using System.Collections.Specialized;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Tracking;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// Hearthpulse's own mulligan guide (task pro-collection, package C1, AC12; metric <c>mulligan.card</c>, rules
/// <c>mull-card-1</c>): the pool's golden answers (<c>server/pool/test/golden/constructed-mulligan.json</c>, made by
/// <c>view-constructed-mulligan.test.mjs</c> from sixty synthetic games) read back through the app's client with the
/// numbers worked out by hand there, the request, what is not trusted, and the deck's slice in the game: its archetype
/// by the pool's rule, the wider slices when it has no value, and the mulligan strip it goes on. The pool is a fake; the
/// clock is the test's.
/// </summary>
public sealed class OwnMulliganTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";
    private const string Route = "/stats/v2/analytics/records/constructed-mulligan";
    private const long Published = 1795694400000;
    private const string Period = """{"line":"constructed","patch":"34.2.0","builds":[231000,231577],"window":"patch","fromDay":20400,"toDay":20418}""";

    /// <summary>A slice under the thresholds, as the pool answers it (and one nobody played).</summary>
    private const string HiddenSlice = """{"games":null,"installs":null,"quality":"small_sample","base":null,"suppressed":null,"cards":[]}""";

    /// <summary>A published slice whose one card has counts and no value: nothing for the overlay to show.</summary>
    private const string CountsOnly = """
        {"games":12,"installs":5,"quality":"small_sample","base":{"num":5,"den":12,"value":0.417,"low":0.193,"high":0.68,"rankable":false},"suppressed":0,"cards":[
          {"card":"WL_001","installs":5,"kept":{"num":4,"den":9,"value":null,"low":null,"high":null,"rankable":false},"opening":null,"drawn":null,
           "played":null,"turnsHeld":null,"turnPlayed":null,"delta":{"opening":null,"drawn":null,"played":null},"quality":"small_sample"}]}
        """;

    private static readonly DateTimeOffset Noon = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly string GoldenFile = Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "constructed-mulligan.json");

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream("""
        [
          {"id":"HERO_07","dbfId":893,"name":"Gul'dan","type":"HERO","cardClass":"WARLOCK"},
          {"id":"HERO_08","dbfId":637,"name":"Jaina Proudmoore","type":"HERO","cardClass":"MAGE"},
          {"id":"GAME_005","dbfId":1746,"name":"The Coin","type":"SPELL","cardClass":"NEUTRAL","cost":0},
          {"id":"WL_001","dbfId":130001,"name":"Flame Imp","type":"MINION","cardClass":"WARLOCK","cost":1},
          {"id":"WL_002","dbfId":130002,"name":"Voidwalker","type":"MINION","cardClass":"WARLOCK","cost":1},
          {"id":"WL_003","dbfId":130003,"name":"Imp Gang Boss","type":"MINION","cardClass":"WARLOCK","cost":3},
          {"id":"WL_004","dbfId":130004,"name":"Doomguard","type":"MINION","cardClass":"WARLOCK","cost":5}
        ]
        """u8.ToArray()));

    /// <summary>A Warlock deck whose core cards are Zoolock's in <see cref="ZooMeta"/>: the pool's rule names it Zoolock.</summary>
    private static readonly DeckDefinition ZooDeck = Deck("WARLOCK", "WL_001", "WL_002", "WL_003", "WL_004");

    /// <summary>The Standard stats of the game's format, one archetype: key Zoolock, name Zoo Warlock.</summary>
    private static readonly ConstructedMeta ZooMeta = new("standard", "legend", "past_week", Noon.UtcDateTime, 1000,
        [new MetaArchetype(7, "Zoolock", "Zoo Warlock", "WARLOCK", 1000, 520, 0.52, 0.1, 0, 0, 0, 0, ["WL_001", "WL_002", "WL_003"], [])], []);

    private readonly string _cache = TestDataFolder.Scratch("ownmull");
    private readonly FakeTimeProvider _time = new(Noon);

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task The_pools_golden_answers_read_back_with_the_numbers_worked_out_by_hand()
    {
        var client = Client(new GoldenPool());
        var query = new OwnMulliganQuery("standard", "all", "MAGE");
        var answer = await OwnMulligan.LoadAsync(client, query);
        Assert.Equal((OwnStatsState.Ok, OwnMulligan.Metric, OwnMulligan.Rules), (answer.State, answer.Metric, answer.RulesVersion));
        var all = OwnMulligan.SliceOf(answer, query)!;
        Assert.Equal((query, new OwnPeriod("constructed", "unknown", null, null, "30d", 20754, 20783), Published), (all.Query, all.Period, all.Published));

        // Sixty games of six installations, two ties among them: every record of the class, 30 won of the 58 won or lost.
        Assert.Equal((60, 6, "ok", 1), (all.Games, all.Installs, all.Quality, all.Suppressed));
        Assert.Equal(new OwnRate(30, 58, 0.517, 0.392, 0.641, false), all.Base);
        var a = all.Card("CARD_A")!;
        Assert.Equal(6, a.Installs);
        // Copies one by one: 60 offered, 36 kept. The Wilson interval of 36 of 60 worked out here as well.
        Assert.Equal(new OwnRate(36, 60, 0.6, 0.474, 0.714, false), a.Kept);
        var (low, high) = Wilson(36, 60);
        Assert.Equal((0.474, 0.714), (Math.Round(low, 3), Math.Round(high, 3)));
        Assert.Equal(new OwnRate(16, 36, 0.444, 0.295, 0.604, false), a.Opening);
        Assert.Equal(new OwnRate(30, 58, 0.517, 0.392, 0.641, false), a.Drawn);
        Assert.Equal(new OwnRate(20, 36, 0.556, 0.396, 0.705, false), a.Played);
        // Held: 3, 3 / 2 / 2, 6 in three rounds of twelve games, 192 turns over 60 copies; first plays 3, 4, 2: 108 over 36 games.
        Assert.Equal(new OwnMean(60, 3.2, 2.825, 3.575, false), a.TurnsHeld);
        Assert.Equal(new OwnMean(36, 3, 2.729, 3.271, false), a.TurnPlayed);
        Assert.Equal(new OwnMulliganDelta(-0.073, 0, 0.039), a.Delta);
        Assert.Equal("ok", a.Quality);

        // Created copies are not counted: E only in its twelve games as a deck card, drawn at 4 and played at once.
        var e = all.Card("CARD_E")!;
        Assert.Equal((new OwnRate(8, 12, 0.667, 0.391, 0.862, false), (OwnRate?)null, (OwnRate?)null), (e.Drawn, e.Kept, e.Opening));
        Assert.Equal(new OwnMean(12, 0, 0, 0, false), e.TurnsHeld);
        Assert.Equal(new OwnMulliganDelta(null, 0.15, 0.15), e.Delta);
        Assert.Equal("small_sample", e.Quality);
        Assert.Null(all.Card("CARD_G"));
        Assert.Null(all.Card("CARD_R"));
        Assert.Equal(["CARD_A", "CARD_S", "CARD_Q1", "CARD_Q2", "CARD_Q3", "CARD_Q4", "CARD_Q5", "CARD_X1", "CARD_Y1", "CARD_E"], all.Cards.Select(c => c.Card));

        // Going first and on the coin are slices of their own.
        var first = (await Slice(client, query with { Coin = "first" }))!;
        var coin = (await Slice(client, query with { Coin = "coin" }))!;
        Assert.Equal((36, new OwnRate(22, 34, 0.647, 0.479, 0.785, false)), (first.Games, first.Base));
        Assert.Equal((24, new OwnRate(8, 24, 0.333, 0.18, 0.533, false)), (coin.Games, coin.Base));
        Assert.Equal(new OwnRate(12, 24, 0.5, 0.314, 0.686, false), first.Card("CARD_A")!.Kept);
        Assert.Equal(new OwnRate(24, 36, 0.667, 0.503, 0.798, false), coin.Card("CARD_A")!.Kept);

        // The archetype's slice holds its own twenty-four games.
        var x = (await Slice(client, query with { Archetype = "Spell Mage" }))!;
        Assert.Equal((24, 6, new OwnRate(12, 24, 0.5, 0.314, 0.686, false)), (x.Games, x.Installs, x.Base));
        Assert.Null(x.Card("CARD_Y1"));
        Assert.Equal((new OwnRate(12, 24, 0.5, 0.314, 0.686, false), new OwnRate(8, 12, 0.667, 0.391, 0.862, false)),
            (x.Card("CARD_A")!.Opening, x.Card("CARD_A")!.Played));
        Assert.Equal(new OwnMulliganDelta(0.167, 0, 0), x.Card("CARD_X1")!.Delta);

        // A slice under the thresholds answers as one nobody played, and it is no slice to show (review m6).
        var silver = query with { Rank = "silver" };
        var hidden = await OwnMulligan.LoadAsync(client, silver);
        Assert.Equal((OwnStatsState.Ok, null, 0), (hidden.State, hidden.Data!.Games, hidden.Data.Cards.Count));
        Assert.Null(OwnMulligan.SliceOf(hidden, silver));
    }

    [Fact]
    public async Task The_request_names_the_slice_with_the_class_in_capitals_and_nothing_of_the_player()
    {
        var pool = new SlicePool();
        await OwnMulligan.LoadAsync(Client(pool), new OwnMulliganQuery("wild", "d4-1", "mage", "Big Spell Mage", "first", "7d", "34.2.0"));
        await OwnMulligan.LoadAsync(Client(pool), new OwnMulliganQuery("standard", "all", "PRIEST"));

        Assert.Equal(
        [
            Route + "?arch=Big%20Spell%20Mage&cls=MAGE&coin=first&fmt=wild&patch=34.2.0&rank=d4-1&window=7d",
            Route + "?cls=PRIEST&coin=any&fmt=standard&rank=all",
        ], pool.Requests);
    }

    [Fact]
    public void A_row_or_a_number_that_cannot_be_true_is_not_read_and_another_shape_is_no_answer()
    {
        var slice = Parse("""
            {"games":"40","installs":-1,"quality":"great","base":{"num":5,"den":4},"suppressed":2.5,"cards":[
              {"card":"CS2_029","installs":5,"kept":{"num":3,"den":4,"value":0.75},"delta":{"opening":0.031,"drawn":1.5,"played":"0.1"},"quality":"ok"},
              {"card":"CS2_030","installs":4},
              {"card":"CS2_031","installs":"9"},
              {"card":"no id!","installs":9},
              {"card":"AB","installs":9},
              {"installs":9},
              "CS2_032",
              {"card":"CS2_033","installs":9,"delta":"none","quality":"great"}]}
            """);

        Assert.Equal((null, null, "small_sample", null, null), (slice.Games, slice.Installs, slice.Quality, slice.Base, slice.Suppressed));
        Assert.Equal(["CS2_029", "CS2_033"], slice.Cards.Select(c => c.Card));
        var row = slice.Card("CS2_029")!;
        Assert.Equal((new OwnRate(3, 4, 0.75, null, null, false), (OwnRate?)null), (row.Kept, row.Opening));
        Assert.Equal((new OwnMulliganDelta(0.031, null, null), "ok"), (row.Delta, row.Quality));
        Assert.Equal((new OwnMulliganDelta(null, null, null), "small_sample"), (slice.Cards[1].Delta, slice.Cards[1].Quality));
        Assert.Null(slice.Card("CS2_030"));

        foreach (var shape in new[] { "[]", "null", "{}", """{"cards":{}}""", "\"cards\"" })
        {
            Assert.Throws<FormatException>(() => Parse(shape));
        }
    }

    [Fact]
    public async Task An_answer_of_other_rules_or_another_metric_is_not_laid_on_the_guide_and_data_of_another_shape_is_offline()
    {
        var query = new OwnMulliganQuery("standard", "all", "MAGE");
        var pool = new SlicePool { Rules = "mull-card-2" };
        var answer = await OwnMulligan.LoadAsync(Client(pool), query);
        Assert.Equal((OwnStatsState.Ok, "mull-card-2"), (answer.State, answer.RulesVersion));
        Assert.Null(OwnMulligan.SliceOf(answer, query));

        Assert.Null(OwnMulligan.SliceOf(answer with { RulesVersion = OwnMulligan.Rules, Metric = "mulligan.keep" }, query));
        Assert.NotNull(OwnMulligan.SliceOf(answer with { RulesVersion = OwnMulligan.Rules }, query));
        Assert.Null(OwnMulligan.SliceOf(answer with { RulesVersion = OwnMulligan.Rules, State = OwnStatsState.NotPublished, Data = null }, query));

        var broken = await OwnMulligan.LoadAsync(Client(new SlicePool { Data = "[]" }), query with { Class = "PRIEST" });
        Assert.Equal(OwnStatsState.Offline, broken.State);
    }

    [Fact]
    public async Task A_slice_that_lists_no_card_is_no_slice_and_one_whose_cards_have_no_value_has_none_to_show()
    {
        // Review m6: the overlay shows its own numbers only where a value exists.
        var query = new OwnMulliganQuery("standard", "all", "MAGE");
        var empty = await OwnMulligan.LoadAsync(Client(new SlicePool { Data = """{"games":40,"installs":6,"quality":"ok","base":null,"suppressed":3,"cards":[]}""" }, "empty"), query);
        Assert.Equal((OwnStatsState.Ok, 40), (empty.State, empty.Data!.Games));
        Assert.Null(OwnMulligan.SliceOf(empty, query));

        var counts = OwnMulligan.SliceOf(await OwnMulligan.LoadAsync(Client(new SlicePool { Data = CountsOnly }, "counts"), query), query)!;
        Assert.Equal((12, 1, false), (counts.Games, counts.Cards.Count, counts.HasValues));
        Assert.True(OwnMulligan.SliceOf(await OwnMulligan.LoadAsync(Client(new SlicePool(), "values"), query), query)!.HasValues);
    }

    [Theory]
    [InlineData("all", null, "all", "any")]
    [InlineData("diamond", true, "d4-1", "first")]
    [InlineData("legend", false, "legend", "coin")]
    [InlineData("top_legend", null, "legend", "any")]
    public void The_deck_asks_for_its_archetype_within_the_class_at_the_bucket_of_the_rank_filter_and_the_coin(string filter, bool? first, string bucket, string coin)
    {
        Assert.Equal(new OwnMulliganQuery("standard", bucket, "WARLOCK", "Zoolock", coin), MulliganGuideSource.OwnQuery("Zoolock", "standard", "warlock", filter, first));
        // No archetype by the pool's rule: the class's slice.
        Assert.Equal(new OwnMulliganQuery("standard", bucket, "WARLOCK", null, coin), MulliganGuideSource.OwnQuery(null, "standard", "WARLOCK", filter, first));
    }

    [Fact]
    public void The_deck_is_its_archetype_by_the_pools_rule_in_its_format_and_class_and_else_its_class()
    {
        Assert.Equal(("Zoolock", "Zoo Warlock"), (MulliganGuideSource.OwnArchetype(ZooDeck, "WARLOCK", "FT_STANDARD", ZooMeta, Cards)?.Key,
            MulliganGuideSource.OwnArchetype(ZooDeck, "WARLOCK", "FT_STANDARD", ZooMeta, Cards)?.Name));

        // The stats of another format, none yet, a deck of another class (a reconnect keeps an earlier game's deck), a
        // deck whose core cards match no archetype: no archetype, the class's slice.
        Assert.Null(MulliganGuideSource.OwnArchetype(ZooDeck, "WARLOCK", "FT_WILD", ZooMeta, Cards));
        Assert.Null(MulliganGuideSource.OwnArchetype(ZooDeck, "WARLOCK", "FT_STANDARD", null, Cards));
        Assert.Null(MulliganGuideSource.OwnArchetype(Deck("MAGE", "WL_001", "WL_002", "WL_003"), "WARLOCK", "FT_STANDARD", ZooMeta, Cards));
        Assert.Null(MulliganGuideSource.OwnArchetype(Deck("WARLOCK", "WL_002", "WL_004"), "WARLOCK", "FT_STANDARD", ZooMeta, Cards));
    }

    [Fact]
    public void The_wider_slices_are_any_coin_then_every_rank_then_the_class_each_once()
    {
        var asked = new OwnMulliganQuery("standard", "legend", "WARLOCK", "Zoolock", "coin");
        Assert.Equal(
            [asked, asked with { Coin = "any" }, asked with { Coin = "any", Rank = "all" }, asked with { Coin = "any", Rank = "all", Archetype = null }],
            MulliganGuideSource.OwnChain(asked));
        var widest = new OwnMulliganQuery("standard", "all", "WARLOCK");
        Assert.Equal([widest], MulliganGuideSource.OwnChain(widest));
    }

    [Fact]
    public async Task The_deck_gets_its_slice_as_soon_as_it_is_known_guide_or_not_and_the_coins_once_the_mulligan_knows_it()
    {
        var api = new MulliganPairsTests.FixtureApi();
        var pool = new SlicePool();
        var (source, changed) = Source(api, pool);
        var deck = new DeckDefinition("Deck", 0, string.Empty, "FT_STANDARD", [], api.DeckList(MulliganPairsTests.Warlock));
        GuideArchetype? Guide(bool? first = null) => source.For("WARLOCK", deck, "FT_STANDARD", CardDb.Empty, null, first);

        // The deck's own numbers are asked for on the first call, before the external guide is out: without stats of the
        // format no archetype is known, so the class's slice, at the default filter's bucket, any coin.
        Guide();
        await source.OwnWork;
        var own = source.OwnFor(deck, "FT_STANDARD")!;
        Assert.Equal(new OwnMulliganQuery("standard", "legend", "WARLOCK"), own.Query);
        Assert.Equal((40, Published, "patch"), (own.Games, own.Published, own.Period!.Window));
        Assert.Equal(new OwnRate(12, 20, 0.6, 0.387, 0.781, false), own.Card("CS2_029")!.Kept);
        Assert.Equal([Route + "?cls=WARLOCK&coin=any&fmt=standard&rank=legend"], pool.Requests);
        Assert.Null(source.OwnFor(deck, "FT_WILD"));

        // The collected deck's guide goes out with them.
        await Until(changed, () => Guide() is { Own: not null });
        Assert.Same(own, Guide()!.Own);

        // The mulligan begins on the coin: the numbers of any coin go at once, those on the coin come.
        Assert.Null(Guide(false)!.Own);
        await Until(changed, () => Guide(false) is { Own.Games: 19 });
        Assert.Equal("coin", source.OwnFor(deck, "FT_STANDARD")!.Query!.Coin);
        Assert.Equal(Route + "?cls=WARLOCK&coin=coin&fmt=standard&rank=legend", pool.Requests[^1]);
    }

    [Fact]
    public async Task The_game_shows_the_first_wider_slice_with_a_value_names_it_and_logs_it()
    {
        var api = new MulliganPairsTests.FixtureApi();
        var asked = new OwnMulliganQuery("standard", "legend", "WARLOCK", "Zoolock", "coin");

        // Zoolock at legend on the coin is hidden and with any coin it lists counts only: every rank, any coin has a value.
        var archetype = new SlicePool { Answer = q => q["arch"] is null || q["rank"] == "all" ? null : q["coin"] == "coin" ? HiddenSlice : CountsOnly };
        var own = await OwnOnTheCoin(Source(api, archetype, folder: "archetype").Source);
        Assert.Equal((asked with { Coin = "any", Rank = "all" }, asked, "Zoo Warlock"), (own!.Query, own.Asked, own.ArchetypeName));
        Assert.Equal(
        [
            Route + "?arch=Zoolock&cls=WARLOCK&coin=coin&fmt=standard&rank=legend",
            Route + "?arch=Zoolock&cls=WARLOCK&coin=any&fmt=standard&rank=legend",
            Route + "?arch=Zoolock&cls=WARLOCK&coin=any&fmt=standard&rank=all",
        ], archetype.Requests);
        Assert.Contains("Mulligan guide: Hearthpulse statistics for standard WARLOCK: 1 card, Zoolock · all · any · patch 34.2.0, wider than Zoolock · legend · coin",
            TestDataFolder.ReadLog(), StringComparison.Ordinal);

        // No slice of the archetype has a value: the class's, every rank, any coin, and no archetype name for it.
        var classOnly = new SlicePool { Answer = q => q["arch"] is null ? null : HiddenSlice };
        own = await OwnOnTheCoin(Source(api, classOnly, folder: "class").Source);
        Assert.Equal((asked with { Coin = "any", Rank = "all", Archetype = null }, asked, null), (own!.Query, own.Asked, own.ArchetypeName));
        Assert.Equal(4, classOnly.Requests.Count);

        // None has one: no numbers, and the log names the slice asked for.
        var none = new SlicePool { Answer = _ => HiddenSlice };
        Assert.Null(await OwnOnTheCoin(Source(api, none, folder: "none").Source));
        Assert.Equal(4, none.Requests.Count);
        Assert.Contains("Mulligan guide: Hearthpulse statistics for standard WARLOCK: none for Zoolock · legend · coin or wider (Ok)",
            TestDataFolder.ReadLog(), StringComparison.Ordinal);

        // A pool without a snapshot answers so for every slice of the view: it is asked once.
        var unpublished = new SlicePool { Reason = "not_published" };
        Assert.Null(await OwnOnTheCoin(Source(api, unpublished, folder: "unpublished").Source));
        Assert.Single(unpublished.Requests);
    }

    [Fact]
    public async Task The_mulligan_strip_carries_the_decks_own_numbers_without_an_external_guide_and_keeps_its_coin_after_the_mulligan()
    {
        var pool = new SlicePool();
        var (source, _) = Source(new MulliganPairsTests.FixtureApi(), pool);
        var parser = new PowerParser(new DateOnly(2026, 11, 26));
        var tracker = new ConstructedTracker { Guide = source, Deck = ZooDeck, Meta = ZooMeta };
        parser.AddListener(tracker);
        Feed(parser, MulliganOnTheCoin);
        var game = parser.Game!;

        // The first update asks for the deck's slice: Zoolock by the pool's rule, on the coin (the Coin is in the hand).
        tracker.BuildView(game, Cards);
        await source.OwnWork;
        var strip = tracker.BuildView(game, Cards).Mulligan!;
        Assert.Equal((new OwnMulliganQuery("standard", "legend", "WARLOCK", "Zoolock", "coin"), 19), (strip.Own!.Query, strip.Own.Games));
        Assert.Equal(Route + "?arch=Zoolock&cls=WARLOCK&coin=coin&fmt=standard&rank=legend", Assert.Single(pool.Requests));
        // The data API has no guide for this deck and the stats no mulligan numbers: no call, and the own numbers make none.
        Assert.All(strip.Cards, c => Assert.Equal(MulliganCall.NoData, c.Call));

        // The hand is kept (QA Q5): the tracker no longer says the coin, and the slice stays the coin's: nothing is
        // dropped or asked again.
        Feed(parser, "DebugPrintPower() - TAG_CHANGE Entity=Me#1111 tag=MULLIGAN_STATE value=DONE ");
        Assert.Null(tracker.BuildView(game, Cards).Mulligan);
        Assert.Same(strip.Own, source.OwnFor(ZooDeck, "FT_STANDARD"));
        await source.OwnWork;
        Assert.Same(strip.Own, source.OwnFor(ZooDeck, "FT_STANDARD"));
        Assert.Single(pool.Requests);
    }

    [Fact]
    public async Task Own_numbers_are_asked_again_in_time_dropped_when_withdrawn_and_dropped_at_once_with_the_pools_address()
    {
        var api = new MulliganPairsTests.FixtureApi();
        var pool = new SlicePool();
        var address = Pool;
        var (source, changed) = Source(api, pool, () => address);
        var deck = new DeckDefinition("Deck", 0, string.Empty, "FT_STANDARD", [], api.DeckList(MulliganPairsTests.Warlock));
        GuideArchetype? Guide() => source.For("WARLOCK", deck, "FT_STANDARD", CardDb.Empty);
        await Until(changed, () => Guide() is { Own: not null });
        var shown = Guide()!.Own;
        Assert.Single(pool.Requests);

        // Inside the refresh time nothing is looked up; past it the copy on disk is still young: the pool is not asked
        // and the guide keeps the same numbers, with no change raised.
        _time.Advance(MulliganGuideSource.PairsRefresh - TimeSpan.FromSeconds(1));
        Assert.Same(shown, Guide()!.Own);
        await source.OwnWork;
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Same(shown, Guide()!.Own);
        await source.OwnWork;
        Assert.Same(shown, Guide()!.Own);
        Assert.Single(pool.Requests);

        // Past the copy's six hours the pool is asked, answers "not published" after a deletion, and the guide loses them.
        pool.Reason = "rebuilding";
        _time.Advance(OwnStatsClient.MaxAge);
        await Until(changed, () => Guide() is { Own: null });
        Assert.Equal(2, pool.Requests.Count);

        // Published again; then another pool in the settings: the numbers of the old one go in the same call.
        pool.Reason = null;
        _time.Advance(OwnStatsClient.MaxAge);
        await Until(changed, () => Guide() is { Own: not null });
        address = "https://other.test/stats";
        Assert.Null(Guide()!.Own);
        await Until(changed, () => Guide() is { Own: not null });
        Assert.StartsWith("https://other.test/", pool.Uris[^1], StringComparison.Ordinal);

        // No pool at all: dropped at once, and nothing is asked.
        var asked = pool.Requests.Count;
        address = string.Empty;
        Assert.Null(Guide()!.Own);
        await source.OwnWork;
        Assert.Equal(asked, pool.Requests.Count);
    }

    [Fact]
    public async Task A_backwards_wall_clock_drops_the_own_numbers_before_the_refresh_time()
    {
        var api = new MulliganPairsTests.FixtureApi();
        var pool = new SlicePool();
        var clock = new OffsetClock(_time);
        var (source, changed) = Source(api, pool, time: clock);
        var deck = new DeckDefinition("Deck", 0, string.Empty, "FT_STANDARD", [], api.DeckList(MulliganPairsTests.Warlock));
        GuideArchetype? Guide() => source.For("WARLOCK", deck, "FT_STANDARD", CardDb.Empty);
        await Until(changed, () => Guide() is { Own: not null });

        // The wall clock alone goes back a day: the copy is from the future to the client, which deletes it and asks again.
        clock.Offset = -TimeSpan.FromDays(1);
        pool.Reason = "not_published";
        Assert.Null(Guide()!.Own);
        await source.OwnWork;
        Assert.Null(Guide()!.Own);
        Assert.Equal(2, pool.Requests.Count);
    }

    [Fact]
    public Task The_app_lays_its_own_numbers_on_the_mulligan_guide() =>
        AppServicesTests.With(new AppSettings(), (services, _) =>
        {
            Assert.Same(services.OwnStats, services.MulliganGuide.Own);
            return Task.CompletedTask;
        });

    /// <summary>A ranked Standard game of the local player (Me#1111, Warlock) in the mulligan, on the coin: two cards and the Coin.</summary>
    private static readonly string[] MulliganOnTheCoin =
    [
        "DebugPrintPower() - CREATE_GAME",
        "DebugPrintPower() -     GameEntity EntityID=1",
        "DebugPrintPower() -         tag=CARDTYPE value=GAME",
        "DebugPrintPower() -         tag=TURN value=1",
        "DebugPrintPower() -     Player EntityID=2 PlayerID=1 GameAccountId=[hi=144115198130930503 lo=11]",
        "DebugPrintPower() -         tag=CONTROLLER value=1",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() -         tag=HERO_ENTITY value=20",
        "DebugPrintPower() -     Player EntityID=3 PlayerID=2 GameAccountId=[hi=144115198130930503 lo=22]",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() - FULL_ENTITY - Creating ID=20 CardID=HERO_07",
        "DebugPrintPower() -     tag=ZONE value=PLAY",
        "DebugPrintPower() -     tag=CONTROLLER value=1",
        "DebugPrintPower() -     tag=CARDTYPE value=HERO",
        "DebugPrintGame() - GameType=GT_RANKED",
        "DebugPrintGame() - FormatType=FT_STANDARD",
        "DebugPrintGame() - PlayerID=1, PlayerName=Me#1111",
        "DebugPrintGame() - PlayerID=2, PlayerName=UNKNOWN HUMAN PLAYER",
        .. InHand(30, "WL_001", "MINION", 1),
        .. InHand(31, "WL_003", "MINION", 2),
        .. InHand(32, "GAME_005", "SPELL", 3),
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1111 tag=MULLIGAN_STATE value=INPUT ",
    ];

    private static string[] InHand(int id, string cardId, string type, int position) =>
    [
        $"DebugPrintPower() - FULL_ENTITY - Creating ID={id} CardID={cardId}",
        "DebugPrintPower() -     tag=ZONE value=HAND",
        "DebugPrintPower() -     tag=CONTROLLER value=1",
        $"DebugPrintPower() -     tag=CARDTYPE value={type}",
        $"DebugPrintPower() -     tag=ZONE_POSITION value={position}",
    ];

    private static void Feed(PowerParser parser, params string[] bodies)
    {
        foreach (var body in bodies)
        {
            parser.Feed("D 12:30:00.0000000 GameState." + body);
        }
    }

    /// <summary>A deck code of the class's default hero with two copies of each card, read back as the game names a deck.</summary>
    private static DeckDefinition Deck(string playerClass, params string[] ids) =>
        DeckString.TryDecode(DeckString.Encode(ids.ToDictionary(id => id, _ => 2, StringComparer.Ordinal), playerClass, "Standard", Cards)!)!;

    /// <summary>The Zoolock deck's own numbers once its first lookup, in the mulligan on the coin, has finished.</summary>
    private static async Task<OwnMulliganSlice?> OwnOnTheCoin(MulliganGuideSource source)
    {
        source.For("WARLOCK", ZooDeck, "FT_STANDARD", Cards, null, false, ZooMeta);
        await source.OwnWork;
        return source.OwnFor(ZooDeck, "FT_STANDARD");
    }

    private static async Task Until(SemaphoreSlim changed, Func<bool> shown)
    {
        while (!shown())
        {
            Assert.True(await changed.WaitAsync(TimeSpan.FromMinutes(1)));
        }
    }

    private OwnStatsClient Client(HttpMessageHandler pool, string folder = "pool") => new(new HttpClient(pool), () => Pool, Path.Combine(_cache, folder), _time);

    private static async Task<OwnMulliganSlice?> Slice(OwnStatsClient client, OwnMulliganQuery query) =>
        OwnMulligan.SliceOf(await OwnMulligan.LoadAsync(client, query), query);

    private (MulliganGuideSource Source, SemaphoreSlim Changed) Source(MulliganPairsTests.FixtureApi api, SlicePool pool, Func<string?>? address = null,
        TimeProvider? time = null, string folder = "pool")
    {
        var clock = time ?? _time;
        var source = new MulliganGuideSource(new HearthpulseData(new HearthpulseApi(new HttpClient(api), "https://api.test/"), Path.Combine(_cache, "api")))
        {
            Time = clock,
            Own = new OwnStatsClient(new HttpClient(pool), address ?? (() => Pool), Path.Combine(_cache, folder), clock),
        };
        var changed = new SemaphoreSlim(0);
        source.Changed += () => changed.Release();
        return (source, changed);
    }

    private static OwnMulliganSlice Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return OwnMulligan.Parse(doc.RootElement);
    }

    /// <summary>The Wilson score interval worked out by hand, apart from the pool (z = 1.96).</summary>
    private static (double Low, double High) Wilson(int k, int n)
    {
        const double z = 1.96;
        double p = (double)k / n, denominator = 1 + (z * z / n), centre = p + (z * z / (2 * n));
        var spread = z * Math.Sqrt((p * (1 - p) / n) + (z * z / (4.0 * n * n)));
        return ((centre - spread) / denominator, (centre + spread) / denominator);
    }

    /// <summary>
    /// The pool of the golden file: each request is answered with the golden answer of the same slice (the pool's defaults
    /// filled in: Standard, every rank, any coin); a slice the file does not hold is a 404.
    /// </summary>
    private sealed class GoldenPool : HttpMessageHandler
    {
        private static readonly (string Name, string? Default)[] Parameters = [("fmt", "standard"), ("rank", "all"), ("coin", "any"), ("cls", null), ("arch", null)];

        private readonly List<(Dictionary<string, string> Query, string Answer)> _answers = [];

        public GoldenPool()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(GoldenFile));
            foreach (var entry in doc.RootElement.GetProperty("answers").EnumerateArray())
            {
                var query = entry.GetProperty("query").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
                _answers.Add((query, entry.GetProperty("answer").GetRawText()));
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var asked = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var found = _answers.FirstOrDefault(a => Parameters.All(p => (a.Query.GetValueOrDefault(p.Name) ?? p.Default) == (asked[p.Name] ?? p.Default)));
            return Task.FromResult(found.Answer is { } text
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"ok":false,"error":"not_found"}""") });
        }
    }

    /// <summary>
    /// A pool that answers every slice it is asked for: 40 games, 19 on the coin and 21 going first, one card with a value;
    /// or the data <see cref="Answer"/> gives for the query, the reason it has none (<see cref="Reason"/>), other rules,
    /// or data of another shape. Records each request's path.
    /// </summary>
    private sealed class SlicePool : HttpMessageHandler
    {
        public string? Reason { get; set; }

        public string Rules { get; init; } = OwnMulligan.Rules;

        public string? Data { get; init; }

        /// <summary>The data of a slice by its query; null leaves it to <see cref="Data"/> and the default.</summary>
        public Func<NameValueCollection, string?>? Answer { get; init; }

        public List<string> Requests { get; } = [];

        public List<string> Uris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            lock (Requests)
            {
                Requests.Add(uri.PathAndQuery);
                Uris.Add(uri.AbsoluteUri);
            }

            var query = HttpUtility.ParseQueryString(uri.Query);
            var games = query["coin"] switch { "coin" => 19, "first" => 21, _ => 40 };
            var data = Answer?.Invoke(query) ?? Data ?? $$"""
                {"games":{{games}},"installs":6,"quality":"ok","base":{"num":20,"den":38,"value":0.526,"low":0.373,"high":0.675,"rankable":false},"suppressed":0,"cards":[
                  {"card":"CS2_029","installs":6,"kept":{"num":12,"den":20,"value":0.6,"low":0.387,"high":0.781,"rankable":false},"opening":null,"drawn":null,
                   "played":null,"turnsHeld":null,"turnPlayed":null,"delta":{"opening":null,"drawn":null,"played":null},"quality":"small_sample"}]}
                """;
            var body = Reason is { } reason
                ? $$"""{"v":2,"source":"game_records","view":"constructed-mulligan","metric":"mulligan.card","rulesVersion":"{{Rules}}","derivers":{},"available":false,"reason":"{{reason}}","published":null,"stale":false,"thresholds":{"minInstalls":5,"minGames":10},"period":null,"windows":[],"data":null}"""
                : $$"""{"v":2,"source":"game_records","view":"constructed-mulligan","metric":"mulligan.card","rulesVersion":"{{Rules}}","derivers":{"deck":"deck-1"},"available":true,"reason":null,"published":{{Published}},"stale":false,"thresholds":{"minInstalls":5,"minGames":10},"period":{{Period}},"windows":[{"patch":"34.2.0","window":"patch"}],"data":{{data}}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    /// <summary>The test's clock with its wall time moved by <see cref="Offset"/>; elapsed time is the clock's own.</summary>
    private sealed class OffsetClock(TimeProvider clock) : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow() + Offset;

        public override long GetTimestamp() => clock.GetTimestamp();

        public override long TimestampFrequency => clock.TimestampFrequency;
    }
}

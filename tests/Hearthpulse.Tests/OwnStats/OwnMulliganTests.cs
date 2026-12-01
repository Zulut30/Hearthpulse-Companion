using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// Hearthpulse's own mulligan guide (task pro-collection, package C1, AC12; metric <c>mulligan.card</c>, rules
/// <c>mull-card-1</c>): the pool's golden answers (<c>server/pool/test/golden/constructed-mulligan.json</c>, made by
/// <c>view-constructed-mulligan.test.mjs</c> from thirty synthetic games) read back through the app's client with the
/// numbers worked out by hand there, the request, what is not trusted, and the slice on the guide in the game. The pool is
/// a fake; the clock is the test's.
/// </summary>
public sealed class OwnMulliganTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";
    private const string Route = "/stats/v2/analytics/records/constructed-mulligan";
    private const long Published = 1795694400000;
    private const string Period = """{"line":"constructed","patch":"34.2.0","builds":[231000,231577],"window":"patch","fromDay":20400,"toDay":20418}""";

    private static readonly DateTimeOffset Noon = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly string GoldenFile = Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "constructed-mulligan.json");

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

        // Thirty games of six installations, the tie among them; 15 won of the 29 won or lost.
        Assert.Equal((30, 6, "ok", 1), (all.Games, all.Installs, all.Quality, all.Suppressed));
        Assert.Equal(new OwnRate(15, 29, 0.517, 0.344, 0.686, false), all.Base);
        var a = all.Card("CARD_A")!;
        Assert.Equal(6, a.Installs);
        // Copies one by one: 30 offered, 18 kept. The Wilson interval of 18 of 30 worked out here as well.
        Assert.Equal(new OwnRate(18, 30, 0.6, 0.423, 0.754, false), a.Kept);
        var (low, high) = Wilson(18, 30);
        Assert.Equal((0.423, 0.754), (Math.Round(low, 3), Math.Round(high, 3)));
        Assert.Equal(new OwnRate(8, 18, 0.444, 0.246, 0.663, false), a.Opening);
        Assert.Equal(new OwnRate(15, 29, 0.517, 0.344, 0.686, false), a.Drawn);
        Assert.Equal(new OwnRate(10, 18, 0.556, 0.337, 0.754, false), a.Played);
        // Held: 3, 3 / 2 / 2, 6 in three rounds of six games, 96 turns over 30 copies; first plays 3, 4, 2: 54 over 18 games.
        Assert.Equal(new OwnMean(30, 3.2, 2.665, 3.735, false), a.TurnsHeld);
        Assert.Equal(new OwnMean(18, 3, 2.612, 3.388, false), a.TurnPlayed);
        Assert.Equal(new OwnMulliganDelta(-0.073, 0, 0.039), a.Delta);
        Assert.Equal("ok", a.Quality);

        // Created copies are not counted: E only in its six games as a deck card, under 10 games a count without a value.
        var e = all.Card("CARD_E")!;
        Assert.Equal((new OwnRate(4, 6, null, null, null, false), (OwnRate?)null), (e.Drawn, e.Kept));
        Assert.Equal(new OwnMean(6, null, null, null, false), e.TurnsHeld);
        Assert.Equal(new OwnMulliganDelta(null, null, null), e.Delta);
        Assert.Equal("small_sample", e.Quality);
        Assert.Null(all.Card("CARD_G"));
        Assert.Null(all.Card("CARD_R"));
        Assert.Equal(["CARD_A", "CARD_S", "CARD_Q1", "CARD_Q2", "CARD_Q3", "CARD_Q4", "CARD_Q5", "CARD_X1", "CARD_Y1", "CARD_E"], all.Cards.Select(c => c.Card));

        // Going first and on the coin are slices of their own.
        var first = (await Slice(client, query with { Coin = "first" }))!;
        var coin = (await Slice(client, query with { Coin = "coin" }))!;
        Assert.Equal((18, new OwnRate(11, 17, 0.647, 0.413, 0.827, false)), (first.Games, first.Base));
        Assert.Equal((12, new OwnRate(4, 12, 0.333, 0.138, 0.609, false)), (coin.Games, coin.Base));
        Assert.Equal(new OwnRate(6, 12, 0.5, 0.254, 0.746, false), first.Card("CARD_A")!.Kept);
        Assert.Equal(new OwnRate(12, 18, 0.667, 0.437, 0.837, false), coin.Card("CARD_A")!.Kept);

        // The archetype's slice holds its own twelve games; nesting hid A's opening and played win rates there.
        var x = (await Slice(client, query with { Archetype = "Spell Mage" }))!;
        Assert.Equal((12, 6, new OwnRate(6, 12, 0.5, 0.254, 0.746, false)), (x.Games, x.Installs, x.Base));
        Assert.Null(x.Card("CARD_Y1"));
        Assert.Equal((null, null), (x.Card("CARD_A")!.Opening, x.Card("CARD_A")!.Played));
        Assert.Equal(new OwnMulliganDelta(null, 0, 0), x.Card("CARD_X1")!.Delta);

        // A slice under the thresholds answers as one nobody played: no totals, no cards.
        var hidden = (await Slice(client, query with { Archetype = "Spell Mage", Coin = "first" }))!;
        Assert.Equal((null, null, "small_sample", null, null, 0), (hidden.Games, hidden.Installs, hidden.Quality, hidden.Base, hidden.Suppressed, hidden.Cards.Count));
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

    [Theory]
    [InlineData("all", null, "all", "any")]
    [InlineData("diamond", true, "d4-1", "first")]
    [InlineData("legend", false, "legend", "coin")]
    [InlineData("top_legend", null, "legend", "any")]
    public void The_guide_asks_for_its_archetype_within_the_class_at_the_bucket_of_the_rank_filter_and_the_coin(string filter, bool? first, string bucket, string coin)
    {
        var guide = new GuideArchetype(1, "Zoo Warlock", "WARLOCK", [], [], string.Empty) { HsguruArchetype = "Zoolock" };

        Assert.Equal(new OwnMulliganQuery("standard", bucket, "WARLOCK", "Zoolock", coin), MulliganGuideSource.OwnQuery(guide, "standard", "warlock", filter, first));
        // Without an HSGuru archetype (the guide of a collected deck), the class's slice.
        Assert.Null(MulliganGuideSource.OwnQuery(guide with { HsguruArchetype = null }, "standard", "WARLOCK", filter, first).Archetype);
    }

    [Fact]
    public async Task The_guide_in_the_game_gets_its_class_slice_once_it_is_out_and_the_coins_slice_once_the_mulligan_knows_it()
    {
        var api = new MulliganPairsTests.FixtureApi();
        var pool = new SlicePool();
        var (source, changed) = Source(api, pool);
        var deck = new DeckDefinition("Deck", 0, string.Empty, "FT_STANDARD", [], api.DeckList(MulliganPairsTests.Warlock));
        GuideArchetype? Guide(bool? first = null) => source.For("WARLOCK", deck, "FT_STANDARD", CardDb.Empty, null, first);

        // Nothing is asked before the guide is out: the guide names the archetype.
        Assert.Null(Guide());
        await source.OwnWork;
        Assert.Empty(pool.Requests);

        // The collected deck's guide names no HSGuru archetype: the class's slice at the default filter's bucket, any coin.
        await Until(changed, () => Guide() is { Own: not null });
        var own = Guide()!.Own!;
        Assert.Equal(new OwnMulliganQuery("standard", "legend", "WARLOCK"), own.Query);
        Assert.Equal((40, Published, "patch"), (own.Games, own.Published, own.Period!.Window));
        Assert.Equal(new OwnRate(12, 20, 0.6, 0.387, 0.781, false), own.Card("CS2_029")!.Kept);
        Assert.Equal([Route + "?cls=WARLOCK&coin=any&fmt=standard&rank=legend"], pool.Requests);

        // The mulligan begins on the coin: the numbers of any coin go at once, those on the coin come.
        Assert.Null(Guide(false)!.Own);
        await Until(changed, () => Guide(false) is { Own.Games: 19 });
        Assert.Equal("coin", Guide(false)!.Own!.Query!.Coin);
        Assert.Equal(Route + "?cls=WARLOCK&coin=coin&fmt=standard&rank=legend", pool.Requests[^1]);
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

    private static async Task Until(SemaphoreSlim changed, Func<bool> shown)
    {
        while (!shown())
        {
            Assert.True(await changed.WaitAsync(TimeSpan.FromMinutes(1)));
        }
    }

    private OwnStatsClient Client(HttpMessageHandler pool) => new(new HttpClient(pool), () => Pool, Path.Combine(_cache, "pool"), _time);

    private static async Task<OwnMulliganSlice?> Slice(OwnStatsClient client, OwnMulliganQuery query) =>
        OwnMulligan.SliceOf(await OwnMulligan.LoadAsync(client, query), query);

    private (MulliganGuideSource Source, SemaphoreSlim Changed) Source(MulliganPairsTests.FixtureApi api, SlicePool pool, Func<string?>? address = null,
        TimeProvider? time = null)
    {
        var clock = time ?? _time;
        var source = new MulliganGuideSource(new HearthpulseData(new HearthpulseApi(new HttpClient(api), "https://api.test/"), Path.Combine(_cache, "api")))
        {
            Time = clock,
            Own = new OwnStatsClient(new HttpClient(pool), address ?? (() => Pool), Path.Combine(_cache, "pool"), clock),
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
    /// A pool that answers every slice it is asked for: 40 games, 19 on the coin and 21 going first, one card; or the
    /// reason it has none (<see cref="Reason"/>), other rules, or data of another shape. Records each request's path.
    /// </summary>
    private sealed class SlicePool : HttpMessageHandler
    {
        public string? Reason { get; set; }

        public string Rules { get; init; } = OwnMulligan.Rules;

        public string? Data { get; init; }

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

            var games = HttpUtility.ParseQueryString(uri.Query)["coin"] switch { "coin" => 19, "first" => 21, _ => 40 };
            var data = Data ?? $$"""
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

using System.Globalization;
using System.Net;
using System.Text;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

/// <summary>
/// The Timewarped tavern (TASK-2026-12-02-bg-overlay-redesign C1: AC11a, AC11c, AC18, contract K1): each Battlegrounds
/// choice keeps the main tribe of the player's own board when it opened, and a game whose log reveals the tavern's system
/// entity (BG34_BlackMarket) carries <see cref="BattlegroundsView.Timewarp"/>: the board tribe now, the open tavern offer
/// with letters from Hearthpulse's own numbers and the pool of Timewarped minions. The lines follow the owner's log of
/// 2026-12-02 (11:10:17 the entity, 11:15:48 the offer, choice id=2, five options, CountMax=1); the numbers come from a
/// fake pool, and no snapshot waits for it.
/// </summary>
public sealed class BgTimewarpTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";
    private const string Mushroom = "BG37_Giant_805";
    private const string Slither = "BG37_Giant_911";
    private const string Scroll = "BG34_Treasure_610";
    private const string Saurolisk = "BG34_Giant_202";
    private const string HeroPower = "BG37_HeroPowerSpell_000";

    // HearthstoneJSON writes the Timewarp flag as a number (cards.json of 2026-11-15: 354 times "battlegroundsTimewarpCard":1);
    // the golden copy keeps true, which the reader takes too.
    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream("""
        [
          {"id":"BG_BEAST_1","dbfId":80001,"name":"Beast 1","type":"MINION","races":["BEAST"],"techLevel":1},
          {"id":"BG_BEAST_2","dbfId":80002,"name":"Beast 2","type":"MINION","races":["BEAST"],"techLevel":2},
          {"id":"BG_BEAST_3","dbfId":80003,"name":"Beast 3","type":"MINION","races":["BEAST"],"techLevel":3},
          {"id":"BG_MECH","dbfId":80004,"name":"Mech","type":"MINION","races":["MECHANICAL"],"techLevel":2},
          {"id":"BG_AMALGAM","dbfId":80005,"name":"Amalgam","type":"MINION","races":["ALL"],"techLevel":4},
          {"id":"BG_UNDEAD","dbfId":80006,"name":"Undead","type":"MINION","races":["UNDEAD"],"techLevel":2},
          {"id":"BG37_Giant_805","dbfId":80011,"name":"Timewarped Mushroom","type":"MINION","races":["UNDEAD"],"techLevel":3,"battlegroundsTimewarpCard":1},
          {"id":"BG37_Giant_911","dbfId":80012,"name":"Timewarped Slither","type":"MINION","races":["NAGA"],"techLevel":5,"battlegroundsTimewarpCard":1},
          {"id":"BG34_Giant_202","dbfId":80013,"name":"Timewarped Saurolisk","type":"MINION","races":["BEAST"],"techLevel":3,"battlegroundsTimewarpCard":1},
          {"id":"BG34_Giant_202_G","dbfId":80014,"name":"Timewarped Saurolisk","type":"MINION","races":["BEAST"],"techLevel":3,"battlegroundsTimewarpCard":true,"battlegroundsNormalDbfId":80013},
          {"id":"BG34_Treasure_610","dbfId":80015,"name":"Timewarped Scroll","type":"BATTLEGROUND_SPELL","techLevel":3},
          {"id":"BG37_HeroPowerSpell_000","dbfId":80016,"name":"Snake Eyes' Power","type":"BATTLEGROUND_SPELL"}
        ]
        """u8.ToArray()));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hp-timewarp-" + Guid.NewGuid().ToString("N"));
    private readonly HearthstoneMemory _memory = new();
    private readonly HistoryStore _history;
    private readonly GameSession _session;
    private readonly List<Func<Task>> _loads = [];
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 11, 10, 0, TimeSpan.Zero));
    private DateTime _now = new(2026, 12, 2, 11, 10, 0, DateTimeKind.Utc);
    private int _ran;
    private bool _endpointFails;

    public BgTimewarpTests()
    {
        Directory.CreateDirectory(_folder);
        _history = new HistoryStore(Path.Combine(_folder, "history.db"));
        _session = new GameSession(_history, _memory)
        {
            Clock = () => _now,
            IsHearthstoneRunning = () => true,
            ReadsMemory = false,
            Cards = Cards,
        };
        _session.OnSessionStarted("Hearthstone_2026_12_02_11_08_00", new DateTime(2026, 12, 2, 11, 8, 0), attachedMidSession: false);
    }

    public void Dispose()
    {
        _memory.Dispose();
        SqliteConnection.ClearAllPools();
        TestDataFolder.TryDelete(_folder);
    }

    // ---- letters ----------------------------------------------------------------------------------

    [Theory]
    [InlineData(3.74, false, "S")]
    [InlineData(3.75, false, "A")]
    [InlineData(4.349, false, "B")]
    [InlineData(4.64, false, "C")]
    [InlineData(4.65, false, "D")]
    [InlineData(2.12, true, "S")]   // 2·2.12 − 0.5 = 3.74
    [InlineData(2.125, true, "A")]  // 3.75
    [InlineData(2.5, true, "C")]    // 4.5
    [InlineData(2.575, true, "D")]  // 4.65
    public void A_letter_is_the_advisor_tier_of_the_mean_place_in_Duos_of_twice_it_less_a_half(double mean, bool duos, string letter)
    {
        Assert.Equal(letter, BgTimewarp.LetterOf(mean, duos));
    }

    [Fact]
    public void Only_the_system_entity_offers_the_Timewarped_tavern()
    {
        Assert.True(BgTimewarp.IsTavern("BG34_BlackMarket"));
        Assert.False(BgTimewarp.IsTavern("BG34_BlackMarket_Skip"));
        Assert.False(BgTimewarp.IsTavern("bg34_blackmarket"));
        Assert.False(BgTimewarp.IsTavern(null));
    }

    // ---- what a choice records (AC11a) ------------------------------------------------------------

    [Fact]
    public void A_choice_keeps_the_board_tribe_it_opened_at_and_the_open_offer_names_its_source()
    {
        Play([.. Setup, .. Board(), .. SystemEntity(), .. TavernOffer()]);
        var view = Bg();
        // Three Beasts and a Mech, by card data: a Beast board.
        var choice = Assert.Single(view.Choices);
        Assert.Equal(("discover", "BG34_BlackMarket"), (choice.Kind, choice.Source));
        Assert.Equal([Mushroom, Slither, Scroll, Saurolisk, HeroPower], choice.Offered);
        Assert.Equal(new BgTableTribe("BEAST", 3, 4), choice.Table);
        Assert.Equal("BG34_BlackMarket", view.DiscoverSourceCardId);

        // A Beast sold after the offer opened: the choice keeps its board, the live view has the new one.
        Play([Tag(62, "ZONE", "REMOVEDFROMGAME"), .. Pick(2762, Slither)]);
        view = Bg();
        Assert.Equal(new BgTableTribe("BEAST", 3, 4), Assert.Single(view.Choices).Table);
        Assert.Equal([Slither], view.Choices[0].Picked);
        Assert.Null(view.DiscoverSourceCardId);
        Assert.Equal(new BgTableTribe("BEAST", 2, 3), view.Timewarp!.Table);
        Assert.Empty(view.Timewarp.Offer);
    }

    [Fact]
    public void A_choice_on_an_empty_board_has_no_table_and_an_amalgam_counts_for_every_tribe()
    {
        Play([.. Setup, .. SystemEntity(), .. TavernOffer()]);
        Assert.Null(Assert.Single(Bg().Choices).Table);

        Play([.. Pick(2762, Slither), .. Entity(70, "BG_AMALGAM", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            .. Entity(71, "BG_UNDEAD", Me, "PLAY", "MINION", "ZONE_POSITION=2"), .. TavernOffer(id: 3, first: 2800)]);
        Assert.Equal(new BgTableTribe("UNDEAD", 2, 2), Bg().Choices[1].Table);
    }

    // ---- the live view (AC11c, AC9 data) ------------------------------------------------------------

    [Fact]
    public void A_game_without_the_system_entity_has_no_Timewarped_tavern()
    {
        _session.SetTimewarpStats(Source(Ok()));
        Play([.. Setup, .. Board(), .. Entity(2761, Mushroom, Me, "SETASIDE", "MINION", "TECH_LEVEL=3")]);
        Assert.Null(Bg().Timewarp);
        Assert.Empty(_loads);
    }

    [Fact]
    public async Task The_open_tavern_offer_gets_letters_for_the_board_tribe_in_on_screen_order()
    {
        _session.SetTimewarpStats(Source(Ok()));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        await LoadAll();
        Tick();
        var timewarp = Bg().Timewarp!;
        Assert.Equal(OwnStatsState.Ok, timewarp.State);
        Assert.Equal(new BgTableTribe("BEAST", 3, 4), timewarp.Table);
        Assert.Empty(timewarp.Offer);

        Play(TavernOffer());
        timewarp = Bg().Timewarp!;
        Assert.Equal([Mushroom, Slither, Scroll, Saurolisk, HeroPower], timewarp.Offer.Select(c => c.CardId));
        Assert.Equal([0, 1, 2, 3, 4], timewarp.Offer.Select(c => c.Slot));
        // The Mushroom has no Beast row: every board's numbers, not precise enough to rank. The Slither has its Beast row.
        // The Saurolisk's Beast row is under the thresholds: every board's. The hero power has no row at all.
        Assert.Equal(new BgTimewarpCard(Mushroom, "Timewarped Mushroom", 3, 0, "A", 3.9, 0.25, 40, false, true) { HalfWidth = 0.65 }, timewarp.Offer[0]);
        Assert.Equal(new BgTimewarpCard(Slither, "Timewarped Slither", 5, 1, "S", 3.6, 0.5, 60, true, false) { HalfWidth = 0.2 }, timewarp.Offer[1]);
        Assert.Equal(("D", true), (timewarp.Offer[2].Letter, timewarp.Offer[2].AllTribes));
        Assert.Equal(("C", 4.5, true), (timewarp.Offer[3].Letter, timewarp.Offer[3].Placement, timewarp.Offer[3].AllTribes));
        Assert.Equal(new BgTimewarpCard(HeroPower, "Snake Eyes' Power", 0, 4, null, null, null, 0, false, false), timewarp.Offer[4]);
    }

    [Fact]
    public async Task The_half_width_comes_from_the_row_the_place_comes_from_and_is_null_without_a_place()
    {
        _session.SetTimewarpStats(Source(Ok()));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        await LoadAll();
        Play(TavernOffer());
        var offer = Bg().Timewarp!.Offer;
        // The Slither's own Beast row (±0.2), the Saurolisk's row of every board (its Beast row has no place, ±0.3), the
        // Mushroom's row of every board (±0.65); the hero power has no row.
        Assert.Equal([0.2, 0.65, 0.3, null], new[] { offer[1], offer[0], offer[3], offer[4] }.Select(c => c.HalfWidth));
        Assert.Equal((false, true, true), (offer[1].AllTribes, offer[0].AllTribes, offer[3].AllTribes));
    }

    [Fact]
    public async Task A_combat_keeps_the_board_tribe_of_the_tavern_before_it()
    {
        _session.SetTimewarpStats(Source(Ok()));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        await LoadAll();
        Tick();
        var before = Bg().Timewarp!;
        Assert.Equal("BEAST", before.Table!.Key);

        // The combat starts and the fight summons three Undead on the player's side: the panel keeps the Beast board.
        Play([Game("BOARD_VISUAL_STATE", 2),
            .. Entity(80, "BG_UNDEAD", Me, "PLAY", "MINION", "ZONE_POSITION=5"),
            .. Entity(81, "BG_UNDEAD", Me, "PLAY", "MINION", "ZONE_POSITION=6"),
            .. Entity(82, "BG_UNDEAD", Me, "PLAY", "MINION", "ZONE_POSITION=7")]);
        var fight = Bg();
        Assert.True(fight.InCombat);
        Assert.Equal(before.Table, fight.Timewarp!.Table);
        Assert.Same(before.Pool, fight.Timewarp.Pool);
    }

    [Fact]
    public async Task The_pool_lists_the_Timewarped_minions_by_tier_letter_and_place_and_is_made_again_only_for_another_board_key()
    {
        _session.SetTimewarpStats(Source(Ok()));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        await LoadAll();
        Tick();
        var first = Bg().Timewarp!;
        // Normal copies of the flagged minions (the golden Saurolisk and the spells left out); tier 3 by letter, then tier 5.
        Assert.Equal([(Mushroom, 3, "A"), (Saurolisk, 3, "C"), (Slither, 5, "S")], first.Pool.Select(c => (c.CardId, c.Tier, c.Letter)));
        Assert.All(first.Pool, c => Assert.Equal(-1, c.Slot));

        // The same board in later snapshots, an offer opening on it: the same list.
        Play(Tag(60, "ATK", 5));
        Play(TavernOffer());
        Assert.Same(first.Pool, Bg().Timewarp!.Pool);

        // One Beast fewer: under three, the board is MIXED and the Slither reads every board's row.
        Play(Tag(62, "ZONE", "REMOVEDFROMGAME"));
        var mixed = Bg().Timewarp!;
        Assert.NotSame(first.Pool, mixed.Pool);
        Assert.Equal("MIXED", mixed.Table!.Key);
        var slither = mixed.Pool.Single(c => c.CardId == Slither);
        Assert.Equal(("B", true), (slither.Letter, slither.AllTribes));
    }

    [Fact]
    public async Task Duos_reads_the_Duos_answer_and_its_letters()
    {
        var handler = new FakePool(Ok(places: 4));
        _session.SetTimewarpStats(Source(handler));
        Play([.. Setup.Select(l => l.Replace("GT_BATTLEGROUNDS", "GT_BATTLEGROUNDS_DUO", StringComparison.Ordinal)), .. Board(), .. SystemEntity(), .. TavernOffer()]);
        await LoadAll();
        Tick();
        Assert.Contains("mode=duos", Assert.Single(handler.Requests), StringComparison.Ordinal);
        // The Slither's Beast row, mean 3.6 of four teams: 2·3.6 − 0.5 = 6.7, a D.
        Assert.Equal("D", Bg().Timewarp!.Offer[1].Letter);
    }

    // ---- states without waiting for the network (AC18) ------------------------------------------------

    [Fact]
    public async Task Each_state_of_the_own_numbers_reaches_the_view_and_no_snapshot_waits_for_the_pool()
    {
        // No source, or no pool set up: nothing is asked.
        Play([.. Setup, .. Board(), .. SystemEntity(), .. TavernOffer()]);
        Assert.Equal(OwnStatsState.NotConfigured, Bg().Timewarp!.State);
        _session.SetTimewarpStats(new TimewarpStatsSource(new OwnStatsClient(new HttpClient(new FakePool(Ok())), () => null, Scratch())) { Start = _loads.Add });
        Tick();
        Assert.Equal(OwnStatsState.NotConfigured, Bg().Timewarp!.State);
        Assert.Empty(_loads);

        // A pool set up: the load is started and not run, and the snapshot is there without it, letters none.
        _session.SetTimewarpStats(Source(Ok()));
        Tick();
        var pending = Bg().Timewarp!;
        Assert.Single(_loads);
        Assert.Equal(OwnStatsState.Loading, pending.State);
        Assert.All(pending.Offer, c => Assert.Null(c.Letter));
        Assert.Equal(5, pending.Offer.Count);

        await LoadAll();
        Tick();
        Assert.Equal(OwnStatsState.Ok, Bg().Timewarp!.State);
    }

    [Theory]
    [InlineData("offline", OwnStatsState.Offline)]
    [InlineData("not_published", OwnStatsState.NotPublished)]
    [InlineData("rebuilding", OwnStatsState.Rebuilding)]
    [InlineData("other rules", OwnStatsState.Unsupported)]
    public async Task A_pool_without_numbers_gives_its_state_and_no_letters(string answer, OwnStatsState state)
    {
        var handler = answer switch
        {
            "offline" => new FakePool(null),
            "other rules" => new FakePool(Ok().Replace("bg-rec-timewarp-1", "bg-rec-timewarp-2", StringComparison.Ordinal)),
            _ => new FakePool(Unavailable(answer)),
        };
        _session.SetTimewarpStats(Source(handler));
        Play([.. Setup, .. Board(), .. SystemEntity(), .. TavernOffer()]);
        await LoadAll();
        Tick();
        var timewarp = Bg().Timewarp!;
        Assert.Equal(state, timewarp.State);
        Assert.All(timewarp.Offer.Concat(timewarp.Pool), c => Assert.Equal((null, 0), (c.Letter, c.Games)));
        Assert.Equal(3, timewarp.Pool.Count);
    }

    [Fact]
    public async Task The_numbers_are_loaded_once_a_game()
    {
        var handler = new FakePool(Ok());
        _session.SetTimewarpStats(Source(handler));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        Tick();
        Tick();
        await LoadAll();
        Play(TavernOffer());
        Tick();
        Assert.Single(_loads);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_new_game_loads_again_shows_the_last_answer_meanwhile_and_takes_the_pools_copy()
    {
        var handler = new FakePool(Ok());
        _session.SetTimewarpStats(Source(handler));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        await LoadAll();
        Tick();
        Assert.Equal(OwnStatsState.Ok, Bg().Timewarp!.State);

        // The next game: its own load starts, and until it is in the view has the last answer of the mode.
        Play([.. Setup, .. Board(), .. SystemEntity(), .. TavernOffer()]);
        Assert.Equal(2, _loads.Count);
        var waiting = Bg().Timewarp!;
        Assert.Equal((OwnStatsState.Ok, "S"), (waiting.State, waiting.Offer[1].Letter));

        // The second load reads the copy of the first: the pool is asked once.
        await LoadAll();
        Tick();
        Assert.Equal(OwnStatsState.Ok, Bg().Timewarp!.State);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_load_without_an_answer_is_tried_once_more_a_minute_later_and_no_more()
    {
        var handler = new FakePool(null);
        _session.SetTimewarpStats(Source(handler));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        Assert.Equal(OwnStatsState.Loading, Bg().Timewarp!.State);
        await LoadAll();
        Tick();
        Assert.Equal(OwnStatsState.Offline, Bg().Timewarp!.State);

        // Not before the minute; the retry comes with the next snapshot after it (a log line here).
        _time.Advance(TimeSpan.FromSeconds(59));
        Play(Tag(60, "ATK", 5));
        Assert.Single(_loads);

        _time.Advance(TimeSpan.FromSeconds(1));
        Play(Tag(60, "ATK", 6));
        Play(Tag(60, "ATK", 7));
        Assert.Equal(2, _loads.Count);
        handler.Body = Ok();
        await LoadAll();
        Play(TavernOffer());
        Assert.Equal((OwnStatsState.Ok, "S"), (Bg().Timewarp!.State, Bg().Timewarp!.Offer[1].Letter));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task The_retry_that_gets_no_answer_either_is_the_last_of_the_game()
    {
        var handler = new FakePool(null);
        _session.SetTimewarpStats(Source(handler));
        Play([.. Setup, .. Board(), .. SystemEntity()]);
        await LoadAll();
        _time.Advance(TimeSpan.FromMinutes(1));
        Play(Tag(60, "ATK", 5));
        Assert.Equal(2, _loads.Count);
        await LoadAll();
        _time.Advance(TimeSpan.FromMinutes(30));
        Play(Tag(60, "ATK", 6));
        Play(Tag(60, "ATK", 7));
        Assert.Equal(2, _loads.Count);
        Assert.Equal(OwnStatsState.Offline, Bg().Timewarp!.State);
    }

    [Fact]
    public async Task A_load_that_throws_leaves_the_snapshot_offline_not_loading_and_may_be_retried()
    {
        _session.SetTimewarpStats(Source(Ok()));
        Play([.. Setup, .. Board(), .. SystemEntity(), .. TavernOffer()]);
        _endpointFails = true;
        await LoadAll();
        _endpointFails = false;
        Tick();
        var failed = Bg().Timewarp!;
        Assert.Equal(OwnStatsState.Offline, failed.State);
        Assert.Equal(5, failed.Offer.Count);
        Assert.All(failed.Offer, c => Assert.Null(c.Letter));

        _time.Advance(TimeSpan.FromMinutes(1));
        Play(Tag(60, "ATK", 5));
        Assert.Equal(2, _loads.Count);
        await LoadAll();
        Tick();
        Assert.Equal(OwnStatsState.Ok, Bg().Timewarp!.State);
    }

    // ---- helpers ----------------------------------------------------------------------------------------

    /// <summary>Three Beasts and a Mech on the player's board.</summary>
    private static string[] Board() =>
    [
        .. Entity(60, "BG_BEAST_1", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
        .. Entity(61, "BG_BEAST_2", Me, "PLAY", "MINION", "ZONE_POSITION=2"),
        .. Entity(62, "BG_BEAST_3", Me, "PLAY", "MINION", "ZONE_POSITION=3"),
        .. Entity(63, "BG_MECH", Me, "PLAY", "MINION", "ZONE_POSITION=4"),
    ];

    /// <summary>The tavern's system entity as the real log brings it: created without a card id, then shown.</summary>
    private static string[] SystemEntity() =>
    [
        "DebugPrintPower() - FULL_ENTITY - Creating ID=346 CardID=",
        "DebugPrintPower() -     tag=ZONE value=SETASIDE",
        $"DebugPrintPower() -     tag=CONTROLLER value={Me}",
        "DebugPrintPower() -     tag=ENTITY_ID value=346",
        "DebugPrintPower() - SHOW_ENTITY - Updating Entity=346 CardID=BG34_BlackMarket",
        $"DebugPrintPower() -     tag=CONTROLLER value={Me}",
        "DebugPrintPower() -     tag=CARDTYPE value=ENCHANTMENT",
        "DebugPrintPower() -     tag=ATTACHED value=2",
        "DebugPrintPower() -     tag=ZONE value=SETASIDE",
        Tag(346, "ZONE", "PLAY"),
    ];

    /// <summary>The tavern's offer of the real log: five options set aside, a GENERAL choice from the system entity.</summary>
    private static string[] TavernOffer(int id = 2, int first = 2761)
    {
        (string Card, string Type, int Tier)[] options =
            [(Mushroom, "MINION", 3), (Slither, "MINION", 5), (Scroll, "BATTLEGROUND_SPELL", 3), (Saurolisk, "MINION", 3), (HeroPower, "BATTLEGROUND_SPELL", 0)];
        return
        [
            .. options.SelectMany((o, i) => Entity(first + i, o.Card, Me, "SETASIDE", o.Type, o.Tier > 0 ? new[] { $"TECH_LEVEL={o.Tier}" } : Array.Empty<string>())),
            $"DebugPrintEntityChoices() - id={id} Player=Me#1234 TaskList=1550 ChoiceType=GENERAL CountMin=1 CountMax=1",
            $"DebugPrintEntityChoices() -   Source={Ref(346, "BG34_BlackMarket", "PLAY")}",
            .. options.Select((o, i) => $"DebugPrintEntityChoices() -   Entities[{i}]={Ref(first + i, o.Card, "SETASIDE")}"),
        ];
    }

    private static string[] Pick(int entity, string card) =>
    [
        "DebugPrintEntitiesChosen() - id=2 Player=Me#1234 EntitiesCount=1",
        $"DebugPrintEntitiesChosen() -   Entities[0]={Ref(entity, card, "SETASIDE")}",
        Tag(entity, "ZONE", "HAND"),
    ];

    private static string Ref(int id, string cardId, string zone) =>
        $"[entityName=X id={id} zone={zone} zonePos=0 cardId={cardId} player={Me}]";

    private void Play(params string[] bodies)
    {
        _session.OnLines("Power.log", bodies.Select(b => "D 11:15:48.6782381 GameState." + b).ToList(), catchingUp: false);
        Tick();
    }

    private void Tick()
    {
        _now += TimeSpan.FromSeconds(1);
        _session.OnTick();
    }

    private BattlegroundsView Bg() => _session.Current.Battlegrounds!;

    /// <summary>Runs the loads started since the last call.</summary>
    private async Task LoadAll()
    {
        while (_ran < _loads.Count)
        {
            await _loads[_ran++]();
        }
    }

    private string Scratch() => Path.Combine(_folder, "pool-" + Guid.NewGuid().ToString("N"));

    private TimewarpStatsSource Source(string answer) => Source(new FakePool(answer));

    private TimewarpStatsSource Source(FakePool pool) =>
        new(new OwnStatsClient(new HttpClient(pool), () => _endpointFails ? throw new InvalidOperationException("endpoint") : Pool, Scratch()))
        {
            Start = _loads.Add,
            Time = _time,
        };

    /// <summary>
    /// A published answer of the view: the Slither 3.6 ± 0.2 on Beast boards (S), 4.1 on every board (B); the Saurolisk
    /// 4.5 ± 0.3 on every board (C), its Beast row under the thresholds; the Mushroom 3.9 ± 0.65 on every board, not
    /// rankable (A); the Scroll 4.7 on every board (D).
    /// </summary>
    private static string Ok(int places = 8) => Envelope(true, null, string.Join(",",
        Row(Slither, "BEAST", 3.6, 60, 0.5, rankable: true, places),
        Row(Slither, "ALL", 4.1, 90, 0.4, rankable: true, places),
        Row(Saurolisk, "ALL", 4.5, 50, 0.3, rankable: true, places, half: 0.3),
        Row(Saurolisk, "BEAST", null, 8, 0.2, rankable: false, places),
        Row(Mushroom, "ALL", 3.9, 40, 0.25, rankable: false, places, half: 0.65),
        Row(Scroll, "ALL", 4.7, 30, 0.1, rankable: false, places)));

    private static string Unavailable(string reason) => Envelope(false, reason, null);

    private static string Envelope(bool available, string? reason, string? rows) =>
        "{\"v\":2,\"source\":\"game_records\",\"view\":\"bg-timewarp\",\"metric\":\"bg.timewarp.records\",\"rulesVersion\":\"bg-rec-timewarp-1\","
        + $"\"derivers\":{{}},\"available\":{(available ? "true" : "false")},\"reason\":{(reason is null ? "null" : "\"" + reason + "\"")},"
        + "\"published\":1795694400000,\"stale\":false,\"thresholds\":{\"minInstalls\":5,\"minGames\":10},"
        + (available
            ? "\"period\":{\"line\":\"battlegrounds\",\"patch\":\"p1\",\"builds\":null,\"window\":\"patch\",\"fromDay\":20700,\"toDay\":20789},"
              + "\"windows\":[{\"patch\":\"p1\",\"window\":\"patch\"}],"
              + $"\"data\":{{\"games\":300,\"installs\":40,\"quality\":\"ok\",\"suppressed\":0,\"rows\":[{rows}]}}}}"
            : "\"period\":null,\"windows\":[],\"data\":null}");

    private static string Row(string card, string tribe, double? mean, int n, double pick, bool rankable, int places, double half = 0.2)
    {
        var number = (double x) => x.ToString(CultureInfo.InvariantCulture);
        var placement = mean is { } m
            ? $"{{\"n\":{n},\"mean\":{number(m)},\"low\":{number(m - half)},\"high\":{number(m + half)},\"dist\":[{string.Join(",", Enumerable.Repeat(1, places))}],\"rankable\":{(rankable ? "true" : "false")}}}"
            : $"{{\"n\":{n},\"mean\":null,\"low\":null,\"high\":null,\"dist\":null,\"rankable\":false}}";
        return $"{{\"card\":\"{card}\",\"tribe\":\"{tribe}\",\"offered\":{n * 2},\"installs\":12,"
            + $"\"pick\":{{\"num\":{n},\"den\":{n * 2},\"value\":{number(pick)},\"low\":0.1,\"high\":0.9,\"rankable\":false}},"
            + $"\"placement\":{placement},\"quality\":\"{(mean is null ? "small_sample" : "ok")}\"}}";
    }

    /// <summary>Answers every request with one body, or fails as a network error without one; keeps the address of each request.</summary>
    private sealed class FakePool(string? body) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        /// <summary>The body of the next answers; null fails as a network error.</summary>
        public string? Body { get; set; } = body;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.RequestUri!.AbsoluteUri);
            }

            return Body is not { } text
                ? Task.FromException<HttpResponseMessage>(new HttpRequestException("offline"))
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(text)) });
        }
    }
}

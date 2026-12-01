using System.Net;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;
using Microsoft.Extensions.Time.Testing;
using static Hearthpulse.Tests.EctoplasmListTests;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// C4 of TASK-2026-11-26-pro-collection (AC15): Hearthpulse's own choices from a source card (<see cref="OwnChoices"/>,
/// view constructed-choices, rules choice-1). The pool's golden answer (<c>server/pool/test/golden/constructed-choices.json</c>,
/// from <c>view-constructed-choices.test.mjs</c>) read through the real client; the request; answers of other rules or
/// shapes, which are not shown; the rows of an open choice; their age and pool address in memory; and the session's pick
/// hint with own rows beside the API's numbers and without them. No network: a fake pool, the test's clock.
/// </summary>
public sealed class OwnChoicesTests : IDisposable
{
    private const string Pool = "https://pool.test";

    /// <summary>The time the golden answer was published (the node test's frozen clock, 2026-11-26 12:00 UTC).</summary>
    private const long Published = 1795694400000L;

    private static readonly string Golden = File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "constructed-choices.json"));

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream("""
        [
          {"id":"HERO_09","dbfId":1,"name":"Anduin","type":"HERO","cardClass":"PRIEST"},
          {"id":"HERO_01","dbfId":7,"name":"Garrosh","type":"HERO","cardClass":"WARRIOR"},
          {"id":"BEAST_1","dbfId":20,"name":"Wolf","type":"MINION","cost":1,"set":"X","collectible":true},
          {"id":"BEAST_2","dbfId":21,"name":"Bear","type":"MINION","cost":3,"set":"X","collectible":true},
          {"id":"TLC_464","dbfId":16,"name":"Mountain Map","type":"SPELL","cost":1,"set":"X","collectible":true}
        ]
        """u8.ToArray()));

    // A pool that depends on the game (CardPoolTables): the catalog cannot answer it, so only the pick hint shows.
    private static readonly CardPoolCatalog Catalog = new(
        [new("TLC_464", 0, "Mountain Map", "Discover a minion of a type you haven't played.", "SPELL", "COMMON", 1, null, null, ["NEUTRAL"], [], null, [], [], "X", true)],
        "test", DateTime.UtcNow);

    private readonly string _cache = TestDataFolder.Scratch("own-choices");
    private readonly FakeTimeProvider _time = new(DateTimeOffset.FromUnixTimeMilliseconds(Published));
    private readonly List<Task> _loads = [];

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task The_pools_golden_answer_reads_as_the_view_test_counted_it()
    {
        var pool = new FakePool(Golden);

        var answer = await OwnChoices.LoadAsync(Client(pool), "standard", "gold");

        Assert.Equal(OwnStatsState.Ok, answer.State);
        Assert.Equal((OwnChoices.View, "constructed.choice", OwnChoices.Rules, Published), (answer.View, answer.Metric, answer.RulesVersion, answer.Published));
        Assert.Equal(new OwnPeriod("constructed", "unknown", null, null, "30d", 20754, 20783), answer.Period);
        Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-choices?fmt=standard&rank=gold"], pool.Requests);
        var (first, second) = (answer.Data!.Sources[0], answer.Data.Sources[1]);
        Assert.Equal(("SRC_1", "discover", 31, 11), (first.Source, first.Kind, first.Offers, first.Installs));
        Assert.Equal(
        [
            new OwnChoiceOption("OPT_A", 31, new OwnRate(20, 31, 0.645, 0.469, 0.789, false), new OwnRate(10, 20, 0.5, 0.299, 0.701, false), "ok"),
            new OwnChoiceOption("OPT_B", 21, new OwnRate(10, 21, 0.476, 0.283, 0.676, false), new OwnRate(0, 10, 0, 0, 0.278, false), "ok"),
            // C was taken only in a tie, D never: counts, no win rate.
            new OwnChoiceOption("OPT_C", 21, new OwnRate(1, 21, 0.048, 0.008, 0.227, false), null, "small_sample"),
            new OwnChoiceOption("OPT_D", 20, new OwnRate(0, 20, 0, 0, 0.161, false), null, "small_sample"),
        ], first.Options);
        Assert.Equal(("SRC_2", "choice", 10, 10), (second.Source, second.Kind, second.Offers, second.Installs));
        Assert.Equal(["OPT_E", "OPT_F"], second.Options.Select(o => o.Card));
        Assert.Equal(2, answer.Data.Sources.Count);
    }

    [Fact]
    public void The_rows_of_an_open_choice_follow_the_offer_once_each_and_keep_only_cards_with_a_value()
    {
        var source = new OwnChoiceSource("SRC_1", "discover", 31, 11,
        [
            new OwnChoiceOption("OPT_A", 31, new OwnRate(20, 31, 0.645, 0.469, 0.789, false), new OwnRate(10, 20, 0.5, 0.299, 0.701, false), "ok"),
            new OwnChoiceOption("OPT_C", 21, new OwnRate(1, 21, 0.048, 0.008, 0.227, false), null, "small_sample"),
            new OwnChoiceOption("OPT_D", 20, new OwnRate(0, 20, 0, 0, 0.161, false), null, "small_sample"),
            // Counted, but under ten offers: no share, so no row.
            new OwnChoiceOption("OPT_Z", 4, new OwnRate(1, 4, null, null, null, false), null, "small_sample"),
        ]);

        var rows = OwnChoices.RowsOf(source, ["OPT_D", "OPT_X", "OPT_Z", "OPT_A", "OPT_A", "OPT_C"]);

        Assert.Equal(
        [
            new OwnChoiceRow("OPT_D", new OwnRate(0, 20, 0, 0, 0.161, false), null),
            new OwnChoiceRow("OPT_A", new OwnRate(20, 31, 0.645, 0.469, 0.789, false), new OwnRate(10, 20, 0.5, 0.299, 0.701, false)),
            new OwnChoiceRow("OPT_C", new OwnRate(1, 21, 0.048, 0.008, 0.227, false), null),
        ], rows);
        Assert.Empty(OwnChoices.RowsOf(null, ["OPT_A"]));
    }

    [Fact]
    public async Task A_window_asked_for_goes_with_the_request()
    {
        var pool = new FakePool(Golden);

        await OwnChoices.LoadAsync(Client(pool), "wild", OwnChoices.AllRanks, new OwnWindow("34.2.0", "7d"));

        Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-choices?fmt=wild&patch=34.2.0&rank=all&window=7d"], pool.Requests);
    }

    [Fact]
    public async Task Numbers_of_other_rules_are_not_shown()
    {
        var answer = await OwnChoices.LoadAsync(Client(new FakePool(Golden.Replace("\"choice-1\"", "\"choice-2\"", StringComparison.Ordinal))), "standard", "gold");

        Assert.Equal(OwnStatsState.Unsupported, answer.State);
        Assert.Null(answer.Data);
        Assert.Null(answer.Period);
    }

    [Theory]
    [InlineData("\"sources\":", "\"rows\":")]
    [InlineData("\"offers\": 31", "\"offers\": -1")]
    [InlineData("\"card\": \"OPT_A\"", "\"card\": 7")]
    [InlineData("\"kind\": \"discover\"", "\"kind\": null")]
    public async Task Data_of_a_shape_the_view_does_not_have_is_offline(string from, string to)
    {
        Assert.Contains(from, Golden, StringComparison.Ordinal);

        var answer = await OwnChoices.LoadAsync(Client(new FakePool(Golden.Replace(from, to, StringComparison.Ordinal))), "standard", "gold");

        Assert.Equal(OwnStatsState.Offline, answer.State);
    }

    /// <summary>
    /// Decision 22 and AC19: an answer counts for six hours from the pool's answer and is never shown after, so a
    /// deletion reaches the hint; then the table is asked for again.
    /// </summary>
    [Fact]
    public async Task The_own_table_counts_for_six_hours_then_a_deletion_reaches_the_hint()
    {
        var pool = new FakePool(Golden);
        var choices = Choices(Client(pool));

        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_B", "OPT_A"]).Rows);
        await Loaded(1);
        var (rows, slice) = choices.TryGetOwn("standard", "SRC_1", ["OPT_B", "OPT_A"]);
        Assert.Equal(["OPT_B", "OPT_A"], rows.Select(r => r.CardId));
        Assert.Equal(new OwnChoiceSlice("standard", "all") { Period = new OwnPeriod("constructed", "unknown", null, null, "30d", 20754, 20783), Published = Published }, slice);
        // A source the table does not have: no rows, and nothing asked.
        Assert.Empty(choices.TryGetOwn("standard", "SRC_9", ["OPT_A"]).Rows);
        Assert.Single(pool.Requests);

        _time.Advance(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(1));
        pool.Body = Golden.Replace("\"available\": true", "\"available\": false", StringComparison.Ordinal).Replace("\"reason\": null", "\"reason\": \"rebuilding\"", StringComparison.Ordinal);
        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        await Loaded(2);
        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        Assert.Equal(2, pool.Requests.Count);
    }

    /// <summary>
    /// Review m4, QA Q1: the table is asked for again only when the hint shows nothing from it, so its numbers build the
    /// hint again, also when the pool answers six hours on with the same snapshot (no new records in between).
    /// </summary>
    [Fact]
    public async Task Numbers_asked_for_again_after_six_hours_build_the_hint_again_from_the_same_snapshot()
    {
        var pool = new FakePool(Golden);
        var choices = Choices(Client(pool));
        var changed = 0;
        choices.Changed += () => Interlocked.Increment(ref changed);

        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        await Loaded(1);
        Assert.Equal(1, changed);

        _time.Advance(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(1));
        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        await Loaded(2);

        Assert.Equal(2, pool.Requests.Count);
        Assert.Equal(2, Volatile.Read(ref changed));
        var (rows, slice) = choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]);
        Assert.Equal(["OPT_A"], rows.Select(r => r.CardId));
        Assert.Equal(Published, slice?.Published);
    }

    /// <summary>QA Q2: a table of another pool address is never shown, and the new address is asked at once.</summary>
    [Fact]
    public async Task A_table_of_another_pool_address_is_not_shown_and_the_new_one_is_asked_at_once()
    {
        var pool = new FakePool(Golden);
        var address = Pool;
        var choices = Choices(Client(pool, () => address));
        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        await Loaded(1);
        Assert.Equal(["OPT_A"], choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows.Select(r => r.CardId));

        address = "https://other.test";

        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        await Loaded(2);
        Assert.StartsWith("GET https://other.test/v2/analytics/records/constructed-choices?", pool.Requests[^1], StringComparison.Ordinal);
        Assert.Equal(["OPT_A"], choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows.Select(r => r.CardId));
    }

    /// <summary>QA Q2: an answer without numbers is asked for again after five minutes, not sooner.</summary>
    [Fact]
    public async Task An_answer_without_numbers_is_asked_for_again_after_five_minutes()
    {
        var pool = new FakePool(Golden.Replace("\"available\": true", "\"available\": false", StringComparison.Ordinal)
            .Replace("\"reason\": null", "\"reason\": \"not_published\"", StringComparison.Ordinal)
            .Replace("\"published\": " + Published, "\"published\": null", StringComparison.Ordinal));
        var choices = Choices(Client(pool));
        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        await Loaded(1);

        _time.Advance(TimeSpan.FromMinutes(4));
        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        lock (_loads)
        {
            Assert.Single(_loads);
        }

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]).Rows);
        await Loaded(2);
    }

    /// <summary>
    /// QA Q3: the app's services give the session's pick hint the reader of Hearthpulse's numbers at the pool address in
    /// the settings, so an open Discover asks that pool for the table of its format, every rank, once.
    /// </summary>
    [Fact]
    public async Task The_apps_services_ask_the_pool_in_the_settings_for_the_table_of_an_open_discover()
    {
        var pool = new ServicesPool();
        var root = Directory.CreateDirectory(TestDataFolder.Scratch("own-choices-services")).FullName;
        var replays = new ReplayStore(Path.Combine(root, "replays"));
        var data = new AppData(root, replays, new ReplayLibrary(replays, Path.Combine(root, "saved"), Path.Combine(root, "imported")),
            new ReplayUploads(Path.Combine(root, "uploads.json")));
        using var http = new HttpClient(pool);
        var services = new AppServices(new AppSettings { PoolEndpoint = Pool }, http, () => Cards, data, Path.Combine(root, "history.db"), Path.Combine(root, "usage.json"));
        try
        {
            var now = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
            var session = services.Session;
            session.Clock = () => now;
            session.IsHearthstoneRunning = () => true;
            session.ReadsMemory = false;
            session.Cards = Cards;
            session.SetCardPoolCatalog(Catalog);
            session.OnSessionStarted("Hearthstone_2026_11_26_12_00_00", new DateTime(2026, 11, 26, 12, 0, 0), attachedMidSession: false);
            session.ApplySettings(new AppSettings());
            Feed(session, [.. Game(), .. Card(40, "TLC_464", "HAND", 1, "SPELL")]);
            Feed(session, PlayAndDiscover("TLC_464", "Mountain Map"));
            now += TimeSpan.FromSeconds(1);
            session.OnTick();

            await pool.Asked.Task.WaitAsync(TimeSpan.FromMinutes(1));
            now += TimeSpan.FromSeconds(1);
            session.OnTick();

            Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-choices?fmt=standard&rank=all"], pool.Requests);
        }
        finally
        {
            services.Memory.Dispose();
            TestDataFolder.TryDelete(root);
        }
    }

    [Fact]
    public void Without_a_pool_reader_there_are_no_own_rows_and_nothing_is_asked()
    {
        var choices = new DiscoverChoiceSource(Data()) { Start = (_, what) => Assert.Fail("nothing to load: " + what) };

        var (rows, slice) = choices.TryGetOwn("standard", "SRC_1", ["OPT_A"]);

        Assert.Empty(rows);
        Assert.Null(slice);
    }

    /// <summary>
    /// The pick hint of an open Discover whose pool the catalog cannot answer: own rows show without the API's numbers
    /// (the hint keeps the pool's place beside the options), in offer order and only for cards with a value; with the
    /// API's numbers the two stand side by side, unmixed.
    /// </summary>
    [Fact]
    public async Task An_open_discover_shows_own_rows_without_the_apis_numbers_and_beside_them()
    {
        var pool = new FakePool(Envelope("""
            {"sources":[{"source":"TLC_464","kind":"discover","offers":40,"installs":6,"options":[
              {"card":"BEAST_2","offered":30,"picked":{"num":12,"den":30,"value":0.4,"low":0.246,"high":0.577,"rankable":false},"winrate":{"num":7,"den":12,"value":0.583,"low":0.32,"high":0.807,"rankable":false},"quality":"ok"},
              {"card":"BEAST_1","offered":8,"picked":{"num":3,"den":8,"value":null,"low":null,"high":null,"rankable":false},"winrate":null,"quality":"small_sample"}]}]}
            """));
        var choices = Choices(Client(pool));
        using var memory = new HearthstoneMemory();
        var now = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
        var session = new GameSession(HistoryStore.InMemory(), memory) { Clock = () => now, IsHearthstoneRunning = () => true, ReadsMemory = false, Cards = Cards };
        session.SetCardPoolCatalog(Catalog);
        session.SetDiscoverPicks(choices);
        session.OnSessionStarted("Hearthstone_2026_11_26_12_00_00", new DateTime(2026, 11, 26, 12, 0, 0), attachedMidSession: false);
        session.ApplySettings(new AppSettings());
        Feed(session, [.. Game(), .. Card(40, "TLC_464", "HAND", 1, "SPELL")]);
        Publish();

        // The choice opens: the first publish asks for the table; nothing to show until it is in.
        Feed(session, PlayAndDiscover("TLC_464", "Mountain Map"));
        Publish();
        Assert.Null(View().DiscoverPicks);
        await Loaded(1);
        Publish();

        var picks = View().DiscoverPicks!;
        Assert.Empty(picks.Rows);
        Assert.Equal([new OwnChoiceRow("BEAST_2", new OwnRate(12, 30, 0.4, 0.246, 0.577, false), new OwnRate(7, 12, 0.583, 0.32, 0.807, false))], picks.Own);
        Assert.Equal(("standard", "all", Published), (picks.OwnSlice!.Format, picks.OwnSlice.Rank, picks.OwnSlice.Published));
        Assert.Equal(("TLC_464", PoolTrigger.Choice), (View().CardPool?.SourceCardId, View().CardPool?.Trigger));
        Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-choices?fmt=standard&rank=all"], pool.Requests);

        // The API's numbers arrive: its rows for every offered card, the own rows beside them as they were.
        choices.Set(
            [new ChoiceCard("TLC_464", 16, new HashSet<string>(StringComparer.Ordinal) { "standard" }, true)],
            new CardChoices("TLC_464", "standard", "legend", [new CardChoiceOption("BEAST_1", 20, 0.7, 0.55, false), new CardChoiceOption("BEAST_2", 21, 0.3, 0.5, false)], null));
        Publish();

        picks = View().DiscoverPicks!;
        Assert.Equal([("BEAST_1", 0.7), ("BEAST_2", 0.3)], picks.Rows.Select(r => (r.CardId, r.PickRate!.Value)));
        Assert.Equal(["BEAST_2"], picks.Own.Select(r => r.CardId));
        Assert.Single(pool.Requests);

        void Publish()
        {
            now += TimeSpan.FromSeconds(1);
            session.OnTick();
        }

        ConstructedView View() => session.Current.Constructed!;
    }

    [Fact]
    public void Without_own_numbers_the_hint_is_the_apis_alone_or_none()
    {
        var external = DiscoverPicks.Build(new CardChoices("SRC", "standard", "legend", [new CardChoiceOption("A", 0, 0.6, 0.5, false)], null), "SRC", ["A", "B"], CardDb.Empty);

        Assert.Same(external, DiscoverPicks.WithOwn(external, "SRC", [], null));
        Assert.Null(DiscoverPicks.WithOwn(null, "SRC", [], null));
        var own = DiscoverPicks.WithOwn(null, "SRC", [new OwnChoiceRow("B", new OwnRate(5, 10, 0.5, 0.237, 0.763, false), null)],
            new OwnChoiceSlice("standard", "all") { Period = new OwnPeriod("constructed", "unknown", null, null, "30d", 1, 30), Published = 1 })!;
        Assert.Equal(("SRC", 0), (own.SourceCardId, own.Rows.Count));
        Assert.False(own.HasNumbers);
        Assert.Equal(["B"], own.Own.Select(r => r.CardId));
    }

    /// <summary>A reader of the fake pool at <paramref name="address"/> (default <see cref="Pool"/>), with the test's clock and copies.</summary>
    private OwnStatsClient Client(FakePool pool, Func<string?>? address = null) =>
        new(new HttpClient(pool), address ?? (() => Pool), _cache, _time);

    /// <summary>A source whose own loads start as in the app (Task.Run) and are kept for <see cref="Loaded"/>; the API's never start.</summary>
    private DiscoverChoiceSource Choices(OwnStatsClient client) =>
        new(Data(), client)
        {
            UtcNow = () => _time.GetUtcNow().UtcDateTime,
            Start = (load, what) =>
            {
                if (what == "Own card choices")
                {
                    lock (_loads)
                    {
                        _loads.Add(Task.Run(load));
                    }
                }
            },
        };

    private HearthpulseData Data() => new(new HearthpulseApi(new HttpClient(new FakePool("{}") { Status = HttpStatusCode.NotFound }), "https://api.test/"), Path.Combine(_cache, "api"));

    /// <summary>Own load number <paramref name="count"/> has started and finished; awaited, not timed (a minute only bounds a hang).</summary>
    private async Task Loaded(int count)
    {
        Task load;
        lock (_loads)
        {
            Assert.Equal(count, _loads.Count);
            load = _loads[^1];
        }

        await load.WaitAsync(TimeSpan.FromMinutes(1));
    }

    private static string Envelope(string data) =>
        Golden[..Golden.IndexOf("\"data\":", StringComparison.Ordinal)] + "\"data\": " + data + "\n}";

    private static string[] Game() =>
    [
        "DebugPrintPower() - CREATE_GAME",
        "DebugPrintPower() -     GameEntity EntityID=1",
        "DebugPrintPower() -         tag=CARDTYPE value=GAME",
        "DebugPrintPower() -         tag=TURN value=5",
        "DebugPrintPower() -     Player EntityID=2 PlayerID=1 GameAccountId=[hi=144115198130930503 lo=11]",
        "DebugPrintPower() -         tag=CONTROLLER value=1",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() -         tag=HERO_ENTITY value=20",
        "DebugPrintPower() -     Player EntityID=3 PlayerID=2 GameAccountId=[hi=144115198130930503 lo=22]",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() -         tag=HERO_ENTITY value=21",
        .. Card(20, "HERO_09", "PLAY", 1, "HERO"),
        .. Card(21, "HERO_01", "PLAY", 2, "HERO"),
        "DebugPrintGame() - GameType=GT_RANKED",
        "DebugPrintGame() - FormatType=FT_STANDARD",
        "DebugPrintGame() - PlayerID=1, PlayerName=velox#21276",
        "DebugPrintGame() - PlayerID=2, PlayerName=UNKNOWN HUMAN PLAYER",
    ];

    /// <summary>The player plays hand card 40, <paramref name="cardId"/>, and its Discover offers the Wolf and the Bear.</summary>
    private static string[] PlayAndDiscover(string cardId, string name) =>
    [
        $"DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName={name} id=40 zone=HAND zonePos=1 cardId={cardId} player=1] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        $"DebugPrintPower() -     TAG_CHANGE Entity=[entityName={name} id=40 zone=HAND zonePos=1 cardId={cardId} player=1] tag=ZONE value=PLAY ",
        "DebugPrintEntityChoices() - id=5 Player=velox#21276 TaskList=570 ChoiceType=GENERAL CountMin=1 CountMax=1",
        $"DebugPrintEntityChoices() -   Source=[entityName={name} id=40 zone=PLAY zonePos=0 cardId={cardId} player=1]",
        "DebugPrintEntityChoices() -   Entities[0]=[entityName=Wolf id=60 zone=SETASIDE zonePos=0 cardId=BEAST_1 player=1]",
        "DebugPrintEntityChoices() -   Entities[1]=[entityName=Bear id=61 zone=SETASIDE zonePos=0 cardId=BEAST_2 player=1]",
    ];

    private static void Feed(GameSession session, IEnumerable<string> lines) =>
        session.OnLines("Power.log", lines.Select(line => "D 12:30:00.0000000 GameState." + line).ToList(), catchingUp: false);

    /// <summary>Answers every request with <see cref="Body"/> and <see cref="Status"/>, and keeps what was asked.</summary>
    private sealed class FakePool(string body) : HttpMessageHandler
    {
        public string Body { get; set; } = body;

        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        /// <summary>Method and address of each request, as sent.</summary>
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add($"{request.Method} {request.RequestUri!.AbsoluteUri}");
            }

            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body) });
        }
    }

    /// <summary>
    /// The network of the app's services: the pool at <see cref="Pool"/> answers the golden table and keeps what was asked
    /// of it, <see cref="Asked"/> completing at the first table asked for; every other request fails as offline.
    /// </summary>
    private sealed class ServicesPool : HttpMessageHandler
    {
        private readonly List<string> _requests = [];

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<string> Requests
        {
            get
            {
                lock (_requests)
                {
                    return [.. _requests];
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            if (!url.StartsWith(Pool + "/", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            lock (_requests)
            {
                _requests.Add($"{request.Method} {url}");
            }

            Asked.TrySetResult();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Golden) });
        }
    }
}

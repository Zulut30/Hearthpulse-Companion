using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Migration;
using Hearthpulse.Core.Pool;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// AC17 of TASK-2026-11-26-pro-collection (package E1), the app's side: the game that ends an Arena run queues one
/// <c>arena_run</c> record of contract K1 after its own record, and only then. The history holds six runs, in this
/// order: MAGE, finished at 3 losses, with its deck id; PRIEST, finished at 12 wins by a game played after a reconnect
/// that has no deck id; ROGUE, not finished; HUNTER, begun in HDT and finished here; WARLOCK in Underground, finished at
/// 5 losses; PALADIN, finished, with no deck id at all.
/// </summary>
public sealed class GameStatsArenaRunTests : IDisposable
{
    private const string Endpoint = "https://pool.test";
    private const string App = "0.31.0";
    private static readonly DateTime First = new(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = TestDataFolder.Scratch("hp-arenarun");
    private readonly AppSettings _settings = new() { PoolEndpoint = Endpoint, PoolSecret = new string('5', 64) };
    private readonly HistoryStore _history;
    private readonly GameStatsQueues _queues;
    private readonly HttpClient _http = new(new NoPool());
    private readonly GameStatsUploader _uploader;
    private readonly List<GameRecord> _games = [];

    public GameStatsArenaRunTests()
    {
        Directory.CreateDirectory(_folder);
        _history = new HistoryStore(Path.Combine(_folder, "history.db"));
        _queues = new GameStatsQueues(Path.Combine(_folder, "game-stats"));
        _uploader = new GameStatsUploader(_settings, _http, _history, () => null, () => null, App, _queues);

        Run("MAGE", 101, "W W L W L L", lastBuild: 255800);
        Run("PRIEST", 202, "L W W W W W W L W W W W W W", withoutDeckId: [13]);
        Run("ROGUE", 303, "W L");
        Run("HUNTER", 404, "W L L L", fromHdt: [0, 1]);
        Run("WARLOCK", 505, "L W L L W L L", type: "GT_UNDERGROUND_ARENA");
        Run("PALADIN", null, "L L L");
        foreach (var game in _games)
        {
            Assert.True(_history.Add(game));
        }
    }

    private GameStatsQueue Queue => _queues.For(PoolDestination.Of(_settings)!)!;

    public void Dispose()
    {
        _uploader.Dispose();
        _http.Dispose();
        TestDataFolder.TryDelete(_folder);
    }

    [Fact]
    public void The_game_that_ends_a_run_queues_one_run_record_as_K1_says_and_a_second_call_none_more()
    {
        var mage = Games("MAGE");
        End(mage[^1]);

        var run = Assert.Single(Runs());
        var expected = new JsonObject
        {
            ["id"] = GameStatsClient.RecordId("arena_run|arena-20261120T100000Z", _settings),
            ["day"] = (int)(mage[^1].StartedAt.Date - DateTime.UnixEpoch).TotalDays,
            ["mode"] = "arena_run",
            ["app"] = App,
            ["build"] = 255800,
            ["run"] = new JsonObject { ["kind"] = "arena", ["cls"] = "MAGE", ["wins"] = 3, ["losses"] = 3 },
        };
        Assert.True(JsonNode.DeepEquals(expected, run), run.ToJsonString());
        Assert.Equal(2, Queue.Count);

        // The game ended again (the session raises it twice for a rating): the same run, the same record id, one file.
        End(mage[^1]);
        Assert.Equal(2, Queue.Count);
        Assert.Single(Runs());
    }

    [Fact]
    public void A_run_ended_by_a_game_without_its_deck_id_after_a_reconnect_is_sent_with_its_twelve_wins()
    {
        var priest = Games("PRIEST");
        Assert.Null(priest[^1].DeckId);
        End(priest[^1]);

        var run = Assert.Single(Runs());
        Assert.Equal("""{"kind":"arena","cls":"PRIEST","wins":12,"losses":2}""", run["run"]!.ToJsonString());
        Assert.Equal(GameStatsClient.RecordId(ArenaRunRecord.Key(Single("PRIEST")), _settings), (string?)run["id"]);
        Assert.Equal(255790, (int?)run["build"]);
    }

    [Fact]
    public void An_unfinished_run_and_a_run_with_a_game_from_another_tracker_send_nothing_but_their_games()
    {
        End(Games("ROGUE")[^1]);
        var hunter = Games("HUNTER");
        Assert.True(hunter[0].FromOtherTracker);
        Assert.True(Single("HUNTER").Finished);
        End(hunter[^1]);

        Assert.Empty(Runs());
        Assert.Equal(2, Queue.Count);
    }

    [Fact]
    public void A_game_inside_a_finished_run_and_a_run_without_any_deck_id_send_no_run_record()
    {
        End(Games("MAGE")[2]);
        var paladin = Games("PALADIN");
        Assert.True(Single("PALADIN").Finished);
        End(paladin[^1]);

        Assert.Empty(Runs());
        Assert.Equal(2, Queue.Count);
    }

    [Fact]
    public void An_Underground_run_is_sent_with_its_kind_and_its_five_losses()
    {
        End(Games("WARLOCK")[^1]);

        var run = Assert.Single(Runs());
        Assert.Equal("""{"kind":"underground","cls":"WARLOCK","wins":2,"losses":5}""", run["run"]!.ToJsonString());
    }

    [Fact]
    public void A_run_record_is_not_queued_across_a_withdrawal()
    {
        _uploader.Enqueue(Outcome(Games("MAGE")[^1]), PoolDestination.Of(_settings)!, _queues.Generation - 1);
        Assert.Equal(0, Queue.Count);
    }

    [Fact]
    public void The_run_key_is_the_run_id_of_the_profile_upload()
    {
        var arena = _history.Recent(ArenaRunRecord.RecentGames, "Arena");
        var ids = ProfileEvents.ForArena(arena).Where(e => e.Type == ProfileEvents.ArenaRun).Select(e => (string)e.Payload["runId"]!).ToList();
        Assert.Contains("arena-20261120T100000Z", ids);
        foreach (var run in ArenaStats.Runs(arena).Where(r => !r.Games.Any(g => g.FromOtherTracker)))
        {
            Assert.Contains(ArenaRunRecord.Key(run)["arena_run|".Length..], ids);
        }
    }

    [Fact]
    public void A_run_the_pool_would_refuse_is_not_built()
    {
        static GameRecord Game(int i, string result, long? deck = 7, string cls = "MAGE") => new()
        {
            Key = $"g{i}",
            StartedAt = First.AddMinutes(i),
            EndedAt = First.AddMinutes(i + 1),
            Mode = "Arena",
            GameType = "GT_ARENA",
            PlayerClass = cls,
            Result = result,
            DeckId = deck,
        };
        Func<string, string> id = _ => new string('a', 32);

        // One deck id over four losses (two runs Decks.log could not tell apart): past the loss limit.
        GameRecord[] four = [Game(0, "Loss"), Game(1, "Loss"), Game(2, "Loss"), Game(3, "Loss")];
        Assert.Null(ArenaRunRecord.Build("g3", four, id, App));
        // A class the pool does not take.
        GameRecord[] neutral = [Game(0, "Loss", cls: "NEUTRAL_X"), Game(1, "Loss", cls: "NEUTRAL_X"), Game(2, "Loss", cls: "NEUTRAL_X")];
        Assert.Null(ArenaRunRecord.Build("g2", neutral, id, App));
        // A key that is no game of these runs.
        Assert.Null(ArenaRunRecord.Build("g9", four[..3], id, App));
        // And the same run up to its third loss is built: no build in its games, so none in the record.
        var built = ArenaRunRecord.Build("g2", four[..3], id, null)!;
        Assert.Equal("""{"id":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","day":20777,"mode":"arena_run","run":{"kind":"arena","cls":"MAGE","wins":0,"losses":3}}""",
            built.ToJsonString());
    }

    /// <summary>The game ended: what the uploader does with it on the pool thread, here on the test's.</summary>
    private void End(GameRecord game) => _uploader.Enqueue(Outcome(game), PoolDestination.Of(_settings)!, _queues.Generation);

    private static GameOutcome Outcome(GameRecord game) =>
        new(game.Mode, game.Result, 0, null, null, game.HeroCardId) { Key = game.Key, GameType = game.GameType };

    private IReadOnlyList<JsonObject> Runs() =>
        Queue.Take(GameStatsQueue.MaxRecords).Where(r => (string?)r["mode"] == ArenaRunRecord.Mode).ToList();

    private List<GameRecord> Games(string cls) => _games.Where(g => g.PlayerClass == cls).ToList();

    private ArenaRun Single(string cls) => ArenaStats.Runs(_games).Single(r => r.PlayerClass == cls);

    /// <summary>
    /// Adds a run's games, ten minutes apart after the games before it: <paramref name="results"/> W and L; the games at
    /// <paramref name="withoutDeckId"/> have no deck id, those at <paramref name="fromHdt"/> came from HDT (without one).
    /// </summary>
    private void Run(string cls, long? deck, string results, int lastBuild = 255790, string type = "GT_ARENA", int[]? withoutDeckId = null, int[]? fromHdt = null)
    {
        var list = results.Split(' ');
        for (var i = 0; i < list.Length; i++)
        {
            var start = First.AddMinutes(10 * _games.Count);
            var hdt = fromHdt?.Contains(i) == true;
            _games.Add(new GameRecord
            {
                Key = start.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "|Me#1234|" + type,
                StartedAt = start,
                EndedAt = start.AddMinutes(8),
                Mode = "Arena",
                GameType = type,
                Format = "FT_WILD",
                PlayerName = "Me#1234",
                HeroCardId = "HERO_08",
                PlayerClass = cls,
                OpponentClass = "ROGUE",
                Result = list[i] == "W" ? "Win" : "Loss",
                Turns = 7,
                DeckId = hdt || withoutDeckId?.Contains(i) == true ? null : deck,
                Build = hdt ? null : i == list.Length - 1 ? lastBuild : 255790,
                Source = hdt ? HdtImport.Source : "live",
            });
        }
    }

    /// <summary>No request reaches it: these tests only queue.</summary>
    private sealed class NoPool : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}

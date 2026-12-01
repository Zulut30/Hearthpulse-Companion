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
/// 5 losses; PALADIN, finished, with no deck id at all. A run begun before sharing was last off sends no summary (m1 of
/// the E1 review); the queues run on the test's clock.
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
    private DateTime _now = First.AddDays(1);

    public GameStatsArenaRunTests()
    {
        Directory.CreateDirectory(_folder);
        _history = new HistoryStore(Path.Combine(_folder, "history.db"));
        _queues = Queues();
        _uploader = Uploader(_queues);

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

    private string Destination => PoolDestination.Of(_settings)!;

    private GameStatsQueue Queue => _queues.For(Destination)!;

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
        Assert.True(JsonNode.DeepEquals(MageSummary(), run), run.ToJsonString());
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
        // The game ended, then sharing went off: its own record is refused, and so is the run's summary, which is built
        // here and refused by the withdrawal count alone (the queues' withdrawal, without the moment the uploader keeps).
        var outcome = Outcome(Games("MAGE")[^1]);
        var generation = _queues.Generation;
        _queues.Withdraw(Destination);
        Assert.NotNull(ArenaRunRecord.For(outcome, _history, _settings, App, _queues.WithdrawnAt));

        _uploader.Enqueue(outcome, Destination, generation);
        _uploader.QueueRunSummary(outcome, Destination, generation);

        Assert.Equal(0, Queue.Count);
    }

    [Fact]
    public void A_run_with_sharing_turned_off_midway_sends_no_summary_when_it_is_on_again_also_after_a_restart()
    {
        // m1 of the review, choice (a): three games of the MAGE run were sent, then sharing went off (what this PC sent
        // is to be forgotten) and on again. The summary would carry the score of those games: it is not sent, also by
        // an app started anew, which reads the moment back from the data folder.
        var mage = Games("MAGE");
        foreach (var game in mage.Take(3))
        {
            End(game);
        }

        _now = mage[2].EndedAt.AddMinutes(1);
        _settings.GameStatsOff = true;
        _uploader.Withdraw();
        Assert.True(Queue.ForgetPending);
        _settings.GameStatsOff = false;
        _now = mage[^1].EndedAt;

        End(mage[^1]);
        Assert.Empty(Runs());
        Assert.Equal(1, Queue.Count);

        var queues = Queues();
        using var uploader = Uploader(queues);
        uploader.Enqueue(Outcome(mage[^1]), Destination, queues.Generation);
        var queue = queues.For(Destination)!;
        Assert.Equal(1, queue.Count);
        Assert.DoesNotContain(queue.Take(GameStatsQueue.MaxRecords), r => (string?)r["mode"] == ArenaRunRecord.Mode);
    }

    [Fact]
    public void A_run_played_after_sharing_is_on_again_sends_its_summary()
    {
        // The other side of m1: sharing went off and on again five minutes before the run's first game.
        _now = First.AddMinutes(-5);
        _settings.GameStatsOff = true;
        _uploader.Withdraw();
        _settings.GameStatsOff = false;
        _now = First.AddHours(1);

        End(Games("MAGE")[^1]);

        Assert.True(JsonNode.DeepEquals(MageSummary(), Assert.Single(Runs())));
    }

    [Fact]
    public void An_Arena_game_that_ends_while_sharing_is_off_keeps_its_run_from_a_summary()
    {
        // Sharing was off when the run's first game ended (that game was not sent) and on for the rest of the run.
        var mage = Games("MAGE");
        _settings.GameStatsOff = true;
        _now = mage[0].EndedAt;
        _uploader.OnGameFinished(Outcome(mage[0]));
        _settings.GameStatsOff = false;
        _now = mage[^1].EndedAt;

        End(mage[^1]);

        Assert.Empty(Runs());
        Assert.Equal(1, Queue.Count);
    }

    [Fact]
    public async Task A_pass_that_finds_sharing_off_keeps_the_runs_begun_before_from_a_summary()
    {
        // The app started with sharing off after games of the run were played while it was closed: its pass applies the
        // refusal again and keeps that moment.
        var mage = Games("MAGE");
        _settings.GameStatsOff = true;
        _now = mage[2].EndedAt;
        await _uploader.PassAsync(CancellationToken.None);
        _settings.GameStatsOff = false;
        _now = mage[^1].EndedAt;

        End(mage[^1]);

        Assert.Empty(Runs());
    }

    [Fact]
    public void A_summary_that_fails_is_logged_as_the_summarys_and_the_game_record_stays_queued()
    {
        // m2 of the review: the summary's file cannot be written (a folder stands where it goes). The game's own record
        // was queued before it and stays, the failure does not leave the call, and the log names the summary.
        var mage = Games("MAGE");
        var id = GameStatsClient.RecordId(ArenaRunRecord.Key(Single("MAGE")), _settings);
        Directory.CreateDirectory(Path.Combine(_folder, "game-stats", PoolDestination.Key(Destination), id + ".json.tmp"));

        End(mage[^1]);

        Assert.Equal(1, Queue.Count);
        Assert.Empty(Runs());
        Assert.Contains("Game stats: building the Arena run summary failed", TestDataFolder.ReadLog(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_day_of_a_run_record_is_the_day_its_last_game_started_in_UTC()
    {
        // n2 of the review, Q1 of QA: a run begun the evening before, whose last game starts five minutes before midnight
        // UTC and ends after it. Its day is the day that game started: not the run's first day, not the day it ended.
        var day = new DateTime(2026, 11, 22, 0, 0, 0, DateTimeKind.Utc);
        GameRecord[] druid =
        [
            ArenaGame(day.AddMinutes(-20), "DRUID", "Loss", 606),
            ArenaGame(day.AddHours(12), "DRUID", "Loss", 606),
            ArenaGame(day.AddDays(1).AddMinutes(-5), "DRUID", "Loss", 606),
        ];
        foreach (var game in druid)
        {
            Assert.True(_history.Add(game));
        }

        End(druid[^1]);

        var run = Assert.Single(Runs());
        Assert.Equal("""{"kind":"arena","cls":"DRUID","wins":0,"losses":3}""", run["run"]!.ToJsonString());
        Assert.Equal((int)(day - DateTime.UnixEpoch).TotalDays, (int?)run["day"]);
    }

    [Fact]
    public void A_game_found_when_the_app_started_that_ends_a_run_sends_the_same_summary()
    {
        // Q2 of QA: a game that ended before the app started is saved for the first time and raised once (Recovered).
        // When it ended a run, the run's summary goes as after a game the app watched.
        _uploader.Enqueue(Outcome(Games("MAGE")[^1]) with { Recovered = true }, Destination, _queues.Generation);

        Assert.True(JsonNode.DeepEquals(MageSummary(), Assert.Single(Runs())));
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
        Assert.Null(ArenaRunRecord.Build("g3", four, id, App, withdrawnAt: null));
        // A class the pool does not take.
        GameRecord[] neutral = [Game(0, "Loss", cls: "NEUTRAL_X"), Game(1, "Loss", cls: "NEUTRAL_X"), Game(2, "Loss", cls: "NEUTRAL_X")];
        Assert.Null(ArenaRunRecord.Build("g2", neutral, id, App, withdrawnAt: null));
        // A key that is no game of these runs.
        Assert.Null(ArenaRunRecord.Build("g9", four[..3], id, App, withdrawnAt: null));
        // And the same run up to its third loss is built: no build in its games, so none in the record.
        var built = ArenaRunRecord.Build("g2", four[..3], id, null, withdrawnAt: null)!;
        Assert.Equal("""{"id":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","day":20777,"mode":"arena_run","run":{"kind":"arena","cls":"MAGE","wins":0,"losses":3}}""",
            built.ToJsonString());
    }

    /// <summary>The game ended: what the uploader does with it on the pool thread, here on the test's.</summary>
    private void End(GameRecord game) => _uploader.Enqueue(Outcome(game), Destination, _queues.Generation);

    private static GameOutcome Outcome(GameRecord game) =>
        new(game.Mode, game.Result, 0, null, null, game.HeroCardId) { Key = game.Key, GameType = game.GameType };

    /// <summary>The game record queues of the test's data folder on the test's clock; a second one is the app started anew.</summary>
    private GameStatsQueues Queues() => new(Path.Combine(_folder, "game-stats")) { UtcNow = () => _now };

    private GameStatsUploader Uploader(GameStatsQueues queues) =>
        new(_settings, _http, _history, () => null, () => null, App, queues) { SaveSettings = () => { } };

    /// <summary>The summary of the MAGE run as contract K1 has it.</summary>
    private JsonObject MageSummary() => new()
    {
        ["id"] = GameStatsClient.RecordId("arena_run|arena-20261120T100000Z", _settings),
        ["day"] = (int)(Games("MAGE")[^1].StartedAt.Date - DateTime.UnixEpoch).TotalDays,
        ["mode"] = "arena_run",
        ["app"] = App,
        ["build"] = 255800,
        ["run"] = new JsonObject { ["kind"] = "arena", ["cls"] = "MAGE", ["wins"] = 3, ["losses"] = 3 },
    };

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
            var hdt = fromHdt?.Contains(i) == true;
            var game = ArenaGame(First.AddMinutes(10 * _games.Count), cls, list[i] == "W" ? "Win" : "Loss",
                hdt || withoutDeckId?.Contains(i) == true ? null : deck, type);
            _games.Add(game with
            {
                Build = hdt ? null : i == list.Length - 1 ? lastBuild : 255790,
                Source = hdt ? HdtImport.Source : "live",
            });
        }
    }

    /// <summary>An Arena game eight minutes long, played live with build 255790.</summary>
    private static GameRecord ArenaGame(DateTime start, string cls, string result, long? deck, string type = "GT_ARENA") => new()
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
        Result = result,
        Turns = 7,
        DeckId = deck,
        Build = 255790,
        Source = "live",
    };

    /// <summary>No request reaches it but a forget, which it answers 503: these tests only queue.</summary>
    private sealed class NoPool : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}

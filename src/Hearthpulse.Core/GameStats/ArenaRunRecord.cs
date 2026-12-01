using System.Globalization;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.GameStats;

/// <summary>
/// A finished Arena run as a game record of its own (mode <c>arena_run</c>, contract K1 of
/// TASK-2026-11-26-pro-collection, docs/game-stats.md "Arena run summary"): the Arena kind, the class, wins and losses,
/// with the app version and the build of the run's last game. The stats pool counts Arena classes by runs from it
/// (metric <c>arena.class.runs</c>). No deck, no result of its own, nothing about the games beyond the score.
/// </summary>
/// <remarks>
/// A run is sent once, when the game that ends it ends (12 wins or the loss limit), and only when one of its games has
/// a deck id (Decks.log named the run's deck, so the run is not a guess from classes alone), none was brought over
/// from another tracker (those stay on this PC, docs/migration.md) and it began after sharing was last off (else the
/// pool deleted some of its games or never got them). Runs that ended before are never sent.
/// </remarks>
public static class ArenaRunRecord
{
    /// <summary>The record's mode: one finished run, not a game.</summary>
    public const string Mode = "arena_run";

    /// <summary>
    /// The Arena games of the history read to find the run a game ended: a run has at most 16 games with a result, so the
    /// newest 200 hold it and the runs before it.
    /// </summary>
    internal const int RecentGames = 200;

    /// <summary>
    /// The record of the run that the finished game ended, read from the history; null when the game ended no run that
    /// is sent (see <see cref="Build"/>).
    /// </summary>
    /// <param name="withdrawnAt">The last moment sharing was found off (<see cref="GameStatsQueues.WithdrawnAt"/>).</param>
    public static JsonObject? For(GameOutcome outcome, HistoryStore history, AppSettings settings, string? appVersion, DateTime? withdrawnAt)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(settings);
        return outcome is { Mode: "Arena", Key: { } key }
            ? Build(key, history.Recent(RecentGames, "Arena"), runKey => GameStatsClient.RecordId(runKey, settings), appVersion, withdrawnAt)
            : null;
    }

    /// <summary>
    /// The record of the run whose last game is <paramref name="gameKey"/>, or null: the game is not in a run or not its
    /// last game, the run is not over, no game of it has a deck id, one came from another tracker, the run began before
    /// <paramref name="withdrawnAt"/> or at that very moment (sharing was still off then), or the class or the score is not
    /// one the pool takes (a class of 4-14 capital letters; 0-12 wins and 0 to the loss limit, over at exactly one of the
    /// two).
    /// </summary>
    /// <param name="gameKey">The history key of the game that just ended.</param>
    /// <param name="arenaGames">Arena games of the history, at least the newest ones; runs are split as My Stats splits them (<see cref="ArenaStats.Runs"/>).</param>
    /// <param name="recordId">The record id of a run key (<see cref="GameStatsClient.RecordId"/>).</param>
    /// <param name="appVersion">The app's version, x.y.z.</param>
    /// <param name="withdrawnAt">The last moment sharing was found off, null when it never was.</param>
    public static JsonObject? Build(string gameKey, IEnumerable<GameRecord> arenaGames, Func<string, string> recordId, string? appVersion, DateTime? withdrawnAt)
    {
        ArgumentNullException.ThrowIfNull(arenaGames);
        ArgumentNullException.ThrowIfNull(recordId);
        var run = ArenaStats.Runs(arenaGames).FirstOrDefault(r => r.Games.Any(g => g.Key == gameKey));
        if (run is null || run.Games[^1].Key != gameKey || !Sendable(run, withdrawnAt))
        {
            return null;
        }

        var last = run.Games[^1];
        var record = new JsonObject
        {
            ["id"] = recordId(Key(run)),
            ["day"] = GameStatsRecord.Day(last.StartedAt),
            ["mode"] = Mode,
        };
        if (appVersion is { Length: > 0 })
        {
            record["app"] = appVersion;
        }

        // The run's patch is the one of its last game.
        if (last.Build is { } build and >= 1 and <= GameStatsRecord.MaxBuild)
        {
            record["build"] = build;
        }

        record["run"] = new JsonObject
        {
            ["kind"] = run.Kind == ArenaKind.Underground ? "underground" : "arena",
            ["cls"] = run.PlayerClass,
            ["wins"] = run.Wins,
            ["losses"] = run.Losses,
        };
        return record;
    }

    /// <summary>
    /// The run's key for its record id: <c>arena_run|</c> and the run id <c>ProfileEvents</c> gives it, its first game's
    /// start in UTC (<c>arena-20261022T150411Z</c>). It stays the same while games are added, so a record built twice is
    /// stored once.
    /// </summary>
    internal static string Key(ArenaRun run) =>
        "arena_run|arena-" + run.Started.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static bool Sendable(ArenaRun run, DateTime? withdrawnAt)
    {
        var limit = ArenaStats.MaxLosses(run.Games[^1]);
        return run.Finished && run.DeckId is > 0 && !run.Games.Any(g => g.FromOtherTracker)
            && (withdrawnAt is not { } off || run.Started.ToUniversalTime() > off.ToUniversalTime())
            && run.PlayerClass.Length is >= 4 and <= 14 && run.PlayerClass.All(char.IsAsciiLetterUpper)
            && run.Wins is >= 0 and <= ArenaStats.MaxWins && run.Losses >= 0 && run.Losses <= limit
            && (run.Wins == ArenaStats.MaxWins) != (run.Losses == limit);
    }
}

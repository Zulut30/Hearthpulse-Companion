using Hearthpulse.Core.Data;
using Hearthpulse.Core.Migration;
using Microsoft.Data.Sqlite;

namespace Hearthpulse.Tests;

/// <summary>
/// The "same game" window a saved game checks against other trackers' rows: found through the start-time index, not
/// a scan of the whole table on every saved game, and with the same edges as the second-precision comparison.
/// </summary>
public sealed class HistorySameGameWindowTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 11, 20, 18, 0, 0, 500);

    private readonly string _dir = TestDataFolder.Scratch("hp-same-window");
    private readonly HistoryStore _history;

    public HistorySameGameWindowTests()
    {
        Directory.CreateDirectory(_dir);
        _history = TestHistory.At(Path.Combine(_dir, "history.db"));
    }

    public void Dispose() => TestDataFolder.TryDelete(_dir);

    private static GameRecord Ranked(string key, DateTime started, string source) => new()
    {
        Key = key,
        StartedAt = started,
        EndedAt = started.AddMinutes(9),
        GameType = "GT_RANKED",
        Mode = "Ranked",
        OpponentClass = "WARRIOR",
        Result = "Win",
        Source = source,
    };

    [Theory]
    [InlineData("SELECT replay FROM games WHERE " + HistoryStore.InWindow)]
    [InlineData("SELECT game_key FROM games WHERE game_key = $key OR (" + HistoryStore.InWindow + ")")]
    public void The_window_is_looked_up_through_the_start_time_index(string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(_dir, "history.db") }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;
        HistoryStore.BindWindow(command, Ranked("k", Start, "backfill"));
        using var reader = command.ExecuteReader();
        var plan = new List<string>();
        while (reader.Read())
        {
            plan.Add(reader.GetString(3));
        }

        Assert.Contains(plan, step => step.Contains("ix_games_started", StringComparison.Ordinal));
        Assert.DoesNotContain(plan, step => step == "SCAN games");
    }

    [Theory]
    [InlineData(-120, true)]
    [InlineData(-121, false)]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void A_transferred_game_goes_when_it_started_within_the_window_to_the_second(int seconds, bool replaced)
    {
        // The own game starts at :00.5; the window is compared on whole seconds, so -2:00 and +2:00 (with any fraction)
        // are inside and a second more is outside.
        var transferred = Start.AddSeconds(seconds).AddMilliseconds(seconds > 0 ? 400 : -400);
        Assert.True(_history.Add(Ranked("hdt-game", transferred, HdtImport.Source)));

        Assert.True(_history.Add(Ranked("own-game", Start, "backfill")));

        var keys = _history.Recent(10).Select(g => g.Key).ToList();
        Assert.Equal(replaced, !keys.Contains("hdt-game"));
        Assert.Contains("own-game", keys);
    }
}

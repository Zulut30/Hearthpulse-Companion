using Hearthpulse.Core.Data;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// Games of client sessions played while the app was closed: the watcher reads only the newest session, so at start the
/// session imports the folders written after the newest game in History and announces each game it saved as a
/// recovered game, for the same uploads as a game the catch-up finds.
/// </summary>
public sealed partial class GameStatsTests
{
    /// <summary>An install whose only log session holds one Battlegrounds game, started 2026-12-01 12:30.</summary>
    private string InstallWithAMissedGame()
    {
        var install = Path.Combine(_folder, "hs-" + Guid.NewGuid().ToString("N"));
        var session = Path.Combine(install, "Logs", "Hearthstone_2026_12_01_12_00_00");
        Directory.CreateDirectory(session);
        File.WriteAllLines(Path.Combine(session, "Power.log"), HeroPowerGame(pick: true, 2).Select(l => "D 12:30:00.0000000 GameState." + l));
        return install;
    }

    private static GameRecord Saved(DateTime start) => new()
    {
        Key = $"{start:yyyyMMddHHmmss}|Me#1234|GT_RANKED",
        StartedAt = start,
        EndedAt = start.AddMinutes(10),
        Mode = "Ranked",
        GameType = "GT_RANKED",
        Result = "Win",
        HeroCardId = "HERO_01",
    };

    private GameSession MissedGamesSession(HistoryStore history, HearthstoneMemory memory) => new(history, memory)
    {
        IsHearthstoneRunning = () => false,
        ReadsMemory = false,
        WarmUpSimulator = () => { },
        Cards = HeroPowerCards,
        ImportOffload = work => work(),
    };

    [Fact]
    public void A_game_played_while_the_app_was_closed_is_saved_and_announced_once_as_recovered()
    {
        var install = InstallWithAMissedGame();
        var history = TestHistory.At(Path.Combine(_folder, $"missed-{Guid.NewGuid():N}.db"));
        Assert.True(history.Add(Saved(new DateTime(2026, 11, 30, 20, 0, 0))));
        using var memory = new HearthstoneMemory();
        var session = MissedGamesSession(history, memory);
        var finished = new List<GameOutcome>();
        session.GameFinished += finished.Add;

        session.OnLogsFound(install);
        // Once per app run: a restarted watcher finds the logs again.
        session.OnLogsFound(install);

        var outcome = Assert.Single(finished);
        Assert.True(outcome.Recovered);
        Assert.Equal(("Battlegrounds", 5), (outcome.Mode, outcome.Placement));
        Assert.Equal(new DateTime(2026, 12, 1, 12, 30, 0), outcome.StartedAt);
        Assert.NotNull(history.Game(outcome.Key!));
        Assert.Equal(2, history.Recent().Count);

        // The game record is built from its history row, as for a game the catch-up finds.
        using var uploader = FieldsUploader(history, HeroPowerCards);
        var bg = uploader.Build(outcome)!["bg"]!.AsObject();
        Assert.Equal(5, (int)bg["placement"]!);
        Assert.False(bg.ContainsKey("tribes"));

        // Already saved: a second import adds and announces nothing.
        Assert.Empty(LogBackfill.ImportMissed(install, history, HeroPowerCards));
    }

    [Fact]
    public void Games_older_than_the_newest_history_row_are_not_brought_back()
    {
        var install = InstallWithAMissedGame();
        var history = TestHistory.At(Path.Combine(_folder, $"missed-{Guid.NewGuid():N}.db"));
        // A later game is in History: the 12:30 game was deleted by the player, or never wanted.
        Assert.True(history.Add(Saved(new DateTime(2026, 12, 1, 13, 0, 0))));

        Assert.Empty(LogBackfill.ImportMissed(install, history, HeroPowerCards));
        Assert.Single(history.Recent());
    }

    /// <summary>
    /// The kept logs (D:\Hearthstone\Logs, read only) as sessions the app missed: with History's newest game before all of
    /// them every finished game comes in once; with it in the middle, only the later games.
    /// </summary>
    [RealLogsFact]
    public void Kept_sessions_the_app_missed_come_in_once_and_only_after_the_newest_saved_game()
    {
        var install = Path.GetDirectoryName(RealLogTests.LogRoot)!;
        var cards = HistoryStoreBuildTests.Cards;
        var all = TestHistory.At(Path.Combine(_folder, $"real-{Guid.NewGuid():N}.db"));
        Assert.True(all.Add(Saved(new DateTime(2000, 1, 1))));

        var imported = LogBackfill.ImportMissed(install, all, cards);

        Assert.NotEmpty(imported);
        Assert.Equal(imported.Count, imported.Select(r => r.Key).Distinct().Count());
        Assert.Empty(LogBackfill.ImportMissed(install, all, cards));

        var middle = imported.OrderBy(r => r.StartedAt).ElementAt(imported.Count / 2);
        var later = TestHistory.At(Path.Combine(_folder, $"real-{Guid.NewGuid():N}.db"));
        Assert.True(later.Add(Saved(middle.StartedAt)));
        var rest = LogBackfill.ImportMissed(install, later, cards);
        Assert.All(rest, r => Assert.True(r.StartedAt > middle.StartedAt));
        Assert.Equal(imported.Count(r => r.StartedAt > middle.StartedAt), rest.Count);
    }

    [Fact]
    public void Without_a_history_row_nothing_is_imported_the_first_import_reads_every_session()
    {
        var install = InstallWithAMissedGame();
        var history = TestHistory.At(Path.Combine(_folder, $"missed-{Guid.NewGuid():N}.db"));
        using var memory = new HearthstoneMemory();
        var session = MissedGamesSession(history, memory);
        var finished = 0;
        session.GameFinished += _ => finished++;

        session.OnLogsFound(install);

        Assert.Equal(0, finished);
        Assert.Empty(history.Recent());
    }
}

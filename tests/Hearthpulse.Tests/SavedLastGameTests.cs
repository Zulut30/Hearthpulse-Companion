using Hearthpulse.Core.Data;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The app starts and joins the client's log at its last game (<see cref="PowerLogLastGame"/>, GameSession.SavedGame.cs):
/// a game that is over and saved is passed over, any other is read from its start.
/// </summary>
public sealed class SavedLastGameTests : IDisposable
{
    private readonly string _logs = TestDataFolder.Scratch("saved-last-game");
    private readonly string _dir;
    private readonly SessionRig _rig;

    public SavedLastGameTests()
    {
        _dir = Path.Combine(_logs, SessionRig.Folder);
        Directory.CreateDirectory(_dir);
        // The rig joins the session as it is built, before there is a log.
        _rig = new SessionRig("hp-saved-last", _dir);
    }

    public void Dispose()
    {
        _rig.Dispose();
        TestDataFolder.TryDelete(_logs);
    }

    [Fact]
    public void A_saved_finished_game_is_not_built_again()
    {
        Log(SessionRig.RankedWin());
        StartApp();
        var saved = Assert.Single(_rig.History.Recent());
        var replay = Path.Combine(_rig.Replays, saved.Replay!);
        var written = new DateTime(2026, 11, 26, 12, 45, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(replay, written);

        StartApp();

        Assert.Null(_rig.Session.Game);
        Assert.Equal(written, File.GetLastWriteTimeUtc(replay));
        Assert.Equal(saved.EndedAt, Assert.Single(_rig.History.Recent()).EndedAt);
        Assert.Single(_rig.Outcomes);
    }

    [Fact]
    public void A_game_still_being_played_is_joined_in_the_middle()
    {
        Log([.. SessionRig.RankedWin(), .. SessionRig.At("12:50:00.0000000", ReplayRecorderTests.Setup)]);

        StartApp();

        Assert.False(_rig.Session.Game!.IsComplete);
        Assert.Equal(new DateTime(2026, 11, 26, 12, 50, 0), _rig.Session.Game.StartedAt);
        Assert.NotEqual(0, _rig.Session.Game.LocalPlayerId);
        Assert.NotEmpty(_rig.Session.Game.Entities);
    }

    [Fact]
    public void A_finished_game_that_is_not_saved_or_lost_its_replay_is_read()
    {
        Log(SessionRig.RankedWin());
        StartApp();
        var replay = Path.Combine(_rig.Replays, Assert.Single(_rig.History.Recent()).Replay!);
        Assert.True(_rig.Session.Game!.IsComplete);

        File.Delete(replay);
        StartApp();

        Assert.True(_rig.Session.Game!.IsComplete);
        Assert.True(File.Exists(replay));
    }

    [Fact]
    public void The_game_after_a_passed_over_one_keeps_its_day()
    {
        // The client started at noon and the saved game ended just before midnight; the log goes on after it.
        Log([.. SessionRig.RankedWin("23:50:00.0000000"), .. SessionRig.At("00:20:00.0000000", ["DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=FINAL_GAMEOVER"])]);
        StartApp();
        StartApp();
        Assert.Null(_rig.Session.Game);

        _rig.Play(SessionRig.At("13:00:00.0000000", ReplayRecorderTests.Setup));

        Assert.Equal(new DateTime(2026, 11, 27, 13, 0, 0), _rig.Session.Game!.StartedAt);
    }

    [Fact]
    public void The_look_for_the_last_games_end_finds_it_over_any_block_boundary()
    {
        var path = Path.Combine(_dir, "Power.log");
        const string Created = "D 14:11:13.8596040 GameState.DebugPrintPower() - CREATE_GAME";
        const string Over = "D 14:30:55.1661032 GameState.DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE ";
        const int Block = 1024 * 1024;
        var start = new TimeSpan(0, 14, 11, 13).Add(TimeSpan.FromTicks(8596040));

        // The start, then the end, moved over the boundary between the last block and the one before.
        for (var shift = 0; shift <= Over.Length + 1; shift++)
        {
            File.WriteAllText(path, $"{Fill(500)}\n{Created}\n{Over}\n{Fill(Block - Over.Length - 2 - Created.Length + shift)}\n");
            Assert.Equal(start, PowerLogLastGame.FinishedStart(path));
            File.WriteAllText(path, $"{Fill(500)}\n{Created}\n{Fill(300)}\n{Over}\n{Fill(Block - Over.Length - 2 + shift)}\n");
            Assert.Equal(start, PowerLogLastGame.FinishedStart(path));
        }

        File.WriteAllText(path, $"{Created}\n{Over}\n{Fill(Block * 2)}\n{Created}\n{Fill(100)}\n");
        Assert.Null(PowerLogLastGame.FinishedStart(path));
        File.WriteAllText(path, Fill(100));
        Assert.Null(PowerLogLastGame.FinishedStart(path));
        Assert.Null(PowerLogLastGame.FinishedStart(path + ".missing"));

        static string Fill(int length) => new('x', length);
    }

    private void StartApp()
    {
        _rig.Start();
        _rig.CatchUpFromLastGame(_dir);
        _rig.Tick(TimeSpan.FromSeconds(3));
    }

    private void Log(IEnumerable<string> lines) => File.WriteAllLines(Path.Combine(_dir, "Power.log"), lines);
}

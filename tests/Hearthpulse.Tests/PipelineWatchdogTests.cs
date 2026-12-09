using Hearthpulse.Core.Hosting;

namespace Hearthpulse.Tests;

/// <summary>The log pipeline watchdog both hosts run every two seconds (App.Watchdog.cs, AppHost.Watchdog.cs).</summary>
public sealed class PipelineWatchdogTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 20, 0, 0, DateTimeKind.Utc);

    private static PipelineReading Healthy(long pending = 0, bool capped = false) =>
        new(capped, LastProgressAgeMs: 500, LastPollAgeMs: 300, PendingBytes: pending, Stage: "idle");

    [Fact]
    public void A_capped_power_log_is_reported_once_until_it_is_uncapped()
    {
        var watchdog = new PipelineWatchdog();
        Assert.Equal(PipelineActions.NotifyLogCapped, watchdog.Check(Healthy(capped: true), T0));
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(capped: true), T0.AddSeconds(2)));
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(), T0.AddSeconds(4)));
        Assert.Equal(PipelineActions.NotifyLogCapped, watchdog.Check(Healthy(capped: true), T0.AddSeconds(6)));
    }

    [Fact]
    public void A_stuck_watcher_is_restarted_at_most_once_a_minute()
    {
        var watchdog = new PipelineWatchdog();
        var stuck = Healthy() with { LastProgressAgeMs = 16_000, Stage = "reading Power.log" };
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy() with { LastProgressAgeMs = 15_000 }, T0));
        Assert.Equal(PipelineActions.RestartWatcher, watchdog.Check(stuck, T0));
        Assert.Equal(PipelineActions.None, watchdog.Check(stuck, T0.AddSeconds(59)));
        Assert.Equal(PipelineActions.RestartWatcher, watchdog.Check(stuck, T0.AddSeconds(60)));
        // A capped log is still told while the watcher is stuck.
        Assert.Equal(PipelineActions.NotifyLogCapped | PipelineActions.RestartWatcher,
            new PipelineWatchdog().Check(stuck with { PowerLogCapped = true }, T0));
    }

    [Fact]
    public void A_log_that_grows_while_nothing_is_read_replays_the_game_after_twelve_seconds_and_not_again_within_thirty()
    {
        var watchdog = new PipelineWatchdog();
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(100), T0));
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(100), T0.AddSeconds(2)));
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(120), T0.AddSeconds(11)));
        Assert.Equal(PipelineActions.ReplayGame, watchdog.Check(Healthy(120), T0.AddSeconds(12)));

        // Counted again from scratch, and the next recovery waits for thirty seconds after this one.
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(120), T0.AddSeconds(14)));
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(120), T0.AddSeconds(30)));
        Assert.Equal(PipelineActions.ReplayGame, watchdog.Check(Healthy(120), T0.AddSeconds(42)));
    }

    [Fact]
    public void Draining_a_backlog_caught_up_or_a_busy_pass_is_not_a_stall()
    {
        var watchdog = new PipelineWatchdog();
        var t = T0;
        foreach (var pending in new long[] { 900, 800, 700, 600, 500, 400, 300, 200, 100, 0, 0, 0 })
        {
            Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(pending), t));
            t = t.AddSeconds(2);
        }

        // A pass still running (no poll for over two seconds) resets the stall clock.
        var busy = new PipelineWatchdog();
        Assert.Equal(PipelineActions.None, busy.Check(Healthy(100), T0));
        Assert.Equal(PipelineActions.None, busy.Check(Healthy(100) with { LastPollAgeMs = 2_500 }, T0.AddSeconds(10)));
        Assert.Equal(PipelineActions.None, busy.Check(Healthy(100), T0.AddSeconds(14)));
        Assert.Equal(PipelineActions.None, busy.Check(Healthy(100), T0.AddSeconds(25)));
        Assert.Equal(PipelineActions.ReplayGame, busy.Check(Healthy(100), T0.AddSeconds(26)));
    }

    [Fact]
    public void A_manual_refresh_starts_the_stall_count_again()
    {
        var watchdog = new PipelineWatchdog();
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(100), T0));
        watchdog.Reset();
        Assert.Equal(PipelineActions.None, watchdog.Check(Healthy(100), T0.AddSeconds(12)));
        Assert.Equal(PipelineActions.ReplayGame, watchdog.Check(Healthy(100), T0.AddSeconds(24)));
    }
}

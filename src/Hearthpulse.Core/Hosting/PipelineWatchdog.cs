using Hearthpulse.Core.Logs;

namespace Hearthpulse.Core.Hosting;

/// <summary>The log pipeline at one watchdog tick, as <see cref="LogWatcher"/> reports it.</summary>
public readonly record struct PipelineReading(bool PowerLogCapped, long LastProgressAgeMs, long LastPollAgeMs, long PendingBytes, string Stage)
{
    public static PipelineReading Of(LogWatcher watcher) =>
        new(watcher.PowerLogCapped, watcher.LastProgressAgeMs, watcher.LastPollAgeMs, watcher.PendingBytes, watcher.Stage);
}

/// <summary>What the host has to do after a watchdog tick.</summary>
[Flags]
public enum PipelineActions
{
    None = 0,

    /// <summary>Power.log hit Hearthstone's 10 MB limit: rewrite log.config and tell the player to restart the game.</summary>
    NotifyLogCapped = 1,

    /// <summary>The watcher is stuck in one place: dispose it and start a new one.</summary>
    RestartWatcher = 2,

    /// <summary>The log grows but nothing is delivered: re-read the current game, quietly.</summary>
    ReplayGame = 4,
}

/// <summary>
/// When the log pipeline needs help, for both hosts (a tick every <see cref="Interval"/>): a watcher stuck in one place
/// is restarted, a log that grows while nothing is delivered (a wedged parser) has its game replayed. The host acts.
/// </summary>
public sealed class PipelineWatchdog
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private long _lastPending = -1;
    private DateTime _stallSince;
    private DateTime _lastRecovery;
    private DateTime _lastRestart;
    private bool _capNotified;

    /// <summary>One tick: what to do now, given the pipeline's state and the time (UTC).</summary>
    public PipelineActions Check(PipelineReading reading, DateTime utcNow)
    {
        var actions = PipelineActions.None;
        if (reading.PowerLogCapped)
        {
            if (!_capNotified)
            {
                _capNotified = true;
                actions |= PipelineActions.NotifyLogCapped;
            }
        }
        else
        {
            _capNotified = false;
        }

        if (reading.LastProgressAgeMs > 15_000)
        {
            // A long replay delivers batches and keeps the clock moving, so only a pass stuck in one place gets here.
            // At most one restart a minute: restarting a watcher that is still busy only adds work.
            if (utcNow - _lastRestart >= TimeSpan.FromSeconds(60))
            {
                _lastRestart = utcNow;
                Diag.Info($"Log watcher stuck for {reading.LastProgressAgeMs / 1000}s while {reading.Stage}; restarting it.");
                Reset();
                actions |= PipelineActions.RestartWatcher;
            }

            return actions;
        }

        if (reading.LastPollAgeMs > 2_000)
        {
            // A pass is still running (a replay or a big batch): that is busy, not stalled. Replaying the game now
            // would only pile more work on a slow PC.
            _stallSince = default;
            return actions;
        }

        var pending = reading.PendingBytes;
        if (pending <= 0 || pending < _lastPending)
        {
            // Caught up, or still draining a backlog (progress) — not a stall.
            _stallSince = default;
            _lastPending = pending;
            return actions;
        }

        _lastPending = pending;
        if (_stallSince == default)
        {
            _stallSince = utcNow;
            return actions;
        }

        if (utcNow - _stallSince < TimeSpan.FromSeconds(12) || utcNow - _lastRecovery < TimeSpan.FromSeconds(30))
        {
            return actions;
        }

        _lastRecovery = utcNow;
        Diag.Info($"Log pipeline stalled with {pending} unread bytes; re-reading the current game.");
        Reset();
        return actions | PipelineActions.ReplayGame;
    }

    /// <summary>The pipeline starts over (a new watcher, a hard refresh): a stall is counted again from scratch.</summary>
    public void Reset()
    {
        _lastPending = -1;
        _stallSince = default;
    }
}

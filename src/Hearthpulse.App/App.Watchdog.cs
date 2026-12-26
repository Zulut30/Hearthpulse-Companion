using System.Windows.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Hearthstone;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Localization;
using Logix.Logs;

namespace Hearthpulse.App;

/// <summary>
/// Watches the app's own health while it runs: the log pipeline (a stuck watcher is restarted, a stalled game is read
/// again; also the manual hard refresh) and how fast the UI thread answers.
/// </summary>
public partial class App
{
    private DispatcherTimer? _watchdog;
    private readonly PipelineWatchdog _pipelineWatchdog = new();

    // Diagnostics: how fast the UI thread shows snapshots and answers at all.
    private System.Threading.Timer? _uiProbe;
    private long _probeSentAt;
    private long _lastFreezeNote;
    private long _slowestUi;
    private int _watchTicks;

    /// <summary>
    /// Watches the UI thread from a background thread. When the window stops answering, this writes it to the log while
    /// it happens; a frozen window could never write that line itself.
    /// </summary>
    private void ProbeUiThread(object? state)
    {
        var now = Environment.TickCount64;
        var sent = Volatile.Read(ref _probeSentAt);
        var snapshotWait = _feed.Waiting;
        if (((sent != 0 && now - sent > 5000) || snapshotWait > 5000) && now - _lastFreezeNote > 10_000)
        {
            _lastFreezeNote = now;
            Diag.Info($"UI thread slow: {(sent != 0 ? $"not answering for {now - sent:N0} ms" : "answering")}, newest snapshot waiting {snapshotWait:N0} ms to be shown");
        }

        if (sent != 0)
        {
            return;
        }

        Volatile.Write(ref _probeSentAt, now);
        _ = Dispatcher.BeginInvoke(() =>
        {
            var lag = Environment.TickCount64 - Volatile.Read(ref _probeSentAt);
            Volatile.Write(ref _probeSentAt, 0);
            _slowestUi = Math.Max(_slowestUi, lag);
            if (lag > 1000)
            {
                Diag.Info($"UI thread answered after {lag:N0} ms ({(_mainLife.Window is { } window ? "page " + window.CurrentPage : "no main window")})");
            }
        }, DispatcherPriority.Normal);
    }

    /// <summary>
    /// Re-reads the log and rebuilds the tracked game: the manual recovery for an overlay frozen on an old turn.
    /// It also un-hides a suppressed overlay and re-asserts topmost, so a vanished overlay comes back with it.
    /// </summary>
    private void HardRefresh(string reason, bool quiet = false)
    {
        if (_watcher is null)
        {
            return;
        }

        Diag.Info($"Hard refresh ({reason})");
        _watcher.RequestResync(replayCurrentGame: true);
        _overlaySuppressed = false;
        _overlay?.Suppressed = false;
        _overlay?.ReassertTopmost();
        _pipelineWatchdog.Reset();
        if (!quiet)
        {
            Notify(Loc.T("Host.Notify.RefreshedTitle"), Loc.T("Host.Notify.Refreshed"));
        }
    }

    /// <summary>
    /// Watches the log pipeline itself (the decisions: <see cref="PipelineWatchdog"/>, shared with the Avalonia host): a
    /// stuck watcher is restarted, a stalled game is read again, a capped Power.log gets its limit removed.
    /// </summary>
    private void WatchPipeline()
    {
        if (_watcher is null)
        {
            return;
        }

        if (++_watchTicks % 8 == 0)
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            var (applied, slowestApply, longestWait) = _feed.TakeStats();
            Diag.State("Window", applied > 0 || _slowestUi > 250, $"Window: showed {applied} snapshots (BG turn {_feed.Last.Battlegrounds?.Turn}), slowest {slowestApply:N0} ms, "
                       + $"longest wait {longestWait:N0} ms, slowest UI answer {_slowestUi:N0} ms, overlay {(_overlay is null ? "not built" : _overlay.Suppressed ? "hidden" : "on")}, "
                       + $"RAM {process.WorkingSet64 / (1024 * 1024):N0} MB, managed {GC.GetTotalMemory(false) / (1024 * 1024):N0} MB");
            _slowestUi = 0;
        }

        var actions = _pipelineWatchdog.Check(PipelineReading.Of(_watcher), DateTime.UtcNow);
        if ((actions & PipelineActions.NotifyLogCapped) != 0)
        {
            var install = _installDir;
            Task.Run(() => LogConfig.EnsureAll(install)).Forget("log.config update");
            Notify(Loc.T("Host.Notify.RestartTitle"), Loc.T("Host.Notify.LogCapped"));
        }

        if ((actions & PipelineActions.RestartWatcher) != 0)
        {
            RestartWatcher();
        }
        else if ((actions & PipelineActions.ReplayGame) != 0)
        {
            HardRefresh("automatic recovery", quiet: true);
        }
    }

    private void RestartWatcher()
    {
        try
        {
            _watcher?.Dispose();
        }
        catch (Exception ex)
        {
            Diag.Error("Log watcher restart failed", ex);
        }

        _watcher = new LogWatcher(_session, () => _installDir);
        _watcher.Start();
        _pipelineWatchdog.Reset();
    }
}

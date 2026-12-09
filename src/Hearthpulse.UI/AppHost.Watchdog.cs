using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Hearthstone;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Logs;

namespace Hearthpulse.UI;

/// <summary>
/// The log pipeline's health while the app runs (as the WPF app's App.Watchdog.cs, with the same decisions from
/// <see cref="PipelineWatchdog"/>): a stuck watcher is restarted, a stalled game is read again, a capped Power.log gets
/// its limit removed; plus the manual hard refresh.
/// </summary>
public sealed partial class AppHost
{
    private readonly PipelineWatchdog _pipelineWatchdog = new();
    private DispatcherTimer? _watchdog;

    /// <summary>
    /// A hard refresh ran (on the UI thread): the shell un-hides a suppressed overlay and puts it on top again, so a
    /// vanished overlay comes back with it.
    /// </summary>
    public event Action? HardRefreshed;

    /// <summary>
    /// Re-reads the log and rebuilds the tracked game: the manual recovery for an overlay frozen on an old turn (tray,
    /// Ctrl+Shift+R). Call on the UI thread. <paramref name="reason"/> goes to the log.
    /// </summary>
    public void HardRefresh(string reason) => Resync(reason, quiet: false);

    private void Resync(string reason, bool quiet)
    {
        if (_watcher is null)
        {
            return;
        }

        Diag.Info($"Hard refresh ({reason})");
        _watcher.RequestResync(replayCurrentGame: true);
        _pipelineWatchdog.Reset();
        HardRefreshed?.Invoke();
        if (!quiet)
        {
            Notification?.Invoke(Loc.T("Host.Notify.RefreshedTitle"), Loc.T("Host.Notify.Refreshed"));
        }
    }

    private void StartWatchdog()
    {
        _watchdog = new DispatcherTimer { Interval = PipelineWatchdog.Interval };
        _watchdog.Tick += (_, _) => WatchPipeline();
        _watchdog.Start();
    }

    private void WatchPipeline()
    {
        if (_watcher is null)
        {
            return;
        }

        var actions = _pipelineWatchdog.Check(PipelineReading.Of(_watcher), DateTime.UtcNow);
        if ((actions & PipelineActions.NotifyLogCapped) != 0)
        {
            var install = InstallDirectory;
            Task.Run(() => LogConfig.EnsureAll(install)).Forget("log.config update");
            Notification?.Invoke(Loc.T("Host.Notify.RestartTitle"), Loc.T("Host.Notify.LogCapped"));
        }

        if ((actions & PipelineActions.RestartWatcher) != 0)
        {
            RestartWatcher();
        }
        else if ((actions & PipelineActions.ReplayGame) != 0)
        {
            Resync("automatic recovery", quiet: true);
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

        _watcher = new LogWatcher(Session, () => InstallDirectory);
        _watcher.Start();
        _pipelineWatchdog.Reset();
    }
}

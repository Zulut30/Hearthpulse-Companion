using System.Windows;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.App;

/// <summary>The host's side of updates: the update loop, its notifications and installing a downloaded update.</summary>
public partial class App
{
    // Written by the update loop on the pool, read on the UI thread.
    private volatile UpdateInfo? _stagedUpdate;
    private readonly UpdateTrigger _updateTrigger = new();
    private readonly UpdateLoop _updateLoop = new();
    private bool _sessionEnding;

    /// <summary>
    /// Looks for a newer release shortly after startup and every six hours after that. With automatic updates on, a
    /// new version is downloaded and installs by itself when the app closes; with them off, it is only told (and
    /// "Check now" still downloads it). The switch is read before each check. Called once at start: it also reads how
    /// the install the previous run started went, and a failure is told once, in a notification and in About.
    /// </summary>
    private void StartUpdateChecks()
    {
        if (UpdateService.TakeInstallReport() is { Succeeded: false } report)
        {
            _mainViewModel.SetInstallFailed(report.Version, report.Message);
            Notify(Loc.T("Host.Update.InstallFailedTitle"), report.Message());
        }

        if (!_settings.AutoUpdate)
        {
            _mainViewModel.SetUpdateStatus(() => Loc.T("Host.Update.Off"));
        }

        // The loop reports a version once (again only for a newer one), so each notification below is once a version;
        // results of a check, "Check now" included, go only to the status line.
        var callbacks = new UpdateCallbacks(
            // The setup would install a second copy; the portable one only says a new version is out. So does an
            // installed copy with automatic updates off.
            Available: info =>
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    _mainViewModel.SetReleaseNotes(info.Version, info.Notes, info.PageUrl);
                    _mainViewModel.SetUpdateDownload(info.Version, info.PageUrl);
                });
                var text = UpdateService.Delivery == UpdateDelivery.NotifyOnly ? "Host.Update.AvailableZip" : "Host.Update.AvailableOff";
                Notify(Loc.T("Host.Update.AvailableTitle"), Loc.F(text, info.Version));
            },
            Staged: info =>
            {
                _stagedUpdate = info;
                _ = Dispatcher.BeginInvoke(() =>
                {
                    _mainViewModel.SetUpdateReady(info.Version, () => UpdateService.ReadyText(info));
                    _mainViewModel.SetReleaseNotes(info.Version, info.Notes, info.PageUrl);
                });
                Notify(Loc.T("Host.Update.ReadyTitle"), Loc.F("Host.Update.Ready", info.Version));
            },
            // A failed check: About only.
            Failed: status => _ = Dispatcher.BeginInvoke(() => _mainViewModel.SetUpdateStatus(status)),
            Checked: check => _ = Dispatcher.BeginInvoke(() => _mainViewModel.UpdateCheckFinished(() => check.Message)),
            // Unverifiable file, failed download or a version left to a manual install: About, with its release page.
            Manual: (info, status) => _ = Dispatcher.BeginInvoke(() =>
            {
                _mainViewModel.SetUpdateStatus(status);
                _mainViewModel.SetUpdateDownload(info.Version, info.PageUrl);
                _mainViewModel.SetReleaseNotes(info.Version, info.Notes, info.PageUrl);
            }));
        _mainViewModel.UpdateCheckRequested += () =>
        {
            if (!_updateTrigger.Request())
            {
                _mainViewModel.UpdateCheckRefused(_updateTrigger.RefusalMessage);
            }
        };
        _updateLoop.Start(stop => UpdateService.WatchAsync(_http, AppPaths.IsPortable, () => _settings.AutoUpdate, callbacks, _updateTrigger, stop));
    }

    /// <summary>Stops the update loop and waits for it (bounded) before a staged update is installed: a download still
    /// running would otherwise replace the staged file under the installer. The loop stays off for this run.</summary>
    private void StopUpdateLoop()
    {
        if (!_updateLoop.Stop(UpdateLoop.StopWait))
        {
            Diag.Info($"Update: the update loop did not end within {UpdateLoop.StopWait.TotalSeconds:0} s; installing anyway.");
        }
    }

    /// <summary>
    /// Windows is logging off or shutting down: the staged update is not handed to its helper at this exit. Windows
    /// ends the helper with the session, maybe mid-install, and the next start would count that as a failed install;
    /// the file stays staged and installs at the next ordinary exit or from the "Update ready" chip.
    /// </summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _sessionEnding = true;
        Diag.Info($"Update: Windows session ends ({e.ReasonSessionEnding}); a staged update waits for the next exit.");
        base.OnSessionEnding(e);
    }

    /// <summary>Installs the staged update as the app exits, except when Windows ends the session.</summary>
    private void ApplyStagedAtExit()
    {
        if (!_sessionEnding && _stagedUpdate is { } staged && UpdateService.ApplyStaged(staged, relaunch: false))
        {
            _stagedUpdate = null;
        }
    }

    /// <summary>The "Update ready" chip: stop the update loop, install the downloaded update now and start the new version.</summary>
    private void OnInstallUpdateRequested()
    {
        if (_stagedUpdate is null)
        {
            return;
        }

        StopUpdateLoop();
        // Read after the loop has stopped: the newest staged version, whose file nothing deletes any more.
        if (_stagedUpdate is not { } staged || !UpdateService.ApplyStaged(staged, relaunch: true))
        {
            return;
        }

        _stagedUpdate = null;
        Quit();
    }
}

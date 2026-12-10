using Avalonia.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Desktop.Platform;

namespace Hearthpulse.Desktop;

/// <summary>Notices to the player: in the dashboard when it is on screen, else kept for it and sent to the desktop.</summary>
internal sealed partial class DesktopApp
{
    /// <summary>
    /// Shown in the dashboard when it is on screen; otherwise kept for it (the newest few) and, where the system can,
    /// shown as a desktop notification: nothing is lost while the dashboard is hidden.
    /// </summary>
    private void Deliver(string title, string text)
    {
        if (DashboardOnScreen() is { } main)
        {
            main.Notify(title, text);
            return;
        }

        _missed.Add(title, text);
        if (!OsNotifier.Show(title, text))
        {
            Diag.Info($"Notification while the dashboard is away: {title}. {text}");
        }
    }

    /// <summary>The dashboard is on screen now: what waited for it is shown.</summary>
    private void ShowWaitingNotices()
    {
        if (DashboardOnScreen() is not { } main)
        {
            return;
        }

        if (_overlayNoticeDue)
        {
            _overlayNoticeDue = false;
            main.NotifyUntilClosed(Loc.T("Host.Overlay.UnavailableTitle"), Loc.T("Host.Overlay.Unavailable"));
        }

        if (_memoryNoticeDue)
        {
            _memoryNoticeDue = false;
            main.NotifyUntilClosed(Loc.T("Host.Memory.DeniedTitle"), Loc.T(_memoryLocked ? "Host.Memory.DeniedLocked" : "Host.Memory.Denied"));
        }

        foreach (var notice in _missed.TakeAll())
        {
            main.Notify(notice.Title, notice.Text);
        }
    }

    private MainWindow? DashboardOnScreen() => _main is { IsVisible: true, WindowState: not WindowState.Minimized } main ? main : null;

    /// <summary>
    /// Linux refused to let the app read the game (ptrace rules): the way to allow it is a command, so the notice stays in
    /// the dashboard until closed; with the dashboard away a desktop notification says the rest waits there. Locked
    /// (ptrace_scope 3) there is no command to give, only the reason.
    /// </summary>
    private void OnMemoryDenied(bool locked)
    {
        _memoryNoticeDue = true;
        _memoryLocked = locked;
        if (DashboardOnScreen() is null && !OsNotifier.Show(Loc.T("Host.Memory.DeniedTitle"), Loc.T("Host.Memory.DeniedShort")))
        {
            Diag.Info("Notification while the dashboard is away: reading the game is not allowed by the system");
        }

        ShowWaitingNotices();
    }
}

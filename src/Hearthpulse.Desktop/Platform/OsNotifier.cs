using System.ComponentModel;
using System.Diagnostics;
using Hearthpulse.Core;
using Hearthpulse.Core.Hosting;

namespace Hearthpulse.Desktop.Platform;

/// <summary>
/// Shows a desktop notification while the dashboard is hidden (<see cref="OsNotification"/>: notify-send on Linux,
/// osascript on macOS). Where that is not possible the first failure is logged once and the caller keeps the notification
/// for the dashboard; nothing is thrown. UI thread only.
/// </summary>
internal static class OsNotifier
{
    private static bool _looked;
    private static string? _notifySend;
    private static bool _failureLogged;

    /// <summary>True when the system was asked to show it.</summary>
    public static bool Show(string title, string text)
    {
        var os = OsNotification.Current;
        if (os == DesktopOs.Linux && !_looked)
        {
            _looked = true;
            _notifySend = OsNotification.FindOnPath("notify-send", Environment.GetEnvironmentVariable("PATH"));
        }

        if (OsNotification.For(os, title, text, _notifySend) is not { } command)
        {
            LogOnce(os == DesktopOs.Linux
                ? "notify-send not found; notifications wait for the dashboard."
                : "No desktop notifications here; notifications wait for the dashboard.");
            return false;
        }

        try
        {
            var start = new ProcessStartInfo(command.FileName) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in command.Arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            return process is not null;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or PlatformNotSupportedException)
        {
            LogOnce($"Desktop notification failed ({command.FileName}): {ex.Message}; notifications wait for the dashboard.");
            return false;
        }
    }

    private static void LogOnce(string message)
    {
        if (!_failureLogged)
        {
            _failureLogged = true;
            Diag.Info(message);
        }
    }
}

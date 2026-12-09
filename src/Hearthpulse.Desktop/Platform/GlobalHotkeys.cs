using Avalonia.Controls;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Desktop.Platform;

/// <summary>The overlay's global shortcuts as one OS registered them; disposing gives the keys back.</summary>
internal interface IGlobalHotkeys : IDisposable
{
    /// <summary>Ids of the shortcuts another app held first: they do nothing here.</summary>
    IReadOnlyCollection<string> Taken { get; }
}

internal static class GlobalHotkeys
{
    /// <summary>
    /// Registers <paramref name="shortcuts"/> with the OS (Windows on <paramref name="window"/>'s handle, X11 on the root
    /// window, macOS through Carbon) and tells Settings which work (<see cref="GlobalShortcuts.Report"/>). Null where the
    /// desktop has none: a Wayland session without X, or a system library missing; the app runs on without them.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The registration is returned to the caller, which disposes it on exit.")]
    public static IGlobalHotkeys? Register(Window window, IReadOnlyList<GlobalShortcut> shortcuts)
    {
        IGlobalHotkeys? hotkeys = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                hotkeys = new WindowsHotkeys(window, shortcuts);
            }
            else if (OperatingSystem.IsMacOS())
            {
                hotkeys = new MacHotkeys(shortcuts);
            }
            else if (OperatingSystem.IsLinux())
            {
                hotkeys = X11Hotkeys.TryCreate(shortcuts);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            Diag.Error("Global overlay shortcuts unavailable", ex);
            hotkeys?.Dispose();
            hotkeys = null;
        }

        if (hotkeys is null)
        {
            Diag.Info("No global overlay shortcuts on this desktop session.");
            GlobalShortcuts.Report([]);
            return null;
        }

        foreach (var shortcut in shortcuts.Where(s => hotkeys.Taken.Contains(s.Id)))
        {
            Diag.Info($"{shortcut.Keys} is taken by another app; the {shortcut.Id} shortcut is off.");
        }

        GlobalShortcuts.Report(shortcuts.Select(s => (s.Id, hotkeys.Taken.Contains(s.Id))));
        return hotkeys;
    }
}

using Avalonia;
using Avalonia.Input;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// The app's own Ctrl shortcuts also answer to the platform's command modifier: Cmd on macOS, where the system keeps
/// Ctrl+arrows for Spaces. Ctrl still works there too, so the tips that name Ctrl stay true on every desktop.
/// </summary>
internal static class CommandKey
{
    public static bool Matches(KeyModifiers pressed) =>
        pressed == KeyModifiers.Control
        || pressed == (Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control);
}

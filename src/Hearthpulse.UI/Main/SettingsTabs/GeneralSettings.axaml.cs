using Avalonia.Controls;

namespace Hearthpulse.UI.Main.SettingsTabs;

/// <summary>Settings, General: language, theme, app (its data: <see cref="MainViewModel"/>).</summary>
public partial class GeneralSettings : UserControl
{
    public GeneralSettings()
    {
        InitializeComponent();
        // Ctrl+Shift+R (hard refresh, AppHost.HardRefresh) is one of the overlay's global shortcuts.
        ShortcutRefreshRow.IsVisible = Overlay.OverlayView.GlobalShortcuts;
    }
}

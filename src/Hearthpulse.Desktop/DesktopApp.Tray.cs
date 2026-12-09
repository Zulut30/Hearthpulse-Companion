using Avalonia.Controls;
using Avalonia.Platform;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Desktop;

/// <summary>The tray icon: its menu, check marks and texts.</summary>
internal sealed partial class DesktopApp
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The tray icon is registered with the application (TrayIcon.SetIcons) and lives until the process ends.")]
    private void SetupTray()
    {
        _overlayItem = new NativeMenuItem(Loc.T("Host.Tray.Overlay"))
        {
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = _host!.Settings.OverlayEnabled,
        };
        // Its check mark follows every settings change (SyncOverlayTray), from the dashboard's switches too.
        _overlayItem.Click += (_, _) =>
        {
            _host.Settings.OverlayEnabled = !_host.Settings.OverlayEnabled;
            _main?.View.SyncOverlaySwitch();
            _host.OnSettingsChanged();
        };

        _streamerItem = new NativeMenuItem(Loc.T("Stream.Tray.Mode"))
        {
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = _host.Settings.StreamerMode,
        };
        _streamerItem.Click += (_, _) => _host.Main.StreamerMode = !_host.Main.StreamerMode;

        var open = new NativeMenuItem(Loc.T("Host.Tray.Open"));
        open.Click += (_, _) => ShowMain();
        var arrange = new NativeMenuItem(Loc.T("Host.Tray.Arrange"));
        arrange.Click += (_, _) => ToggleLayout();
        _refreshItem = new NativeMenuItem(Loc.T(RefreshTrayKey()));
        var refresh = _refreshItem;
        refresh.Click += (_, _) => _host.HardRefresh("tray menu");
        var quit = new NativeMenuItem(Loc.T("Host.Tray.Quit"));
        quit.Click += (_, _) => Quit();

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Hearthpulse.UI/Assets/hearthpulse.ico"))),
            ToolTipText = StreamerTrayTip(),
            Menu = new NativeMenu { open, _overlayItem, _streamerItem, arrange, refresh, new NativeMenuItemSeparator(), quit },
        };
        _tray = tray;
        tray.Clicked += (_, _) => ShowMain();
        TrayIcon.SetIcons(this, [tray]);

        // A language switch retitles the menu (the event fires on the UI thread).
        _trayTexts.AddRange([(open, "Host.Tray.Open"), (_overlayItem, "Host.Tray.Overlay"), (_streamerItem, "Stream.Tray.Mode"), (arrange, "Host.Tray.Arrange"), (quit, "Host.Tray.Quit")]);
        Loc.Instance.LanguageChanged += SetTrayTexts;
        GlobalShortcuts.Changed += SetTrayTexts;
    }

    private void SyncOverlayTray()
    {
        if (_overlayItem is not null && _host is not null)
        {
            _overlayItem.IsChecked = _host.Settings.OverlayEnabled;
        }
    }

    /// <summary>The tray's hard refresh names Ctrl+Shift+R only once the desktop registered it (GlobalShortcuts).</summary>
    private static string RefreshTrayKey() => GlobalShortcuts.Works("refresh") ? "Host.Tray.HardRefresh" : "Host.Tray.HardRefreshNoKey";

    private void SetTrayTexts()
    {
        foreach (var (item, key) in _trayTexts)
        {
            item.Header = Loc.T(key);
        }

        _refreshItem?.Header = Loc.T(RefreshTrayKey());
        SyncStreamerTray();
    }

    /// <summary>The tray icon's tooltip says when streamer mode is on (the indicator for the streamer, never on stream).</summary>
    private string StreamerTrayTip() => _host?.Settings.StreamerMode == true ? Loc.T("Stream.Tray.Tip") : "Hearthpulse";

    private void SyncStreamerTray()
    {
        if (_streamerItem is not null && _host is not null)
        {
            _streamerItem.IsChecked = _host.Settings.StreamerMode;
        }

        if (_tray is not null)
        {
            _tray.ToolTipText = StreamerTrayTip();
        }
    }
}

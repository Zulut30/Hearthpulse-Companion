using System.IO.Pipes;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Localization;
using Hearthpulse.Desktop.Platform;
using Hearthpulse.UI;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Desktop;

/// <summary>Desktop shell: dashboard window, overlay window, tray icon, hotkeys and autostart.</summary>
internal sealed class DesktopApp : HearthpulseApp
{
    private const string ActivatePipe = "Hearthpulse.Activate";

    /// <summary>
    /// <c>--smoke-test</c> (CI on Linux and macOS): starts as usual, with the windows, tray and overlay, and quits once
    /// start-up is done. The exit code is 0 only when the card data loaded.
    /// </summary>
    private static readonly bool SmokeTest = Environment.GetCommandLineArgs().Contains("--smoke-test");

    private SingleInstance? _instance;
    private AppHost? _host;
    private Core.Diagnostics.CrashReporter? _crashReporter;

    /// <summary>
    /// The dashboard: built when first shown (start minimized: from the tray), let go after a minute hidden in the tray
    /// (<see cref="ReleaseMain"/>), forgotten once closed for good; <see cref="ShowMain"/> builds it again where it was.
    /// </summary>
    private readonly MainWindowLife<MainWindow, MainPlace> _mainLife = new(PlaceOf);

    /// <summary>Null while there is no dashboard to show (see <see cref="_mainLife"/>).</summary>
    private MainWindow? _main => _mainLife.Window;

    /// <summary>While the dashboard waits in the tray: is it time to let it go? (A game in progress puts it off.)</summary>
    private DispatcherTimer? _releaseMain;
    private OverlayWindow? _overlay;
    private IOverlayPlatform? _platform;
    private NativeMenuItem? _overlayItem;
    private readonly MissedNotifications _missed = new();

    /// <summary>Linux without an X11 display: the overlay cannot run, and Settings and the dashboard say so.</summary>
    private bool _overlayUnavailable;

    /// <summary>The dashboard has not yet shown the "overlay unavailable" notice this run.</summary>
    private bool _overlayNoticeDue;
    private NativeMenuItem? _streamerItem;
    private TrayIcon? _tray;
    private StreamWindows? _stream;
    private readonly List<(NativeMenuItem Item, string Key)> _trayTexts = [];
    private NativeMenuItem? _refreshItem;
    private IDisposable? _hotkeys;
    private CancellationTokenSource? _pipeCts;

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Start(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "A dying background thread (never the UI thread: CheckAccess) waits up to 30 s for the error window before the process ends.")]
    private void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _instance = SingleInstance.Acquire();
        if (!_instance.IsFirst)
        {
            // Bring the running copy to the front instead of starting a second one.
            AskRunningInstanceToShow();
            Dispatcher.UIThread.Post(() => desktop.Shutdown());
            return;
        }

        // Every unexpected error is logged; the player sees a window (Open log / Continue) the first time a kind of error
        // happens, instead of a silent stop or nothing at all.
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            if (CrashLog.Record("UI error", e.Exception))
            {
                var reporter = _crashReporter;
                var autoSent = reporter?.OnError("UI error", e.Exception, fatal: false) ?? false;
                CrashWindow.ShowAsync(e.Exception, fatal: false, reporter, "UI error", autoSent).Forget("Error window");
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var ex = e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString());
            var where = e.IsTerminating ? "Fatal error" : "Unhandled error";
            var first = CrashLog.Record(where, ex);
            var reporter = _crashReporter;
            // A crash that ends the process is only queued: it goes at the next start.
            var autoSent = (first || e.IsTerminating) && (reporter?.OnError(where, ex, fatal: e.IsTerminating) ?? false);
            if (e.IsTerminating && !Dispatcher.UIThread.CheckAccess())
            {
                try
                {
                    // A background thread is dying and takes the process with it: say so before it goes.
                    Dispatcher.UIThread.InvokeAsync(() => CrashWindow.ShowAsync(ex, fatal: true, reporter, where, autoSent)).Wait(TimeSpan.FromSeconds(30));
                }
                catch (Exception dialogError)
                {
                    Diag.Error("Error window could not be shown", dialogError);
                }
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            if (CrashLog.Record("Background error", e.Exception))
            {
                _crashReporter?.OnError("Background error", e.Exception, fatal: false);
            }

            e.SetObserved();
        };

        var settings = AppSettings.Load();
        // Crash reports (plan 0.5) from here on: a crash in the host's constructor is reported too.
        _crashReporter = Core.Diagnostics.CrashReporter.ForApp(settings, "avalonia", AppHost.Version);
        _crashReporter.SendPendingAsync().Forget("Crash reports");
        _host = new AppHost(settings) { ApplyAutostart = Autostart.Apply, CrashReporter = _crashReporter };
        _crashReporter.Activity = _host.Account.Activity; // the account center's journal of report sends
        // Before any window: started minimized there is no dashboard to apply it, and the overlay comes first.
        ThemeEngine.ApplySaved(this, settings);
        Motion.Apply(settings.ReduceMotion);
        _releaseMain = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _releaseMain.Tick += (_, _) => ReleaseMain();
        // Before the dashboard: its Settings show whether the overlay can run here at all.
        _platform = OverlayPlatform.Create();
        _overlayUnavailable = !_platform.Supported && OperatingSystem.IsLinux();
        _overlayNoticeDue = _overlayUnavailable;
        // Started minimized, the dashboard is built the first time it is opened from the tray.
        if (!settings.StartMinimized)
        {
            _mainLife.Open(CreateMain);
        }

        // The update check raises it on a pool thread, where showing a notification threw (and the update loop took it
        // for a failed check, so a portable copy never told about a new version): it is shown on the UI thread.
        _host.Notification += (title, text) => Dispatcher.UIThread.Post(() => Deliver(title, text));
        _host.ExitRequested += Quit;
        _host.HardRefreshed += OnHardRefreshed;
        _host.SettingsApplied += SyncOverlayTray;

        if (_platform.Supported)
        {
            _overlay = new OverlayWindow(_host, _platform);
            _overlay.PanelLockChanged += () => _main?.View.SyncOverlaySwitch();
            // The overlay reads Ctrl on its tick: the card pool's hover reads follow it (GameSession.SetCardPoolControl).
            _host.Overlay.CardPoolControlChanged += _host.Session.SetCardPoolControl;
            _host.Overlay.StrategyPinChanged += _host.OnSettingsChanged;
            _host.FollowBgHub();
            _overlay.Show();
            // Ctrl+Shift+H, L and R on every desktop that has them (GlobalHotkeys); Settings lists what registered.
            _overlay.Opened += (_, _) => _hotkeys ??= GlobalHotkeys.Register(_overlay,
            [
                new GlobalShortcut("hide", 'H', () =>
                {
                    ToggleSuppressed();
                    // As in the WPF app: a notification says the overlay was hidden on purpose.
                    var hidden = _overlay.Suppressed;
                    Deliver(Loc.T(hidden ? "Host.Notify.OverlayHiddenTitle" : "Host.Notify.OverlayShownTitle"),
                        Loc.T(hidden ? "Host.Notify.OverlayHidden" : "Host.Notify.OverlayShown"));
                }),
                new GlobalShortcut("layout", 'L', ToggleLayout),
                new GlobalShortcut("refresh", 'R', () => _host?.HardRefresh("Ctrl+Shift+R")),
            ]);
        }
        else
        {
            Diag.Info("No overlay on this desktop session; the dashboard still works.");
        }

        _main?.Show();
        SyncWindowInUse();
        ShowWaitingNotices();

        // The OBS capture windows left on open again where they were (docs/streaming.md).
        _stream = new StreamWindows(_host);
        _host.Main.StreamSettingsChanged += OnStreamSettingsChanged;
        _stream.Sync();

        SetupTray();
        ListenForActivation();
        // macOS: a click on the Dock icon while the dashboard is hidden in the tray (or closed) opens it again.
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
        {
            activatable.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen)
                {
                    ShowMain();
                }
            };
        }

        desktop.Exit += (_, _) => Shutdown();
        var startup = _host.InitializeAsync();
        if (SmokeTest)
        {
            ReportSmokeTestAsync(desktop, startup).Forget("Smoke test");
        }
        else
        {
            startup.Forget("Start-up");
        }
    }

    private async Task ReportSmokeTestAsync(IClassicDesktopStyleApplicationLifetime desktop, Task startup)
    {
        var finished = await Task.WhenAny(startup, Task.Delay(TimeSpan.FromMinutes(2))) == startup;
        var cards = _host!.Cards.Count;
        Console.WriteLine($"Smoke test: start-up {(finished ? "done" : "timed out")}, {cards} cards, "
                          + $"overlay {(_platform!.Supported ? _platform.GetType().Name : "unsupported")}, data {AppPaths.Root}");
        if (_main is not null)
        {
            _main.AllowClose = true;
        }

        desktop.Shutdown(finished && cards > 0 ? 0 : 1);
    }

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

        foreach (var notice in _missed.TakeAll())
        {
            main.Notify(notice.Title, notice.Text);
        }
    }

    private MainWindow? DashboardOnScreen() => _main is { IsVisible: true, WindowState: not WindowState.Minimized } main ? main : null;

    /// <summary>A hard refresh also brings a vanished overlay back: un-hidden, and on top again.</summary>
    private void OnHardRefreshed()
    {
        if (_overlay is null)
        {
            return;
        }

        _overlay.Suppressed = false;
        // macOS keeps the overlay on a window level of its own (MacOverlayPlatform.Attach); Topmost would reset it.
        if (!OperatingSystem.IsMacOS())
        {
            _overlay.Topmost = false;
            _overlay.Topmost = true;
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

    /// <summary>A stream setting changed (Settings → Stream, the live bar, the tray, a window's menu): windows and tray follow.</summary>
    private void OnStreamSettingsChanged()
    {
        _stream?.Sync();
        SyncStreamerTray();
        _host?.OnSettingsChanged();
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

    private void ShowMain()
    {
        if (_host is null)
        {
            return;
        }

        _releaseMain?.Stop();
        var built = _main is null;
        var main = _mainLife.Open(CreateMain);
        _mainLife.Shown(main);
        main.Show();
        if (built && _mainLife.Place is { Maximized: true })
        {
            main.WindowState = WindowState.Maximized;
        }
        else if (!built && main.WindowState == WindowState.Minimized)
        {
            main.WindowState = WindowState.Normal;
        }

        main.Activate();
        SyncWindowInUse();
        ShowWaitingNotices();
    }

    /// <summary>A collection asked for by a meta load waits while the dashboard is on screen or waiting in the tray.</summary>
    private void SyncWindowInUse()
    {
        if (_host is not null)
        {
            _host.Session.MainWindowInUse = _main is { WindowState: not WindowState.Minimized };
        }
    }

    /// <summary>A new dashboard, on the page, tabs and bounds of <paramref name="place"/> when given.</summary>
    private MainWindow CreateMain(MainPlace? place)
    {
        var main = new MainWindow(_host!);
        ThemeEngine.Dress(main);
        main.View.SettingsOverlay.OverlayUnavailable = _overlayUnavailable;
        main.HiddenToTray += () =>
        {
            // No collection of its own: the one after the release takes the pages and the rest.
            if (ReferenceEquals(main, _main))
            {
                _mainLife.Hidden(main, DateTime.UtcNow);
                _releaseMain?.Start();
            }
        };
        main.Closing += (_, e) =>
        {
            if (!e.Cancel)
            {
                _mainLife.Closing(main);
            }
        };
        main.Closed += (_, _) => OnMainClosed(main);
        main.PropertyChanged += (_, e) =>
        {
            if (e.Property != Window.WindowStateProperty || !ReferenceEquals(main, _main))
            {
                return;
            }

            SyncWindowInUse();
            // Building and leaving pages leaves garbage an idle app would never collect.
            if (main.WindowState == WindowState.Minimized)
            {
                _host!.Session.RequestMemoryTrimWhenWindowAway();
            }
            else
            {
                ShowWaitingNotices();
            }
        };
        if (place is not null)
        {
            main.WindowStartupLocation = WindowStartupLocation.Manual;
            main.Position = place.Position;
            main.Width = place.Width;
            main.Height = place.Height;
            main.View.ShowPage(place.Page);
        }

        return main;
    }

    /// <summary>
    /// Closed for good (no tray to hide it in): forgotten, so the tray's Open builds a new one instead of showing a closed
    /// window (which threw), and its view lets go of the view model, so the window and its pages are garbage now.
    /// </summary>
    private void OnMainClosed(MainWindow main)
    {
        if (!ReferenceEquals(main, _main))
        {
            return;
        }

        _releaseMain?.Stop();
        _mainLife.Closed(main);
        main.View.DataContext = null;
        SyncWindowInUse();
        _host?.Session.RequestMemoryTrimWhenWindowAway(windowLetGo: true);
    }

    /// <summary>
    /// The dashboard stayed hidden in the tray for a minute, and no game is being played: it is let go with every page it
    /// built, and built again on the same page when opened.
    /// </summary>
    private void ReleaseMain()
    {
        if (!_mainLife.Waiting)
        {
            _releaseMain?.Stop();
            return;
        }

        if (!_mainLife.ReleaseDue(DateTime.UtcNow, _host?.Main.InGame == true) || _main is not { IsVisible: false })
        {
            return;
        }

        _releaseMain?.Stop();
        var main = _mainLife.Release()!;
        main.CloseForReal();
        Diag.Info("Main window let go while hidden in the tray");
        SyncWindowInUse();
        _host?.Session.RequestMemoryTrimWhenWindowAway(windowLetGo: true);
    }

    // The normal bounds, not those of a maximized window or the parking spot of a minimized one.
    private static MainPlace PlaceOf(MainWindow main)
    {
        var (position, size, maximized) = main.RestoreBounds.Current;
        return new(main.View.CurrentPage, position, size.Width, size.Height, maximized);
    }

    /// <summary>Where a dashboard is: rebuilt (back from the tray) on the same page and normal bounds.</summary>
    private sealed record MainPlace(string Page, Avalonia.PixelPoint Position, double Width, double Height, bool Maximized);

    private void ToggleSuppressed()
    {
        if (_overlay is not null)
        {
            _overlay.Suppressed = !_overlay.Suppressed;
        }
    }

    private void ToggleLayout()
    {
        if (_host is not null)
        {
            _host.Overlay.LayoutEditing = !_host.Overlay.LayoutEditing;
        }
    }

    private void Quit()
    {
        _releaseMain?.Stop();
        if (_mainLife.Release() is { } main)
        {
            main.AllowClose = true;
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    private void Shutdown()
    {
        Loc.Instance.LanguageChanged -= SetTrayTexts;
        GlobalShortcuts.Changed -= SetTrayTexts;
        if (_host is not null)
        {
            _host.Main.StreamSettingsChanged -= OnStreamSettingsChanged;
            _host.HardRefreshed -= OnHardRefreshed;
            _host.SettingsApplied -= SyncOverlayTray;
        }

        _stream?.CloseAll();
        _pipeCts?.Cancel();
        _hotkeys?.Dispose();
        _platform?.Dispose();
        _host?.Dispose();
        _instance?.Dispose();
    }

    /// <summary>A second launch connects here so the running copy shows its window.</summary>
    private void ListenForActivation()
    {
        _pipeCts = new CancellationTokenSource();
        var token = _pipeCts.Token;
        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(ActivatePipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token);
                    Dispatcher.UIThread.Post(ShowMain);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (IOException ex)
                {
                    Diag.Error("Activation pipe failed", ex);
                    await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
                }
            }
        }, token).Forget("Activation pipe");
    }

    private static void AskRunningInstanceToShow()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", ActivatePipe, PipeDirection.Out);
            client.Connect(1500);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Diag.Info("Hearthpulse is already running.");
        }
    }
}

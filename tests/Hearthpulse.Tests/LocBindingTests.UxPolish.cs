using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The usability pass (TASK-2026-10-29-ux-polish) in the Avalonia views: what was hidden in tips or easy to hit by
/// mistake. Styles, templates and bindings only: the window is not shown, so nothing measures text (no fonts here).
/// </summary>
public sealed partial class LocBindingTests
{
    [Fact]
    public void Busy_line_tip_carries_the_whole_message() => Headless.Run(() => WithMainView((view, model) =>
    {
        model.Busy = Loc.T("Host.Busy.GameNotFound");
        Dispatcher.UIThread.RunJobs();

        var line = view.FindControl<DockPanel>("BusyLine")!;
        Assert.True(line.IsVisible);
        var shown = line.Children.OfType<TextBlock>().Last();
        Assert.Equal(model.Busy, shown.Text);
        Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, shown.TextTrimming);

        var tip = Assert.IsType<StackPanel>(ToolTip.GetTip(line));
        // A tooltip takes its owner's data context when it opens; unopened it is handed over here.
        tip.DataContext ??= model;
        Dispatcher.UIThread.RunJobs();
        var texts = tip.Children.OfType<TextBlock>().ToList();
        Assert.Equal(model.Busy, texts[0].Text);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, texts[0].TextWrapping);
        Assert.Equal(Loc.T("Main.Busy.Tip"), texts[1].Text);
    }));

    [Fact]
    public void Settings_cards_say_what_they_are_for_and_the_replay_rule_is_a_visible_line() => Headless.Run(() => WithMainView((view, _) =>
    {
        // The same notes, in the same order, as the WPF settings page (UxPolishContractTests); the leaderboard
        // calibration has its cross-platform wording here.
        string[] cards =
        [
            "Settings.Gallery.Hint", "Overlay.Move.SettingsWindows", "Settings.Leaderboard.CaptionCrossPlatform",
            "Twitch.Note", "Stream.Windows.Note", "Source.Health.Caption", "Settings.File.Caption", "Migration.Settings.Note",
        ];
        var notes = view.FindControl<ScrollViewer>("PageSettings")!.GetLogicalDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("cardNote")).ToList();
        Assert.Equal(cards.Select(Loc.T), notes.Select(t => t.Text));

        var rule = Named<TextBlock>(view, "ReplayLimitNote")!;
        Assert.True(rule.IsVisible);
        Assert.Equal(Loc.T("Match.Settings.ReplayLimit"), rule.Text);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, rule.TextWrapping);
        // The data folder path above it no longer hides the rule in its tip.
        var folder = Assert.IsType<TextBlock>(((Panel)rule.Parent!).Children[((Panel)rule.Parent!).Children.IndexOf(rule) - 1]);
        Assert.Null(ToolTip.GetTip(folder));
    }));

    [Fact]
    public void Counter_cross_has_its_own_column_and_leaves_the_art_to_open_the_cards() => Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        try
        {
            var view = new Hearthpulse.UI.Overlay.OverlayView { DataContext = new Hearthpulse.UI.Overlay.OverlayViewModel() };
            var template = Assert.IsAssignableFrom<IDataTemplate>(view.FindResource("CounterTemplate"));
            var row = template.Build(null)!;
            var hide = Assert.Single(row.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("hideCounter"));
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Right, hide.HorizontalAlignment);
            // The row's own button (art, title, value) keeps an empty last column the cross sits over.
            var grid = row.GetLogicalDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count > 0);
            Assert.Equal(4, grid.ColumnDefinitions.Count);
            Assert.True(grid.ColumnDefinitions[3].Width.Value >= hide.Width);
            Assert.DoesNotContain(grid.Children, c => Grid.GetColumn(c) == 3);
        }
        finally
        {
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>Both counter crosses name the real place the counter comes back from, the Counters tab, in each language.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void Counter_hide_tips_name_the_counters_tab(string language)
    {
        var table = Loc.Table(language);
        foreach (var key in new[] { "Overlay.Counter.HideTip", "Overlay.BgCounter.HideTip" })
        {
            Assert.EndsWith(" → " + table["Settings.Tab.Tracker"] + ")", table[key], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Leaderboard_calibration_shows_each_sliders_value() => Headless.Run(() => WithMainView((view, _) =>
    {
        foreach (var name in new[] { "LeaderboardTopSlider", "LeaderboardSlotSlider", "LeaderboardWidthSlider" })
        {
            var slider = Named<Slider>(view, name);
            slider.Value = 0.08;
            Dispatcher.UIThread.RunJobs();
            var value = ((Grid)slider.Parent!).Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 2);
            Assert.Equal(0.08.ToString("P0", System.Globalization.CultureInfo.CurrentCulture), value.Text);
        }
    }));

    /// <summary>
    /// G-1: the deck tracker's switches are the first group of the Overlay card and no tab points to the other one; the
    /// search finds each of them on the Overlay tab. An off overlay says so on the Overlay and Counters tabs at full
    /// contrast.
    /// </summary>
    [Fact]
    public void Deck_tracker_switches_lead_the_overlay_card_and_an_off_overlay_says_so_at_full_contrast() => Headless.Run(() => WithMainView((view, model) =>
    {
        view.ShowSettingsTab("Overlay");
        Dispatcher.UIThread.RunJobs();
        var tracker = Named<StackPanel>(view, "TrackerPanelSwitches")!;
        var groups = new[] { Named<StackPanel>(view, "OverlayPanelSwitches")! };
        Assert.Same(groups[0], tracker.Parent);
        Assert.Same(tracker, groups[0].Children[0]);
        Assert.Contains(view.SettingsOverlay, tracker.GetLogicalAncestors());
        Assert.DoesNotContain(view.GetLogicalDescendants().OfType<Control>(), c => c.Name is "OpenTrackerTab" or "OpenOverlayTab");
        Assert.Equal(Loc.T("Settings.Tab.Tracker"), view.SettingsTabTracker.Content);
        string[] moved = ["Settings.Tracker.Title", "Settings.Tracker.Deck", "Settings.Tracker.DrawChance", "Settings.Tracker.Opponent", "Settings.Tracker.CardPool",
            "Settings.Tracker.CardPoolDiscover", "Arena.Settings.Show", "Settings.Tracker.Summary"];
        foreach (var label in moved.Select(Loc.T))
        {
            model.SettingsQuery = label;
            Assert.Equal("Overlay", Assert.Single(model.SettingsHits, h => h.Label == label).Tab);
        }

        // The hover row is there only where game memory is read (Windows).
        model.SettingsQuery = Loc.T("Settings.Tracker.CardPoolHover");
        Assert.Equal(Core.Memory.HearthstoneMemory.IsSupported ? new[] { "Overlay" } : [],
            model.SettingsHits.Where(h => h.Label == Loc.T("Settings.Tracker.CardPoolHover")).Select(h => h.Tab));
        model.SettingsQuery = Loc.T("Settings.Counters.Show");
        var counters = Assert.Single(model.SettingsHits, h => h.Label == Loc.T("Settings.Counters.Show"));
        Assert.Equal(("Tracker", Loc.T("Settings.Tab.Tracker")), (counters.Tab, counters.TabTitle));
        model.SettingsQuery = string.Empty;
        Dispatcher.UIThread.RunJobs();

        var master = Named<CheckBox>(view, "OverlaySetting")!;
        var banners = new[] { Named<Border>(view, "OverlayOffBanner")!, Named<Border>(view, "TrackerOverlayOffBanner")! };
        Assert.Contains(view.SettingsTracker, banners[1].GetLogicalAncestors());
        var note = Named<TextBlock>(view, "OverlayOffNote")!;
        var switches = groups.SelectMany(g => g.GetLogicalDescendants().OfType<CheckBox>()).ToList();
        var headings = groups[0].GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("settingGroup")).ToList();
        string[] sections = ["Settings.Tracker.Title", "Settings.Overlay.Battlegrounds", "Widgets.Settings.Section", "Settings.Overlay.Constructed", "Settings.Overlay.BgPanels"];
        Assert.Equal(sections.Select(Loc.T), headings.Select(h => h.Text));
        Assert.All(banners, b => Assert.False(b.IsVisible));
        Assert.All(headings, h => Assert.Equal(1, Opacity(h, groups[0].Parent!)));

        master.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        // "Off" is said by a banner in the accent container colours on both tabs, as the setup warning on Home.
        Assert.All(banners, b => Assert.True(b.IsVisible));
        Assert.True(view.TryFindResource("AccentContainer", out var container));
        Assert.True(view.TryFindResource("OnAccentContainer", out var onContainer));
        Assert.All(banners, b => Assert.Same(container, b.Background));
        Assert.Same(banners[0], note.GetLogicalAncestors().OfType<Border>().First());
        Assert.Equal(Loc.T("Settings.Overlay.OffNote"), note.Text);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, note.TextWrapping);
        Assert.Same(onContainer, note.Foreground);
        Assert.Equal(Loc.T("Settings.Overlay.OffNote"), banners[1].GetLogicalDescendants().OfType<TextBlock>().Last().Text);
        // Nothing dims: the headings and the switches keep their theme contrast, and the switches still work.
        Assert.All(headings, h => Assert.Equal(1, Opacity(h, groups[0].Parent!)));
        Assert.All(groups, g => Assert.All(g.GetLogicalDescendants().OfType<CheckBox>(), c => Assert.Equal(1, Opacity(c, g.Parent!))));
        Assert.All(switches, c => Assert.True(c.IsEnabled));

        master.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.All(banners, b => Assert.False(b.IsVisible));
        Assert.All(headings, h => Assert.Equal(1, Opacity(h, groups[0].Parent!)));

        // The live bar's panel buttons stay at full contrast whatever the overlay switch says.
        var quick = view.FindControl<ItemsControl>("QuickPanels")!;
        view.FindControl<CheckBox>("OverlaySwitch")!.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, quick.Opacity);
        Assert.True(quick.IsEnabled);

        // The opacity a control is drawn with, up to its card.
        static double Opacity(Control control, Avalonia.LogicalTree.ILogical card)
        {
            var opacity = 1.0;
            for (Avalonia.LogicalTree.ILogical? e = control; e is not null && !ReferenceEquals(e, card); e = e.LogicalParent)
            {
                opacity *= (e as Visual)?.Opacity ?? 1;
            }

            return opacity;
        }
    }));

    [Fact]
    public void Settings_list_the_global_shortcuts_the_host_registered_and_the_live_bar_names_the_working_ones() => Headless.Run(() =>
    {
        try
        {
            // No desktop registration (a Wayland session, a missing library): only the app's own shortcuts are listed.
            GlobalShortcuts.Report([]);
            WithMainView((view, _) =>
            {
                var card = Named<Border>(view, "ShortcutsCard")!;
                Assert.Same(view.FindControl<UserControl>("SettingsGeneral")!.Content, card.Parent);
                var rows = card.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("settingLabel")).ToList();
                Assert.Equal(new[] { "Pages", "Back", "Hide", "Layout", "Refresh" }.Select(r => Loc.T("Settings.Shortcuts." + r)), rows.Select(r => r.Text));
                Assert.All(new[] { "ShortcutHideRow", "ShortcutLayoutRow", "ShortcutRefreshRow" }, n => Assert.False(Named<Grid>(view, n)!.IsVisible));
                Assert.Equal(Loc.T("Main.Live.ArrangeTipShort"), ToolTip.GetTip(view.FindControl<Button>("ArrangeButton")!));
                Assert.Equal(Loc.T("Main.Live.OverlayTipShort"), ToolTip.GetTip(view.FindControl<CheckBox>("OverlaySwitch")!));
            });

            // Ctrl+Shift+H registered, Ctrl+Shift+L held by another app; Ctrl+Shift+R not wired.
            GlobalShortcuts.Report([("hide", false), ("layout", true)]);
            WithMainView((view, _) =>
            {
                Assert.True(Named<Grid>(view, "ShortcutHideRow")!.IsVisible);
                Assert.False(Named<TextBlock>(view, "ShortcutHideTaken")!.IsVisible);
                Assert.True(Named<Grid>(view, "ShortcutLayoutRow")!.IsVisible);
                var taken = Named<TextBlock>(view, "ShortcutLayoutTaken")!;
                Assert.True(taken.IsVisible);
                Assert.Equal(Loc.T("Settings.Shortcuts.Taken"), taken.Text);
                Assert.False(Named<Grid>(view, "ShortcutRefreshRow")!.IsVisible);
                Assert.Equal(Loc.T("Main.Live.ArrangeTipShort"), ToolTip.GetTip(view.FindControl<Button>("ArrangeButton")!));
                Assert.Equal(Loc.T("Main.Live.OverlayTip"), ToolTip.GetTip(view.FindControl<CheckBox>("OverlaySwitch")!));
            });
        }
        finally
        {
            GlobalShortcuts.Report([]);
        }
    });

    /// <summary>The overlay switch's tips no longer present Ctrl+Shift+H as its own shortcut; the tray names Ctrl+Shift+R.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void Shortcut_texts_say_what_each_combination_does(string language)
    {
        var table = Loc.Table(language);
        Assert.Contains("Ctrl+Shift+R", table["Host.Tray.HardRefresh"], StringComparison.Ordinal);
        // The old wording made Ctrl+Shift+H the switch's own shortcut; now it says the key only hides the overlay for a while.
        var forAWhile = language == "en"
            ? new Dictionary<string, string> { ["Main.Live.OverlayTip"] = "for a while", ["Settings.Overlay.EnabledTip"] = "for a while", ["Settings.Overlay.EnabledTipWindows"] = "for a while" }
            : new Dictionary<string, string> { ["Main.Live.OverlayTip"] = "временно", ["Settings.Overlay.EnabledTip"] = "на время", ["Settings.Overlay.EnabledTipWindows"] = "на время" };
        foreach (var (key, phrase) in forAWhile)
        {
            Assert.Contains("Ctrl+Shift+H", table[key], StringComparison.Ordinal);
            Assert.Contains(phrase, table[key], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Getting_started_steps_follow_the_app_and_its_buttons_run_the_existing_actions()
    {
        var model = new MainViewModel(TestHistory.At(Path.Combine(AppPaths.Root, $"hp-ux-polish-{Guid.NewGuid():N}.db")), new AppSettings(), TestDataFolder.App);
        await model.RefreshAsync();
        Assert.True(model.ShowGettingStarted);
        Headless.Run(() => WithMainView((view, _) =>
        {
            var card = Named<Border>(view, "GettingStartedCard");
            Assert.True(card.IsVisible);
            var steps = card.GetLogicalDescendants().OfType<Grid>().ToList();
            Assert.Equal(3, steps.Count);
            Assert.Equal(new[] { "Step1", "Step2", "Step3" }.Select(k => Loc.T("Main.Home.Start." + k)),
                steps.Select(g => g.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 1).Text));

            model.Apply(LiveSnapshot.Empty with { LogConfigMissing = ["Power"] });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([Waiting, Waiting, Waiting], steps.Select(Glyph));

            // Not found yet: with no install folder nothing reads as missing, yet the logs are not known to be ready.
            model.Apply(LiveSnapshot.Empty);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([Waiting, Waiting, Waiting], steps.Select(Glyph));
            Assert.Equal(Loc.T("Main.Home.Start.Step2Tip"), ToolTip.GetTip(steps[1].Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 1)));

            model.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([Done, Done, Waiting], steps.Select(Glyph));

            var imports = 0;
            var arranges = 0;
            view.ReimportRequested += () => imports++;
            view.ArrangeOverlayRequested += () => arranges++;
            Named<Button>(view, "GettingStartedImport").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Named<Button>(view, "GettingStartedArrange").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((1, 1), (imports, arranges));
        }, model: model));

        static string? Glyph(Grid step) => step.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 0 && t.IsVisible).Text;
    }

    private const string Done = "\U000F05E0";
    private const string Waiting = "\U000F0766";

    [Fact]
    public void Live_line_tip_carries_the_whole_line() => Headless.Run(() => WithMainView((view, model) =>
    {
        model.Apply(LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED",
            Constructed = new ConstructedView(5, null, false, "HERO_08", "MAGE", "HERO_01", "WARRIOR", null, [], 30, 4, [], [], 0, 0, 0, null, null),
        });
        Dispatcher.UIThread.RunJobs();
        var line = view.FindControl<TextBlock>("LiveDetailLine")!;
        Assert.EndsWith(Loc.T("Main.Live.DeckUnknown"), model.LiveDetail);
        Assert.Equal(model.LiveDetail, line.Text);
        Assert.Equal(model.LiveDetail, ToolTip.GetTip(line));
        // Bug hunt #10: one line of detail, so the status card is two lines at most and the nav keeps its place.
        Assert.Equal(Avalonia.Media.TextWrapping.NoWrap, line.TextWrapping);
        Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, line.TextTrimming);
    }));

    /// <summary>
    /// No bar floats over the pages (the owner's pick B, 2026-11-05): the status card under the logo and the overlay card
    /// at the sidebar's foot; compact keeps the dot, the switch, the ⋯ menu and streamer mode, one under the other.
    /// </summary>
    [Fact]
    public void Status_and_overlay_cards_live_in_the_sidebar_and_shrink_in_compact() => Headless.Run(() => WithMainView((view, model) =>
    {
        Assert.Null(view.FindControl<Border>("LiveBar"));
        var sidebar = view.FindControl<RadioButton>("NavSettings")!.FindLogicalAncestorOfType<DockPanel>();
        string[] names = ["StatusCard", "StatusDot", "LiveDetailLine", "OverlayCard", "OverlaySwitch", "QuickPanels", "PanelsMenuButton", "ArrangeButton", "StreamerModeButton"];
        Assert.All(names, n => Assert.Same(sidebar, view.FindControl<Control>(n)!.FindLogicalAncestorOfType<DockPanel>()));
        var status = view.FindControl<Border>("StatusCard")!;
        Assert.Equal(model.LiveTitle, Avalonia.Automation.AutomationProperties.GetName(status));
        Assert.Equal(model.LiveDetail, Avalonia.Automation.AutomationProperties.GetHelpText(status));

        var streamer = view.FindControl<Avalonia.Controls.Primitives.ToggleButton>("StreamerModeButton")!;
        Assert.Equal((2, 0), (Grid.GetColumn(streamer), Grid.GetRow(streamer)));

        view.Classes.Add("compact");
        Dispatcher.UIThread.RunJobs();
        Assert.All(["StatusDot", "OverlaySwitch", "PanelsMenuButton", "StreamerModeButton"], n => Assert.True(view.FindControl<Control>(n)!.IsVisible, n));
        Assert.All(["QuickPanels", "ArrangeButton"], n => Assert.False(view.FindControl<Control>(n)!.IsVisible, n));
        Assert.False(((Control)view.FindControl<TextBlock>("LiveDetailLine")!.Parent!).IsVisible);
        // Streamer mode stands under the panels menu, not beside it.
        Assert.Equal((0, 1), (Grid.GetColumn(streamer), Grid.GetRow(streamer)));
    }));

    /// <summary>The turn timer's detail ("of 1:15", "last turn") reads Muted; a burning rope still turns it red.</summary>
    [Theory]
    [InlineData(false, "Muted")]
    [InlineData(true, "Negative")]
    public void Turn_timer_detail_is_muted_and_red_on_the_rope(bool rope, string brush) => Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        var window = new Window { Width = 400, Height = 200 };
        try
        {
            var panel = new Hearthpulse.UI.Overlay.TurnTimerPanel { DataContext = new Hearthpulse.UI.Overlay.TurnTimerSide("You", true, rope, "0:42", "of 1:15", "") };
            window.Content = panel;
            Dispatcher.UIThread.RunJobs();
            var detail = panel.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("detail"));
            Assert.True(panel.TryFindResource(brush, out var expected));
            Assert.Same(expected, detail.Foreground);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>The main view over a fresh view model with the theme applied, in English.</summary>
    private static void WithMainView(Action<MainView, MainViewModel> body, AppSettings? settings = null, MainViewModel? model = null)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        var window = new Window { Width = 1260, Height = 840 };
        model ??= new MainViewModel(TestHistory.At(Path.Combine(AppPaths.Root, $"hp-ux-polish-{Guid.NewGuid():N}.db")), settings ?? new AppSettings(), TestDataFolder.App);
        try
        {
            var view = new MainView { DataContext = model };
            window.Content = view;
            Dispatcher.UIThread.RunJobs();
            body(view, model);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }
}

using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using PoolScenes = Hearthpulse.UI.Overlay.BgPoolScenes;
using Scenes = Hearthpulse.UI.Overlay.BgHubScenes;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds tab strip at the screen's top edge ("bg-hub", task 2026-12-04) in both hosts: every tab folded by
/// default, a tab opening its panel and folding it again, one open at a time, the open tab kept in the settings, and the
/// Timewarped cards' tab only while the mode has them.
/// </summary>
public sealed class BgHubTests : IDisposable
{
    public BgHubTests() => Loc.Instance.SetLanguage(Loc.English);

    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static dynamic Model(bool wpf, Action onSave)
    {
        if (wpf)
        {
            var model = new WpfOverlay();
            model.BgHubChanged += onSave;
            return model;
        }

        var ava = new AvaOverlay();
        ava.BgHubChanged += onSave;
        return ava;
    }

    private static void Show(dynamic model, LiveSnapshot snapshot, AppSettings settings) =>
        model.Update(snapshot, BgLobbyPanelTests.SeasonCards(), settings, null);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tabs_start_folded_open_one_at_a_time_and_fold_again_on_a_second_click(bool wpf)
    {
        var saves = 0;
        var model = Model(wpf, () => saves++);
        var settings = new AppSettings();
        var lobby = Scenes.Lobby(BgLobbyPanelTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        Assert.True((bool)model.ShowBgHub);
        Assert.False((bool)model.HubOpen);
        Assert.Equal((false, false, false), ((bool)model.HubOnLibrary, (bool)model.HubOnStrategies, (bool)model.HubOnTimewarp));

        model.HubOnLibrary = true;
        Assert.True((bool)model.HubOpen);
        Assert.Equal(AvaOverlay.HubLibrary, settings.BgHubTab);
        // The Library opens on the player's tavern tier.
        Assert.Equal([4], (IEnumerable<int>)model.SelectedTiers);

        // Another tab takes its place.
        model.HubOnStrategies = true;
        Assert.Equal((false, true), ((bool)model.HubOnLibrary, (bool)model.HubOnStrategies));
        Assert.Equal(AvaOverlay.HubStrategies, settings.BgHubTab);

        // The open tab again folds it; a folded tab turned off changes nothing.
        model.HubOnStrategies = false;
        Assert.False((bool)model.HubOpen);
        Assert.Equal(string.Empty, settings.BgHubTab);
        model.HubOnLibrary = false;
        Assert.Equal(3, saves);

        // The next snapshot keeps the choice.
        model.HubOnLibrary = true;
        Show(model, lobby, settings);
        Assert.True((bool)model.HubOnLibrary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_timewarped_cards_tab_shows_and_opens_only_while_the_mode_has_them(bool wpf)
    {
        var model = Model(wpf, () => { });
        var settings = new AppSettings { BgHubTab = AvaOverlay.HubTimewarp };
        var cards = BgLobbyPanelTests.SeasonCards();
        Show(model, Scenes.Lobby(cards, mmr: false), settings);
        Assert.False((bool)model.ShowTimewarpPool);
        Assert.False((bool)model.HubOnTimewarp);
        Assert.False((bool)model.HubOpen);

        var timewarp = Hearthpulse.UI.Overlay.BgPoolScenes.Timewarp(cards, OwnStatsState.Ok);
        Show(model, Scenes.Lobby(cards, mmr: false, timewarp: timewarp), settings);
        Assert.True((bool)model.ShowTimewarpPool);
        Assert.True((bool)model.HubOnTimewarp && (bool)model.HubOpen);

        // Without the setting the tab goes, and with it the open panel; the kept choice stays for the next game.
        settings.ShowTimewarpPool = false;
        Show(model, Scenes.Lobby(cards, mmr: false, timewarp: timewarp), settings);
        Assert.False((bool)model.HubOnTimewarp || (bool)model.HubOpen);
        Assert.Equal(AvaOverlay.HubTimewarp, settings.BgHubTab);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_open_tab_survives_a_restart_and_the_strip_hides_with_its_setting(bool wpf)
    {
        var model = Model(wpf, () => { });
        // Loaded as the app loads them: an up-to-date file is not migrated again on the next start.
        var settings = AppSettings.FromJson("{}");
        var lobby = Scenes.Lobby(BgLobbyPanelTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        model.HubOnStrategies = true;

        var restarted = AppSettings.FromJson(settings.ToJson());
        var fresh = Model(wpf, () => { });
        Show(fresh, lobby, restarted);
        Assert.True((bool)fresh.HubOnStrategies);

        restarted.ShowBgHub = false;
        Show(fresh, lobby, restarted);
        Assert.False((bool)fresh.ShowBgHub);

        // The hero pick shows no strip.
        restarted.ShowBgHub = true;
        Show(fresh, lobby with { Battlegrounds = lobby.Battlegrounds! with { IsHeroSelection = true } }, restarted);
        Assert.False((bool)fresh.ShowBgHub);
    }

    /// <summary>
    /// AC6, AC7, AC13 in WPF (task 2026-12-05): with the Timewarped tab on, in Russian and English, the card is 272 wide
    /// folded and open and at most 600 high with a long Library list (it scrolls inside); the turn and all three tabs fit
    /// the strip side by side; the Strategies slot is 246 x 536 at most and the Timewarped tab's rows stay inside the card.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wpf_hub_card_is_272_wide_and_600_high_at_most_with_the_strip_in_it(bool russian) => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(russian ? Loc.Russian : Loc.English);
        var cards = BgLobbyPanelTests.SeasonCards();
        var settings = new AppSettings();
        var model = new WpfOverlay();
        model.Update(Scenes.Lobby(cards, mmr: false, timewarp: PoolScenes.Timewarp(cards, OwnStatsState.Ok)), cards, settings, null);
        var panel = new BgHubPanel { DataContext = model };
        Settle(panel);
        var card = (FrameworkElement)panel.FindName("HubCard");
        Assert.Equal((272d, 41d), (card.ActualWidth, card.ActualHeight));
        StripFits(panel, card);

        // The turn reads "Turn 9" to UI Automation, its glyph is no control element; the third tab is "Хроно" in Russian,
        // its full name in the tooltip and to UI Automation (QA P2, Q5).
        Assert.Equal(russian ? "Ход 9" : "Turn 9", model.HubTurnTip);
        var turnPeer = UIElementAutomationPeer.CreatePeerForElement((UIElement)panel.FindName("TurnBlock"));
        Assert.Equal(model.HubTurnTip, turnPeer.GetName());
        var glyphs = Descendants<TextBlock>(panel).Where(t => t.Text == "\U000F051F").ToList();
        Assert.NotEmpty(glyphs);
        Assert.All(glyphs, t => Assert.False(UIElementAutomationPeer.CreatePeerForElement(t).IsControlElement()));
        var timewarpTab = (ToggleButton)panel.FindName("TimewarpTab");
        Assert.Equal(russian ? ("Хроно", "Хрономальные") : ("Timewarped", "Timewarped"), ((string)timewarpTab.Content, AutomationProperties.GetName(timewarpTab)));
        Assert.Equal(AutomationProperties.GetName(timewarpTab), timewarpTab.ToolTip);

        model.SelectTier.Execute(3);
        model.ShowHubTier.Execute(1);
        model.ShowHubTier.Execute(2);
        Settle(panel);
        Assert.Equal(272, card.ActualWidth);
        Assert.InRange(card.ActualHeight, 400, 600);
        var list = Descendants<ScrollViewer>((DependencyObject)panel.FindName("LibraryList")).First();
        Assert.True(list.ExtentHeight > list.ViewportHeight, $"{list.ExtentHeight} <= {list.ViewportHeight}");
        // Virtualized: fewer lines built than the list holds (review of P2, m7).
        var built = Descendants<VirtualizingStackPanel>(list).Single().Children.Count;
        Assert.InRange(built, 1, model.BrowserLines.Count - 1);
        Inside(card, (FrameworkElement)panel.FindName("OpenPanel"));
        StripFits(panel, card);

        model.HubOnStrategies = true;
        Settle(panel);
        var strategies = (FrameworkElement)panel.FindName("StrategiesHost");
        // 272 less the card's 1 px side borders and the slot's 12 px margins.
        Assert.Equal(246, strategies.ActualWidth);
        Assert.InRange(strategies.ActualHeight, 1, 536);
        Assert.InRange(card.ActualHeight, 41, 600);
        Inside(card, strategies);
        StripFits(panel, card);

        // A strategy's page in the same slot.
        model.OpenStrategy.Execute(model.StrategyGroups[0].Rows[0].Id);
        Settle(panel);
        Assert.Equal(246, strategies.ActualWidth);
        Assert.InRange(strategies.ActualHeight, 1, 536);
        Inside(card, strategies);

        model.HubOnTimewarp = true;
        Settle(panel);
        Assert.Equal(272, card.ActualWidth);
        Assert.InRange(card.ActualHeight, 41, 600);
        Inside(card, (FrameworkElement)panel.FindName("TimewarpHost"));
        StripFits(panel, card);
    });

    /// <summary>
    /// AC11 in WPF: the shields and chips are toggles an agent finds by name ("Tier 3", "Demons"; Russian "Уровень 3",
    /// "Демоны") and toggles through UI Automation; a click on the only tier on show leaves it checked.
    /// </summary>
    [Fact]
    public void Wpf_shields_and_chips_toggle_by_name_and_the_last_tier_stays_checked() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var cards = BgLobbyPanelTests.SeasonCards();
        var settings = new AppSettings { BgHubTab = WpfOverlay.HubLibrary };
        var model = new WpfOverlay();
        model.Update(Scenes.Lobby(cards, mmr: false), cards, settings, null);
        var panel = new BgHubPanel { DataContext = model };
        Settle(panel);
        Assert.Equal(new[] { 4 }, model.SelectedTiers);

        var tier3 = Toggle(panel, "Tier 3");
        Assert.Equal(ToggleState.Off, tier3.ToggleState);
        tier3.Toggle();
        Settle(panel);
        Assert.Equal(new[] { 3, 4 }, model.SelectedTiers);
        Assert.Equal(ToggleState.On, Toggle(panel, "Tier 3").ToggleState);

        Toggle(panel, "Demons").Toggle();
        Settle(panel);
        Assert.Equal(new[] { "DEMON" }, model.SelectedTribes);
        Assert.Equal(ToggleState.On, Toggle(panel, "Demons").ToggleState);
        Assert.Equal(ToggleState.Off, Toggle(panel, "All tribes").ToggleState);

        // A click on the only tier on show changes nothing, the shield stays checked.
        model.SelectTier.Execute(4);
        Settle(panel);
        var shield = Named(panel, "Tier 4");
        typeof(ToggleButton).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shield, null);
        Settle(panel);
        Assert.Equal(new[] { 4 }, model.SelectedTiers);
        Assert.True(Named(panel, "Tier 4").IsChecked);

        Loc.Instance.SetLanguage(Loc.Russian);
        model.Update(Scenes.Lobby(cards, mmr: false), cards, settings, null);
        Settle(panel);
        Assert.Equal(ToggleState.On, Toggle(panel, "Уровень 4").ToggleState);
        Assert.Equal(ToggleState.On, Toggle(panel, "Демоны").ToggleState);
    });

    private static ChoiceToggle Named(DependencyObject root, string name) =>
        Descendants<ChoiceToggle>(root).Single(t => AutomationProperties.GetName(t) == name);

    private static IToggleProvider Toggle(DependencyObject root, string name) =>
        (IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(Named(root, name)).GetPattern(PatternInterface.Toggle);

    /// <summary>
    /// The turn and every tab shown lie side by side inside the card, none cut; the last tab's label ends as far in from
    /// the card's right edge as the turn starts from its left one (the owner, 2026-12-07: "Хроно" read as cut off at 8).
    /// </summary>
    private static void StripFits(FrameworkElement panel, FrameworkElement card)
    {
        var turn = (FrameworkElement)panel.FindName("TurnBlock");
        var tabs = new[] { "LibraryTab", "StrategiesTab", "TimewarpTab" }.Select(n => (FrameworkElement)panel.FindName(n)).ToList();
        Assert.All(tabs, t => Assert.Equal(Visibility.Visible, t.Visibility));
        var turnLeft = turn.TranslatePoint(default, card).X;
        var turnRight = turn.TranslatePoint(new Point(turn.ActualWidth, 0), card).X;
        var tabsLeft = tabs[0].TranslatePoint(default, card).X;
        var tabsRight = tabs[2].TranslatePoint(new Point(tabs[2].ActualWidth, 0), card).X;
        Assert.True(turnLeft >= 0 && turnRight <= tabsLeft && tabsRight <= card.ActualWidth,
            $"turn ends at {turnRight}, tabs {tabsLeft}-{tabsRight} in {card.ActualWidth}");
        var lastLabel = Descendants<TextBlock>(tabs[2]).Single();
        var labelRight = lastLabel.TranslatePoint(new Point(lastLabel.ActualWidth, 0), card).X;
        Assert.True(labelRight <= card.ActualWidth - turnLeft + 0.5, $"the last tab's label ends at {labelRight}, the turn starts at {turnLeft} in {card.ActualWidth}");
        turn.Measure(new Size(double.PositiveInfinity, 40));
        var turnWants = turn.DesiredSize.Width - turn.Margin.Left - turn.Margin.Right;
        Assert.True(turnWants <= turn.ActualWidth + 0.5, $"turn: {turnWants} > {turn.ActualWidth}");
        foreach (var tab in tabs)
        {
            tab.Measure(new Size(double.PositiveInfinity, 40));
            Assert.True(tab.DesiredSize.Width <= tab.ActualWidth + 0.5, $"{AutomationProperties.GetName(tab)}: {tab.DesiredSize.Width} > {tab.ActualWidth}");
        }
    }

    /// <summary>
    /// Every shown text, icon and button under <paramref name="root"/> ends at the tab's content edge: the card's right
    /// border (1) and the tab's padding (12) stay clear.
    /// </summary>
    private static void Inside(FrameworkElement card, FrameworkElement root)
    {
        var shown = Descendants<FrameworkElement>(root).Where(e => e is TextBlock or BgIcon or ButtonBase && Shown(e, root)).ToList();
        Assert.NotEmpty(shown);
        foreach (var e in shown)
        {
            var right = e.TranslatePoint(new Point(e.ActualWidth, 0), card).X;
            Assert.True(right <= card.ActualWidth - 13 + 0.5, $"{e.GetType().Name} {(e as TextBlock)?.Text} ends at {right}");
        }
    }

    /// <summary>Shown in <paramref name="root"/>: neither the element nor a parent up to it is hidden (the panel has no window).</summary>
    private static bool Shown(DependencyObject element, DependencyObject root)
    {
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Lets the bindings attach and lays the panel out as the overlay does, at its own size.</summary>
    private static void Settle(FrameworkElement panel)
    {
        for (var i = 0; i < 2; i++)
        {
            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            panel.Arrange(new Rect(panel.DesiredSize));
            var frame = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            panel.UpdateLayout();
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}

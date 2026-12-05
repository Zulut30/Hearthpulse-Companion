using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia "bg-hub" card (task 2026-12-05, AC6, AC13): in Russian and English, 272 wide folded and open, at most
    /// 600 high with a long Library list that scrolls inside; the Strategies slot 248 x 536 at most; the Timewarped tab's
    /// rows inside the card. This headless platform sizes text by the font size per character, so the strip's text (AC7)
    /// is measured with real fonts in the Windows suite (BgHubAvaloniaLayoutTests).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Bg_hub_card_is_272_wide_and_600_high_at_most(bool russian) =>
        Headless.Run(() => BgHubCardSize(russian));

    /// <summary>
    /// AC11 in Avalonia: the shields and chips are toggles an agent finds by name and toggles through UI Automation; a click
    /// on the only tier on show leaves it checked.
    /// </summary>
    [Fact]
    public void Bg_hub_shields_and_chips_toggle_by_name_and_the_last_tier_stays_checked() => Headless.Run(BgHubToggles);

    /// <summary>Thirty minions of the scene lobby's five tribes on tiers 1 to 3, enough to overflow the Library's list.</summary>
    private static CardDb HubCards()
    {
        var cards = new List<string>();
        var dbf = 5000;
        foreach (var tribe in new[] { "QUILBOAR", "MURLOC", "UNDEAD", "DEMON", "ELEMENTAL" })
        {
            for (var i = 0; i < 6; i++)
            {
                cards.Add(System.Text.Json.JsonSerializer.Serialize(new
                {
                    id = $"BG_{tribe}_{i}", dbfId = ++dbf, name = $"{tribe} minion {i}", type = "MINION", races = new[] { tribe }, techLevel = (i % 3) + 1,
                    isBattlegroundsPoolMinion = true,
                }));
            }
        }

        return CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("[" + string.Join(',', cards) + "]")));
    }

    private static void BgHubCardSize(bool russian)
    {
        Loc.Instance.SetLanguage(russian ? Loc.Russian : Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 400, Height = 1000 };
        try
        {
            var cards = HubCards();
            var settings = new AppSettings();
            var model = new OverlayViewModel();
            model.Update(BgHubScenes.Lobby(cards, mmr: false, timewarp: BgPoolScenes.Timewarp(cards, OwnStatsState.Ok)), cards, settings, null);
            var panel = new BgHubPanel { DataContext = model, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var card = panel.FindControl<Border>("HubCard")!;
            Assert.Equal((272d, 41d), (card.Bounds.Width, card.Bounds.Height));
            // The turn reads "Turn 9", the glyph is out of the control view; the third tab is "Хроно" in Russian, its full
            // name in the tooltip and to UI Automation (QA P2, Q5).
            Assert.Equal(russian ? "Ход 9" : "Turn 9", AutomationProperties.GetName(panel.FindControl<StackPanel>("TurnBlock")!));
            var glyphs = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == "\U000F051F").ToList();
            Assert.NotEmpty(glyphs);
            Assert.All(glyphs, t => Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(t)));
            var timewarpTab = panel.FindControl<ToggleButton>("TimewarpTab")!;
            Assert.Equal(russian ? ("Хроно", "Хрономальные") : ("Timewarped", "Timewarped"), ((string)timewarpTab.Content!, AutomationProperties.GetName(timewarpTab)));
            Assert.Equal(AutomationProperties.GetName(timewarpTab), ToolTip.GetTip(timewarpTab));

            model.SelectTier.Execute(3);
            model.ShowHubTier.Execute(1);
            model.ShowHubTier.Execute(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(272, card.Bounds.Width);
            Assert.InRange(card.Bounds.Height, 400, 600);
            var list = panel.FindControl<ScrollViewer>("LibraryList")!;
            Assert.True(list.Extent.Height > list.Viewport.Height, $"{list.Extent.Height} <= {list.Viewport.Height}");
            // Virtualized: fewer lines built than the list holds (review of P2, m7).
            var built = list.GetVisualDescendants().OfType<ItemsControl>().First().GetRealizedContainers().Count();
            Assert.InRange(built, 1, model.BrowserLines.Count - 1);

            model.HubOnStrategies = true;
            Dispatcher.UIThread.RunJobs();
            var strategies = panel.FindControl<ContentControl>("StrategiesHost")!;
            // 272 less the card's 1 px side borders and the slot's 12 px margins.
            Assert.Equal(246, strategies.Bounds.Width);
            Assert.InRange(strategies.Bounds.Height, 1, 536);
            Assert.InRange(card.Bounds.Height, 41, 600);
            InsideTab(card, strategies);

            // A strategy's page in the same slot.
            model.OpenStrategy.Execute(model.StrategyGroups[0].Rows[0].Id);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(246, strategies.Bounds.Width);
            Assert.InRange(strategies.Bounds.Height, 1, 536);
            InsideTab(card, strategies);

            model.HubOnTimewarp = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(272, card.Bounds.Width);
            Assert.InRange(card.Bounds.Height, 41, 600);
            InsideTab(card, panel.FindControl<ContentControl>("TimewarpHost")!);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>
    /// Every shown text, icon and button under <paramref name="root"/> ends at the tab's content edge: the card's right
    /// border (1) and the tab's padding (12) stay clear.
    /// </summary>
    private static void InsideTab(Border card, Control root)
    {
        var shown = root.GetVisualDescendants().OfType<Control>().Where(e => e is TextBlock or BgIcon or Button && e.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(shown);
        foreach (var e in shown)
        {
            var right = e.TranslatePoint(new Point(e.Bounds.Width, 0), card)!.Value.X;
            Assert.True(right <= card.Bounds.Width - 13 + 0.5, $"{e.GetType().Name} {(e as TextBlock)?.Text} ends at {right}");
        }
    }

    private static void BgHubToggles()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 400, Height = 1000 };
        try
        {
            var cards = HubCards();
            var settings = new AppSettings { BgHubTab = OverlayViewModel.HubLibrary };
            var model = new OverlayViewModel();
            model.Update(BgHubScenes.Lobby(cards, mmr: false), cards, settings, null);
            var panel = new BgHubPanel { DataContext = model };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { 4 }, model.SelectedTiers);

            ChoiceToggle Named(string name) => panel.GetVisualDescendants().OfType<ChoiceToggle>().Single(t => AutomationProperties.GetName(t) == name);
            IToggleProvider Toggle(string name) => ControlAutomationPeer.CreatePeerForElement(Named(name)).GetProvider<IToggleProvider>()!;

            Assert.Equal(ToggleState.Off, Toggle("Tier 3").ToggleState);
            Toggle("Tier 3").Toggle();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { 3, 4 }, model.SelectedTiers);
            Assert.Equal(ToggleState.On, Toggle("Tier 3").ToggleState);

            Toggle("Demons").Toggle();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "DEMON" }, model.SelectedTribes);
            Assert.Equal(ToggleState.On, Toggle("Demons").ToggleState);
            Assert.Equal(ToggleState.Off, Toggle("All tribes").ToggleState);

            // A click on the only tier on show changes nothing, the shield stays checked.
            model.SelectTier.Execute(4);
            Dispatcher.UIThread.RunJobs();
            typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Named("Tier 4"), null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { 4 }, model.SelectedTiers);
            Assert.True(Named("Tier 4").IsChecked);

            Loc.Instance.SetLanguage(Loc.Russian);
            model.Update(BgHubScenes.Lobby(cards, mmr: false), cards, settings, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ToggleState.On, Toggle("Уровень 4").ToggleState);
            Assert.Equal(ToggleState.On, Toggle("Демоны").ToggleState);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }
}

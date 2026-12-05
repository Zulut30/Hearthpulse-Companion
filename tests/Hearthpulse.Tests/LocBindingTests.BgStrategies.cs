using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia "Strategies" tab in its 246 (task 2026-12-05, AC14, AC17): a row holds the medal, emblem, name in at most
    /// two lines, chevron and a 28 pin, no card and no tooltip, named "Open strategy “…”"; a long strategy's page (420
    /// letters, 12 cards) stays within 536, scrolls under its rule, "All strategies" and the name stay on top while it
    /// scrolls; "All strategies" brings the list back.
    /// </summary>
    [Fact]
    public void Bg_strategies_rows_fit_246_and_a_long_page_scrolls_under_its_head() => Headless.Run(BgStrategiesPageBindings);

    private static void BgStrategiesPageBindings()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var panel = new BgStrategiesPanel();
        var window = new Window { Width = 246, SizeToContent = SizeToContent.Height, Content = panel };
        try
        {
            var (snapshot, cards) = LongStrategies();
            var model = new OverlayViewModel();
            model.Update(snapshot, cards, new AppSettings(), null);
            panel.DataContext = model;
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.True(panel.Bounds.Height <= 536.5, $"list {panel.Bounds.Height}");
            var heads = panel.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("strategyHead") && b.IsEffectivelyVisible).ToList();
            Assert.NotEmpty(heads);
            foreach (var head in heads)
            {
                Assert.Null(ToolTip.GetTip(head));
                Assert.StartsWith("Open strategy “", Avalonia.Automation.AutomationProperties.GetName(head), StringComparison.Ordinal);
                Assert.DoesNotContain(head.GetVisualDescendants().OfType<Control>(), c => CardPreview.GetCardId(c) is not null);
                Assert.True(head.TranslatePoint(new Point(head.Bounds.Width, 0), panel)!.Value.X <= 246 - 32 + 0.5);
                var name = head.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("strategyName"));
                Assert.True(name.Bounds.Height <= 32.5, $"name {name.Bounds.Height}");
                EmblemsWhole(head.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Classes.Contains("strategyTribes")), 20);
            }

            var pins = panel.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("strategyPin") && b.IsEffectivelyVisible).ToList();
            Assert.All(pins, p => Assert.Equal(28, p.Bounds.Width));
            Assert.All(pins, p => Assert.True(p.TranslatePoint(new Point(p.Bounds.Width, 0), panel)!.Value.X <= 246.5));

            model.OpenStrategy.Execute("long");
            Dispatcher.UIThread.RunJobs();
            Assert.True(panel.Bounds.Height <= 536.5, $"page {panel.Bounds.Height}");
            var scroll = panel.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "StrategyPageScroll");
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height, $"{scroll.Extent.Height} in {scroll.Viewport.Height}");
            var back = panel.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "StrategyBack");
            Assert.Equal("All strategies", Avalonia.Automation.AutomationProperties.GetName(back));
            var pageName = panel.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PageName");
            EmblemsWhole(panel.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "PageTribes"), 24);
            Assert.DoesNotContain(back, scroll.GetVisualDescendants());
            double Top(Visual v) => v.TranslatePoint(default, panel)!.Value.Y;
            var top = (Top(back), Top(pageName));
            scroll.ScrollToEnd();
            Dispatcher.UIThread.RunJobs();
            Assert.True(scroll.Offset.Y > 0);
            Assert.Equal(top, (Top(back), Top(pageName)));
            Assert.All(scroll.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible), c => Assert.True(c.Bounds.Width <= 246.5, $"{c} {c.Bounds.Width}"));

            // Another strategy's page opens at its top; the same page rebuilt by its pin stays where it was scrolled.
            model.OpenStrategy.Execute("long2");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("long2", model.StrategyPage!.Row.Id);
            Assert.Equal(0.0, scroll.Offset.Y);
            scroll.Offset = new Vector(0, 40);
            Dispatcher.UIThread.RunJobs();
            var scrolled = scroll.Offset.Y;
            Assert.Equal(40.0, scrolled);
            var pin = panel.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PagePin");
            pin.Command!.Execute(pin.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.True(model.StrategyPage!.Row.Pinned);
            Assert.Equal(scrolled, scroll.Offset.Y);

            back.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(scroll.IsEffectivelyVisible);
            Assert.True(panel.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "StrategyListScroll").IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
        }
    }

    /// <summary>
    /// Every emblem of a strategy's overlapping row has its full size and ends inside the list that holds it: a negative
    /// margin once shrank the emblem's box and the list cut the last one in half.
    /// </summary>
    private static void EmblemsWhole(ItemsControl tribes, double size)
    {
        var emblems = tribes.GetVisualDescendants().OfType<TribeMedallion>().ToList();
        Assert.NotEmpty(emblems);
        foreach (var emblem in emblems)
        {
            Assert.Equal(size, emblem.Bounds.Width);
            var right = emblem.TranslatePoint(new Point(emblem.Bounds.Width, 0), tribes)!.Value.X;
            Assert.True(right <= tribes.Bounds.Width + 0.5, $"emblem ends at {right} in a list of {tribes.Bounds.Width}");
        }
    }

    /// <summary>
    /// A long strategy (a name of three lines, 420 letters of description, a moment, 12 cards on six tiers), a second long
    /// one to open after it, and eight short ones, in a lobby of five tribes.
    /// </summary>
    private static (LiveSnapshot Snapshot, CardDb Cards) LongStrategies()
    {
        var ids = Enumerable.Range(1, 12).Select(i => $"L{i}").ToList();
        var json = "[" + string.Join(',', ids.Select((id, i) =>
            $$"""{ "id": "{{id}}", "dbfId": {{i + 1}}, "name": "Very long minion name number {{i + 1}}", "type": "MINION", "races": ["ELEMENTAL"], "techLevel": {{1 + (i % 6)}} }""")) + "]";
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        var description = string.Concat(Enumerable.Repeat("Buy elementals early and play them as they grow. ", 9)).Trim();
        BgStrategy[] strategies =
        [
            new("long", "Elementals - Living azerite, the slowest of all the APM comps in the game", "S", "medium", ["ELEMENTAL", "DEMON"], [.. ids.Take(8)], [.. ids.Skip(8)], 4.12,
                "Turn 6, when the tavern offers two tier 4 elementals and your board is still weak", description, BgStrategyBlock.None),
            new("long2", "Elementals - Living azerite again, the second slow comp of the game", "A", "medium", ["ELEMENTAL"], [.. ids.Skip(4)], [], null,
                null, description, BgStrategyBlock.None),
            .. Enumerable.Range(0, 8).Select(i => new BgStrategy($"short{i}", $"Murlocs - Keywords {i}", i < 4 ? "A" : "B", "easy", ["MURLOC"], [ids[0]], [], null, null, null, BgStrategyBlock.None)),
        ];
        var view = new BattlegroundsView(6, 3, 6, "HERO_ME", 30, 0, 1, false, false, false, [], ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"], true,
            [], [], [], [], null, 0, [], []) { Strategies = strategies };
        return (LiveSnapshot.Empty with { InGame = true, HearthstoneRunning = true, Battlegrounds = view }, cards);
    }
}

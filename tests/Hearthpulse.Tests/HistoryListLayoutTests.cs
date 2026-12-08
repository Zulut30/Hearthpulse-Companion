using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Main.Pages;

namespace Hearthpulse.Tests;

/// <summary>
/// The Avalonia History list fills its page and scrolls to the very last game: its card ends 24 px above the page's
/// bottom (16 in compact), not 110 (the room the floating live bar once took, gone since 5159f021), and with Battlegrounds
/// rows (two lines, the board) between Constructed ones the last game is brought into view. Owner's report "в истории баг
/// что список не до конца", 2026-12-07; the WPF twin is <c>HistoryListLayoutTests</c> in the Windows suite.
/// </summary>
public sealed class HistoryListLayoutTests
{
    private static List<LibraryCard> Games(int count) => [.. Enumerable.Range(0, count).Select(Game)];

    private static LibraryCard Game(int i)
    {
        if (i % 3 == 0)
        {
            var bg = new LibraryCard(ReplayShelf.Recent, $"g{i}.hpr", $"k{i}", battlegrounds: true)
            {
                Title = "Hero " + i, Caption = "Уровень 5 · 14 ходов", Result = "1", When = "Today 12:49 · 27 min",
            };
            bg.SetSummary([new LibraryChip("TB_BaconShop_HP_061", "Power")],
                [.. Enumerable.Range(1, 7).Select(m => new LibraryMinion("BG21_00" + m, "136/63", false, false, false, "Minion " + m))]);
            return bg;
        }

        return new LibraryCard(ReplayShelf.Recent, null, $"k{i}", battlegrounds: false)
        {
            Title = "Жрец " + i, Caption = "Рейтинговая · Вольный · 7 ходов · Золото 9", Opponent = "vs Разбойник", Result = "Победа", When = "16 нояб. 10:35 · 8 мин",
        };
    }

    [Theory]
    [InlineData(1040, 660, 24, true)]
    [InlineData(1260, 840, 24, false)]
    [InlineData(420, 700, 16, true)]
    public void The_list_fills_the_page_and_scrolls_to_the_last_game(double width, double height, double gap, bool lowBanner) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings { SetupDone = true }, TestDataFolder.App)
        {
            Background = BackgroundWork.Inline,
            SaveSettings = _ => { },
        };
        var view = new MainView { DataContext = model };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Resources["UiFont"] = FontFamily.Default;
        try
        {
            window.Show();
            view.ShowPage("History");
            var games = Games(103);
            model.Library.SetCards(games);
            PageRowsPanelAvaloniaTests.Settle(window);

            var page = view.GetVisualDescendants().OfType<HistoryPage>().Single();
            var list = page.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "List");
            var card = list.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("card"));
            var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), page)!.Value.Y;
            Assert.InRange(page.Bounds.Height - bottom, gap - 0.5, gap + 0.5);

            // A short window: the banner is only as tall as its text (owner, 2026-12-08), else the full 200.
            var banner = page.GetVisualDescendants().OfType<Hearthpulse.UI.Controls.PageBanner>().Single();
            Assert.Equal(lowBanner, banner.IsLow);
            Assert.True(lowBanner ? banner.Bounds.Height < 160 : banner.Bounds.Height >= 200, $"banner {banner.Bounds.Height}");

            // The list's own viewport is bounded by the page: it scrolls, the page does not.
            var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroller.Viewport.Height < scroller.Extent.Height, $"viewport {scroller.Viewport.Height}, extent {scroller.Extent.Height}");
            Assert.True(scroller.Viewport.Height <= list.Bounds.Height + 0.5, $"viewport {scroller.Viewport.Height}, list {list.Bounds.Height}");

            // One scroll reaches the end: a Battlegrounds row is measured at its final height when it is built (BoardFit),
            // not 28 px shorter until arranged, which kept the panel re-anchoring short of the end (1260: 6012 of 7796).
            scroller.ScrollToEnd();
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.InRange(scroller.Offset.Y, scroller.Extent.Height - scroller.Viewport.Height - 0.5, scroller.Extent.Height);

            var last = Assert.IsAssignableFrom<Control>(list.ContainerFromIndex(games.Count - 1));
            Assert.True(last.IsEffectivelyVisible);
            var top = last.TranslatePoint(default, scroller)!.Value.Y;
            var end = last.TranslatePoint(new Point(0, last.Bounds.Height), scroller)!.Value.Y;
            // Scrolled to the end, the last game ends at the viewport's bottom; whole when it fits (headless fonts wrap the
            // filters at 1040, and a Battlegrounds row is then taller than what is left).
            var whole = last.Bounds.Height <= scroller.Viewport.Height;
            Assert.True(Math.Abs(end - scroller.Viewport.Height) <= 1 && (!whole || top >= -0.5), $"the last game spans {top}..{end}, the viewport is {scroller.Viewport.Height}");
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
        }
    });
}

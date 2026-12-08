using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Main.Match;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfWindow = Hearthpulse.App.Main.MainWindow;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF History list fills its page and scrolls to the very last game: its card ends 24 px above the page's bottom,
/// not 110 (the room the floating live bar once took, gone since 5159f021), and with Battlegrounds rows (two lines, the
/// board) between Constructed ones the last game is brought into view, at the minimum window and the default one.
/// Owner's report "в истории баг что список не до конца", 2026-12-07; the Avalonia twin is in the cross-platform suite.
/// </summary>
public sealed class HistoryListLayoutTests
{
    private static HistoryStore History() => TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));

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
    [InlineData(1040, 660, true)]
    [InlineData(1260, 840, false)]
    public void The_list_fills_the_page_and_scrolls_to_the_last_game(double width, double height, bool lowBanner) => WpfThread.RunFresh(() =>
    {
        var model = new WpfMain(History(), new AppSettings { SetupDone = true }, TestApp.Data);
        var window = new WpfWindow(model)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000, Top = -20000, Width = width, Height = height,
            ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show();
        try
        {
            window.ShowPage("History");
            var games = Games(103);
            model.Library.SetCards(games);
            Settle(window);

            var page = window.PageHistory;
            var list = page.LibraryView.List;
            var card = Ancestors(list).OfType<Border>().First();
            var bottom = card.TranslatePoint(new Point(0, card.ActualHeight), page).Y;
            Assert.InRange(page.ActualHeight - bottom, 23.5, 24.5);

            // A short window: the banner is only as tall as its text (owner, 2026-12-08), else the full 200. The screen may
            // cap the window below the size asked for (768 high on the CI runner), so the page's own height decides.
            var low = page.ActualHeight < Hearthpulse.App.Main.Pages.HistoryPage.LowBannerBelow;
            Assert.True(low || !lowBanner, $"page {page.ActualHeight}");
            Assert.Equal(low, page.Banner.IsLow);
            Assert.True(low ? page.Banner.ActualHeight < 160 : page.Banner.ActualHeight >= 200, $"banner {page.Banner.ActualHeight}");

            // The list's own viewport is bounded by the page: it scrolls, the page does not.
            var scroller = Descendants(list).OfType<ScrollViewer>().First();
            Assert.True(scroller.ViewportHeight < scroller.ExtentHeight, $"viewport {scroller.ViewportHeight}, extent {scroller.ExtentHeight}");
            Assert.True(scroller.ViewportHeight <= list.ActualHeight + 0.5, $"viewport {scroller.ViewportHeight}, list {list.ActualHeight}");

            // One scroll reaches the end: a Battlegrounds row is measured at its final height when it is built (BoardFit).
            scroller.ScrollToEnd();
            Settle(window);
            Assert.InRange(scroller.VerticalOffset, scroller.ScrollableHeight - 0.5, scroller.ScrollableHeight + 0.5);

            var last = Assert.IsAssignableFrom<FrameworkElement>(list.ItemContainerGenerator.ContainerFromIndex(games.Count - 1));
            Assert.True(last.IsVisible);
            var top = last.TranslatePoint(default, scroller).Y;
            var end = last.TranslatePoint(new Point(0, last.ActualHeight), scroller).Y;
            Assert.True(top >= -0.5 && Math.Abs(end - scroller.ViewportHeight) <= 1, $"the last game spans {top}..{end}, the viewport is {scroller.ViewportHeight}");
        }
        finally
        {
            window.CloseForReal();
        }
    });

    private static void Settle(Window window)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            var frame = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.SystemIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            window.UpdateLayout();
        }
    }

    private static IEnumerable<DependencyObject> Ancestors(DependencyObject element)
    {
        for (var at = VisualTreeHelper.GetParent(element); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            yield return at;
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}

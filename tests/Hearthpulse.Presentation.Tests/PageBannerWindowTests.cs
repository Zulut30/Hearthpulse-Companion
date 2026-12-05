using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfWindow = Hearthpulse.App.Main.MainWindow;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The page banners in the real WPF main window (TASK-2026-12-05-main-window-banner): every page's banner follows the
/// window's page hero and its brightness through the content grid (review m2 of P2), and on Battlegrounds the banner
/// takes the dark tiles' row on Heroes without moving the tab row, whatever the window's width did meanwhile, while the
/// dark row reads nothing to UI Automation (AC5; QA Q3, review m1 and m3 of P2).
/// </summary>
public sealed class PageBannerWindowTests
{
    [Fact]
    public void Every_banner_of_the_window_follows_the_page_hero_and_its_brightness() => WpfThread.RunFresh(() =>
    {
        var model = new WpfMain(HistoryStore.InMemory(), new AppSettings(), TestApp.Data);
        var window = Open(model, 1260);
        try
        {
            foreach (var page in new[] { "Battlegrounds", "Standard", "Arena", "Brawl", "History", "Collection", "Achievements", "Wrapped", "Settings", "Overview" })
            {
                window.ShowPage(page);
                Idle();
            }

            // Every banner of the window, drawn or not: the match, deck and card pages stand in collapsed pages, out of
            // the visual tree until shown but in the logical one, and joined to the content grid all the same
            var banners = Tree(window).OfType<PageBanner>().ToList();
            Assert.True(banners.Count >= 10, $"{banners.Count} banners");
            model.BackgroundIntensity = 0.4;
            Assert.All(banners, b => Assert.Equal(model.BackgroundIntensity, PageBanner.GetHeroStrength(b)));
            Assert.All(banners, b => Assert.Equal(model.PageHero, PageBanner.GetHero(b)));
            var host = Visuals(window).OfType<Grid>().Single(g => g.ReadLocalValue(PageBanner.HeroProperty) != DependencyProperty.UnsetValue);
            Assert.Equal(banners.Count, PageBanner.Hosted(host));
        }
        finally
        {
            window.CloseForReal();
        }
    });

    [Fact]
    public void Battlegrounds_banner_takes_the_dark_tiles_row_and_the_tabs_stay() => WpfThread.RunFresh(() =>
    {
        var history = HistoryStore.InMemory();
        int[] places = [1, 3, 4, 2, 6, 8, 1, 5];
        for (var i = 0; i < places.Length; i++)
        {
            Assert.True(history.Add(new GameRecord
            {
                Key = "banner-bg-" + i,
                StartedAt = DateTime.Now.AddMinutes(-90 + (i * 10)),
                EndedAt = DateTime.Now.AddMinutes(-82 + (i * 10)),
                Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS", Placement = places[i], RatingAfter = 6000 + (i * 20),
            }));
        }

        var model = new WpfMain(history, new AppSettings(), TestApp.Data) { Background = BackgroundWork.Inline };
        Assert.True(model.RefreshAsync().IsCompleted, "the refresh ran on the caller");
        var window = Open(model, 1280);
        try
        {
            window.ShowPage("Battlegrounds");
            Idle();
            var page = window.PageBattlegrounds;
            var (banner, overlap, mine) = (page.Banner, page.TilesOverlap, page.TabMine);
            Assert.NotEmpty(model.BgStatTiles);
            var label = model.BgStatTiles[0].Label;
            var (tabs, height) = (Top(mine, page), banner.ActualHeight);
            Assert.Equal(Top(banner, page) + height - 48, Top(overlap, page), 1);
            Assert.Contains(label, PeerNames(overlap));

            page.TabHeroes.IsChecked = true;
            Idle();
            Assert.Equal(tabs, Top(mine, page), 1);
            Assert.Equal(Top(overlap, page) + overlap.ActualHeight, Top(banner, page) + banner.ActualHeight, 1);
            Assert.False(overlap.IsHitTestVisible);
            Assert.DoesNotContain(label, PeerNames(overlap));

            mine.IsChecked = true;
            Idle();
            Assert.Equal((tabs, height), (Top(mine, page), banner.ActualHeight));
            Assert.Contains(label, PeerNames(overlap));

            // Another width while the numbers are away (the minimum window): back on them, the tabs keep the place they
            // had on Heroes
            page.TabHeroes.IsChecked = true;
            window.Width = 1040;
            Idle();
            var away = Top(mine, page);
            mine.IsChecked = true;
            Idle();
            Assert.Equal(away, Top(mine, page), 1);
        }
        finally
        {
            window.CloseForReal();
        }
    });

    private static WpfWindow Open(WpfMain model, double width)
    {
        var window = new WpfWindow(model)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000, Top = -20000, Width = width, Height = 840,
            ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show();
        Idle();
        return window;
    }

    private static double Top(UIElement element, UIElement page) => element.TranslatePoint(default, page).Y;

    private static List<string> PeerNames(UIElement page)
    {
        var names = new List<string>();
        void Walk(AutomationPeer peer)
        {
            names.Add(peer.GetName());
            foreach (var child in peer.GetChildren() ?? [])
            {
                Walk(child);
            }
        }

        Walk(UIElementAutomationPeer.CreatePeerForElement(page));
        return names;
    }

    /// <summary>Everything under <paramref name="root"/> in the visual tree and in the logical one, once each.</summary>
    private static HashSet<DependencyObject> Tree(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>();
        var stack = new Stack<DependencyObject>([root]);
        while (stack.TryPop(out var node))
        {
            if (!seen.Add(node))
            {
                continue;
            }

            foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            {
                stack.Push(child);
            }

            if (node is Visual)
            {
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                {
                    stack.Push(VisualTreeHelper.GetChild(node, i));
                }
            }
        }

        seen.Remove(root);
        return seen;
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Visuals(child))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>Runs what the dispatcher has queued, idle work included.</summary>
    private static void Idle()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.SystemIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }
}

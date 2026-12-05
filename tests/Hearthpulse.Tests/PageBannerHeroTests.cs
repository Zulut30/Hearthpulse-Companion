using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The page's hero reaches the Avalonia banners from the view's content grid (TASK-2026-12-05-main-window-banner): a
/// shared source, not an inherited value (AC13: inheriting walked the whole tree on every brightness step); a banner
/// taken out of the tree misses the changes and takes the current hero when put back; the real view hands its hero and
/// brightness to every page's banner whether its data context comes before or after it is shown. On a page change the
/// leaving page keeps its hero, the page coming in shows the new one at once, and a page that stays swaps (AC2).
/// The WPF twin: PageBannerHeroWpfTests.
/// </summary>
public sealed class PageBannerHeroTests
{
    /// <summary>A 4x4 PNG, the art each test hero gets on disk (nothing is downloaded).</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAK0lEQVR4nBXIMQEAMAzDsAArMJ8FFX6be+hRkn0jVCVjCHUuMITKRQ2h6gM5yCMxNa2/WQAAAABJRU5ErkJggg==";

    [Fact]
    public void Hero_and_its_strength_are_not_inherited()
    {
        Assert.False(PageBanner.HeroProperty.Inherits);
        Assert.False(PageBanner.HeroStrengthProperty.Inherits);
    }

    [Fact]
    public void A_banner_taken_out_misses_the_changes_and_takes_the_current_hero_when_put_back() => Run(() =>
    {
        var (first, second) = (Hero(), Hero());
        var banner = new PageBanner { Title = "Battlegrounds" };
        var page = new StackPanel { Children = { banner } };
        var grid = new Grid { Children = { page } };
        PageBanner.SetHero(grid, first);
        var window = Show(grid);

        Assert.Equal((first, 1), (banner.Swap?.Hero, PageBanner.Hosted(grid)));
        page.Children.Remove(banner);
        Assert.Equal(0, PageBanner.Hosted(grid));
        PageBanner.SetHero(grid, second);
        PageBanner.SetHeroStrength(grid, 0.3);
        Assert.Equal((first, 1.0), (PageBanner.GetHero(banner), PageBanner.GetHeroStrength(banner)));

        page.Children.Add(banner);
        Settle(window);
        Assert.Equal((second, second, 0.3), (PageBanner.GetHero(banner), banner.Swap?.Hero, PageBanner.GetHeroStrength(banner)));

        // Out and back again and again (a deck or match page opened and closed): one entry, still reached
        for (var i = 0; i < 3; i++)
        {
            page.Children.Remove(banner);
            page.Children.Add(banner);
        }

        Settle(window);
        Assert.Equal(1, PageBanner.Hosted(grid));
        PageBanner.SetHero(grid, first);
        Settle(window);
        Assert.Equal(first, banner.Swap?.Hero);
        window.Close();
    });

    /// <summary>
    /// The window raises PageShown, which changes the hero, before PageSwitch shows the new page and takes input from
    /// the old one, all in one call: the banner of the page leaving keeps its hero while it fades out, the banner of the
    /// page coming in shows the new hero as it comes into view, and a hero that changes on a page that stays (Standard
    /// to Wild) reaches its banner after that call.
    /// </summary>
    [Fact]
    public void The_leaving_page_keeps_its_hero_and_the_page_coming_in_shows_the_new_one() => Run(() =>
    {
        var (battlegrounds, standard, wild) = (Hero(), Hero(), Hero());
        var leaving = new PageBanner { Title = "Battlegrounds" };
        var coming = new PageBanner { Title = "Standard" };
        var pageA = new Panel { Children = { leaving } };
        var pageB = new Panel { Children = { coming } };
        var grid = new Grid { Children = { pageA, pageB } };
        PageBanner.SetHero(grid, battlegrounds);
        var window = Show(grid);
        pageB.IsVisible = false;
        Settle(window);
        Assert.Equal(battlegrounds, leaving.Swap?.Hero);

        PageBanner.SetHero(grid, standard);
        pageA.IsHitTestVisible = false;
        pageB.IsVisible = true;
        Assert.Equal(standard, coming.Swap?.Hero);
        Settle(window);
        Assert.Equal(battlegrounds, leaving.Swap?.Hero);
        pageA.IsVisible = false;

        PageBanner.SetHero(grid, wild);
        Assert.Equal(standard, coming.Swap?.Hero);
        Settle(window);
        Assert.Equal(wild, coming.Swap?.Hero);
        Assert.Equal(battlegrounds, leaving.Swap?.Hero);

        // Back to the first page: its banner shows the current hero as it comes into view
        pageA.IsHitTestVisible = true;
        pageA.IsVisible = true;
        Assert.Equal(wild, leaving.Swap?.Hero);
        window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_banner_of_the_view_follows_the_page_hero_and_its_brightness(bool dataFirst) => Run(() =>
    {
        var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App);
        var view = new MainView();
        if (dataFirst)
        {
            view.DataContext = model;
        }

        var window = new Window { Width = 1260, Height = 840 };
        window.Resources["UiFont"] = Avalonia.Media.FontFamily.Default;
        window.Resources["DisplayFont"] = Avalonia.Media.FontFamily.Default;
        window.Content = view;
        window.Show();
        if (!dataFirst)
        {
            view.DataContext = model;
        }

        // A page joins the tree when first shown
        foreach (var page in new[] { "Battlegrounds", "Standard", "Arena", "Brawl", "History", "Collection", "Achievements", "Wrapped", "Settings", "Overview" })
        {
            view.ShowPage(page);
            Settle(window);
        }

        var banners = view.GetVisualDescendants().OfType<PageBanner>().ToList();
        Assert.True(banners.Count >= 10, $"{banners.Count} banners");
        model.BackgroundIntensity = 0.4;
        Assert.All(banners, b => Assert.Equal(model.BackgroundIntensity, PageBanner.GetHeroStrength(b)));
        Assert.All(banners, b => Assert.Equal(model.PageHero, PageBanner.GetHero(b)));
        Assert.Equal(banners.Count, PageBanner.Hosted(banners[0].GetVisualAncestors().OfType<Control>().First(c => c.IsSet(PageBanner.HeroProperty))));
        window.Close();
    });

    private static void Run(Action body) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            body();
        }
        finally
        {
            Avalonia.Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    private static Window Show(Control content)
    {
        var window = new Window { Width = 1010, Height = 400, Content = content };
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window) => PageRowsPanelAvaloniaTests.Settle(window);

    private static string Hero()
    {
        var id = "BANNER_" + Guid.NewGuid().ToString("N");
        var (_, file) = CardImageFiles.Art(ArtKind.Splash, id, CardArt.Locale, AppPaths.Images);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Convert.FromBase64String(Png));
        return id;
    }
}

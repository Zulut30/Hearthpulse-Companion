using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF PageBanner laid out from the theme (TASK-2026-12-05-main-window-banner, the twin of the Avalonia cases in
/// PageBannerTests): the hero and its strength come down from an outer grid, no hero hides only the art; the text
/// column ends 8 before the art box at every width; under 640 the banner is narrow (padding 16, a 24 title, the
/// actions under the subtitle); the art is clipped at the plate's own radius (RadiusLarge, which sharp corners rewrite).
/// The banner's style is in Main/MainLook.xaml, over the theme as in the window.
/// </summary>
public sealed class PageBannerWpfTests
{
    /// <summary>A 4x4 PNG, the art the test hero gets on disk (nothing is downloaded).</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAK0lEQVR4nBXIMQEAMAzDsAArMJ8FFX6be+hRkn0jVCVjCHUuMITKRQ2h6gM5yCMxNa2/WQAAAABJRU5ErkJggg==";

    [Fact]
    public void Wpf_banner_takes_the_window_hero_and_keeps_its_text_off_the_art() => OnSta(() =>
    {
        foreach (var width in new[] { 1418.0, 928.0, 708.0, 640.0, 639.0, 500.0 })
        {
            var hero = Hero();
            var (host, banner, actions) = Banner();
            PageBanner.SetHero(host, hero);
            PageBanner.SetHeroStrength(host, 0.25);
            Layout(host, width);

            var art = Part<Grid>(banner, "PART_Art");
            var box = Part<Grid>(banner, "PART_ArtBox");
            Assert.Equal(Visibility.Visible, art.Visibility);
            Assert.IsType<BitmapCache>(art.CacheMode);
            Assert.Equal(Part<Border>(banner, "PART_Plate").CornerRadius.TopLeft - 1, RoundClip.GetRadius(Part<Grid>(banner, "PART_Layers")));
            Assert.Equal(0.25, Assert.Single(box.Children.Cast<UIElement>()).Opacity);
            Assert.Contains(hero, new[] { CardArt.GetSplash(Part<Border>(banner, "PART_ArtA")), CardArt.GetSplash(Part<Border>(banner, "PART_ArtB")) });

            // The brightness slider moves while the banner is shown: the art follows.
            PageBanner.SetHeroStrength(host, 0.5);
            Layout(host, width);
            Assert.Equal(0.5, Assert.Single(box.Children.Cast<UIElement>()).Opacity);

            var narrow = width < 640;
            Assert.Equal(narrow, banner.IsNarrow);
            Assert.True(banner.ActualHeight >= 200);
            var text = Part<StackPanel>(banner, "PART_Text");
            var textRight = text.TranslatePoint(new Point(text.ActualWidth, 0), banner).X;
            var boxLeft = box.TranslatePoint(default, banner).X;
            Assert.True(textRight <= boxLeft - 8 + 0.5, $"{width}: text ends at {textRight:0.0}, the art box starts at {boxLeft:0.0}");
            Assert.True(box.ActualWidth <= 640.5);
            Assert.Equal(narrow ? 24 : 32, Part<TextBlock>(banner, "PART_Title").FontSize);
            Assert.Equal(narrow ? 16 : 24, banner.Padding.Left);
            var corner = actions.TranslatePoint(default, banner);
            var subtitle = Part<TextBlock>(banner, "PART_Subtitle");
            var under = subtitle.TranslatePoint(new Point(0, subtitle.ActualHeight), banner).Y;
            Assert.True(narrow ? corner.Y >= under && Math.Abs(corner.X - 17) < 1 : corner.X >= boxLeft && corner.Y < under,
                $"{width}: actions at {corner}, subtitle ends at {under:0.0}");
        }
    });

    /// <summary>
    /// The banner is the page's level 1 heading for UI Automation, named by its title and in the control view (the title
    /// drawn in its template is no control element).
    /// </summary>
    [Fact]
    public void Wpf_banner_is_the_page_heading_for_ui_automation() => OnSta(() =>
    {
        var (host, banner, _) = Banner();
        Layout(host, 928);
        var peer = UIElementAutomationPeer.CreatePeerForElement(banner);
        Assert.Equal(AutomationHeadingLevel.Level1, peer.GetHeadingLevel());
        Assert.True(peer.IsControlElement());
        Assert.Equal("Поля сражений", peer.GetName());
        // The subtitle is read after the title (review m5); an element in its place is not a line of text
        banner.Subtitle = "Ваши результаты и тир-листы";
        Assert.Equal("Ваши результаты и тир-листы", peer.GetHelpText());
        banner.Subtitle = new Border();
        Assert.Equal(string.Empty, peer.GetHelpText());
        // A title that changes on the shown page (Standard / Wild, a renamed deck) is the peer's new name; the banner
        // raises NameProperty for a reader listening (QA N2; the event itself is checked in the Avalonia suite)
        banner.Title = "Вольный";
        Assert.Equal("Вольный", peer.GetName());
    });

    /// <summary>
    /// The subtitle is a string (the muted line) or an element (shown as it is), and it can change after the template is
    /// applied: string -> element -> none shows the matching part only.
    /// </summary>
    [Fact]
    public void Wpf_banner_subtitle_shows_a_string_or_an_element_and_follows_changes() => OnSta(() =>
    {
        var (host, banner, _) = Banner();
        Layout(host, 928);
        var line = Part<TextBlock>(banner, "PART_Subtitle");
        var content = Part<ContentPresenter>(banner, "PART_SubtitleContent");
        Assert.Equal(Visibility.Visible, line.Visibility);
        Assert.Equal("Ваши результаты и тир-листы", line.Text);
        Assert.Equal(Visibility.Collapsed, content.Visibility);

        var element = new TextBlock { Text = "Маг · 30 карт" };
        banner.Subtitle = element;
        Layout(host, 928);
        Assert.Equal(Visibility.Collapsed, line.Visibility);
        Assert.Equal(Visibility.Visible, content.Visibility);
        Assert.Same(element, content.Content);
        Assert.True(element.ActualWidth > 0);

        banner.Subtitle = null;
        Layout(host, 928);
        Assert.Equal(Visibility.Collapsed, line.Visibility);
        Assert.Equal(Visibility.Collapsed, content.Visibility);
    });

    /// <summary>A shared source, not an inherited value: inheriting walked the whole window on every brightness step (AC13).</summary>
    [Fact]
    public void Wpf_hero_and_its_strength_are_not_inherited()
    {
        Assert.False(((FrameworkPropertyMetadata)PageBanner.HeroProperty.GetMetadata(typeof(Grid))).Inherits);
        Assert.False(((FrameworkPropertyMetadata)PageBanner.HeroStrengthProperty.GetMetadata(typeof(Grid))).Inherits);
    }

    /// <summary>
    /// A banner templated and taken out before it was ever loaded (no Unloaded comes) leaves its host (QA Q1 of P2): the
    /// host's changes no longer reach it; put back, it joins again and takes the current hero, once however often.
    /// </summary>
    [Fact]
    public void Wpf_banner_taken_out_before_loading_leaves_its_host_and_comes_back() => OnSta(() =>
    {
        var (first, second) = (Hero(), Hero());
        var (host, banner, _) = Banner();
        PageBanner.SetHero(host, first);
        Layout(host, 928);
        Assert.Equal((first, 1), (banner.Swap?.Hero, PageBanner.Hosted(host)));

        var slot = (ContentControl)banner.Parent;
        slot.Content = null;
        Assert.Equal(0, PageBanner.Hosted(host));
        PageBanner.SetHero(host, second);
        Assert.Equal(first, PageBanner.GetHero(banner));

        for (var i = 0; i < 3; i++)
        {
            slot.Content = banner;
            Layout(host, 928);
            slot.Content = null;
        }

        slot.Content = banner;
        Layout(host, 928);
        Assert.Equal((second, second, 1), (PageBanner.GetHero(banner), banner.Swap?.Hero, PageBanner.Hosted(host)));
    });

    /// <summary>
    /// The window raises PageShown, which changes the hero, before PageSwitch shows the new page and takes input from
    /// the old one, in one call (AC2): the leaving page's banner keeps its hero while it fades out, the banner coming
    /// in shows the new hero as it comes into view, and a hero that changes on a page that stays (Standard to Wild)
    /// reaches its banner after that call.
    /// </summary>
    [Fact]
    public void Wpf_leaving_page_keeps_its_hero_and_the_page_coming_in_shows_the_new_one() => OnSta(() =>
    {
        var (battlegrounds, standard, wild) = (Hero(), Hero(), Hero());
        var (host, leaving, _) = Banner();
        var coming = new PageBanner { Title = "Standard" };
        var pageA = (UIElement)host.Children[0];
        var pageB = new ContentControl { Content = coming };
        host.Children.Add(pageB);
        PageBanner.SetHero(host, battlegrounds);
        var window = new Window
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, Width = 1010, Height = 400,
            ShowActivated = false, ShowInTaskbar = false, Content = host,
        };
        window.Show();
        Pump();
        pageB.Visibility = Visibility.Collapsed;
        Pump();
        Assert.Equal(battlegrounds, leaving.Swap?.Hero);

        PageBanner.SetHero(host, standard);
        pageA.IsHitTestVisible = false;
        pageB.Visibility = Visibility.Visible;
        Assert.Equal(standard, coming.Swap?.Hero);
        Pump();
        Assert.Equal(battlegrounds, leaving.Swap?.Hero);
        pageA.Visibility = Visibility.Collapsed;

        PageBanner.SetHero(host, wild);
        Assert.Equal(standard, coming.Swap?.Hero);
        Pump();
        Assert.Equal((wild, battlegrounds), (coming.Swap?.Hero, leaving.Swap?.Hero));

        pageA.IsHitTestVisible = true;
        pageA.Visibility = Visibility.Visible;
        Assert.Equal(wild, leaving.Swap?.Hero);

        // No hero (Settings: no hero): the art box goes, the banner keeps its height
        var height = leaving.ActualHeight;
        PageBanner.SetHero(host, null);
        Pump();
        Assert.Equal(Visibility.Collapsed, Part<Grid>(leaving, "PART_Art").Visibility);
        Assert.Equal(height, leaving.ActualHeight, 1);
        window.Close();
    });

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.SystemIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    private static (Grid Host, PageBanner Banner, Border Actions) Banner()
    {
        var actions = new Border { Width = 128, Height = 32 };
        var banner = new PageBanner { Title = "Поля сражений", Subtitle = "Ваши результаты и тир-листы", Actions = actions };
        var host = new Grid { Children = { new ContentControl { DataContext = new object(), Content = banner } } };
        // MainLook takes the theme's tokens from the application, as in the app.
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Tavern", 0, 0, 1)));
        host.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/Hearthpulse;component/Main/MainLook.xaml", UriKind.Relative)));
        return (host, banner, actions);
    }

    private static void Layout(FrameworkElement root, double width)
    {
        root.Measure(new Size(width, double.PositiveInfinity));
        root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
        root.UpdateLayout();
        root.Measure(new Size(width, double.PositiveInfinity));
        root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
        root.UpdateLayout();
    }

    private static T Part<T>(PageBanner banner, string name) where T : DependencyObject =>
        Assert.IsType<T>(banner.Template.FindName(name, banner));

    private static string Hero()
    {
        var id = "BANNER_" + Guid.NewGuid().ToString("N");
        var (_, file) = CardImageFiles.Art(ArtKind.Splash, id, CardArt.Locale, AppPaths.Images);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Convert.FromBase64String(Png));
        return id;
    }

    private static void OnSta(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException("PageBanner check failed", failure);
        }
    }
}

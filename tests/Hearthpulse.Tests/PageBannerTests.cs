using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Tests;

/// <summary>
/// The page banner's design system (TASK-2026-12-05-main-window-banner, P1), in both UIs: the banner swaps its own hero
/// on its template parts, the hero and its strength come from the window's content grid, the window draws one frame and
/// no hero, the template takes its corners and padding from the tokens, caches its art in WPF, keeps its text column
/// clear of the art box and turns narrow under 640; less gold in the sidebar, the card edges and the headings.
/// </summary>
public sealed class PageBannerTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private const string WpfTheme = "src/Hearthpulse.App/Themes/Theme.xaml";

    /// <summary>The WPF banner's style and the KPI row's shadow: the theme is parsed without the app's types and draws no effect.</summary>
    private const string WpfLook = "src/Hearthpulse.App/Main/MainLook.xaml";
    private const string AvaloniaTheme = "src/Hearthpulse.UI/Themes/Theme.axaml";
    private const string WpfWindow = "src/Hearthpulse.App/Main/MainWindow.xaml";
    private const string AvaloniaWindow = "src/Hearthpulse.UI/Main/MainView.axaml";

    /// <summary>A 4x4 PNG, the art every test hero gets on disk (nothing is downloaded).</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAK0lEQVR4nBXIMQEAMAzDsAArMJ8FFX6be+hRkn0jVCVjCHUuMITKRQ2h6gM5yCMxNa2/WQAAAABJRU5ErkJggg==";

    [Theory]
    [InlineData("src/Hearthpulse.App/Controls/PageBanner.cs", WpfLook)]
    [InlineData("src/Hearthpulse.UI/Controls/PageBanner.cs", AvaloniaTheme)]
    public void Each_banner_swaps_its_hero_on_its_own_template_parts(string code, string theme)
    {
        var source = Read(code);
        Assert.Matches(new Regex(@"""PART_GlowA"".*_artA.*""PART_GlowB"".*_artB.*new HeroSwap\(glowA, _artA, glowB, _artB[,)]", RegexOptions.Singleline), source);
        Assert.Contains("_swap?.Show(hero)", source, StringComparison.Ordinal);

        var template = Template(theme);
        foreach (var part in new[] { "PART_GlowA", "PART_ArtA", "PART_GlowB", "PART_ArtB" })
        {
            Assert.Equal("Border", Part(template, part).Name.LocalName);
        }
    }

    /// <summary>The window no longer draws a hero, an inner frame or the stone; the tokens that drew them are gone.</summary>
    [Fact]
    public void The_window_draws_one_frame_and_no_hero_of_its_own()
    {
        string[] gone = ["PageFrame", "PageStone", "PageVignette", "PageShade", "PageGlowMask", "PageHeroFloor", "PageLayer", "pageLayer"];
        foreach (var file in new[] { WpfWindow, AvaloniaWindow, WpfTheme, AvaloniaTheme, "src/Hearthpulse.App/Main/MainLook.xaml", "src/Hearthpulse.UI/Main/MainLook.axaml" })
        {
            var text = Read(file);
            Assert.All(gone, key => Assert.DoesNotContain(key, text, StringComparison.Ordinal));
        }

        foreach (var window in new[] { WpfWindow, AvaloniaWindow })
        {
            var plates = Load(window).Descendants().Where(e => (string?)e.Attribute("BorderBrush") == "{StaticResource ContentEdge}").ToList();
            Assert.Equal("16", (string?)Assert.Single(plates).Attribute("CornerRadius"));
        }
    }

    /// <summary>The sidebar's "Modes" and "Library" groups are a label only, no gold rule.</summary>
    [Theory]
    [InlineData(WpfWindow)]
    [InlineData(AvaloniaWindow)]
    public void Navigation_groups_have_no_rule(string window)
    {
        var groups = Load(window).Descendants().Where(e => e.Name.LocalName == "Grid"
            && ((string?)e.Attribute("Style") == "{StaticResource NavGroup}" || ((string?)e.Attribute("Classes"))?.Split(' ').Contains("navGroup") == true)).ToList();
        Assert.Equal(2, groups.Count);
        Assert.All(groups, g => Assert.DoesNotContain(g.Descendants(), e => e.Name.LocalName == "Wave"));
    }

    /// <summary>A card's edge is the Border tone in both themes, one solid brush, no gold gradient; the fill is opaque.</summary>
    [Theory]
    [InlineData(WpfTheme)]
    [InlineData(AvaloniaTheme)]
    public void Card_edges_are_the_border_tone(string theme)
    {
        var root = Load(theme);
        var edge = Keyed(root, "CardEdge");
        Assert.Equal("SolidColorBrush", edge.Name.LocalName);
        Assert.Equal("{StaticResource BorderColor}", (string?)edge.Attribute("Color"));
        Assert.All(Keyed(root, "CardFill").Elements(), stop => Assert.StartsWith("#FF", (string)stop.Attribute("Color")!, StringComparison.Ordinal));
    }

    /// <summary>
    /// The banner's corners and padding come from RadiusLarge and CardPadding (no literal), so sharp corners and the dense
    /// look reach it: WPF through ThemeEngine.Source (the art's clip follows the plate's radius in code), Avalonia through
    /// the sharp and dense classes.
    /// </summary>
    [Fact]
    public void The_banner_takes_its_corners_and_padding_from_the_tokens()
    {
        var wpf = Load(WpfLook);
        var style = wpf.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute("TargetType") == "c:PageBanner");
        Assert.Equal("{StaticResource CardPadding}", Setter(style, "Padding"));
        Assert.Equal("{StaticResource RadiusLarge}", (string?)Part(Template(WpfLook), "PART_Plate").Attribute("CornerRadius"));
        Assert.Contains("RoundClip.SetRadius(_layers, Math.Max(0, _plate.CornerRadius.TopLeft - BorderThickness.Left))",
            Read("src/Hearthpulse.App/Controls/PageBanner.cs"), StringComparison.Ordinal);

        var avalonia = Load(AvaloniaTheme);
        var theme = avalonia.Descendants().Single(e => e.Name.LocalName == "ControlTheme" && (string?)e.Attribute("TargetType") == "c:PageBanner");
        Assert.Equal("{StaticResource CardPadding}", Setter(theme, "Padding"));
        Assert.Equal("{StaticResource RadiusLarge}", Setter(theme, "CornerRadius"));
        var plate = Part(Template(AvaloniaTheme), "PART_Plate");
        Assert.Equal("{TemplateBinding CornerRadius}", (string?)plate.Attribute("CornerRadius"));
        Assert.Equal("True", (string?)plate.Attribute("ClipToBounds"));
        foreach (var selector in new[] { ".sharp c|PageBanner", ".sharp Border.kpiTile", ".sharp Border.segmentBar", ".dense c|PageBanner" })
        {
            Assert.Single(avalonia.Elements(), e => (string?)e.Attribute("Selector") == selector);
        }
    }

    /// <summary>
    /// WPF caches the banner's art layer as a bitmap (no mask re-blended on every scrolled frame), and the KPI row casts one
    /// shadow for its four tiles (an effect on the overlap, none on a tile); Avalonia gives each tile over the banner a
    /// box shadow, the tiles elsewhere none.
    /// </summary>
    [Fact]
    public void The_art_is_cached_and_the_tile_row_casts_one_shadow()
    {
        var art = Part(Template(WpfLook), "PART_Art");
        Assert.Single(art.Elements(), e => e.Name.LocalName == "Grid.CacheMode" && e.Elements().Any(c => c.Name.LocalName == "BitmapCache"));

        var look = Load(WpfLook);
        Assert.Equal("DropShadowEffect", Keyed(look, "KpiShadow").Name.LocalName);
        Assert.Equal("{StaticResource KpiShadow}", Setter(Keyed(look, "BannerOverlap"), "Effect"));
        Assert.Equal("24,-48,24,0", Setter(Keyed(look, "BannerOverlap"), "Margin"));
        var wpf = Load(WpfTheme);
        Assert.Null(Setter(Keyed(wpf, "KpiTile"), "Effect"));
        Assert.Equal("{StaticResource Surface2}", Setter(Keyed(wpf, "KpiTile"), "Background"));
        Assert.Equal("{StaticResource GrooveFill}", Setter(Keyed(wpf, "SegmentBar"), "Background"));

        var avalonia = Load(AvaloniaTheme);
        XElement Styled(string selector) => avalonia.Elements().Single(e => (string?)e.Attribute("Selector") == selector);
        Assert.Equal("BoxShadows", Keyed(avalonia, "KpiShadow").Name.LocalName);
        Assert.Equal("{StaticResource KpiShadow}", Setter(Styled("Border.bannerOverlap Border.kpiTile"), "BoxShadow"));
        Assert.Null(Setter(Styled("Border.kpiTile"), "BoxShadow"));
        Assert.Equal("24,-48,24,0", Setter(Styled("Border.bannerOverlap"), "Margin"));
        Assert.Equal("{StaticResource Surface2}", Setter(Styled("Border.kpiTile"), "Background"));
        Assert.Equal("{StaticResource GrooveFill}", Setter(Styled("Border.segmentBar"), "Background"));
    }

    /// <summary>
    /// The hero set once on an outer grid reaches a banner under a control with data of its own (as the deck and match
    /// pages are), shows on the banner's swap at the outer grid's strength; no hero hides the art box, not the banner.
    /// </summary>
    [Fact]
    public void The_hero_and_its_strength_come_down_from_the_window() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            var hero = Hero();
            var banner = new PageBanner { Title = "Battlegrounds", Subtitle = "Your results" };
            var grid = new Grid { Children = { new ContentControl { DataContext = new object(), Content = banner } } };
            PageBanner.SetHero(grid, hero);
            PageBanner.SetHeroStrength(grid, 0.25);
            var window = new Window { Width = 1010, Height = 400, Content = grid };
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);

            Assert.Equal(hero, banner.Swap?.Hero);
            var box = Named<Panel>(banner, "PART_ArtBox");
            Assert.True(box.IsEffectivelyVisible);
            Assert.Equal(0.25, Assert.Single(box.Children).Opacity);
            Assert.Contains(hero, new[] { CardArt.GetSplash(Named<Border>(banner, "PART_ArtA")), CardArt.GetSplash(Named<Border>(banner, "PART_ArtB")) });

            // The brightness slider moves while the banner is shown: the art follows.
            PageBanner.SetHeroStrength(grid, 0.5);
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.Equal(0.5, Assert.Single(box.Children).Opacity);

            var height = banner.Bounds.Height;
            PageBanner.SetHero(grid, null);
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.Null(banner.Swap?.Hero);
            Assert.False(box.IsEffectivelyVisible);
            Assert.True(banner.IsEffectivelyVisible);
            Assert.Equal(height, banner.Bounds.Height);
            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// The text column ends 8 before the art box at every width, so the title and the subtitle never lie on the art; the
    /// banner is at least 200 high; under 640 of its own width it is narrow (:tight): padding 16, a 24 title, the actions
    /// under the subtitle on the left.
    /// </summary>
    [Theory]
    [InlineData(1500)]
    [InlineData(1010)]
    [InlineData(708)]
    [InlineData(640)]
    [InlineData(639)]
    [InlineData(500)]
    public void The_text_stays_clear_of_the_art_and_narrows_under_640(double width) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            var actions = new Border { Classes = { "segmentBar", "banner" }, Width = 128, Height = 32 };
            var banner = new PageBanner { Title = "Поля сражений", Subtitle = "Ваши результаты и тир-листы", Actions = actions };
            PageBanner.SetHero(banner, Hero());
            var window = new Window { Width = width, Height = 600, Content = new StackPanel { Children = { banner } } };
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);

            var narrow = width < 640;
            Assert.Equal(narrow, banner.IsNarrow);
            Assert.True(banner.Bounds.Height >= 200);
            var (textRight, boxLeft) = Gap(banner);
            Assert.True(textRight <= boxLeft - 8 + 0.5, $"text ends at {textRight:0.0}, the art box starts at {boxLeft:0.0}");
            Assert.True(Named<Panel>(banner, "PART_ArtBox").Bounds.Width <= 640 + 0.5);

            var title = Named<TextBlock>(banner, "PART_Title");
            Assert.Equal(narrow ? 24 : 32, title.FontSize);
            Assert.Equal(narrow ? 16 : 24, banner.Padding.Left);
            var right = actions.TranslatePoint(default, banner)!.Value;
            var subtitle = Named<TextBlock>(banner, "PART_Subtitle");
            var under = subtitle.TranslatePoint(new Point(0, subtitle.Bounds.Height), banner)!.Value.Y;
            if (narrow)
            {
                Assert.True(right.Y >= under, "narrow: the actions go under the subtitle");
                Assert.Equal(1 + 16, right.X, 1);
            }
            else
            {
                Assert.True(right.X >= boxLeft, "wide: the actions sit top right, over the art box");
                Assert.True(right.Y < under);
            }

            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// A one-word title wider than the narrow text column ("Стандартный" in compact) shrinks instead of breaking in the
    /// middle of the word ("Стандартн / ый"); a title whose words fit keeps the 24 of the narrow look.
    /// </summary>
    [Theory]
    [InlineData("Стандартный", true)]
    [InlineData("Поля сражений", false)]
    public void A_word_wider_than_the_text_column_shrinks_the_title(string text, bool shrinks) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            var banner = new PageBanner { Title = text, Subtitle = "Ваши колоды, матчапы и ранг" };
            PageBanner.SetHero(banner, Hero());
            var window = new Window { Width = 300, Height = 600, Content = new StackPanel { Children = { banner } } };
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);

            var title = Named<TextBlock>(banner, "PART_Title");
            var column = Named<StackPanel>(banner, "PART_Text");
            Assert.True(banner.IsNarrow);
            Assert.Equal(shrinks, title.FontSize < 24);
            Assert.True(title.FontSize >= 16);
            // Every line starts a word
            Assert.All(title.TextLayout.TextLines, l => Assert.True(l.FirstTextSourceIndex == 0 || text[l.FirstTextSourceIndex - 1] == ' ', $"a line starts at {l.FirstTextSourceIndex}"));
            Assert.True(title.Bounds.Width <= column.Width + 0.5, $"title {title.Bounds.Width:0.0} in {column.Width:0.0}");

            // Wider again: the style's size comes back.
            window.Width = 1010;
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.Equal(32, title.FontSize);
            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// A section heading (not centered) is its cookie and its title and nothing after: measured with room to spare it asks
    /// for the icon, the 10 gap and the title only; its code draws the gold rules only in the centered variant.
    /// </summary>
    [Fact]
    public void A_heading_is_its_icon_and_title_without_a_rule() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            const string Text = "Где вы финишируете";
            var title = new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), 16, Brushes.Black).Width;
            var plain = new Ornament { Text = Text, Size = 13 };
            var iconed = new Ornament { Text = Text, Size = 13, Icon = "\U000F012A" };
            var window = new Window { Width = 900, Height = 120, Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { plain, iconed } } };
            window.Resources["DisplayFont"] = FontFamily.Default;
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);

            Assert.Equal(title, plain.Bounds.Width, 1);
            Assert.Equal(title + Math.Round(13 * 2.3) + 10, iconed.Bounds.Width, 1);
            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }

        foreach (var code in new[] { "src/Hearthpulse.App/Controls/Ornament.cs", "src/Hearthpulse.UI/Controls/Ornament.cs" })
        {
            var source = Read(code);
            var centered = source.IndexOf("if (Centered)", source.IndexOf("Render(", StringComparison.Ordinal), StringComparison.Ordinal);
            var end = source.IndexOf("return;", centered, StringComparison.Ordinal);
            Assert.All(Regex.Matches(source, @"Wave\.Draw\(").Select(m => m.Index), at => Assert.InRange(at, centered, end));
            Assert.DoesNotContain("+ 48", source, StringComparison.Ordinal);
        }
    });

    /// <summary>
    /// The dense look is a class switched on the window at run time: the padding changes at the same size (the banner's
    /// 200 minimum holds it), and the text column follows, 8 before the art box, both ways.
    /// </summary>
    [Fact]
    public void The_text_column_follows_the_dense_look_switched_on_the_fly() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            var banner = new PageBanner { Title = "Поля сражений", Subtitle = "Ваши результаты и тир-листы" };
            PageBanner.SetHero(banner, Hero());
            var window = new Window { Width = 1010, Height = 600, Content = new StackPanel { Children = { banner } } };
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);
            var size = banner.Bounds.Size;
            foreach (var dense in new[] { true, false })
            {
                window.Classes.Set("dense", dense);
                PageRowsPanelAvaloniaTests.Settle(window);
                Assert.Equal(dense ? 16 : 24, banner.Padding.Left);
                Assert.Equal(size, banner.Bounds.Size);
                var (textRight, boxLeft) = Gap(banner);
                Assert.InRange(boxLeft - textRight, 7.5, 9.5);
            }

            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// The subtitle is a string (the muted line) or a control (shown as it is), and it can change after the template is
    /// applied: string -> control -> none shows the matching part only.
    /// </summary>
    [Fact]
    public void The_subtitle_shows_a_string_or_a_control_and_follows_changes() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            var banner = new PageBanner { Title = "Колода", Subtitle = "Маг" };
            var window = new Window { Width = 1010, Height = 600, Content = banner };
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);
            var line = Named<TextBlock>(banner, "PART_Subtitle");
            var content = banner.GetVisualDescendants().OfType<ContentPresenter>().Single(c => c.Name == "PART_SubtitleContent");
            Assert.True(line.IsVisible);
            Assert.Equal("Маг", line.Text);
            Assert.False(content.IsVisible);

            var element = new TextBlock { Text = "Маг · 30 карт" };
            banner.Subtitle = element;
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.False(line.IsVisible);
            Assert.True(content.IsVisible);
            Assert.Same(element, content.Content);
            Assert.True(element.IsEffectivelyVisible);

            banner.Subtitle = null;
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.False(line.IsVisible);
            Assert.False(content.IsVisible);
            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// The banner is the page's level 1 heading for UI Automation, named by its title and in the control view; the title
    /// drawn in its template stays out of the tree (no second heading).
    /// </summary>
    [Fact]
    public void The_banner_is_the_page_heading_for_ui_automation() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            var banner = new PageBanner { Title = "Поля сражений", Subtitle = "Ваши результаты и тир-листы" };
            var window = new Window { Width = 1010, Height = 600, Content = banner };
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);

            var peer = ControlAutomationPeer.CreatePeerForElement(banner);
            Assert.Equal(1, peer.GetHeadingLevel());
            Assert.True(peer.IsControlElement());
            Assert.Equal("Поля сражений", peer.GetName());
            // The subtitle is read after the title (review m5); an element in its place is not a line of text
            Assert.Equal("Ваши результаты и тир-листы", peer.GetHelpText());
            banner.Subtitle = new Border();
            Assert.True(string.IsNullOrEmpty(peer.GetHelpText()));
            // A title or subtitle that changes on the shown page (Standard / Wild, a renamed deck) is told to the reader (QA N2)
            var changed = new List<(AutomationProperty Property, object? Value)>();
            peer.PropertyChanged += (_, e) => changed.Add((e.Property, e.NewValue));
            banner.Title = "Вольный";
            banner.Subtitle = "Ваши колоды";
            Assert.Contains((AutomationElementIdentifiers.NameProperty, (object?)"Вольный"), changed);
            Assert.Contains((AutomationElementIdentifiers.HelpTextProperty, (object?)"Ваши колоды"), changed);
            Assert.Equal("Вольный", peer.GetName());
            var title = ControlAutomationPeer.CreatePeerForElement(Named<TextBlock>(banner, "PART_Title"));
            Assert.False(title.IsControlElement());
            Assert.False(title.IsContentElement());
            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// Popups and the share pictures keep the gold rim (PopupEdge, CardEdge as it was before the banner): their edge is
    /// their only border. CardEdge, the Border tone, is for the main window's cards only.
    /// </summary>
    [Fact]
    public void Popups_and_share_pictures_keep_their_gold_edge()
    {
        foreach (var theme in new[] { WpfTheme, AvaloniaTheme })
        {
            var edge = Keyed(Load(theme), "PopupEdge");
            Assert.Equal("LinearGradientBrush", edge.Name.LocalName);
            Assert.Equal(["#A88146", "#765834", "#58412C"], edge.Elements().Select(s => (string)s.Attribute("Color")!));
        }

        var wpf = Load(WpfTheme).Elements().ToList();
        foreach (var target in new[] { "ToolTip", "ContextMenu", "ComboBox" })
        {
            var style = wpf.Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute("TargetType") == target && e.Attribute(X + "Key") is null);
            Assert.Contains(style.Descendants(), e => (string?)e.Attribute("BorderBrush") == "{StaticResource PopupEdge}");
        }

        var avalonia = Load(AvaloniaTheme).Elements().ToList();
        foreach (var selector in new[] { "ToolTip", "FlyoutPresenter.deckBuild" })
        {
            Assert.Equal("{StaticResource PopupEdge}", Setter(avalonia.Single(e => (string?)e.Attribute("Selector") == selector), "BorderBrush"));
        }

        foreach (var file in new[] { "src/Hearthpulse.App/Main/Share/ShareLook.xaml", "src/Hearthpulse.UI/Main/Share/ShareStyles.axaml", "src/Hearthpulse.App/Main/Match/MatchResources.xaml" })
        {
            var text = Read(file);
            Assert.DoesNotContain("CardEdge", text, StringComparison.Ordinal);
            Assert.Contains("PopupEdge", text, StringComparison.Ordinal);
        }

        Assert.Contains("FindResource(\"PopupEdge\")", Read("src/Hearthpulse.App/DevRender.cs"), StringComparison.Ordinal);
    }

    /// <summary>The right edge of the text column and the left edge of the art box, in the banner's coordinates.</summary>
    private static (double TextRight, double BoxLeft) Gap(PageBanner banner)
    {
        var text = Named<StackPanel>(banner, "PART_Text");
        return (text.TranslatePoint(new Point(text.Bounds.Width, 0), banner)!.Value.X,
            Named<Panel>(banner, "PART_ArtBox").TranslatePoint(default, banner)!.Value.X);
    }

    /// <summary>A test hero with its splash and wash on disk, so nothing is downloaded.</summary>
    private static string Hero()
    {
        var id = "BANNER_" + Guid.NewGuid().ToString("N");
        var (_, file) = CardImageFiles.Art(ArtKind.Splash, id, CardArt.Locale, AppPaths.Images);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Convert.FromBase64String(Png));
        return id;
    }

    private static T Named<T>(PageBanner banner, string name) where T : Control =>
        banner.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoFiles.Root, relative));

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;

    private static XElement Keyed(XElement root, string key) =>
        root.Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key));

    /// <summary>The PageBanner's control template in a theme file.</summary>
    private static XElement Template(string theme) =>
        Load(theme).Descendants().Single(e => e.Name.LocalName == "ControlTemplate" && e.Ancestors().Any(a => (string?)a.Attribute("TargetType") == "c:PageBanner"));

    private static XElement Part(XElement template, string name) =>
        template.Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == name));

    /// <summary>The value a style's own setter gives <paramref name="property"/> (not its nested styles), or null.</summary>
    private static string? Setter(XElement style, string property) =>
        (string?)style.Elements().SingleOrDefault(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == property)?.Attribute("Value");
}

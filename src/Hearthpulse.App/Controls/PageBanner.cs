using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The first block of every main-window page (TASK-2026-12-05-main-window-banner): a card with the page's title,
/// subtitle and actions, and the page's hero in a box on the right that fades in from the left. The page colour rises
/// from the bottom, where the KPI tiles overlap the card (<c>BannerOverlap</c>). The look is the implicit style in
/// <c>Main/MainLook.xaml</c> (the theme file is parsed without the app's types); the same control with the same parts is
/// in the Avalonia UI.
/// <para>The hero comes from <see cref="HeroProperty"/>, inherited from the window's content grid, and changes through
/// this banner's own <see cref="HeroSwap"/>. The code keeps the text column clear of the art box, so the title and the
/// subtitle never lie over the art and read in every theme (ThemeContrastTests).</para>
/// </summary>
public sealed class PageBanner : ContentControl
{
    /// <summary>Below this own width the banner is narrow: smaller padding and title, the actions under the subtitle.</summary>
    public const double NarrowWidth = 640;

    /// <summary>The gap between the text column and the art box.</summary>
    private const double ArtGap = 8;

    /// <summary>The star shares of the text side and the art box, wide and narrow.</summary>
    private static readonly (double Text, double Art) WideShares = (48, 52), NarrowShares = (56, 44);

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(PageBanner), new FrameworkPropertyMetadata(string.Empty));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(object), typeof(PageBanner), new FrameworkPropertyMetadata(null, (d, _) => ((PageBanner)d).ShowSubtitle()));

    public static readonly DependencyProperty ActionsProperty = DependencyProperty.Register(
        nameof(Actions), typeof(object), typeof(PageBanner), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(PageBanner), new FrameworkPropertyMetadata(string.Empty));

    /// <summary>The page's hero (card id), inherited: the window sets it once on its content grid. Null: no art.</summary>
    public static readonly DependencyProperty HeroProperty = DependencyProperty.RegisterAttached(
        "Hero", typeof(string), typeof(PageBanner),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits, OnHeroChanged));

    /// <summary>How strongly the hero shows (Settings → Appearance brightness, 0..1), inherited like <see cref="HeroProperty"/>.</summary>
    public static readonly DependencyProperty HeroStrengthProperty = DependencyProperty.RegisterAttached(
        "HeroStrength", typeof(double), typeof(PageBanner),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits));

    private static readonly DependencyPropertyKey IsNarrowKey = DependencyProperty.RegisterReadOnly(
        nameof(IsNarrow), typeof(bool), typeof(PageBanner), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty IsNarrowProperty = IsNarrowKey.DependencyProperty;

    private HeroSwap? _swap;
    private Border? _plate;
    private FrameworkElement? _layers;
    private Grid? _art;
    private FrameworkElement? _text;
    private Border? _artA;
    private Border? _artB;
    private TextBlock? _subtitle;
    private ContentPresenter? _subtitleContent;

    static PageBanner() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(PageBanner), new FrameworkPropertyMetadata(typeof(PageBanner)));

    public PageBanner() => SizeChanged += (_, _) => Fit();

    /// <summary>The page title (Display, a level 1 heading for UI Automation).</summary>
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>The line under the title: a string (muted, wraps) or an element; null for none.</summary>
    public object? Subtitle { get => GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }

    /// <summary>Top right (under the subtitle when narrow): the mode switch or the page's buttons, on an opaque plate.</summary>
    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }

    /// <summary>An MDI glyph before the title ("" for none, the default: the sidebar shows the page's icon).</summary>
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    /// <summary>Whether the banner is narrower than <see cref="NarrowWidth"/>.</summary>
    public bool IsNarrow => (bool)GetValue(IsNarrowProperty);

    public static string? GetHero(DependencyObject element) => (string?)element.GetValue(HeroProperty);

    public static void SetHero(DependencyObject element, string? value) => element.SetValue(HeroProperty, value);

    public static double GetHeroStrength(DependencyObject element) => (double)element.GetValue(HeroStrengthProperty);

    public static void SetHeroStrength(DependencyObject element, double value) => element.SetValue(HeroStrengthProperty, value);

    /// <summary>
    /// The page's title is drawn inside the template, where a TextBlock is no control element: the banner itself is the
    /// page's level 1 heading for UI Automation, named by its title (as <see cref="Ornament"/> is a card's heading).
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PageBannerAutomationPeer(this);

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _plate = GetTemplateChild("PART_Plate") as Border;
        _layers = GetTemplateChild("PART_Layers") as FrameworkElement;
        _art = GetTemplateChild("PART_Art") as Grid;
        _text = GetTemplateChild("PART_Text") as FrameworkElement;
        _artA = GetTemplateChild("PART_ArtA") as Border;
        _artB = GetTemplateChild("PART_ArtB") as Border;
        _subtitle = GetTemplateChild("PART_Subtitle") as TextBlock;
        _subtitleContent = GetTemplateChild("PART_SubtitleContent") as ContentPresenter;

        // The art follows the banner's rounded corners: RadiusLarge less the edge (2 with sharp corners, ThemeEngine.Source).
        if (_layers is not null && _plate is not null)
        {
            RoundClip.SetRadius(_layers, Math.Max(0, _plate.CornerRadius.TopLeft - BorderThickness.Left));
        }

        _swap = GetTemplateChild("PART_GlowA") is Border glowA && _artA is not null
                && GetTemplateChild("PART_GlowB") is Border glowB && _artB is not null
            ? new HeroSwap(glowA, _artA, glowB, _artB)
            : null;
        ShowHero(GetHero(this));
        ShowSubtitle();
        Fit();
    }

    private static void OnHeroChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PageBanner banner)
        {
            banner.ShowHero((string?)e.NewValue);
        }
    }

    /// <summary>The hero in the art box (null: the box is gone and the banner is a plain card with a dark floor).</summary>
    private void ShowHero(string? hero)
    {
        if (_art is not null)
        {
            _art.Visibility = hero is null ? Visibility.Collapsed : Visibility.Visible;
        }

        _swap?.Show(hero);
    }

    private void ShowSubtitle()
    {
        if (_subtitle is null || _subtitleContent is null)
        {
            return;
        }

        var text = Subtitle as string;
        _subtitle.Text = text ?? string.Empty;
        _subtitle.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        _subtitleContent.Content = Subtitle is string ? null : Subtitle;
        _subtitleContent.Visibility = Subtitle is null or string ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Narrow or wide by the banner's own width; the art box's share, the text column up to the box (less the gap) and
    /// the art squares: as wide as the box or as tall as the banner, at the right, their top 30 % of the overhang up so
    /// the hero's face falls into the band.
    /// </summary>
    private void Fit()
    {
        var width = ActualWidth;
        if (width <= 0 || _art is not { ColumnDefinitions.Count: 2 } grid)
        {
            return;
        }

        var narrow = width < NarrowWidth;
        SetValue(IsNarrowKey, narrow);
        var (text, art) = narrow ? NarrowShares : WideShares;
        grid.ColumnDefinitions[0].Width = new GridLength(text, GridUnitType.Star);
        grid.ColumnDefinitions[1].Width = new GridLength(art, GridUnitType.Star);

        var inner = width - BorderThickness.Left - BorderThickness.Right;
        var box = Math.Min(grid.ColumnDefinitions[1].MaxWidth, inner * art / (text + art));
        if (_text is not null)
        {
            // Whole pixels down: layout rounding must not eat into the gap.
            _text.Width = Math.Max(0, Math.Floor(inner - box - ArtGap - Padding.Left));
        }

        var height = ActualHeight - BorderThickness.Top - BorderThickness.Bottom;
        var side = Math.Max(box, height);
        foreach (var square in new[] { _artA, _artB })
        {
            if (square is not null)
            {
                square.Width = side;
                square.Height = side;
                Canvas.SetTop(square, -0.3 * (side - height));
            }
        }
    }

    private sealed class PageBannerAutomationPeer(PageBanner owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(PageBanner);

        protected override string GetNameCore() =>
            base.GetNameCore() is { Length: > 0 } name ? name : owner.Title ?? string.Empty;

        protected override AutomationHeadingLevel GetHeadingLevelCore() =>
            base.GetHeadingLevelCore() is var level and not AutomationHeadingLevel.None ? level : AutomationHeadingLevel.Level1;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }
}

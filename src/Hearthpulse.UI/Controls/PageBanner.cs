using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// The first block of every main-window page (TASK-2026-12-05-main-window-banner): a card with the page's title,
/// subtitle and actions, and the page's hero in a box on the right that fades in from the left. The page colour rises
/// from the bottom, where the KPI tiles overlap the card (<c>Border.bannerOverlap</c>). The look is the
/// <c>ControlTheme</c> in <c>Themes/Theme.axaml</c>; the same control with the same parts is in the WPF app.
/// <para>The hero comes from <see cref="HeroProperty"/>, inherited from the view's content grid, and changes through
/// this banner's own <see cref="HeroSwap"/>. The code keeps the text column clear of the art box, so the title and the
/// subtitle never lie over the art and read in every theme (ThemeContrastTests). Narrower than
/// <see cref="NarrowWidth"/>, the banner takes the pseudo-class <c>:tight</c>.</para>
/// </summary>
public sealed class PageBanner : ContentControl
{
    /// <summary>Below this own width the banner is narrow: smaller padding and title, the actions under the subtitle.</summary>
    public const double NarrowWidth = 640;

    /// <summary>The gap between the text column and the art box.</summary>
    private const double ArtGap = 8;

    /// <summary>The star shares of the text side and the art box, wide and narrow.</summary>
    private static readonly (double Text, double Art) WideShares = (48, 52), NarrowShares = (56, 44);

    public static readonly StyledProperty<string> TitleProperty = AvaloniaProperty.Register<PageBanner, string>(nameof(Title), string.Empty);

    public static readonly StyledProperty<object?> SubtitleProperty = AvaloniaProperty.Register<PageBanner, object?>(nameof(Subtitle));

    public static readonly StyledProperty<object?> ActionsProperty = AvaloniaProperty.Register<PageBanner, object?>(nameof(Actions));

    public static readonly StyledProperty<string> GlyphProperty = AvaloniaProperty.Register<PageBanner, string>(nameof(Glyph), string.Empty);

    /// <summary>The page's hero (card id), inherited: the view sets it once on its content grid. Null: no art.</summary>
    public static readonly AttachedProperty<string?> HeroProperty =
        AvaloniaProperty.RegisterAttached<PageBanner, Control, string?>("Hero", inherits: true);

    /// <summary>How strongly the hero shows (Settings → Appearance brightness, 0..1), inherited like <see cref="HeroProperty"/>.</summary>
    public static readonly AttachedProperty<double> HeroStrengthProperty =
        AvaloniaProperty.RegisterAttached<PageBanner, Control, double>("HeroStrength", 1.0, inherits: true);

    private HeroSwap? _swap;
    private Control? _art;
    private Grid? _artGrid;
    private Control? _text;
    private Border? _artA;
    private Border? _artB;
    private TextBlock? _subtitle;
    private ContentPresenter? _subtitleContent;

    /// <summary>The page title (display, a level 1 heading for UI Automation).</summary>
    public string Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>The line under the title: a string (muted, wraps) or a control; null for none.</summary>
    public object? Subtitle { get => GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }

    /// <summary>Top right (under the subtitle when narrow): the mode switch or the page's buttons, on an opaque plate.</summary>
    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }

    /// <summary>An MDI glyph before the title ("" for none, the default: the sidebar shows the page's icon).</summary>
    public string Glyph { get => GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    /// <summary>Whether the banner is narrower than <see cref="NarrowWidth"/> (pseudo-class <c>:tight</c>).</summary>
    public bool IsNarrow => PseudoClasses.Contains(":tight");

    /// <summary>The banner's own hero swap, built on its template parts (for tests).</summary>
    internal HeroSwap? Swap => _swap;

    public static string? GetHero(Control element) => element.GetValue(HeroProperty);

    public static void SetHero(Control element, string? value) => element.SetValue(HeroProperty, value);

    public static double GetHeroStrength(Control element) => element.GetValue(HeroStrengthProperty);

    public static void SetHeroStrength(Control element, double value) => element.SetValue(HeroStrengthProperty, value);

    /// <summary>
    /// The page's title is drawn inside the template: the banner itself is the page's level 1 heading for UI Automation,
    /// named by its title (as <see cref="Ornament"/> is a card's heading).
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PageBannerAutomationPeer(this);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _art = e.NameScope.Find<Control>("PART_Art");
        _artGrid = _art as Grid;
        _text = e.NameScope.Find<Control>("PART_Text");
        _artA = e.NameScope.Find<Border>("PART_ArtA");
        _artB = e.NameScope.Find<Border>("PART_ArtB");
        _subtitle = e.NameScope.Find<TextBlock>("PART_Subtitle");
        _subtitleContent = e.NameScope.Find<ContentPresenter>("PART_SubtitleContent");
        _swap = e.NameScope.Find<Border>("PART_GlowA") is { } glowA && _artA is not null
                && e.NameScope.Find<Border>("PART_GlowB") is { } glowB && _artB is not null
            ? new HeroSwap(glowA, _artA, glowB, _artB)
            : null;
        ShowHero(GetHero(this));
        ShowSubtitle();
        Fit(Bounds.Size);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HeroProperty)
        {
            ShowHero(change.GetNewValue<string?>());
        }
        else if (change.Property == SubtitleProperty)
        {
            ShowSubtitle();
        }
        else if (change.Property == PaddingProperty || change.Property == BorderThicknessProperty)
        {
            // The dense look changes the padding on the fly at the same size: the text column follows it.
            Fit(Bounds.Size);
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Fit(e.NewSize);
    }

    /// <summary>The hero in the art box (null: the box is gone and the banner is a plain card with a dark floor).</summary>
    private void ShowHero(string? hero)
    {
        if (_art is not null)
        {
            _art.IsVisible = hero is not null;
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
        _subtitle.IsVisible = !string.IsNullOrEmpty(text);
        _subtitleContent.Content = Subtitle is string ? null : Subtitle;
        _subtitleContent.IsVisible = Subtitle is not (null or string);
    }

    /// <summary>
    /// Narrow or wide by the banner's own width; the art box's share, the text column up to the box (less the gap) and
    /// the art squares: as wide as the box or as tall as the banner, at the right, their top 30 % of the overhang up so
    /// the hero's face falls into the band.
    /// </summary>
    private void Fit(Size size)
    {
        if (size.Width <= 0 || _artGrid is not { ColumnDefinitions.Count: 2 } grid)
        {
            return;
        }

        var narrow = size.Width < NarrowWidth;
        PseudoClasses.Set(":tight", narrow);
        var (text, art) = narrow ? NarrowShares : WideShares;
        grid.ColumnDefinitions[0].Width = new GridLength(text, GridUnitType.Star);
        grid.ColumnDefinitions[1].Width = new GridLength(art, GridUnitType.Star);

        var inner = size.Width - BorderThickness.Left - BorderThickness.Right;
        var box = Math.Min(grid.ColumnDefinitions[1].MaxWidth, inner * art / (text + art));
        if (_text is not null)
        {
            // Whole pixels down: layout rounding must not eat into the gap.
            _text.Width = Math.Max(0, Math.Floor(inner - box - ArtGap - Padding.Left));
        }

        var height = size.Height - BorderThickness.Top - BorderThickness.Bottom;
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

    private sealed class PageBannerAutomationPeer(PageBanner owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(PageBanner);

        protected override string? GetNameCore() =>
            base.GetNameCore() is { Length: > 0 } name ? name : owner.Title;

        protected override int GetHeadingLevelCore() => base.GetHeadingLevelCore() is > 0 and var level ? level : 1;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}

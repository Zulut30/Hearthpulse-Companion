using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// The first block of every main-window page (TASK-2026-12-05-main-window-banner): a card with the page's title,
/// subtitle and actions, and the page's hero in a box on the right that fades in from the left. The page colour rises
/// from the bottom, where the KPI tiles overlap the card (<c>Border.bannerOverlap</c>). The look is the
/// <c>ControlTheme</c> in <c>Themes/Theme.axaml</c>; the same control with the same parts is in the WPF app.
/// <para>The hero comes from <see cref="HeroProperty"/>, shared from the view's content grid, and changes through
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

    public static readonly StyledProperty<bool> IsLowProperty = AvaloniaProperty.Register<PageBanner, bool>(nameof(IsLow));

    /// <summary>
    /// The page's hero (card id): the view sets it once on its content grid (the host), and every banner under the host
    /// takes it from there (<see cref="OnAttachedToVisualTree"/>). Not an inherited value: inheriting walked every
    /// element under the grid on each step of the brightness slider and each hero change (AC13 of
    /// TASK-2026-12-05-main-window-banner, measured in WPF). Null: no art.
    /// </summary>
    public static readonly AttachedProperty<string?> HeroProperty =
        AvaloniaProperty.RegisterAttached<PageBanner, Control, string?>("Hero");

    /// <summary>How strongly the hero shows (Settings → Appearance brightness, 0..1), shared like <see cref="HeroProperty"/>.</summary>
    public static readonly AttachedProperty<double> HeroStrengthProperty =
        AvaloniaProperty.RegisterAttached<PageBanner, Control, double>("HeroStrength", 1.0);

    /// <summary>The banners attached under each host, which a change on the host reaches.</summary>
    private static readonly ConditionalWeakTable<Control, List<PageBanner>> Banners = [];

    private Control? _host;

    /// <summary>The page the banner is on: the host's child that holds it, shown and hidden by PageSwitch.</summary>
    private Control? _page;

    /// <summary>Whether the swap may move for the hero asked for last: only a change on a shown banner that stays shown.</summary>
    private bool _moving;

    /// <summary>Each hero change on a shown banner; a later one supersedes a check still waiting.</summary>
    private int _heroTurn;
    private HeroSwap? _swap;
    private Control? _art;
    private Grid? _artGrid;
    private Control? _text;
    private Border? _artA;
    private Border? _artB;
    private TextBlock? _title;
    private TextBlock? _subtitle;
    private ContentPresenter? _subtitleContent;

    static PageBanner()
    {
        HeroProperty.Changed.AddClassHandler<Control>((host, e) => Share(host, HeroProperty, e.NewValue));
        HeroStrengthProperty.Changed.AddClassHandler<Control>((host, e) => Share(host, HeroStrengthProperty, e.NewValue));
        IsLowProperty.Changed.AddClassHandler<PageBanner>((banner, e) => banner.PseudoClasses.Set(":low", e.GetNewValue<bool>()));
    }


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

    /// <summary>
    /// Only as tall as its text (pseudo-class <c>:low</c>): no KPI tiles overlap it, so it keeps no floor for them
    /// (History in a short window, where the full banner and the filters left about two games in view).
    /// </summary>
    public bool IsLow { get => GetValue(IsLowProperty); set => SetValue(IsLowProperty, value); }

    /// <summary>The banner's own hero swap, built on its template parts (for tests).</summary>
    internal HeroSwap? Swap => _swap;

    /// <summary>How many banners the host's changes reach now (for tests).</summary>
    internal static int Hosted(Control host) => Banners.TryGetValue(host, out var banners) ? banners.Count : 0;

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
        _title = e.NameScope.Find<TextBlock>("PART_Title");
        _subtitle = e.NameScope.Find<TextBlock>("PART_Subtitle");
        _subtitleContent = e.NameScope.Find<ContentPresenter>("PART_SubtitleContent");
        _swap = e.NameScope.Find<Border>("PART_GlowA") is { } glowA && _artA is not null
                && e.NameScope.Find<Border>("PART_GlowB") is { } glowB && _artB is not null
            ? new HeroSwap(glowA, _artA, glowB, _artB, () => _moving && CardArt.Moves(glowA))
            : null;
        Present(animate: false);
        ShowSubtitle();
        Fit(Bounds.Size);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HeroProperty)
        {
            HeroChanged();
        }
        else if (change.Property == SubtitleProperty)
        {
            ShowSubtitle();
            Announce(AutomationElementIdentifiers.HelpTextProperty, change);
        }
        else if (change.Property == TitleProperty)
        {
            Announce(AutomationElementIdentifiers.NameProperty, change);
            FitTitle();
        }
        else if (change.Property == PaddingProperty || change.Property == BorderThicknessProperty)
        {
            // The dense look changes the padding on the fly at the same size: the text column follows it.
            Fit(Bounds.Size);
        }
    }

    /// <summary>
    /// A title or subtitle that changes on the shown page (the format of Standard / Wild, a renamed deck) is told to a
    /// screen reader that already read the banner (QA N2 of P1); no peer yet, nobody has read it.
    /// </summary>
    private void Announce(AutomationProperty property, AvaloniaPropertyChangedEventArgs change) =>
        ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(property, change.OldValue as string, change.NewValue as string);

    /// <summary>
    /// Attached: the nearest ancestor that sets the hero or its strength is the host; the banner takes both from it and
    /// follows its changes, on a hidden page too (it shows a change when it comes into view). A host whose values come
    /// later (its data context set after the view is shown) gathers its banners itself (<see cref="Share"/>).
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.GetVisualAncestors().OfType<Control>().FirstOrDefault(c => c.IsSet(HeroProperty) || c.IsSet(HeroStrengthProperty)) is { } host)
        {
            Join(host);
        }
    }

    private void Join(Control host)
    {
        if (_host is not null)
        {
            return;
        }

        _host = host;
        Banners.GetOrCreateValue(host).Add(this);
        _page = this.GetVisualAncestors().OfType<Control>().FirstOrDefault(a => ReferenceEquals(a.GetVisualParent(), host));
        if (_page is not null)
        {
            _page.PropertyChanged += OnPageChanged;
        }

        SetCurrentValue(HeroProperty, GetHero(host));
        SetCurrentValue(HeroStrengthProperty, GetHeroStrength(host));
    }

    /// <summary>The page comes into view: its banner shows the page's hero at once, the page's own fade is the motion.</summary>
    private void OnPageChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && e.NewValue is true)
        {
            Present(animate: false);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_host is not null && Banners.TryGetValue(_host, out var banners))
        {
            banners.Remove(this);
        }

        if (_page is not null)
        {
            _page.PropertyChanged -= OnPageChanged;
        }

        (_host, _page) = (null, null);
    }

    /// <summary>
    /// A change on a host goes to the banners under it, hidden pages' too. The host's first value gathers the banners
    /// already attached under it that found no host then.
    /// </summary>
    private static void Share(Control host, AvaloniaProperty property, object? value)
    {
        if (host is PageBanner)
        {
            return;
        }

        if (!Banners.TryGetValue(host, out var banners))
        {
            Banners.Add(host, []);
            if (TopLevel.GetTopLevel(host) is null)
            {
                return;
            }

            foreach (var orphan in host.GetVisualDescendants().OfType<PageBanner>().Where(b => b._host is null).ToList())
            {
                orphan.Join(host);
            }

            return;
        }

        foreach (var banner in banners)
        {
            banner.SetCurrentValue(property, value);
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Fit(e.NewSize);
    }

    /// <summary>
    /// The page's hero changed. A hidden banner keeps its art and shows the new hero when it comes into view. A shown one
    /// waits for the page switch that follows in the same call (the view raises PageShown, which changes the hero,
    /// before PageSwitch shows the page): the page that leaves takes no input from then on and keeps its hero while it
    /// fades out; a page that stays (Standard to Wild) cross-fades to the new one.
    /// </summary>
    private void HeroChanged()
    {
        if (_swap is null || !IsEffectivelyVisible)
        {
            return;
        }

        var turn = ++_heroTurn;
        Dispatcher.UIThread.Post(() =>
        {
            if (turn == _heroTurn && IsEffectivelyVisible && this.GetSelfAndVisualAncestors().OfType<InputElement>().All(a => a.IsHitTestVisible))
            {
                Present(animate: true);
            }
        }, DispatcherPriority.Loaded);
    }

    /// <summary>The page's hero in the art box (null: the box is gone and the banner is a plain card with a dark floor).</summary>
    private void Present(bool animate)
    {
        var hero = GetHero(this);
        if (_art is not null)
        {
            _art.IsVisible = hero is not null;
        }

        _moving = animate;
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
            FitTitle();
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

    /// <summary>The smallest a title shrinks to so its longest word fits.</summary>
    private const double TitleMinFontSize = 16;

    /// <summary>
    /// The title wraps between words; a word wider than the text column ("Стандартный" in compact) would break in its
    /// middle, so the title shrinks until its longest word fits. A title that fits keeps the style's size.
    /// </summary>
    private void FitTitle()
    {
        if (_title is null || _text is null || double.IsNaN(_text.Width))
        {
            return;
        }

        _title.ClearValue(TextBlock.FontSizeProperty);
        var styled = _title.FontSize;
        var typeface = new Typeface(_title.FontFamily, _title.FontStyle, _title.FontWeight);
        var longest = Title.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word =>
            {
                using var layout = new TextLayout(word, typeface, styled, null);
                return layout.WidthIncludingTrailingWhitespace;
            })
            .DefaultIfEmpty(0)
            .Max();
        if (longest > _text.Width && _text.Width > 0)
        {
            _title.FontSize = Math.Max(TitleMinFontSize, Math.Floor(styled * _text.Width / longest));
        }
    }

    private sealed class PageBannerAutomationPeer(PageBanner owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(PageBanner);

        protected override string? GetNameCore() =>
            base.GetNameCore() is { Length: > 0 } name ? name : owner.Title;

        /// <summary>The subtitle line, read after the title; an element in its place has its own peer.</summary>
        protected override string? GetHelpTextCore() =>
            base.GetHelpTextCore() is { Length: > 0 } help ? help : owner.Subtitle as string;

        protected override int GetHeadingLevelCore() => base.GetHeadingLevelCore() is > 0 and var level ? level : 1;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}

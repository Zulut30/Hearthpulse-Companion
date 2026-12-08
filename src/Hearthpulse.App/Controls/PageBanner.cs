using System.Collections;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The first block of every main-window page (TASK-2026-12-05-main-window-banner): a card with the page's title,
/// subtitle and actions, and the page's hero in a box on the right that fades in from the left. The page colour rises
/// from the bottom, where the KPI tiles overlap the card (<c>BannerOverlap</c>). The look is the implicit style in
/// <c>Main/MainLook.xaml</c> (the theme file is parsed without the app's types); the same control with the same parts is
/// in the Avalonia UI.
/// <para>The hero comes from <see cref="HeroProperty"/>, shared from the window's content grid, and changes through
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
        nameof(Title), typeof(string), typeof(PageBanner), new FrameworkPropertyMetadata(string.Empty, (d, e) => ((PageBanner)d).Announce(AutomationElementIdentifiers.NameProperty, e)));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(object), typeof(PageBanner), new FrameworkPropertyMetadata(null, (d, e) =>
        {
            var banner = (PageBanner)d;
            banner.Adopt(e.OldValue, e.NewValue);
            banner.ShowSubtitle();
            banner.Announce(AutomationElementIdentifiers.HelpTextProperty, e);
        }));

    public static readonly DependencyProperty ActionsProperty = DependencyProperty.Register(
        nameof(Actions), typeof(object), typeof(PageBanner), new FrameworkPropertyMetadata(null, (d, e) => ((PageBanner)d).Adopt(e.OldValue, e.NewValue)));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(PageBanner), new FrameworkPropertyMetadata(string.Empty));

    /// <summary>
    /// The page's hero (card id): the window sets it once on its content grid (the host), and every banner under the
    /// host takes it from there (<see cref="Join"/>). Not an inherited value: inheriting walked every element under the
    /// grid on each step of the brightness slider and each hero change (about 1.2 µs an element, 15-20 ms with every page
    /// built; AC13 of TASK-2026-12-05-main-window-banner). Null: no art.
    /// </summary>
    public static readonly DependencyProperty HeroProperty = DependencyProperty.RegisterAttached(
        "Hero", typeof(string), typeof(PageBanner), new FrameworkPropertyMetadata(null, OnHeroChanged));

    /// <summary>How strongly the hero shows (Settings → Appearance brightness, 0..1), shared like <see cref="HeroProperty"/>.</summary>
    public static readonly DependencyProperty HeroStrengthProperty = DependencyProperty.RegisterAttached(
        "HeroStrength", typeof(double), typeof(PageBanner), new FrameworkPropertyMetadata(1.0, OnStrengthChanged));

    /// <summary>The banners loaded under each host, which a change on the host reaches.</summary>
    private static readonly ConditionalWeakTable<DependencyObject, List<PageBanner>> Banners = [];

    private static readonly DependencyPropertyKey IsNarrowKey = DependencyProperty.RegisterReadOnly(
        nameof(IsNarrow), typeof(bool), typeof(PageBanner), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty IsNarrowProperty = IsNarrowKey.DependencyProperty;

    public static readonly DependencyProperty IsLowProperty = DependencyProperty.Register(
        nameof(IsLow), typeof(bool), typeof(PageBanner), new FrameworkPropertyMetadata(false));

    private DependencyObject? _host;
    private HeroSwap? _swap;

    /// <summary>Whether the swap may move for the hero asked for last: only a change on a shown banner that stays shown.</summary>
    private bool _moving;

    /// <summary>Each hero change on a shown banner; a later one supersedes a check still waiting.</summary>
    private int _heroTurn;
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

    public PageBanner()
    {
        SizeChanged += (_, _) => Fit();
        Loaded += (_, _) => Join();
        Unloaded += (_, _) => Leave();
        // A banner coming into view shows the page's hero at once: the page's own fade (PageSwitch) is the motion.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                Present(animate: false);
            }
        };
    }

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

    /// <summary>
    /// Only as tall as its text: no KPI tiles overlap it, so it keeps no floor for them (History in a short window, where
    /// the full banner and the filters left about two games in view).
    /// </summary>
    public bool IsLow { get => (bool)GetValue(IsLowProperty); set => SetValue(IsLowProperty, value); }

    /// <summary>The banner's own hero swap, built on its template parts (for tests).</summary>
    internal HeroSwap? Swap => _swap;

    /// <summary>How many banners the host's changes reach now (for tests).</summary>
    internal static int Hosted(DependencyObject host) => Banners.TryGetValue(host, out var banners) ? banners.Count : 0;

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
            ? new HeroSwap(glowA, _artA, glowB, _artB, () => _moving && CardArt.Moves(glowA))
            : null;
        Join();
        Present(animate: false);
        ShowSubtitle();
        Fit();
    }

    /// <summary>
    /// Taken out of the tree, loaded or not (no Unloaded comes for a banner never loaded): the host no longer reaches it.
    /// Put back in: it joins the host it finds then.
    /// </summary>
    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        if (VisualParent is null)
        {
            Leave();
        }
        else if (_swap is not null)
        {
            Join();
        }
    }

    private static void OnHeroChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PageBanner banner)
        {
            banner.HeroChanged();
        }
        else
        {
            Share(d, HeroProperty, e.NewValue);
        }
    }

    private static void OnStrengthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PageBanner)
        {
            Share(d, HeroStrengthProperty, e.NewValue);
        }
    }

    /// <summary>A change on a host goes to the banners under it, hidden pages' too (they show it when they come into view).</summary>
    private static void Share(DependencyObject host, DependencyProperty property, object? value)
    {
        if (Banners.TryGetValue(host, out var banners))
        {
            foreach (var banner in banners)
            {
                banner.SetCurrentValue(property, value);
            }
        }
    }

    /// <summary>
    /// Templated or loaded, whichever comes first: the nearest ancestor that sets the hero or its strength is the host;
    /// the banner takes both from it and follows its changes. The walk goes up the visual tree and, where an element has
    /// no visual parent yet, the logical one.
    /// </summary>
    private void Join()
    {
        if (_host is not null)
        {
            return;
        }

        for (var node = Up(this); node is not null; node = Up(node))
        {
            if (node.ReadLocalValue(HeroProperty) != DependencyProperty.UnsetValue || node.ReadLocalValue(HeroStrengthProperty) != DependencyProperty.UnsetValue)
            {
                _host = node;
                Banners.GetOrCreateValue(node).Add(this);
                SetCurrentValue(HeroProperty, GetHero(node));
                SetCurrentValue(HeroStrengthProperty, GetHeroStrength(node));
                return;
            }
        }

        static DependencyObject? Up(DependencyObject child) =>
            (child is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(child) : null) ?? LogicalTreeHelper.GetParent(child);
    }

    private void Leave()
    {
        if (_host is not null && Banners.TryGetValue(_host, out var banners))
        {
            banners.Remove(this);
        }

        _host = null;
    }

    /// <summary>
    /// The page's hero changed. A hidden banner keeps its art and shows the new hero when it comes into view. A shown one
    /// waits for the page switch that follows in the same call (the window raises PageShown, which changes the hero,
    /// before PageSwitch shows the page): the page that leaves takes no input from then on and keeps its hero while it
    /// fades out; a page that stays (Standard to Wild) cross-fades to the new one.
    /// </summary>
    private void HeroChanged()
    {
        if (_swap is null || !IsVisible)
        {
            return;
        }

        var turn = ++_heroTurn;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (turn == _heroTurn && IsVisible && IsHitTestVisible)
            {
                Present(animate: true);
            }
        });
    }

    /// <summary>The page's hero in the art box (null: the box is gone and the banner is a plain card with a dark floor).</summary>
    private void Present(bool animate)
    {
        var hero = GetHero(this);
        if (_art is not null)
        {
            _art.Visibility = hero is null ? Visibility.Collapsed : Visibility.Visible;
        }

        _moving = animate;
        _swap?.Show(hero);
    }

    /// <summary>
    /// A title or subtitle that changes on the shown page (the format of Standard / Wild, a renamed deck) is told to a
    /// screen reader that already read the banner (QA N2 of P1); no peer yet, nobody has read it.
    /// </summary>
    private void Announce(AutomationProperty property, DependencyPropertyChangedEventArgs e) =>
        UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(property, e.OldValue as string ?? string.Empty, e.NewValue as string ?? string.Empty);

    /// <summary>
    /// The page's controls in the actions (Solo / Duos, the deck's buttons) and an element subtitle are the banner's
    /// logical children, as a header is a HeaderedContentControl's: the window and tests find them by the logical tree.
    /// </summary>
    protected override IEnumerator LogicalChildren
    {
        get
        {
            var children = new List<object>();
            for (var content = base.LogicalChildren; content?.MoveNext() == true;)
            {
                children.Add(content.Current);
            }

            children.AddRange(new[] { Actions, Subtitle }.OfType<DependencyObject>());
            return children.GetEnumerator();
        }
    }

    private void Adopt(object? old, object? value)
    {
        if (old is DependencyObject gone)
        {
            RemoveLogicalChild(gone);
        }

        if (value is DependencyObject child)
        {
            AddLogicalChild(child);
        }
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

        /// <summary>The subtitle line, read after the title; an element in its place has its own peer.</summary>
        protected override string GetHelpTextCore() =>
            base.GetHelpTextCore() is { Length: > 0 } help ? help : owner.Subtitle as string ?? string.Empty;

        protected override AutomationHeadingLevel GetHeadingLevelCore() =>
            base.GetHeadingLevelCore() is var level and not AutomationHeadingLevel.None ? level : AutomationHeadingLevel.Level1;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }
}

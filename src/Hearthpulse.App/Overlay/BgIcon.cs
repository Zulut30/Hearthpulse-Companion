using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core.Localization;
using Path = System.Windows.Shapes.Path;

namespace Hearthpulse.App.Overlay;

/// <summary>The path data of <see cref="BgIconSet"/>, parsed once per path and frozen: every icon shares them.</summary>
public static class BgIcons
{
    private static readonly ConcurrentDictionary<string, Geometry> Parsed = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, ImageSource> Pictures = new(StringComparer.Ordinal);

    public static Geometry Parse(string data) => Parsed.GetOrAdd(data, static d =>
    {
        var geometry = Geometry.Parse(d);
        geometry.Freeze();
        return geometry;
    });

    /// <summary>A picture of Assets/BgIcons (<see cref="BgIconShape.Picture"/>, <see cref="BgIconSet.TierPicture"/>), decoded once and frozen.</summary>
    public static ImageSource Picture(string name) => Pictures.GetOrAdd(name, static n =>
    {
        var image = new BitmapImage(new Uri($"pack://application:,,,/Hearthpulse;component/Assets/BgIcons/{n}.png"));
        image.Freeze();
        return image;
    });

    /// <summary>Gives <paramref name="element"/> its automation name unless the markup set one of its own.</summary>
    internal static void Label(FrameworkElement element, ref string own, string name)
    {
        var current = AutomationProperties.GetName(element);
        if (string.IsNullOrEmpty(current) || string.Equals(current, own, StringComparison.Ordinal))
        {
            element.SetCurrentValue(AutomationProperties.NameProperty, name);
        }

        own = name;
    }

    /// <summary>
    /// Rebuilds <paramref name="element"/>'s words (its name, a ribbon) when the interface language switches, while it is
    /// in a window. WPF may raise Loaded again without an Unloaded in between: one subscription at most, or the app-wide
    /// event keeps a closed window.
    /// </summary>
    internal static void FollowLanguage(FrameworkElement element, Action rebuild)
    {
        element.Loaded += (_, _) =>
        {
            Loc.Instance.LanguageChanged -= rebuild;
            Loc.Instance.LanguageChanged += rebuild;
        };
        element.Unloaded += (_, _) => Loc.Instance.LanguageChanged -= rebuild;
    }

    /// <summary>
    /// An icon is one picture for UI Automation: the parts it is drawn from stay out of the tree, and an icon that draws
    /// nothing (an unknown key, a medal with no data) has no name and is no element of it.
    /// </summary>
    internal sealed class ImagePeer(FrameworkElement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => Owner.GetType().Name;

        protected override List<AutomationPeer>? GetChildrenCore() => null;

        protected override bool IsContentElementCore() => Named;

        protected override bool IsControlElementCore() => Named;

        private bool Named => !string.IsNullOrEmpty(AutomationProperties.GetName(Owner));
    }
}

/// <summary>
/// A Battlegrounds icon (task K6): a tribe's picture from the game (a tribe without one in the theme's gold,
/// <see cref="GoldGlyph"/>), a keyword's mark in the game's colour, or the tavern tier's shield with its number
/// (<see cref="TavernTierShield"/>). Set exactly one of <see cref="Tribe"/>, <see cref="Keyword"/> and
/// <see cref="Tier"/>; an unknown key draws nothing and takes no room. <see cref="Muted"/> is a tribe missing from the
/// lobby: the icon at 45 % under a stroke. The icon names itself for UI Automation. Same as the Avalonia BgIcon.
/// </summary>
public sealed class BgIcon : Decorator
{
    public static readonly DependencyProperty TribeProperty = Register(nameof(Tribe), typeof(string), null);

    public static readonly DependencyProperty KeywordProperty = Register(nameof(Keyword), typeof(string), null);

    public static readonly DependencyProperty TierProperty = Register(nameof(Tier), typeof(int), 0);

    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), typeof(double), 18.0);

    public static readonly DependencyProperty MutedProperty = Register(nameof(Muted), typeof(bool), false);

    private string _ownName = string.Empty;

    public BgIcon() => BgIcons.FollowLanguage(this, Build);

    /// <summary>A tribe (<c>Races.ById</c> name, <see cref="BgIconSet.Mixed"/> or ALL).</summary>
    public string? Tribe { get => (string?)GetValue(TribeProperty); set => SetValue(TribeProperty, value); }

    /// <summary>A keyword (TAUNT, DIVINE_SHIELD, POISONOUS, VENOMOUS, REBORN, WINDFURY, MEGA_WINDFURY, STEALTH).</summary>
    public string? Keyword { get => (string?)GetValue(KeywordProperty); set => SetValue(KeywordProperty, value); }

    /// <summary>A tavern tier, 1 to 7 (0: none).</summary>
    public int Tier { get => (int)GetValue(TierProperty); set => SetValue(TierProperty, value); }

    /// <summary>The icon's side in units (the shield's height; <see cref="BgIconSet.TierWidth"/> is its width).</summary>
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>A tribe missing from the lobby.</summary>
    public bool Muted { get => (bool)GetValue(MutedProperty); set => SetValue(MutedProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(BgIcon), new FrameworkPropertyMetadata(fallback, (d, _) => ((BgIcon)d).Build()));

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

    // Transparent, not empty: a tooltip on the icon takes the mouse over its whole box, between the strokes too. An icon
    // that draws nothing takes no mouse.
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Child is not null)
        {
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        }
    }

    private void Build()
    {
        var size = Size > 0 ? Size : 18;
        FrameworkElement? icon = null;
        var name = string.Empty;
        if (BgIconSet.Tribe(Tribe) is { } tribe)
        {
            icon = tribe switch
            {
                { Picture: { } picture } => Pictured(picture, size),
                { PathData: { } glyph } => new GoldGlyph { Glyph = BgIcons.Parse(glyph), Width = size, Height = size },
                _ => Mdi(tribe, size),
            };
            name = BgIconSet.Name("tribe", Tribe!);
        }
        else if (BgIconSet.Keyword(Keyword) is { PathData: { } mark } keyword)
        {
            var path = new Path { Data = BgIcons.Parse(mark), Width = 24, Height = 24 };
            path.SetResourceReference(Shape.FillProperty, keyword.BrushKey);
            icon = new Viewbox { Width = size, Height = size, Child = path };
            name = BgIconSet.Name("keyword", Keyword!);
        }
        else if (BgIconSet.IsTier(Tier))
        {
            icon = new TavernTierShield { Tier = Tier, Width = BgIconSet.TierWidth(size), Height = size };
            name = BgIconSet.Name("tier", Tier.ToString(CultureInfo.InvariantCulture));
        }

        Child = icon is not null && Muted ? Struck(icon) : icon;
        InvalidateVisual();
        BgIcons.Label(this, ref _ownName, name);
    }

    private static Image Pictured(string picture, double size)
    {
        var image = new Image { Source = BgIcons.Picture(picture), Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private static TextBlock Mdi(BgIconShape shape, double size)
    {
        var text = new TextBlock
        {
            Text = shape.MdiGlyph,
            FontSize = size,
            Width = size,
            Height = size,
            LineHeight = size,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextAlignment = TextAlignment.Center,
        };
        TextOptions.SetTextRenderingMode(text, TextRenderingMode.Grayscale);
        text.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        text.SetResourceReference(TextBlock.ForegroundProperty, shape.BrushKey);
        return text;
    }

    /// <summary>The icon at 45 % with a stroke from its top right to its bottom left corner.</summary>
    private static Grid Struck(FrameworkElement icon)
    {
        icon.Opacity = BgIconSet.MutedOpacity;
        var stroke = new Line
        {
            X1 = icon.Width,
            Y1 = 0,
            X2 = 0,
            Y2 = icon.Height,
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        stroke.SetResourceReference(Shape.StrokeProperty, "Muted");
        return new Grid { Width = icon.Width, Height = icon.Height, Children = { icon, stroke } };
    }
}

/// <summary>
/// The tavern tier as the game shows it on a Battlegrounds card: its shield (<see cref="BgIconSet.TierPicture"/>) with the
/// tier's number on the plate, white in a dark outline like the game's numbers, so it reads on the magenta in every theme.
/// The shield fills the control; <see cref="BgIcon"/> gives it <see cref="BgIconSet.TierWidth"/>. Same as the Avalonia one.
/// </summary>
public sealed class TavernTierShield : FrameworkElement
{
    public static readonly DependencyProperty TierProperty = DependencyProperty.Register(
        nameof(Tier), typeof(int), typeof(TavernTierShield), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public TavernTierShield() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

    /// <summary>The tier the number shows; outside 1 to <see cref="BgIconSet.MaxTier"/> the shield is blank.</summary>
    public int Tier { get => (int)GetValue(TierProperty); set => SetValue(TierProperty, value); }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var height = ActualHeight;
        if (height <= 0)
        {
            return;
        }

        drawingContext.DrawImage(BgIcons.Picture(BgIconSet.TierPicture), new Rect(RenderSize));
        if (!BgIconSet.IsTier(Tier))
        {
            return;
        }

        var family = TryFindResource("DisplayFont") as FontFamily ?? TextFont.Family;
        var digit = new FormattedText(Tier.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), height * BgIconSet.TierNumberSize, Brushes.White,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var glyphs = digit.BuildGeometry(new Point((ActualWidth - digit.Width) / 2, (height * BgIconSet.TierNumberMiddle) - (digit.Height / 2)));

        // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
        var pen = new Pen(Brushes.Black, Math.Max(1.5, height * 0.1)) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        drawingContext.DrawGeometry(null, pen, glyphs);
        drawingContext.DrawGeometry(Brushes.White, null, glyphs);
    }
}

/// <summary>
/// A tribe on a round plate (design section 1.1): <see cref="Size"/> 28 in the bar, 40 in the hub, 28 at the leaderboard; a
/// tribe's picture fills the plate inside its rim (a glyph: 16 and 18). <see cref="Missing"/>: not in the lobby (faint rim,
/// faded picture under a red cross, <see cref="BgIconSet.AbsentCross"/>); <see cref="Guessed"/>: seen in the tavern, not
/// confirmed (dashed rim). An unknown tribe draws nothing. Same as the Avalonia TribeMedallion.
/// </summary>
public sealed class TribeMedallion : Decorator
{
    public static readonly DependencyProperty TribeProperty = Register(nameof(Tribe), typeof(string), null);

    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), typeof(double), 24.0);

    public static readonly DependencyProperty MissingProperty = Register(nameof(Missing), typeof(bool), false);

    public static readonly DependencyProperty GuessedProperty = Register(nameof(Guessed), typeof(bool), false);

    private readonly BgIcon _glyph = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Path _crossShade = Cross("Bg");
    private readonly Path _cross = Cross("Negative");
    private string _ownName = string.Empty;

    public TribeMedallion()
    {
        Child = new Grid { Children = { _glyph, _crossShade, _cross } };
        Build();
        BgIcons.FollowLanguage(this, Build);
    }

    public string? Tribe { get => (string?)GetValue(TribeProperty); set => SetValue(TribeProperty, value); }

    /// <summary>The plate's diameter in units.</summary>
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>The tribe is not in this lobby.</summary>
    public bool Missing { get => (bool)GetValue(MissingProperty); set => SetValue(MissingProperty, value); }

    /// <summary>The lobby's tribes were guessed from the tavern and are not confirmed yet.</summary>
    public bool Guessed { get => (bool)GetValue(GuessedProperty); set => SetValue(GuessedProperty, value); }

    private bool Shown => BgIconSet.Tribe(Tribe) is not null && Size > 0;

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(TribeMedallion), new FrameworkPropertyMetadata(
            fallback, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((TribeMedallion)d).Build()));

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

    private static Path Cross(string brushKey)
    {
        var path = new Path
        {
            Data = BgIcons.Parse(BgIconSet.AbsentCross),
            Stretch = Stretch.Fill,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            IsHitTestVisible = false,
        };
        path.SetResourceReference(Shape.StrokeProperty, brushKey);
        return path;
    }

    private void Build()
    {
        _glyph.Tribe = Tribe;
        _glyph.Size = BgIconSet.MedallionIcon(Tribe, Size);
        _glyph.Opacity = Missing ? BgIconSet.AbsentOpacity : 1;
        var width = Math.Max(2, Size * BgIconSet.AbsentCrossWidth);
        // The dark stroke under the red one keeps the cross readable over bright tribe art.
        foreach (var (path, stroke) in new[] { (_crossShade, width + 2), (_cross, width) })
        {
            path.Visibility = Missing ? Visibility.Visible : Visibility.Collapsed;
            path.Margin = new Thickness((Size * BgIconSet.AbsentCrossInset) + ((width + 2 - stroke) / 2));
            path.StrokeThickness = stroke;
        }

        var name = Shown ? BgIconSet.Name("tribe", Tribe!) : string.Empty;
        if (name.Length > 0 && (Missing || Guessed))
        {
            name = Loc.F(Missing ? "Overlay.BgIcon.Missing" : "Overlay.BgIcon.Guessed", name);
        }

        BgIcons.Label(this, ref _ownName, name);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        // The plate's own box: the cross stretches to it, so it never takes the room a panel offers.
        base.MeasureOverride(new Size(Size, Size));
        return Shown ? new Size(Size, Size) : default;
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        // The picture and the cross keep the plate's square, centred where OnRender draws the plate: a cell taller or
        // wider than the plate (a stretched row) no longer stretches the cross or shifts the picture off the rim.
        Child?.Arrange(new Rect((arrangeSize.Width - Size) / 2, (arrangeSize.Height - Size) / 2, Size, Size));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (!Shown)
        {
            return;
        }

        var rim = new Pen(TryFindResource(Missing ? "OverlayBorder" : "GoldTrim") as Brush, 1);
        if (Guessed)
        {
            rim.DashStyle = new DashStyle([2, 2], 0);
        }

        var radius = (Size / 2) - 0.5;
        drawingContext.DrawEllipse(TryFindResource("OverlayBadgeShade") as Brush, rim, new Point(ActualWidth / 2, ActualHeight / 2), radius, radius);
    }
}

/// <summary>
/// The tier medal (design section 1.3): the letter on a tier-coloured cookie over a capsule with the average place;
/// Small is the cookie alone. No <see cref="Letter"/>: a grey cookie with a dash and <see cref="Value"/> as a muted note
/// ("not enough data"). <see cref="Best"/>: the "best pick" ribbon, gold edge and halo. Same as the Avalonia TierMark.
/// </summary>
public sealed class TierMark : Decorator
{
    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), typeof(TierMarkSize), TierMarkSize.Medium);

    public static readonly DependencyProperty LetterProperty = Register(nameof(Letter), typeof(string), null);

    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), typeof(string), null);

    public static readonly DependencyProperty BestProperty = Register(nameof(Best), typeof(bool), false);

    public static readonly DependencyProperty DimmedProperty = Register(nameof(Dimmed), typeof(bool), false);

    /// <summary>The opacity of a <see cref="Dimmed"/> letter's circle.</summary>
    public const double DimmedOpacity = 0.6;

    private string _ownName = string.Empty;

    public TierMark()
    {
        Build();
        BgIcons.FollowLanguage(this, Build);
    }

    public TierMarkSize Size { get => (TierMarkSize)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>S, A, B, C or D; empty when there is no tier to show.</summary>
    public string? Letter { get => (string?)GetValue(LetterProperty); set => SetValue(LetterProperty, value); }

    /// <summary>The average place ("3,62"), or the note that stands for it ("not enough data").</summary>
    public string? Value { get => (string?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>The best pick of "Mark the best".</summary>
    public bool Best { get => (bool)GetValue(BestProperty); set => SetValue(BestProperty, value); }

    /// <summary>A rough letter: the letter's circle at 60 %, the capsule and its number left whole so the number still reads.</summary>
    public bool Dimmed { get => (bool)GetValue(DimmedProperty); set => SetValue(DimmedProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? fallback) =>
        DependencyProperty.Register(name, type, typeof(TierMark), new FrameworkPropertyMetadata(fallback, (d, _) => ((TierMark)d).Build()));

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

    private void Build()
    {
        var size = BgIconSet.Mark(Size);
        var graded = !string.IsNullOrEmpty(Letter);
        // Transparent, not empty: a tooltip on the mark takes the mouse over its whole box.
        var root = new Grid { Background = Brushes.Transparent };
        if (size.CapsuleWidth > 0)
        {
            if (Best)
            {
                var halo = new Ellipse
                {
                    Width = size.Medal * 1.6,
                    Height = size.Medal * 1.6,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(-size.Medal * 0.3, -size.Medal, 0, -size.Medal),
                    IsHitTestVisible = false,
                };
                halo.SetResourceReference(Shape.FillProperty, "BestHalo");
                root.Children.Add(halo);
            }

            root.Children.Add(Capsule(size, graded));
        }

        var medal = Medal(size, graded);
        if (Dimmed)
        {
            // An opaque disc of the capsule's own fill under the faded circle: the capsule's edge must not show through it.
            var backing = new Scallop
            {
                Lobes = 9,
                Depth = 0.1,
                Width = size.Medal,
                Height = size.Medal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            };
            backing.SetResourceReference(Scallop.FillProperty, "OverlayPanelSolid");
            root.Children.Add(backing);
            medal.Opacity = DimmedOpacity;
        }

        root.Children.Add(medal);
        Child = root;
        var name = graded ? Loc.F("Overlay.BgIcon.Mark", Letter, Value ?? string.Empty)
            : string.IsNullOrEmpty(Value) ? string.Empty : Loc.F("Overlay.BgIcon.MarkNoData", Value);
        BgIcons.Label(this, ref _ownName, name);
    }

    private Grid Capsule(TierMarkMetrics size, bool graded)
    {
        var value = new TextBlock { Text = Value, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (graded)
        {
            value.FontWeight = FontWeights.ExtraBold;
            System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            value.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
            value.SetResourceReference(TextBlock.FontSizeProperty, size.NumberSize);
            value.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        }
        else
        {
            value.SetResourceReference(TextBlock.FontSizeProperty, size.NoteSize);
            value.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        }

        var capsule = new Border
        {
            MinWidth = size.CapsuleWidth,
            Height = size.CapsuleHeight,
            CornerRadius = new CornerRadius(size.CapsuleHeight / 2),
            BorderThickness = new Thickness(Best ? 1.5 : 1),
            Padding = new Thickness(size.PadLeft, 0, size.PadRight, 0),
            Child = value,
        };
        capsule.SetResourceReference(Border.BackgroundProperty, "OverlayPanelSolid");
        capsule.SetResourceReference(Border.BorderBrushProperty, Best ? "BestEdge" : "OverlayBorder");
        var host = new Grid
        {
            Margin = new Thickness(size.CapsuleLeft, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { capsule },
        };
        if (Best)
        {
            host.Children.Add(Ribbon());
        }

        return host;
    }

    /// <summary>"Best pick" over the middle of the capsule's top edge, as on the hero pick badge.</summary>
    private static Border Ribbon()
    {
        var star = new TextBlock { Text = "\U000F0AE2", Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        star.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        star.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeLabel");
        star.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
        var text = new TextBlock { Text = Loc.T("Overlay.Badge.BestPick"), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeLabel");
        text.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
        var ribbon = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -12, 0, 0),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 0, 8, 0),
            IsHitTestVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { star, text } },
        };
        ribbon.SetResourceReference(Border.BackgroundProperty, "PrimaryFill");
        return ribbon;
    }

    private Grid Medal(TierMarkMetrics size, bool graded)
    {
        var cookie = new Scallop { Lobes = 9, Depth = 0.1 };
        cookie.SetResourceReference(Scallop.FillProperty, graded ? DisplayRules.BrushKey(Letter) : "Surface4");
        var letter = new TextBlock
        {
            Text = graded ? Letter : "–",
            FontWeight = size.CapsuleWidth > 0 ? FontWeights.ExtraBold : FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        letter.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        letter.SetResourceReference(TextBlock.FontSizeProperty, size.LetterSize);
        letter.SetResourceReference(TextBlock.ForegroundProperty, graded ? "Ink" : "Muted");
        return new Grid
        {
            Width = size.Medal,
            Height = size.Medal,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { cookie, letter },
        };
    }
}

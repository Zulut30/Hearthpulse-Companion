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
    private static readonly ConcurrentDictionary<string, ImageBrush> Faces = new(StringComparer.Ordinal);

    public static Geometry Parse(string data) => Parsed.GetOrAdd(data, static d =>
    {
        var geometry = Geometry.Parse(d);
        geometry.Freeze();
        return geometry;
    });

    /// <summary>A picture of Assets/BgIcons (<see cref="TribeEmblemShape.Picture"/>, <see cref="BgIconSet.TierPicture"/>), decoded once and frozen.</summary>
    public static ImageSource Picture(string name) => Pictures.GetOrAdd(name, static n =>
    {
        var image = new BitmapImage(new Uri($"pack://application:,,,/Hearthpulse;component/Assets/BgIcons/{n}.png"));
        image.Freeze();
        return image;
    });

    /// <summary>
    /// The one way a tribe's emblem is drawn (<see cref="TribeMedallion"/>, the child of a tribe's <see cref="BgIcon"/> too):
    /// around <paramref name="centre"/>, <paramref name="size"/> across - the disc, the face (the picture filling the disc,
    /// or the symbol fitted by its bounds), the rim over the picture's edge, dashed when <paramref name="dashed"/>.
    /// Brushes come from <paramref name="owner"/>'s resources. Same as the Avalonia BgIcons.DrawEmblem.
    /// </summary>
    internal static void DrawEmblem(FrameworkElement owner, DrawingContext drawingContext, TribeEmblemShape shape, Point centre, double size, bool dashed = false)
    {
        var emblem = BgIconSet.Emblem(size);
        drawingContext.DrawEllipse(owner.TryFindResource(shape.Picture is null ? shape.DiscKey : BgIconSet.PlateKey) as Brush, null, centre, emblem.Radius, emblem.Radius);
        if (shape.Picture is { } picture)
        {
            drawingContext.DrawEllipse(Face(picture), null, centre, emblem.Radius, emblem.Radius);
        }
        else
        {
            var symbol = Parse(shape.Symbol);
            var bounds = symbol.Bounds;
            var (scale, x, y) = BgIconSet.PlaceSymbol(bounds.X, bounds.Y, bounds.Width, bounds.Height, emblem.SymbolSide, centre.X, centre.Y);
            drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
            drawingContext.DrawGeometry(owner.TryFindResource(BgIconSet.SymbolKey) as Brush, null, symbol);
            drawingContext.Pop();
        }

        var rim = new Pen(owner.TryFindResource(BgIconSet.RimKey) as Brush, emblem.Rim);
        if (dashed)
        {
            rim.DashStyle = new DashStyle([2, 2], 0);
        }

        drawingContext.DrawEllipse(null, rim, centre, emblem.Radius, emblem.Radius);
    }

    /// <summary>An emblem picture stretched over the disc it fills, one frozen brush per picture.</summary>
    internal static ImageBrush Face(string picture) => Faces.GetOrAdd(picture, static n =>
    {
        var brush = new ImageBrush(Picture(n)) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    });

    /// <summary>
    /// The red cross over a tribe the lobby lacks, corner to corner (<see cref="BgIconSet.AbsentCrossReach"/>) around the
    /// emblem's <paramref name="centre"/>, on a dark stroke 2 units wider.
    /// </summary>
    internal static void DrawAbsentCross(FrameworkElement owner, DrawingContext drawingContext, Point centre, double size)
    {
        var width = BgIconSet.AbsentCrossStroke(size);
        var reach = BgIconSet.AbsentCrossReach(size);
        foreach (var (key, stroke) in new[] { ("Bg", width + 2), ("Negative", width) })
        {
            var pen = new Pen(owner.TryFindResource(key) as Brush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            drawingContext.DrawLine(pen, new Point(centre.X - reach, centre.Y - reach), new Point(centre.X + reach, centre.Y + reach));
            drawingContext.DrawLine(pen, new Point(centre.X + reach, centre.Y - reach), new Point(centre.X - reach, centre.Y + reach));
        }
    }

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
/// A Battlegrounds icon (task K6): a tribe's emblem (<see cref="TribeMedallion"/>), a keyword's mark in the game's colour,
/// or the tavern tier's shield with its number
/// (<see cref="TavernTierShield"/>). Set exactly one of <see cref="Tribe"/>, <see cref="Keyword"/> and
/// <see cref="Tier"/>; an unknown key draws nothing and takes no room. <see cref="Muted"/> is a tribe missing from the
/// lobby, drawn as <see cref="TribeMedallion.Missing"/>. The icon names itself for UI Automation. Same as the Avalonia BgIcon.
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

    /// <summary>A tribe missing from the lobby: the emblem faded under the red cross, as <see cref="TribeMedallion.Missing"/>.</summary>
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
        if (BgIconSet.Tribe(Tribe) is not null)
        {
            icon = new TribeMedallion { Tribe = Tribe, Size = size, Missing = Muted };
            name = BgIconSet.Name("tribe", Tribe!);
        }
        else if (BgIconSet.Keyword(Keyword) is { } keyword)
        {
            var path = new Path { Data = BgIcons.Parse(keyword.PathData), Width = 24, Height = 24 };
            path.SetResourceReference(Shape.FillProperty, keyword.BrushKey);
            icon = new Viewbox { Width = size, Height = size, Child = path };
            name = BgIconSet.Name("keyword", Keyword!);
        }
        else if (BgIconSet.IsTier(Tier))
        {
            icon = new TavernTierShield { Tier = Tier, Width = BgIconSet.TierWidth(size), Height = size };
            name = BgIconSet.Name("tier", Tier.ToString(CultureInfo.InvariantCulture));
        }

        Child = icon;
        InvalidateVisual();
        BgIcons.Label(this, ref _ownName, name);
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

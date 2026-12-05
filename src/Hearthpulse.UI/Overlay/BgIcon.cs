using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Path = Avalonia.Controls.Shapes.Path;

namespace Hearthpulse.UI.Overlay;

/// <summary>The path data of <see cref="BgIconSet"/>, parsed once per path: every icon shares them (UI thread).</summary>
public static class BgIcons
{
    private static readonly ConcurrentDictionary<string, Geometry> Parsed = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Bitmap> Pictures = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, ImageBrush> Faces = new(StringComparer.Ordinal);

    public static Geometry Parse(string data) => Parsed.GetOrAdd(data, static d => StreamGeometry.Parse(d));

    /// <summary>A picture of Assets/BgIcons (<see cref="TribeEmblemShape.Picture"/>, <see cref="BgIconSet.TierPicture"/>), decoded once.</summary>
    public static Bitmap Picture(string name) =>
        Pictures.GetOrAdd(name, static n => new Bitmap(AssetLoader.Open(new Uri($"avares://Hearthpulse.UI/Assets/BgIcons/{n}.png"))));

    /// <summary>The theme's font family or size under <paramref name="key"/>.</summary>
    internal static T? Resource<T>(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is T found ? found : default;

    internal static double FontSize(string key) => Resource<double>(key) is var size and > 0 ? size : 12;

    /// <summary>
    /// The one way a tribe's emblem is drawn (<see cref="TribeMedallion"/>, the child of a tribe's <see cref="BgIcon"/> too):
    /// around <paramref name="centre"/>, <paramref name="size"/> across - the disc, the face (the picture filling the disc,
    /// or the symbol fitted by its bounds), the rim over the picture's edge, dashed when <paramref name="dashed"/>.
    /// Same as the WPF BgIcons.DrawEmblem.
    /// </summary>
    internal static void DrawEmblem(DrawingContext context, TribeEmblemShape shape, Point centre, double size, bool dashed = false)
    {
        var emblem = BgIconSet.Emblem(size);
        context.DrawEllipse(ThemeBrushes.Get(shape.Picture is null ? shape.DiscKey : BgIconSet.PlateKey), null, centre, emblem.Radius, emblem.Radius);
        if (shape.Picture is { } picture)
        {
            context.DrawEllipse(Face(picture), null, centre, emblem.Radius, emblem.Radius);
        }
        else
        {
            var symbol = Parse(shape.Symbol);
            var bounds = symbol.Bounds;
            var (scale, x, y) = BgIconSet.PlaceSymbol(bounds.X, bounds.Y, bounds.Width, bounds.Height, emblem.SymbolSide, centre.X, centre.Y);
            using (context.PushTransform(new Matrix(scale, 0, 0, scale, x, y)))
            {
                context.DrawGeometry(ThemeBrushes.Get(BgIconSet.SymbolKey), null, symbol);
            }
        }

        var rim = new Pen(ThemeBrushes.Get(BgIconSet.RimKey), emblem.Rim, dashed ? new DashStyle([2, 2], 0) : null);
        context.DrawEllipse(null, rim, centre, emblem.Radius, emblem.Radius);
    }

    /// <summary>An emblem picture stretched over the disc it fills, one brush per picture (UI thread).</summary>
    internal static ImageBrush Face(string picture) => Faces.GetOrAdd(picture, static n => new ImageBrush(Picture(n)) { Stretch = Stretch.Fill });

    /// <summary>
    /// The red cross over a tribe the lobby lacks, corner to corner (<see cref="BgIconSet.AbsentCrossReach"/>) around the
    /// emblem's <paramref name="centre"/>, on a dark stroke 2 units wider.
    /// </summary>
    internal static void DrawAbsentCross(DrawingContext context, Point centre, double size)
    {
        var width = BgIconSet.AbsentCrossStroke(size);
        var reach = BgIconSet.AbsentCrossReach(size);
        foreach (var (key, stroke) in new[] { ("Bg", width + 2), ("Negative", width) })
        {
            var pen = new Pen(ThemeBrushes.Get(key), stroke, lineCap: PenLineCap.Round);
            context.DrawLine(pen, new Point(centre.X - reach, centre.Y - reach), new Point(centre.X + reach, centre.Y + reach));
            context.DrawLine(pen, new Point(centre.X + reach, centre.Y - reach), new Point(centre.X - reach, centre.Y + reach));
        }
    }

    /// <summary>Gives <paramref name="element"/> its automation name unless the markup set one of its own.</summary>
    internal static void Label(Control element, ref string own, string name)
    {
        var current = AutomationProperties.GetName(element);
        if (string.IsNullOrEmpty(current) || string.Equals(current, own, StringComparison.Ordinal))
        {
            element.SetCurrentValue(AutomationProperties.NameProperty, name);
        }

        own = name;
    }

    /// <summary>
    /// An icon is one picture for UI Automation: the parts it is drawn from stay out of the tree, and an icon that draws
    /// nothing (an unknown key, a medal with no data) has no name and is no element of it.
    /// </summary>
    internal sealed class ImagePeer(Control owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => Owner.GetType().Name;

        protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => null;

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
/// lobby, drawn as <see cref="TribeMedallion.Missing"/>. The icon names itself for UI Automation. Same as the WPF BgIcon.
/// </summary>
public sealed class BgIcon : Decorator
{
    public static readonly StyledProperty<string?> TribeProperty = AvaloniaProperty.Register<BgIcon, string?>(nameof(Tribe));

    public static readonly StyledProperty<string?> KeywordProperty = AvaloniaProperty.Register<BgIcon, string?>(nameof(Keyword));

    public static readonly StyledProperty<int> TierProperty = AvaloniaProperty.Register<BgIcon, int>(nameof(Tier));

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<BgIcon, double>(nameof(Size), 18);

    public static readonly StyledProperty<bool> MutedProperty = AvaloniaProperty.Register<BgIcon, bool>(nameof(Muted));

    private string _ownName = string.Empty;

    /// <summary>A tribe (<c>Races.ById</c> name, <see cref="BgIconSet.Mixed"/> or ALL).</summary>
    public string? Tribe { get => GetValue(TribeProperty); set => SetValue(TribeProperty, value); }

    /// <summary>A keyword (TAUNT, DIVINE_SHIELD, POISONOUS, VENOMOUS, REBORN, WINDFURY, MEGA_WINDFURY, STEALTH).</summary>
    public string? Keyword { get => GetValue(KeywordProperty); set => SetValue(KeywordProperty, value); }

    /// <summary>A tavern tier, 1 to 7 (0: none).</summary>
    public int Tier { get => GetValue(TierProperty); set => SetValue(TierProperty, value); }

    /// <summary>The icon's side in units (the shield's height; <see cref="BgIconSet.TierWidth"/> is its width).</summary>
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>A tribe missing from the lobby: the emblem faded under the red cross, as <see cref="TribeMedallion.Missing"/>.</summary>
    public bool Muted { get => GetValue(MutedProperty); set => SetValue(MutedProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

    // Transparent, not empty: a tooltip on the icon takes the mouse over its whole box, between the strokes too. An icon
    // that draws nothing takes no mouse.
    public override void Render(DrawingContext context)
    {
        if (Child is not null)
        {
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        }
    }

    // The name comes from Loc when built: a language switch rebuilds it while the icon is in a window.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Loc.Instance.LanguageChanged += Build;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Loc.Instance.LanguageChanged -= Build;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TribeProperty || change.Property == KeywordProperty || change.Property == TierProperty
            || change.Property == SizeProperty || change.Property == MutedProperty)
        {
            Build();
        }
    }

    private void Build()
    {
        var size = Size > 0 ? Size : 18;
        Control? icon = null;
        var name = string.Empty;
        if (BgIconSet.Tribe(Tribe) is not null)
        {
            icon = new TribeMedallion { Tribe = Tribe, Size = size, Missing = Muted };
            name = BgIconSet.Name("tribe", Tribe!);
        }
        else if (BgIconSet.Keyword(Keyword) is { } keyword)
        {
            var path = new Path { Data = BgIcons.Parse(keyword.PathData), Width = 24, Height = 24, Fill = ThemeBrushes.Get(keyword.BrushKey) };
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
/// The shield fills the control; <see cref="BgIcon"/> gives it <see cref="BgIconSet.TierWidth"/>. Same as the WPF one.
/// </summary>
public sealed class TavernTierShield : Control
{
    public static readonly StyledProperty<int> TierProperty = AvaloniaProperty.Register<TavernTierShield, int>(nameof(Tier));

    static TavernTierShield()
    {
        AffectsRender<TavernTierShield>(TierProperty);
    }

    public TavernTierShield() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    /// <summary>The tier the number shows; outside 1 to <see cref="BgIconSet.MaxTier"/> the shield is blank.</summary>
    public int Tier { get => GetValue(TierProperty); set => SetValue(TierProperty, value); }

    public override void Render(DrawingContext context)
    {
        var height = Bounds.Height;
        if (height <= 0)
        {
            return;
        }

        context.DrawImage(BgIcons.Picture(BgIconSet.TierPicture), new Rect(Bounds.Size));
        if (!BgIconSet.IsTier(Tier))
        {
            return;
        }

        var family = this.TryFindResource("DisplayFont", ActualThemeVariant, out var value) && value is FontFamily found ? found : FontFamily.Default;
        var digit = new FormattedText(Tier.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, FontWeight.Bold), height * BgIconSet.TierNumberSize, Brushes.White);
        if (digit.BuildGeometry(new Point((Bounds.Width - digit.Width) / 2, (height * BgIconSet.TierNumberMiddle) - (digit.Height / 2))) is not { } glyphs)
        {
            return;
        }

        // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
        context.DrawGeometry(null, new Pen(Brushes.Black, Math.Max(1.5, height * 0.1), lineJoin: PenLineJoin.Round), glyphs);
        context.DrawGeometry(Brushes.White, null, glyphs);
    }
}

/// <summary>
/// The tier medal (design section 1.3): the letter on a tier-coloured cookie over a capsule with the average place;
/// Small is the cookie alone. No <see cref="Letter"/>: a grey cookie with a dash and <see cref="Value"/> as a muted note
/// ("not enough data"). <see cref="Best"/>: the "best pick" ribbon, gold edge and halo. Same as the WPF TierMark.
/// </summary>
public sealed class TierMark : Decorator
{
    public static readonly StyledProperty<TierMarkSize> SizeProperty = AvaloniaProperty.Register<TierMark, TierMarkSize>(nameof(Size), TierMarkSize.Medium);

    public static readonly StyledProperty<string?> LetterProperty = AvaloniaProperty.Register<TierMark, string?>(nameof(Letter));

    public static readonly StyledProperty<string?> ValueProperty = AvaloniaProperty.Register<TierMark, string?>(nameof(Value));

    public static readonly StyledProperty<bool> BestProperty = AvaloniaProperty.Register<TierMark, bool>(nameof(Best));

    public static readonly StyledProperty<bool> DimmedProperty = AvaloniaProperty.Register<TierMark, bool>(nameof(Dimmed));

    /// <summary>The opacity of a <see cref="Dimmed"/> letter's circle.</summary>
    public const double DimmedOpacity = 0.6;

    private string _ownName = string.Empty;

    public TierMark() => Build();

    public TierMarkSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>S, A, B, C or D; empty when there is no tier to show.</summary>
    public string? Letter { get => GetValue(LetterProperty); set => SetValue(LetterProperty, value); }

    /// <summary>The average place ("3,62"), or the note that stands for it ("not enough data").</summary>
    public string? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>The best pick of "Mark the best".</summary>
    public bool Best { get => GetValue(BestProperty); set => SetValue(BestProperty, value); }

    /// <summary>A rough letter: the letter's circle at 60 %, the capsule and its number left whole so the number still reads.</summary>
    public bool Dimmed { get => GetValue(DimmedProperty); set => SetValue(DimmedProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

    // The ribbon's words and the name come from Loc when built: a language switch rebuilds them while the mark is in a window.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Loc.Instance.LanguageChanged += Build;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Loc.Instance.LanguageChanged -= Build;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SizeProperty || change.Property == LetterProperty || change.Property == ValueProperty || change.Property == BestProperty || change.Property == DimmedProperty)
        {
            Build();
        }
    }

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
                root.Children.Add(new Ellipse
                {
                    Width = size.Medal * 1.6,
                    Height = size.Medal * 1.6,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(-size.Medal * 0.3, -size.Medal, 0, -size.Medal),
                    IsHitTestVisible = false,
                    Fill = ThemeBrushes.Get("BestHalo"),
                });
            }

            root.Children.Add(Capsule(size, graded));
        }

        var medal = Medal(size, graded);
        if (Dimmed)
        {
            // An opaque disc of the capsule's own fill under the faded circle: the capsule's edge must not show through it.
            root.Children.Add(new Scallop
            {
                Lobes = 9,
                Depth = 0.1,
                Width = size.Medal,
                Height = size.Medal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = ThemeBrushes.Get("OverlayPanelSolid"),
            });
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
            value.FontFamily = BgIcons.Resource<FontFamily>("DisplayFont") ?? FontFamily.Default;
            value.FontWeight = FontWeight.ExtraBold;
            value.FontSize = BgIcons.FontSize(size.NumberSize);
            value.FontFeatures = [new FontFeature { Tag = "tnum", Value = 1 }];
            value.Foreground = ThemeBrushes.Get("Text");
        }
        else
        {
            value.FontSize = BgIcons.FontSize(size.NoteSize);
            value.Foreground = ThemeBrushes.Get("Muted");
        }

        var capsule = new Border
        {
            MinWidth = size.CapsuleWidth,
            Height = size.CapsuleHeight,
            CornerRadius = new CornerRadius(size.CapsuleHeight / 2),
            BorderThickness = new Thickness(Best ? 1.5 : 1),
            Padding = new Thickness(size.PadLeft, 0, size.PadRight, 0),
            Background = ThemeBrushes.Get("OverlayPanelSolid"),
            BorderBrush = ThemeBrushes.Get(Best ? "BestEdge" : "OverlayBorder"),
            Child = value,
        };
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
        var onAccent = ThemeBrushes.Get("OnAccent");
        var label = BgIcons.FontSize("FontSizeLabel");
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -12, 0, 0),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 0, 8, 0),
            IsHitTestVisible = false,
            Background = ThemeBrushes.Get("PrimaryFill"),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock
                    {
                        Text = "\U000F0AE2", FontFamily = BgIcons.Resource<FontFamily>("IconFont") ?? FontFamily.Default, FontSize = label,
                        Foreground = onAccent, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
                    },
                    new TextBlock
                    {
                        Text = Loc.T("Overlay.Badge.BestPick"), FontSize = label, FontWeight = FontWeight.Bold, Foreground = onAccent,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                },
            },
        };
    }

    private Grid Medal(TierMarkMetrics size, bool graded) => new()
    {
        Width = size.Medal,
        Height = size.Medal,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            new Scallop { Lobes = 9, Depth = 0.1, Fill = ThemeBrushes.Get(graded ? DisplayRules.BrushKey(Letter) : "Surface4") },
            new TextBlock
            {
                Text = graded ? Letter : "–",
                FontFamily = BgIcons.Resource<FontFamily>("DisplayFont") ?? FontFamily.Default,
                FontSize = BgIcons.FontSize(size.LetterSize),
                FontWeight = size.CapsuleWidth > 0 ? FontWeight.ExtraBold : FontWeight.Bold,
                Foreground = ThemeBrushes.Get(graded ? "Ink" : "Muted"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        },
    };
}

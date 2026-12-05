using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;
using Path = Avalonia.Controls.Shapes.Path;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// A tribe's picture from the game, cut to the circle of the control's box (<see cref="BgIcons.DrawTribePicture"/>) and
/// drawn by the control itself, so it stays round and centred at any size and pixel offset. Same as the WPF one.
/// </summary>
public sealed class TribePicture : Control
{
    public static readonly StyledProperty<IImage?> SourceProperty = AvaloniaProperty.Register<TribePicture, IImage?>(nameof(Source));

    static TribePicture()
    {
        AffectsRender<TribePicture>(SourceProperty);
    }

    public TribePicture() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    public override void Render(DrawingContext context)
    {
        var radius = Math.Min(Bounds.Width, Bounds.Height) / 2;
        if (Source is { } source && radius > 0)
        {
            BgIcons.DrawTribePicture(context, source, new Point(Bounds.Width / 2, Bounds.Height / 2), radius);
        }
    }
}

/// <summary>
/// A tribe on a round plate (design section 1.1): <see cref="Size"/> 28 in the bar, 40 in the hub, 28 at the leaderboard; a
/// tribe's picture fills the plate up to its rim, drawn with plate and rim in one pass (a glyph: 16 and 18). <see cref="Missing"/>: not in the lobby (faint rim,
/// faded picture under a red cross, <see cref="BgIconSet.AbsentCross"/>); <see cref="Guessed"/>: seen in the tavern, not
/// confirmed (dashed rim). An unknown tribe draws nothing. Same as the WPF TribeMedallion.
/// </summary>
public sealed class TribeMedallion : Decorator
{
    public static readonly StyledProperty<string?> TribeProperty = AvaloniaProperty.Register<TribeMedallion, string?>(nameof(Tribe));

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<TribeMedallion, double>(nameof(Size), 24);

    public static readonly StyledProperty<bool> MissingProperty = AvaloniaProperty.Register<TribeMedallion, bool>(nameof(Missing));

    public static readonly StyledProperty<bool> GuessedProperty = AvaloniaProperty.Register<TribeMedallion, bool>(nameof(Guessed));

    private readonly BgIcon _glyph = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Path _crossShade = Cross("Bg");
    private readonly Path _cross = Cross("Negative");
    private string _ownName = string.Empty;

    static TribeMedallion()
    {
        AffectsMeasure<TribeMedallion>(TribeProperty, SizeProperty);
        AffectsRender<TribeMedallion>(TribeProperty, SizeProperty, MissingProperty, GuessedProperty);
    }

    public TribeMedallion()
    {
        Child = new Panel { Children = { _glyph, _crossShade, _cross } };
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
        Build();
    }

    public string? Tribe { get => GetValue(TribeProperty); set => SetValue(TribeProperty, value); }

    /// <summary>The plate's diameter in units.</summary>
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <summary>The tribe is not in this lobby.</summary>
    public bool Missing { get => GetValue(MissingProperty); set => SetValue(MissingProperty, value); }

    /// <summary>The lobby's tribes were guessed from the tavern and are not confirmed yet.</summary>
    public bool Guessed { get => GetValue(GuessedProperty); set => SetValue(GuessedProperty, value); }

    private bool Shown => BgIconSet.Tribe(Tribe) is not null && Size > 0;

    /// <summary>The tribe's picture the plate draws; null for a tribe drawn as a glyph, or none.</summary>
    internal IImage? Picture => BgIconSet.Tribe(Tribe)?.Picture is { } picture ? BgIcons.Picture(picture) : null;

    protected override AutomationPeer OnCreateAutomationPeer() => new BgIcons.ImagePeer(this);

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
        if (change.Property == TribeProperty || change.Property == SizeProperty || change.Property == MissingProperty || change.Property == GuessedProperty)
        {
            Build();
        }
    }

    private static Path Cross(string brushKey) => new()
    {
        Data = BgIcons.Parse(BgIconSet.AbsentCross),
        Stretch = Stretch.Fill,
        Stroke = ThemeBrushes.Get(brushKey),
        StrokeLineCap = PenLineCap.Round,
        IsHitTestVisible = false,
    };

    private void Build()
    {
        // A picture is drawn by the plate itself (Render); the child shows only a tribe without one.
        _glyph.Tribe = Picture is null ? Tribe : null;
        _glyph.Size = BgIconSet.MedallionGlyph(Size);
        _glyph.Opacity = Missing ? BgIconSet.AbsentOpacity : 1;
        var width = Math.Max(2, Size * BgIconSet.AbsentCrossWidth);
        // The dark stroke under the red one keeps the cross readable over bright tribe art.
        foreach (var (path, stroke) in new[] { (_crossShade, width + 2), (_cross, width) })
        {
            path.IsVisible = Missing;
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

    protected override Size MeasureOverride(Size availableSize)
    {
        // The plate's own box: the cross stretches to it, so it never takes the room a panel offers.
        base.MeasureOverride(new Size(Size, Size));
        return Shown ? new Size(Size, Size) : default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // The picture and the cross keep the plate's square, centred where Render draws the plate: a cell taller or wider
        // than the plate (a stretched row) no longer stretches the cross or shifts the picture off the rim.
        Child?.Arrange(new Rect((finalSize.Width - Size) / 2, (finalSize.Height - Size) / 2, Size, Size));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        if (!Shown)
        {
            return;
        }

        var rim = new Pen(ThemeBrushes.Get(Missing ? "OverlayBorder" : "GoldTrim"), 1, Guessed ? new DashStyle([2, 2], 0) : null);
        // Plate, picture and rim around one centre: the picture cannot drift off the rim, and the rim covers the cut.
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = BgIconSet.MedallionPictureRadius(Size);
        context.DrawEllipse(ThemeBrushes.Get("OverlayBadgeShade"), null, centre, radius, radius);
        if (Picture is { } picture)
        {
            using (context.PushOpacity(Missing ? BgIconSet.AbsentOpacity : 1))
            {
                BgIcons.DrawTribePicture(context, picture, centre, radius);
            }
        }

        context.DrawEllipse(null, rim, centre, radius, radius);
    }
}

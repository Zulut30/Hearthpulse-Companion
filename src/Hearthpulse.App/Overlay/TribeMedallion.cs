using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Hearthpulse.Core.Localization;
using Path = System.Windows.Shapes.Path;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// A tribe's picture from the game, cut to the circle of the element's box (<see cref="BgIcons.DrawTribePicture"/>) and
/// drawn by the element itself, so it stays round and centred at any size and pixel offset. Same as the Avalonia one.
/// </summary>
public sealed class TribePicture : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(TribePicture), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public TribePicture() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

    public ImageSource? Source { get => (ImageSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var radius = Math.Min(ActualWidth, ActualHeight) / 2;
        if (Source is { } source && radius > 0)
        {
            BgIcons.DrawTribePicture(drawingContext, source, new Point(ActualWidth / 2, ActualHeight / 2), radius);
        }
    }
}

/// <summary>
/// A tribe on a round plate (design section 1.1): <see cref="Size"/> 28 in the bar, 40 in the hub, 28 at the leaderboard; a
/// tribe's picture fills the plate up to its rim, drawn with plate and rim in one pass (a glyph: 16 and 18). <see cref="Missing"/>: not in the lobby (faint rim,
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
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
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

    /// <summary>The tribe's picture the plate draws; null for a tribe drawn as a glyph, or none.</summary>
    internal ImageSource? Picture => BgIconSet.Tribe(Tribe)?.Picture is { } picture ? BgIcons.Picture(picture) : null;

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
        // A picture is drawn by the plate itself (OnRender); the child shows only a tribe without one.
        _glyph.Tribe = Picture is null ? Tribe : null;
        _glyph.Size = BgIconSet.MedallionGlyph(Size);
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

        // Plate, picture and rim around one centre: the picture cannot drift off the rim, and the rim covers the cut.
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = BgIconSet.MedallionPictureRadius(Size);
        drawingContext.DrawEllipse(TryFindResource("OverlayBadgeShade") as Brush, null, centre, radius, radius);
        if (Picture is { } picture)
        {
            drawingContext.PushOpacity(Missing ? BgIconSet.AbsentOpacity : 1);
            BgIcons.DrawTribePicture(drawingContext, picture, centre, radius);
            drawingContext.Pop();
        }

        drawingContext.DrawEllipse(null, rim, centre, radius, radius);
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The whole chrome of a segment (the theme's <c>Segment</c> look) as one element: the chosen one's raised plate with
/// its lit top hairline, the hover tint and the padding around the label. The theme's template takes three Grids and
/// Borders for it; a filter bar of thirty segments is cheaper to build with one. The template animates
/// <see cref="HoverOpacity"/> and <see cref="PlateOpacity"/> as it animated the layers.
/// </summary>
public sealed class SegmentPlate : Border
{
    public static readonly DependencyProperty HoverBrushProperty = DependencyProperty.Register(
        nameof(HoverBrush), typeof(Brush), typeof(SegmentPlate), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HoverOpacityProperty = DependencyProperty.Register(
        nameof(HoverOpacity), typeof(double), typeof(SegmentPlate), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PlateBrushProperty = DependencyProperty.Register(
        nameof(PlateBrush), typeof(Brush), typeof(SegmentPlate), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PlateEdgeProperty = DependencyProperty.Register(
        nameof(PlateEdge), typeof(Brush), typeof(SegmentPlate), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PlateOpacityProperty = DependencyProperty.Register(
        nameof(PlateOpacity), typeof(double), typeof(SegmentPlate), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The plate's and the tint's corner radius (the theme's segment: 5, nested in the bar's 8).</summary>
    private const double Corner = 5;

    /// <summary>The hairline: 1 high on the plate's top edge, 6 in from each side, at half strength.</summary>
    private const double EdgeInset = 6;
    private const double EdgeStrength = 0.5;

    /// <summary>The tint under the pointer (the pressed one while pressed).</summary>
    public Brush? HoverBrush { get => (Brush?)GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }

    /// <summary>How much of the tint shows, 0 to 1.</summary>
    public double HoverOpacity { get => (double)GetValue(HoverOpacityProperty); set => SetValue(HoverOpacityProperty, value); }

    /// <summary>The chosen segment's plate.</summary>
    public Brush? PlateBrush { get => (Brush?)GetValue(PlateBrushProperty); set => SetValue(PlateBrushProperty, value); }

    /// <summary>The lit hairline along the plate's top.</summary>
    public Brush? PlateEdge { get => (Brush?)GetValue(PlateEdgeProperty); set => SetValue(PlateEdgeProperty, value); }

    /// <summary>How much of the plate shows, 0 to 1.</summary>
    public double PlateOpacity { get => (double)GetValue(PlateOpacityProperty); set => SetValue(PlateOpacityProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var whole = new Rect(RenderSize);
        if (whole.Width > 0 && whole.Height > 0)
        {
            var radius = Math.Min(Corner, Math.Min(whole.Width, whole.Height) / 2);
            if (PlateOpacity > 0 && PlateBrush is { } plate)
            {
                dc.PushOpacity(Math.Min(1, PlateOpacity));
                dc.DrawRoundedRectangle(plate, null, whole, radius, radius);
                if (PlateEdge is { } edge && whole.Width > 2 * EdgeInset)
                {
                    dc.PushOpacity(EdgeStrength);
                    dc.DrawRectangle(edge, null, new Rect(EdgeInset, 0, whole.Width - (2 * EdgeInset), 1));
                    dc.Pop();
                }

                dc.Pop();
            }

            if (HoverOpacity > 0 && HoverBrush is { } hover)
            {
                dc.PushOpacity(Math.Min(1, HoverOpacity));
                dc.DrawRoundedRectangle(hover, null, whole, radius, radius);
                dc.Pop();
            }
        }

        // The Border's own fill (transparent, so the whole segment takes the pointer).
        base.OnRender(dc);
    }
}

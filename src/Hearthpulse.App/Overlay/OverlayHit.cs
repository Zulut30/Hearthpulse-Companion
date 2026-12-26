using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Hearthpulse.App.Overlay;

/// <summary>Marks what the mouse meets on the overlay; everything else is the game's. Same as the Avalonia OverlayHit.</summary>
public static class OverlayHit
{
    /// <summary>The element is pressed or scrolled: over it the overlay takes the mouse.</summary>
    public static readonly DependencyProperty InteractiveProperty = DependencyProperty.RegisterAttached(
        "Interactive", typeof(bool), typeof(OverlayHit), new PropertyMetadata(false));

    /// <summary>
    /// The element is only read under the mouse: its card and tool tip show (<see cref="OverlayHover"/>), the click goes to
    /// the game.
    /// </summary>
    public static readonly DependencyProperty HoverProperty = DependencyProperty.RegisterAttached(
        "Hover", typeof(bool), typeof(OverlayHit), new PropertyMetadata(false));

    /// <summary>The mouse is on a <see cref="HoverProperty"/> element: what <c>IsMouseOver</c> says where the overlay takes the mouse.</summary>
    public static readonly DependencyProperty HoveredProperty = DependencyProperty.RegisterAttached(
        "Hovered", typeof(bool), typeof(OverlayHit), new PropertyMetadata(false));

    public static bool GetInteractive(DependencyObject d) => (bool)d.GetValue(InteractiveProperty);

    public static void SetInteractive(DependencyObject d, bool value) => d.SetValue(InteractiveProperty, value);

    public static bool GetHover(DependencyObject d) => (bool)d.GetValue(HoverProperty);

    public static void SetHover(DependencyObject d, bool value) => d.SetValue(HoverProperty, value);

    public static bool GetHovered(DependencyObject d) => (bool)d.GetValue(HoveredProperty);

    public static void SetHovered(DependencyObject d, bool value) => d.SetValue(HoveredProperty, value);

    /// <summary>The zone of the element the hit test found: one to press anywhere around it wins over one to read.</summary>
    internal static MouseZone ZoneOf(DependencyObject? hit)
    {
        var zone = MouseZone.None;
        for (var node = hit; node is not null; node = ParentOf(node))
        {
            if (GetInteractive(node))
            {
                return MouseZone.Click;
            }

            if (GetHover(node))
            {
                zone = MouseZone.Hover;
            }
        }

        return zone;
    }

    internal static DependencyObject? ParentOf(DependencyObject node) =>
        node is Visual or Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
}

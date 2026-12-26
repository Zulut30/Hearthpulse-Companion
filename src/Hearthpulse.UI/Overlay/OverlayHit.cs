using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Hearthpulse.UI.Overlay;

/// <summary>Marks what the mouse meets on the overlay; everything else is the game's. Same as the WPF OverlayHit.</summary>
public static class OverlayHit
{
    /// <summary>The element is pressed or scrolled: over it the overlay takes the mouse.</summary>
    public static readonly AttachedProperty<bool> InteractiveProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Interactive", typeof(OverlayHit));

    /// <summary>
    /// The element is only read under the mouse: its card and tool tip show (<see cref="OverlayHover"/>), the click goes to
    /// the game.
    /// </summary>
    public static readonly AttachedProperty<bool> HoverProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Hover", typeof(OverlayHit));

    /// <summary>The mouse is on a <see cref="HoverProperty"/> element: what <c>:pointerover</c> says where the overlay takes the mouse.</summary>
    public static readonly AttachedProperty<bool> HoveredProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Hovered", typeof(OverlayHit));

    public static bool GetInteractive(AvaloniaObject element) => element.GetValue(InteractiveProperty);

    public static void SetInteractive(AvaloniaObject element, bool value) => element.SetValue(InteractiveProperty, value);

    public static bool GetHover(AvaloniaObject element) => element.GetValue(HoverProperty);

    public static void SetHover(AvaloniaObject element, bool value) => element.SetValue(HoverProperty, value);

    public static bool GetHovered(AvaloniaObject element) => element.GetValue(HoveredProperty);

    public static void SetHovered(AvaloniaObject element, bool value) => element.SetValue(HoveredProperty, value);

    /// <summary>The zone of the element the hit test found: one to press anywhere around it wins over one to read.</summary>
    internal static MouseZone ZoneOf(Visual? hit)
    {
        var zone = MouseZone.None;
        for (var node = hit; node is not null; node = node.GetVisualParent())
        {
            if (GetInteractive(node))
            {
                return node.IsEffectivelyVisible ? MouseZone.Click : MouseZone.None;
            }

            if (GetHover(node))
            {
                zone = MouseZone.Hover;
            }
        }

        return zone;
    }
}

using Avalonia;
using Avalonia.Input;

namespace Hearthpulse.UI.Overlay;

/// <summary>Whose the mouse is: the overlay takes it only over what is pressed or scrolled, everything else goes to the game.</summary>
public partial class OverlayView
{
    private readonly OverlayHover _hover = new();
    private bool _hasMouse;

    /// <summary>What the mouse meets at a point of this view.</summary>
    public MouseZone ZoneAt(Point point) =>
        point.X < 0 || point.Y < 0 || point.X > Bounds.Width || point.Y > Bounds.Height ? MouseZone.None : OverlayHit.ZoneOf(this.InputHitTest(point) as Visual);

    /// <summary>True when the point (in this view's coordinates) is over something that takes the mouse from the game.</summary>
    public bool IsInteractiveAt(Point point) => ZoneAt(point) == MouseZone.Click;

    /// <summary>Hides the card hover preview at once.</summary>
    public void HidePreview() => PreviewHost.Hide();

    /// <summary>
    /// One tick of the host with the pointer (view coordinates, null when outside or the overlay is hidden): whether the
    /// overlay takes the mouse, over what is pressed or while a panel is <paramref name="held"/>. Over what is only read
    /// it does not, and shows the card or the tool tip itself.
    /// </summary>
    public bool TakeMouse(Point? pointer, bool held)
    {
        var zone = held ? MouseZone.Click : pointer is { } at ? ZoneAt(at) : MouseZone.None;
        var takes = zone == MouseZone.Click;
        if (_hasMouse && !takes)
        {
            // A click-through window gets no pointer-exit, so the hover preview would stay up.
            HidePreview();
        }

        _hasMouse = takes;
        _hover.Tick(zone == MouseZone.Hover ? this.InputHitTest(pointer!.Value) as Visual : null, _viewModel, DateTime.UtcNow);
        return takes;
    }
}

using System.Windows;
using System.Windows.Input;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;

/// <summary>Whose the mouse is: the overlay takes it only over what is pressed or scrolled, everything else goes to the game.</summary>
public partial class OverlayWindow
{
    private readonly OverlayHover _hover = new();

    /// <summary>What the mouse meets at a point of the window.</summary>
    internal MouseZone ZoneAt(Point point) => OverlayHit.ZoneOf(Root.InputHitTest(point) as DependencyObject);

    private void UpdateClickThrough(Native.POINT cursor, Native.RECT r, bool controlDown)
    {
        var inside = cursor.X >= r.Left && cursor.X < r.Right && cursor.Y >= r.Top && cursor.Y < r.Bottom;
        var point = new Point((cursor.X - r.Left) / _dpi, (cursor.Y - r.Top) / _dpi);
        var held = UpdateDragArm(inside ? point : null, controlDown) || Mouse.Captured is not null;
        var zone = held ? MouseZone.Click : inside ? ZoneAt(point) : MouseZone.None;
        if (zone == MouseZone.Click && _clickThrough)
        {
            // What the hover showed goes; the element under the mouse now hears the mouse itself.
            HoverAt(null);
            _clickThrough = false;
            Native.SetExStyle(_hwnd, 0, Native.WS_EX_TRANSPARENT);
        }
        else if (zone != MouseZone.Click)
        {
            if (!_clickThrough)
            {
                PassClicksThrough();
            }

            HoverAt(zone == MouseZone.Hover ? point : null);
        }
    }

    /// <summary>Shows what the element at the point says under the mouse, without taking the mouse from the game.</summary>
    internal void HoverAt(Point? point) => _hover.Tick(point is { } at ? Root.InputHitTest(at) as DependencyObject : null, ViewModel, DateTime.UtcNow);

    private void PassClicksThrough()
    {
        _clickThrough = true;
        Native.SetExStyle(_hwnd, Native.WS_EX_TRANSPARENT, 0);
        // A click-through window gets no mouse-leave, so the hover preview would stay up.
        PreviewHost.Hide();
    }
}

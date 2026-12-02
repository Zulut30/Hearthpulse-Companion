using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Hearthpulse.Core;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The pointer on the panel: a drag moves it or, from the corner marker, resizes it; the wheel changes its size or
/// opacity; a right-click resets it.
/// </summary>
public sealed partial class MovablePanel
{
    /// <summary>
    /// Marks an element of the panel's content that moves the panel when dragged, armed or not (the counters' grip):
    /// the handle says by its look that it is there to be dragged, so it needs neither Ctrl nor unlocked panels.
    /// </summary>
    public static readonly AttachedProperty<bool> MoveHandleProperty =
        AvaloniaProperty.RegisterAttached<MovablePanel, Control, bool>("MoveHandle");

    private bool _dragsFromContent;

    public static bool GetMoveHandle(Control c) => c.GetValue(MoveHandleProperty);

    public static void SetMoveHandle(Control c, bool value) => c.SetValue(MoveHandleProperty, value);

    /// <summary>
    /// The panel's content clicks (the counters' chips): armed, a press on it stays the content's click unless it moves
    /// <see cref="PanelArming.DragDistance"/> first, so no shield covers the content (class <c>contentFirst</c>).
    /// </summary>
    public bool DragsFromContent
    {
        get => _dragsFromContent;
        set
        {
            _dragsFromContent = value;
            Classes.Set("contentFirst", value);
        }
    }

    private Point _dragStart;
    private Point _originStart;
    private bool _dragging;

    // A press on content that clicks, waiting to see whether it moves far enough to become a drag.
    private bool _pending;

    // A drag that started on the corner marker resizes from the size the panel had then (scale, on-screen size).
    private bool _resizing;
    private double _startScale;
    private Size _startSize;

    /// <summary>Whether the pointer went down on a button, which must click rather than start a drag (tag or content).</summary>
    private bool OnTool(object? source) => PressedOn(source).Button;

    /// <summary>What the pointer went down on: a button, the tag with its buttons, the move handle, the corner marker.</summary>
    private (bool Button, bool Tag, bool Handle, bool Corner) PressedOn(object? source)
    {
        var (button, tag, handle, corner) = (false, false, false, false);
        for (var node = source as Visual; node is not null && node != this; node = node.GetVisualParent())
        {
            button |= node is Button;
            tag |= node == _chrome;
            handle |= node is Control control && GetMoveHandle(control);
            corner |= node == _grip;
        }

        return (button, tag, handle, corner);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Surface is not { } surface)
        {
            return;
        }

        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsRightButtonPressed)
        {
            if (CanMove && !OnTool(e.Source))
            {
                // Right-click resets the panel (layout mode, or Ctrl held during a game); it is released below.
                e.Handled = true;
            }

            return;
        }

        var on = PressedOn(e.Source);
        var press = PanelArming.Press(on.Button, on.Tag, on.Handle && properties.IsLeftButtonPressed, on.Corner, CanMove, DragsFromContent);
        if (press == PanelPress.None)
        {
            return;
        }

        _dragStart = e.GetPosition(surface);
        if (press == PanelPress.Pending)
        {
            // The chip gets the press and clicks on release, unless the pointer moves far enough first (OnMoved).
            _pending = true;
            return;
        }

        StartDrag(e.Pointer, on.Corner);
        e.Handled = true;
    }

    /// <summary>A move, or from the corner marker a resize, of the press at <see cref="_dragStart"/>.</summary>
    private void StartDrag(IPointer pointer, bool resizing)
    {
        CaptureDefaults();
        // The pointer first: a chip holding it from a pending press loses it, lets go of its press and will not click.
        pointer.Capture(this);
        _pending = false;
        _dragging = true;
        _resizing = resizing;
        _startScale = _scale;
        _startSize = Bounds.Size;
        _originStart = TopLeft();
        Diag.Debug(PanelArming.DragStarted(Id, _resizing));
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!(_dragging || _pending) || Surface is not { } surface)
        {
            return;
        }

        var position = e.GetPosition(surface);
        if (_pending && !_dragging)
        {
            // A pending press whose button came up elsewhere: no drag from a pointer that is only moving.
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _pending = false;
                return;
            }

            if (!PanelArming.Dragged(position.X - _dragStart.X, position.Y - _dragStart.Y))
            {
                return;
            }

            StartDrag(e.Pointer, resizing: false);
        }

        if (!_dragging)
        {
            return;
        }

        if (_resizing)
        {
            Resize(position - _dragStart);
            e.Handled = true;
            return;
        }

        // Edges, the centre line and the other panels' edges pull the panel in, so panels line up without pixel hunting.
        var neighbours = _neighbours ??= Neighbours(surface);
        var (left, top) = PanelLayout.DragSpot(_originStart.X, _originStart.Y, position.X - _dragStart.X, position.Y - _dragStart.Y, Bounds.Width, Bounds.Height,
            surface.Bounds.Width, surface.Bounds.Height, neighbours.Across, neighbours.Down);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(left, top, 0, 0);
        e.Handled = true;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (CanMove && e.InitialPressMouseButton == MouseButton.Right && !OnTool(e.Source))
        {
            Reset();
            e.Handled = true;
            return;
        }

        // Released before it moved far enough: the chip's own click.
        _pending = false;
        if (!_dragging)
        {
            return;
        }

        EndDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>
    /// The panel lost the pointer in the middle of a drag (the player switched windows, the platform took the capture
    /// back): the drag ends where the panel is, rather than leaving it dragging, armed and taking clicks.
    /// </summary>
    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndMissedDrag();

    /// <summary>
    /// Ends a move or resize whose release the panel never got (the pointer was lost, or the host read every mouse
    /// button up); it is saved where the panel is, as on the release.
    /// </summary>
    public void EndMissedDrag()
    {
        _pending = false;
        if (_dragging)
        {
            EndDrag();
        }
    }

    /// <summary>Ends a move or resize and saves where the panel is and how big, like the wheel does.</summary>
    private void EndDrag()
    {
        _dragging = false;
        _resizing = false;
        _neighbours = null;
        _saved = TopLeft();
        PlacementChanged?.Invoke(this, CurrentPlacement());
    }

    /// <summary>The corner marker: the size follows the pointer and the top-left corner stays where it was.</summary>
    private void Resize(Vector moved)
    {
        var next = PanelSnap.CornerScale(_startScale, _startSize.Width, _startSize.Height, moved.X, moved.Y);
        if (Math.Abs(next - _scale) < 0.001)
        {
            return;
        }

        _scale = next;
        ApplyScale();
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(_originStart.X, _originStart.Y, 0, 0);
    }

    // The other shown panels' spans on the surface (left-right, top-bottom), taken once per drag.
    private ((double Start, double End)[] Across, (double Start, double End)[] Down)? _neighbours;

    private ((double Start, double End)[] Across, (double Start, double End)[] Down) Neighbours(Control surface)
    {
        var across = new List<(double, double)>();
        var down = new List<(double, double)>();
        foreach (var other in (surface as Panel)?.Children.OfType<MovablePanel>() ?? [])
        {
            if (other != this && PanelLayout.PullsDrags(other.IsVisible, other.Bounds.Width, other.Shown, other.IsEditing, other.PlaceholderAlignment == HorizontalAlignment.Stretch)
                && other.TranslatePoint(default, surface) is { } origin)
            {
                across.Add((origin.X, origin.X + other.Bounds.Width));
                down.Add((origin.Y, origin.Y + other.Bounds.Height));
            }
        }

        return (across.ToArray(), down.ToArray());
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!CanMove)
        {
            return;
        }

        // Shift+wheel may arrive as a sideways scroll.
        var up = (e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X) > 0;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            ChangeLook(PanelSnap.WheelOpacity(PanelOpacity, up), IsCompact);
        }
        else
        {
            StepScale(up);
        }

        e.Handled = true;
    }

    private void StepScale(bool up)
    {
        CaptureDefaults();
        var origin = TopLeft();
        _scale = PanelLayout.StepScale(_scale, up);
        ApplyScale();
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(origin.X, origin.Y, 0, 0);
        _saved = origin;
        PlacementChanged?.Invoke(this, CurrentPlacement());
    }
}

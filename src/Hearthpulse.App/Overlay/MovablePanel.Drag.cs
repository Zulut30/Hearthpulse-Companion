using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Hearthpulse.Core;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// The pointer on the panel: a drag moves it or, from the corner marker, resizes it; the wheel changes its size or
/// opacity; a right-click resets it.
/// </summary>
public sealed partial class MovablePanel
{
    /// <summary>Virtual-key code of either Shift key: held while scrolling over a panel, it fades the panel.</summary>
    private const int ShiftKey = 0x10;

    /// <summary>
    /// Marks an element of the panel's content that moves the panel when dragged, armed or not (the counters' grip):
    /// the handle says by its look that it is there to be dragged, so it needs neither Ctrl nor unlocked panels.
    /// </summary>
    public static readonly DependencyProperty MoveHandleProperty = DependencyProperty.RegisterAttached(
        "MoveHandle", typeof(bool), typeof(MovablePanel), new PropertyMetadata(false));

    /// <summary>
    /// The panel's content clicks (the counters' chips): armed, a press on it stays the content's click unless it moves
    /// <see cref="PanelArming.DragDistance"/> first, so no shield covers the content.
    /// </summary>
    public static readonly DependencyProperty DragsFromContentProperty = DependencyProperty.Register(
        nameof(DragsFromContent), typeof(bool), typeof(MovablePanel));

    public static bool GetMoveHandle(DependencyObject d) => (bool)d.GetValue(MoveHandleProperty);

    public static void SetMoveHandle(DependencyObject d, bool value) => d.SetValue(MoveHandleProperty, value);

    /// <inheritdoc cref="DragsFromContentProperty"/>
    public bool DragsFromContent { get => (bool)GetValue(DragsFromContentProperty); set => SetValue(DragsFromContentProperty, value); }

    private Point _dragStart;
    private Point _originStart;
    private bool _dragging;

    // A press on content that clicks, waiting to see whether it moves far enough to become a drag.
    private bool _pending;

    // A drag that started on the corner marker resizes from the size the panel had then (scale, on-screen size).
    private bool _resizing;
    private double _startScale;
    private Size _startSize;

    /// <summary>What the mouse went down on: a button, the tag with its buttons, the move handle, the corner marker.</summary>
    private (bool Button, bool Tag, bool Handle, bool Corner) PressedOn(object source)
    {
        var (button, tag, handle, corner) = (false, false, false, false);
        for (var node = source as DependencyObject; node is not null && !ReferenceEquals(node, this); node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            button |= node is ButtonBase;
            tag |= ReferenceEquals(node, _chrome);
            handle |= GetMoveHandle(node);
            corner |= ReferenceEquals(node, _grip);
        }

        return (button, tag, handle, corner);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var on = PressedOn(e.OriginalSource);
        var press = PanelArming.Press(on.Button, on.Tag, on.Handle, on.Corner, CanMove, DragsFromContent);
        if (press == PanelPress.None || Surface is not { } surface)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            return;
        }

        _dragStart = e.GetPosition(surface);
        if (press == PanelPress.Pending)
        {
            // The chip gets the press and clicks on release, unless the mouse moves far enough first (DragTo).
            _pending = true;
            base.OnPreviewMouseLeftButtonDown(e);
            return;
        }

        StartDrag(on.Corner);
        e.Handled = true;
    }

    /// <summary>A move, or from the corner marker a resize, of the press at <see cref="_dragStart"/>.</summary>
    private void StartDrag(bool resizing)
    {
        CaptureDefaults();
        // The mouse first: a chip holding it from a pending press lets go of its press and will not click on release.
        CaptureMouse();
        _pending = false;
        _dragging = true;
        _resizing = resizing;
        _startScale = _scale.ScaleX;
        _startSize = new Size(ActualWidth * _scale.ScaleX, ActualHeight * _scale.ScaleY);
        _originStart = TopLeft();
        Diag.Debug(PanelArming.DragStarted(Id, _resizing));
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        // A pending press whose button came up outside the window: no drag from a mouse that is only moving.
        if (_pending && e.LeftButton != MouseButtonState.Pressed)
        {
            _pending = false;
        }

        if (!(_dragging || _pending) || Surface is not { } surface)
        {
            base.OnPreviewMouseMove(e);
            return;
        }

        DragTo(e.GetPosition(surface));
        if (_dragging)
        {
            e.Handled = true;
        }
        else
        {
            base.OnPreviewMouseMove(e);
        }
    }

    /// <summary>
    /// One step of the drag, for the mouse at <paramref name="position"/> on the surface: the panel moves, or from the
    /// corner marker it resizes. A pending press on a chip becomes the drag here once it has moved
    /// <see cref="PanelArming.DragDistance"/>. A no-op when no drag is going.
    /// </summary>
    public void DragTo(Point position)
    {
        if (_pending && PanelArming.Dragged(position.X - _dragStart.X, position.Y - _dragStart.Y))
        {
            StartDrag(resizing: false);
        }

        if (!_dragging || Surface is not { } surface)
        {
            return;
        }

        if (_resizing)
        {
            Resize(position - _dragStart);
            return;
        }

        var width = ActualWidth * _scale.ScaleX;
        var height = ActualHeight * _scale.ScaleY;
        // Edges, the centre line and the other panels' edges pull the panel in, so panels line up without pixel hunting.
        var neighbours = _neighbours ??= Neighbours(surface);
        var (left, top) = PanelLayout.DragSpot(_originStart.X, _originStart.Y, position.X - _dragStart.X, position.Y - _dragStart.Y, width, height,
            surface.ActualWidth, surface.ActualHeight, neighbours.Across, neighbours.Down);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(left, top, 0, 0);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        // Released before it moved far enough: the chip's own click.
        _pending = false;
        if (!_dragging)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            return;
        }

        EndDrag();
        ReleaseMouseCapture();
        e.Handled = true;
    }

    /// <summary>
    /// The panel lost the mouse in the middle of a drag: it hid because the game moved on, or the player switched
    /// windows. The drag ends where the panel is; before, it stayed dragging, so the overlay kept it armed and taking
    /// clicks, and it followed the mouse the next time it showed. A chip that hands the mouse over to the drag is not
    /// the panel losing it.
    /// </summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging && ReferenceEquals(e.OriginalSource, this))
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
        if (Math.Abs(next - _scale.ScaleX) < 0.001)
        {
            return;
        }

        SetScale(next);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(_originStart.X, _originStart.Y, 0, 0);
    }

    // The other shown panels' spans on the surface (left-right, top-bottom), taken once per drag.
    private ((double Start, double End)[] Across, (double Start, double End)[] Down)? _neighbours;

    private ((double Start, double End)[] Across, (double Start, double End)[] Down) Neighbours(FrameworkElement surface)
    {
        var across = new List<(double, double)>();
        var down = new List<(double, double)>();
        foreach (var other in (surface as Panel)?.Children.OfType<MovablePanel>() ?? [])
        {
            if (other != this && PanelLayout.PullsDrags(other.IsVisible, other.ActualWidth, other.Shown, other.IsEditing, other.PlaceholderAlignment == HorizontalAlignment.Stretch))
            {
                var origin = other.TranslatePoint(new Point(0, 0), surface);
                across.Add((origin.X, origin.X + (other.ActualWidth * other._scale.ScaleX)));
                down.Add((origin.Y, origin.Y + (other.ActualHeight * other._scale.ScaleY)));
            }
        }

        return (across.ToArray(), down.ToArray());
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (!CanMove)
        {
            base.OnPreviewMouseWheel(e);
            return;
        }

        // The overlay never has the keyboard focus (the game has), so Shift is read from the keyboard itself.
        if (PoolInput.IsDown(ShiftKey))
        {
            ChangeLook(PanelSnap.WheelOpacity(PanelOpacity, e.Delta > 0), GetCompact(this));
        }
        else
        {
            StepScale(e.Delta > 0);
        }

        e.Handled = true;
    }

    private void StepScale(bool up)
    {
        CaptureDefaults();
        var next = PanelLayout.StepScale(_scale.ScaleX, up);
        var origin = TopLeft();
        SetScale(next);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(origin.X, origin.Y, 0, 0);
        _saved = origin;
        PlacementChanged?.Invoke(this, CurrentPlacement());
    }

    /// <summary>Right-click resets the panel in layout mode, Ctrl+right-click during a game; otherwise it is the game's.</summary>
    protected override void OnPreviewMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (!CanMove)
        {
            base.OnPreviewMouseRightButtonUp(e);
            return;
        }

        Reset();
        e.Handled = true;
    }
}

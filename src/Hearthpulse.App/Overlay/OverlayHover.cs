using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Hearthpulse.App.Controls;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// What shows under the mouse over an <see cref="OverlayHit.HoverProperty"/> element: the card, the tool tip, a counter's
/// cards. The overlay is click-through there and hears no mouse, so its tick tells where the mouse is. Same as the
/// Avalonia OverlayHover.
/// </summary>
internal sealed class OverlayHover
{
    /// <summary>How long the mouse rests on a counter before its cards open.</summary>
    internal static readonly TimeSpan CounterDelay = TimeSpan.FromMilliseconds(600);

    private readonly HoverTrack<FrameworkElement> _element = new();
    private readonly HoverTrack<FrameworkElement> _card = new();
    private readonly HoverTrack<FrameworkElement> _tip = new();
    private ToolTip? _open;

    /// <summary>One tick: <paramref name="hit"/> is what the hit test found under the mouse, null away from what is only read.</summary>
    public void Tick(DependencyObject? hit, OverlayViewModel model, DateTime now)
    {
        FrameworkElement? element = null, card = null, tip = null;
        for (var node = hit; node is not null && element is null; node = OverlayHit.ParentOf(node))
        {
            if (node is not FrameworkElement at)
            {
                continue;
            }

            card ??= CardPreview.HasPreview(at) ? at : null;
            tip ??= at.ToolTip is not null ? at : null;
            element = OverlayHit.GetHover(at) ? at : null;
        }

        var (left, rested) = _element.Tick(element, CounterDelay, now);
        if (left is not null)
        {
            Light(left, on: false);
            model.HoverCounter(null);
        }

        if (element is not null && !OverlayHit.GetHovered(element))
        {
            Light(element, on: true);
        }

        // A counter opens the card with what it counted, which holds all its tool tip says.
        if (element?.DataContext is CounterChip)
        {
            tip = null;
            if (rested?.DataContext is CounterChip chip)
            {
                model.HoverCounter(chip.Id);
            }
        }

        var (from, to) = _card.Tick(card, TimeSpan.Zero, now);
        if (from is not null)
        {
            CardPreviewHost.For(from)?.HideSoon(from);
        }

        if (to is not null)
        {
            CardPreviewHost.For(to)?.Show(to);
        }

        var (_, due) = _tip.Tick(tip, tip is null ? TimeSpan.Zero : TimeSpan.FromMilliseconds(ToolTipService.GetInitialShowDelay(tip)), now);
        if (_open is not null && !ReferenceEquals(_open.PlacementTarget, tip))
        {
            _open.IsOpen = false;
            _open = null;
        }

        if (due is not null)
        {
            Open(due);
        }
    }

    private static void Light(FrameworkElement element, bool on)
    {
        OverlayHit.SetHovered(element, on);
        if (element is CardRow row)
        {
            row.Lit = on;
        }
    }

    private void Open(FrameworkElement element)
    {
        var tip = element.ToolTip as ToolTip ?? new ToolTip { Content = element.ToolTip };
        tip.PlacementTarget = element;
        tip.Placement = ToolTipService.GetPlacement(element);
        if (BindingOperations.GetBindingExpression(tip, FrameworkElement.DataContextProperty) is null)
        {
            tip.SetBinding(FrameworkElement.DataContextProperty, new Binding("PlacementTarget.DataContext") { RelativeSource = RelativeSource.Self });
        }

        tip.IsOpen = true;
        _open = tip;
    }
}

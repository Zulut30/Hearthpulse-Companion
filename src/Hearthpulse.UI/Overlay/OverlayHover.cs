using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.UI.Controls;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// What shows under the mouse over an <see cref="OverlayHit.HoverProperty"/> element: the card, the tool tip, a counter's
/// cards. The overlay is click-through there and hears no mouse, so its tick tells where the mouse is. Same as the WPF
/// OverlayHover.
/// </summary>
internal sealed class OverlayHover
{
    /// <summary>How long the mouse rests on a counter before its cards open.</summary>
    internal static readonly TimeSpan CounterDelay = TimeSpan.FromMilliseconds(600);

    private readonly HoverTrack<Control> _element = new();
    private readonly HoverTrack<Control> _card = new();
    private readonly HoverTrack<Control> _tip = new();

    /// <summary>One tick: <paramref name="hit"/> is what the hit test found under the mouse, null away from what is only read.</summary>
    public void Tick(Visual? hit, OverlayViewModel? model, DateTime now)
    {
        Control? element = null, card = null, tip = null;
        for (var node = hit; node is not null && element is null; node = node.GetVisualParent())
        {
            if (node is not Control at)
            {
                continue;
            }

            card ??= CardPreview.HasPreview(at) ? at : null;
            tip ??= ToolTip.GetTip(at) is not null ? at : null;
            element = OverlayHit.GetHover(at) ? at : null;
        }

        var (left, rested) = _element.Tick(element, CounterDelay, now);
        if (left is not null)
        {
            Light(left, on: false);
            model?.HoverCounter(null);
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
                model?.HoverCounter(chip.Id);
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

        var (closed, due) = _tip.Tick(tip, tip is null ? TimeSpan.Zero : TimeSpan.FromMilliseconds(ToolTip.GetShowDelay(tip)), now);
        if (closed is not null)
        {
            ToolTip.SetIsOpen(closed, false);
        }

        if (due is not null)
        {
            ToolTip.SetIsOpen(due, true);
        }
    }

    private static void Light(Control element, bool on)
    {
        OverlayHit.SetHovered(element, on);
        if (element is CardRow row)
        {
            row.Lit = on;
        }
    }
}

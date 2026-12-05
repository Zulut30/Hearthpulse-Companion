using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// The row of KPI tiles under a page's banner (<c>Border.bannerOverlap</c>) on a page with tabs. Dark on a tab without
/// its numbers (<see cref="ContentMotion"/> Lit false: out of sight, keeping its room), it reads nothing to UI
/// Automation either, so a screen reader on Heroes does not read numbers that are not on screen. Styled as a
/// <see cref="Border"/>; the WPF twin has the same name.
/// </summary>
public sealed class KpiRow : Border
{
    protected override Type StyleKeyOverride => typeof(Border);

    protected override AutomationPeer OnCreateAutomationPeer() => new KpiRowAutomationPeer(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ContentMotion.LitProperty && ControlAutomationPeer.FromElement(this) is KpiRowAutomationPeer peer)
        {
            peer.Refresh();
        }
    }

    private sealed class KpiRowAutomationPeer(KpiRow owner) : ControlAutomationPeer(owner)
    {
        public void Refresh() => InvalidateChildren();

        protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => ContentMotion.GetLit(owner) == false ? null : base.GetChildrenCore();

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}

using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The row of KPI tiles under a page's banner (style <c>BannerOverlap</c>) on a page with tabs. Dark on a tab without
/// its numbers (<see cref="ContentMotion"/> Lit false: out of sight, keeping its room), it reads nothing to UI
/// Automation either, so a screen reader on Heroes does not read numbers that are not on screen. The Avalonia twin has
/// the same name.
/// </summary>
public sealed class KpiRow : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new KpiRowAutomationPeer(this);

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ContentMotion.LitProperty)
        {
            UIElementAutomationPeer.FromElement(this)?.ResetChildrenCache();
        }
    }

    private sealed class KpiRowAutomationPeer(KpiRow owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override List<AutomationPeer>? GetChildrenCore() => ContentMotion.GetLit(owner) == false ? null : base.GetChildrenCore();

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}

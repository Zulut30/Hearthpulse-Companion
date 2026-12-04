using System.Windows.Controls;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Content of the "bg-hub" overlay panel, the tab strip at the screen's top edge: the turn and the tabs "Library",
/// "Strategies" (<c>StrategiesHost</c>) and "Timewarped cards" (<c>TimewarpHost</c>).
/// </summary>
public partial class BgHubPanel : UserControl
{
    public BgHubPanel() => InitializeComponent();
}

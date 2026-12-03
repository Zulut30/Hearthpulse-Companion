using System.Windows.Controls;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Content of the "bg-hub" overlay panel: the turn and the tabs "Tiers", "Strategies" (its <c>StrategiesHost</c> slot takes
/// the strategies panel) and "Lobby".
/// </summary>
public partial class BgHubPanel : UserControl
{
    public BgHubPanel() => InitializeComponent();
}

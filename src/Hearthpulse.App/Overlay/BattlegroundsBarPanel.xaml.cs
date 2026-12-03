using System.Windows.Controls;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Content of the "bgbar" overlay panel: the lobby's tribes and the season's it lacks, the rating, the turn, the anomaly
/// and the button that opens the minion pool (the hub "bg-hub" on its Tiers tab).
/// </summary>
public partial class BattlegroundsBarPanel : UserControl
{
    public BattlegroundsBarPanel() => InitializeComponent();
}

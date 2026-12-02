using System.Windows.Controls;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Content of the "bgbar" overlay panel: the lobby's tribes and the season's it lacks, the rating, the turn, the anomaly
/// and the button that opens the minion pool ("bg-minion-pool").
/// </summary>
public partial class BattlegroundsBarPanel : UserControl
{
    public BattlegroundsBarPanel() => InitializeComponent();
}

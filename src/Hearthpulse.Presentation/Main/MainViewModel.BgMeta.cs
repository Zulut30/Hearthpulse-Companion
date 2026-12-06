#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>The community Battlegrounds stats My stats compares the player's heroes with (<see cref="Hearthpulse.Core.Battlegrounds.BattlegroundsMeta"/>).</summary>
public sealed partial class MainViewModel
{
    private bool _bgMetaFailed;

    /// <summary>
    /// The host's community load returned nothing. With nothing loaded yet My stats says the community numbers are
    /// unavailable; with stats already in, nothing changes.
    /// </summary>
    public void BattlegroundsMetaUnavailable()
    {
        if (_meta is not null)
        {
            return;
        }

        _bgMetaFailed = true;
        RebuildBattlegroundsStats();
    }

    /// <summary>Community data came: My stats no longer says it is unavailable.</summary>
    private void ClearBattlegroundsMetaFailure() => _bgMetaFailed &= _meta is null;
}

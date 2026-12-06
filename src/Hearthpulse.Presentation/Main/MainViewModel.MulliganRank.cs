#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The overlay mulligan guide's rank filter (plan 2.4), in Settings → Counters beside the guide's switch: All / Diamond /
/// Legend / Top Legend, Legend by default. The host passes the choice to the guide.
/// </summary>
public sealed partial class MainViewModel
{
    private RelayCommand? _setMulliganRank;

    /// <summary>Raised after the player picks a mulligan rank (the host saves the settings and tells the overlay's guide).</summary>
    public event Action? MulliganRankChanged;

    public IReadOnlyList<MetaChoice> MulliganRanks =>
        MulliganGuide.Ranks.Select(r => new MetaChoice(r, Loc.T("Core.MulliganRank." + r), r == CurrentMulliganRank)).ToList();

    public RelayCommand SetMulliganRank => _setMulliganRank ??= new RelayCommand(p =>
    {
        if (p is not string rank || !MulliganGuide.Ranks.Contains(rank) || rank == CurrentMulliganRank)
        {
            return;
        }

        Settings.MulliganRank = rank;
        Raise(nameof(MulliganRanks));
        MulliganRankChanged?.Invoke();
    });

    private string CurrentMulliganRank => MulliganGuide.Ranks.Contains(Settings.MulliganRank) ? Settings.MulliganRank : MulliganGuide.DefaultRank;
}

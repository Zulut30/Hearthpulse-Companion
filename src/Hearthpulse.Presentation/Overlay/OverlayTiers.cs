using Hearthpulse.Core.Constructed;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// Tier letters for overlay numbers that have no letter of their own, on the scales hearthpulse.net uses, so the overlay
/// and the site agree. Arena card and Battlegrounds tiers come from Core (ArenaMeta, ArenaDraft, BattlegroundsAdvisor).
/// </summary>
public static class OverlayTiers
{
    /// <summary>z of a two-sided 90% interval: the site's meta tiers use the lower end of that Wilson interval.</summary>
    private const double MetaZ = 1.6448536;

    /// <summary>
    /// Tier of an archetype's meta win rate as on the site's meta page ("Тиры архетипов"): by the lower bound of the
    /// 90% Wilson interval, S from 53%, A from 51%, B from 49%, C from 47%, else D; so few games rank a tier lower.
    /// Null without games.
    /// </summary>
    public static string? Meta(double winRate, int games)
    {
        if (games <= 0)
        {
            return null;
        }

        var p = Math.Clamp(winRate, 0, 1);
        var z2 = MetaZ * MetaZ;
        var lower = (p + z2 / (2 * games) - MetaZ * Math.Sqrt(p * (1 - p) / games + z2 / (4.0 * games * games))) / (1 + z2 / games);
        return MetaTiers.Of(lower);
    }
}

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
    /// <summary>
    /// Tier of an archetype's meta win rate as on the site's meta page ("Тиры архетипов") and the app's tier list:
    /// <see cref="MetaTiers.Of(double, int)"/>, so few games rank a tier lower. Null without games.
    /// </summary>
    public static string? Meta(double winRate, int games) => MetaTiers.Of(winRate, games);
}

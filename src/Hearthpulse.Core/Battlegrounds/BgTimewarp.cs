namespace Hearthpulse.Core.Battlegrounds;

/// <summary>
/// The Timewarped tavern: it opens as a choice offered by its system entity, and its letters are the advisor's tiers
/// of the pool's mean place.
/// </summary>
public static class BgTimewarp
{
    /// <summary>The source of the Timewarped tavern's choice ("Хрономальная система таверны").</summary>
    public const string TavernSource = "BG34_BlackMarket";

    /// <summary>Whether a choice offered by this card is the Timewarped tavern.</summary>
    public static bool IsTavern(string? sourceCardId) => string.Equals(sourceCardId, TavernSource, StringComparison.Ordinal);

    /// <summary>BattlegroundsAdvisor.TierOf of the mean place; Duos (places 1-4): TierOf(2·mean − 0.5).</summary>
    public static string LetterOf(double meanPlace, bool duos) =>
        BattlegroundsAdvisor.TierOf(duos ? (2 * meanPlace) - 0.5 : meanPlace);
}

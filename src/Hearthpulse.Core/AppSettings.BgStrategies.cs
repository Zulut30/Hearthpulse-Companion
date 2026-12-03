namespace Hearthpulse.Core;

/// <summary>The Battlegrounds strategies the player pinned on the overlay's strategy tier list.</summary>
public sealed partial class AppSettings
{
    /// <summary>How many strategies may be pinned at once; pinning one more unpins the oldest.</summary>
    public const int MaxPinnedBgStrategies = 2;

    /// <summary>
    /// Ids of the pinned Battlegrounds strategies (comp ids of the meta), oldest first. They stay pinned across games and
    /// restarts until unpinned; the tavern marks their minions, and the first one is the advisor's game plan.
    /// </summary>
    public List<string> PinnedBgStrategies { get; set; } = [];

    private void NormalizeBgStrategies() =>
        PinnedBgStrategies = [.. (PinnedBgStrategies ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).TakeLast(MaxPinnedBgStrategies)];
}

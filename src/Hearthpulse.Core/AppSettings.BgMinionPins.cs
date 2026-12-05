namespace Hearthpulse.Core;

/// <summary>The Battlegrounds minions the player pinned in the hub's Library.</summary>
public sealed partial class AppSettings
{
    /// <summary>How many minions may be pinned at once; pinning one more unpins the oldest.</summary>
    public const int MaxPinnedBgMinions = 10;

    /// <summary>
    /// Card ids (normal, not golden) of the minions pinned in the Library of the Battlegrounds hub, oldest first. They stay
    /// pinned across games and restarts until unpinned; the Library lists them on top and the tavern marks them.
    /// </summary>
    public List<string> PinnedBgMinions { get; set; } = [];

    private void NormalizeBgMinionPins() =>
        PinnedBgMinions = [.. (PinnedBgMinions ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).TakeLast(MaxPinnedBgMinions)];
}

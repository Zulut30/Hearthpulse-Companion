namespace Hearthpulse.Core.Tracking;

/// <summary>
/// The main tribe of the player's own board: the tribe most minions share (amalgams count for every tribe; a tie goes
/// to the first key in ordinal order; a board without tribes is MIXED with Count 0), how many minions have it and how
/// many the board has.
/// </summary>
public sealed record BgTableTribe(string Tribe, int Count, int Size)
{
    /// <summary>Fewest minions of one tribe for the board to count as that tribe in the pool's rows.</summary>
    public const int MinCount = 3;

    private const string Mixed = "MIXED";

    /// <summary>The key the pool groups by: <see cref="Tribe"/>, or MIXED under <see cref="MinCount"/>.</summary>
    public string Key => Count >= MinCount ? Tribe : Mixed;

    /// <summary>The races of each minion on the board (card data, ALL for an amalgam); null for an empty board.</summary>
    public static BgTableTribe? Of(IReadOnlyList<IReadOnlyList<string>> minionRaces)
    {
        ArgumentNullException.ThrowIfNull(minionRaces);
        if (minionRaces.Count == 0)
        {
            return null;
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var amalgams = 0;
        foreach (var races in minionRaces)
        {
            if (races.Contains("ALL", StringComparer.Ordinal))
            {
                amalgams++;
                continue;
            }

            foreach (var race in races.Where(r => r is { Length: > 0 } and not "INVALID").Distinct(StringComparer.Ordinal))
            {
                counts[race] = counts.GetValueOrDefault(race) + 1;
            }
        }

        string? best = null;
        var most = 0;
        foreach (var (race, count) in counts)
        {
            if (count > most || (count == most && string.CompareOrdinal(race, best) < 0))
            {
                best = race;
                most = count;
            }
        }

        return best is null
            ? new BgTableTribe(Mixed, 0, minionRaces.Count)
            : new BgTableTribe(best, most + amalgams, minionRaces.Count);
    }
}

/// <summary>One card of the Timewarped tavern, with the pool's numbers for the player's board tribe.</summary>
/// <param name="CardId">The card.</param>
/// <param name="Name">Its name.</param>
/// <param name="Tier">Its tavern tier.</param>
/// <param name="Slot">0-based on-screen position in the open offer (index in DiscoverOptions); -1 in the pool.</param>
/// <param name="Letter">S, A, B, C or D (BgTimewarp.LetterOf); null below the thresholds ("not enough data").</param>
/// <param name="Placement">Mean final place of the games that picked it at this table tribe (or ALL); null below the thresholds.</param>
/// <param name="PickRate">Share of its offers that picked it; null below the thresholds.</param>
/// <param name="Games">Games behind Placement; 0 when unknown.</param>
/// <param name="Rankable">The placement's half-width is at most 0.3 places (K3).</param>
/// <param name="AllTribes">The numbers are of every table tribe: the tribe's own row has none.</param>
public sealed record BgTimewarpCard(string CardId, string Name, int Tier, int Slot, string? Letter,
    double? Placement, double? PickRate, int Games, bool Rankable, bool AllTribes)
{
    /// <summary>
    /// Half the width of <see cref="Placement"/>'s interval, (high - low) / 2 of the same row in places ("±h places"),
    /// to 4 decimals (the pool's bounds have 3); null without a placement. In Duos it is in team places 1-4, not converted
    /// as the letter is.
    /// </summary>
    public double? HalfWidth { get; init; }
}

/// <summary>
/// The Timewarped tavern of this game: the player's board tribe now, the offer open now (empty when none) in on-screen
/// order, and every Timewarped card of the pool (tier, then letter, then placement) with its numbers for that tribe.
/// </summary>
public sealed record BgTimewarpView(BgTableTribe? Table, IReadOnlyList<BgTimewarpCard> Offer, IReadOnlyList<BgTimewarpCard> Pool)
{
    /// <summary>
    /// State of the own numbers behind the letters (Ok, Loading before the pool's first answer, NotConfigured, Offline,
    /// NotPublished, Rebuilding, NoWindow, Unsupported).
    /// </summary>
    public Hearthpulse.Core.Pool.Own.OwnStatsState State { get; init; }
}

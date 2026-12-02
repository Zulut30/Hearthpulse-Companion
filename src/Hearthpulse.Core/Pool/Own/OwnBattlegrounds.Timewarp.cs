using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// A slice of <c>bg-timewarp</c>: the games of the mode and MMR range the Timewarped tavern opened in. Totals as
/// <see cref="OwnBgHeroSlice"/>: null under five installations, which publishes no rows either; <see cref="Suppressed"/>
/// counts the rows not listed. Rows in the pool's order: those whose placement is precise enough to rank by it, then the
/// others by <see cref="OwnBgTimewarpRow.Offered"/>.
/// </summary>
public sealed record OwnBgTimewarpSlice(int? Games, int? Installs, string Quality, int? Suppressed, IReadOnlyList<OwnBgTimewarpRow> Rows);

/// <summary>
/// A card of the tavern's offers for one board: <see cref="Tribe"/> <c>ALL</c> for every board, else the main tribe of the
/// player's board when the offer opened (<c>MIXED</c> under three of one tribe). The games that offered it there, their
/// installations, the share of them that took it, and the placement of the games that took it.
/// </summary>
public sealed record OwnBgTimewarpRow(string Card, string Tribe, int Offered, int Installs, OwnRate? Pick, OwnPlacement? Placement, string Quality);

public static partial class OwnBattlegrounds
{
    /// <summary>The rules of <c>bg-timewarp</c> this version reads (metric <c>bg.timewarp.records</c>).</summary>
    public const string TimewarpRules = "bg-rec-timewarp-1";

    /// <summary>The Timewarped tavern's cards of one slice. An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.</summary>
    public static Task<OwnStatsAnswer<OwnBgTimewarpSlice>> LoadTimewarpAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-timewarp", TimewarpRules, query, data => Timewarp(data, LastPlace(query)), cancellationToken);

    private static OwnBgTimewarpSlice Timewarp(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"), Rows(data, row => new OwnBgTimewarpRow(
            Text(row, "card"), Text(row, "tribe"), Count(row, "offered"), Count(row, "installs"), OwnStatsClient.Rate(row.GetProperty("pick")),
            Places(row.GetProperty("placement"), last), Text(row, "quality"))));
}

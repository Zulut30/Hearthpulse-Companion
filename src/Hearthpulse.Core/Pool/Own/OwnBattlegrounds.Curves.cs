using System.Globalization;
using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// A slice of <c>bg-curves</c>, every game of the mode and MMR range (a game whose tier-ups are not a whole list counts
/// in the totals only): totals as <see cref="OwnBgHeroSlice"/>, <see cref="Suppressed"/> counting the rows of both lists
/// not listed; <see cref="Tiers"/> in order of tier and turn, <see cref="Curves"/> those precise enough to rank by
/// placement first, then the others by games. The pool does not publish <c>bg-curves</c> now (<c>bg.curve.records</c>
/// in <c>docs/analytics-metrics.md</c>): its route answers <c>unknown_view</c>, read as
/// <see cref="OwnStatsState.Unsupported"/>, until a later package returns the view under new rules.
/// </summary>
public sealed record OwnBgCurveSlice(int? Games, int? Installs, string Quality, int? Suppressed,
    IReadOnlyList<OwnBgTierTurnRow> Tiers, IReadOnlyList<OwnBgCurveRow> Curves);

/// <summary>
/// The games that reached tavern tier <see cref="Tier"/> (2 to 6) on turn <see cref="Turn"/> (a round, 0 before the
/// first shop): their share of the games that reached the tier and their placement. "3 on 3" is the row (3, 3).
/// </summary>
public sealed record OwnBgTierTurnRow(int Tier, int Turn, int Games, int Installs, OwnRate? Share, OwnPlacement? Placement, string Quality);

/// <summary>
/// The games that reached tier 4 on the turns of <see cref="Curve"/> (tiers 2, 3 and 4, as <c>2-3-5</c>): their share of
/// the games that reached tier 4 and their placement.
/// </summary>
public sealed record OwnBgCurveRow(string Curve, int Games, int Installs, OwnRate? Share, OwnPlacement? Placement, string Quality);

public static partial class OwnBattlegrounds
{
    /// <summary>The rules of <c>bg-curves</c> this version reads (metric <c>bg.curve.records</c>).</summary>
    public const string CurveRules = "bg-rec-curve-1";

    /// <summary>
    /// The tavern curves of one slice; <see cref="OwnStatsState.Unsupported"/> while the pool does not publish the view.
    /// An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.
    /// </summary>
    public static Task<OwnStatsAnswer<OwnBgCurveSlice>> LoadCurvesAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-curves", CurveRules, query, data => Curves(data, LastPlace(query)), cancellationToken);

    private static OwnBgCurveSlice Curves(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"),
            [.. data.GetProperty("tiers").EnumerateArray().Select(row => new OwnBgTierTurnRow(
                CurveTier(row), Count(row, "turn"), Count(row, "games"), Count(row, "installs"), OwnStatsClient.Rate(row.GetProperty("share")),
                Places(row.GetProperty("placement"), last), Text(row, "quality")))],
            [.. data.GetProperty("curves").EnumerateArray().Select(row => new OwnBgCurveRow(
                CurveKey(row), Count(row, "games"), Count(row, "installs"), OwnStatsClient.Rate(row.GetProperty("share")),
                Places(row.GetProperty("placement"), last), Text(row, "quality")))]);

    private static int CurveTier(JsonElement row) =>
        Count(row, "tier") is var tier and >= 2 and <= 6 ? tier : throw new FormatException("A tier of bg-curves is 2 to 6.");

    /// <summary>Three turns joined by hyphens, each a whole number (<c>2-3-5</c>); anything else throws.</summary>
    private static string CurveKey(JsonElement row)
    {
        var curve = Text(row, "curve");
        var turns = curve.Split('-');
        return turns.Length == 3 && turns.All(t => t.Length is > 0 and <= 3 && int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            ? curve
            : throw new FormatException("A curve is three turns joined by hyphens.");
    }
}

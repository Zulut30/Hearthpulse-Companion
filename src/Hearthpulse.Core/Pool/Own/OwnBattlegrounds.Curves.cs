using System.Globalization;
using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// A slice of <c>bg-curves</c>, every game of the mode and MMR range (a game without a whole list of tier-ups to tier 4
/// counts in the totals only): totals as <see cref="OwnBgHeroSlice"/>, <see cref="Suppressed"/> counting the curves not
/// listed; <see cref="Curves"/> by games, more first.
/// </summary>
public sealed record OwnBgCurveSlice(int? Games, int? Installs, string Quality, int? Suppressed, IReadOnlyList<OwnBgCurveRow> Curves);

/// <summary>
/// The games that reached tavern tiers 2, 3 and 4 on the turns of <see cref="Curve"/> (<c>2-5-7</c>: tier 2 on turn 2,
/// 3 on 5, 4 on 7; a late turn as <c>4+</c>, <c>7+</c>, <c>9+</c>): their share of the games that reached tier 4, and the
/// placement, top and first places of its games.
/// </summary>
public sealed record OwnBgCurveRow(string Curve, int Games, int Installs, OwnRate? Share, OwnPlacement? Placement, OwnRate? Top, OwnRate? First, string Quality);

public static partial class OwnBattlegrounds
{
    /// <summary>The rules of <c>bg-curves</c> this version reads (metric <c>bg.curve.records</c>).</summary>
    public const string CurveRules = "bg-rec-curve-2";

    /// <summary>The tavern curves of one slice. An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.</summary>
    public static Task<OwnStatsAnswer<OwnBgCurveSlice>> LoadCurvesAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-curves", CurveRules, query, data => Curves(data, LastPlace(query)), cancellationToken);

    private static OwnBgCurveSlice Curves(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"),
            [.. data.GetProperty("curves").EnumerateArray().Select(row => new OwnBgCurveRow(
                CurveKey(row), Count(row, "games"), Count(row, "installs"), OwnStatsClient.Rate(row.GetProperty("share")),
                Places(row.GetProperty("placement"), last), OwnStatsClient.Rate(row.GetProperty("top")), OwnStatsClient.Rate(row.GetProperty("first")),
                Text(row, "quality")))]);

    /// <summary>Three turns joined by hyphens, each a whole number or one followed by <c>+</c> (<c>2-5-9+</c>); anything else throws.</summary>
    private static string CurveKey(JsonElement row)
    {
        var curve = Text(row, "curve");
        var turns = curve.Split('-');
        return turns.Length == 3 && turns.All(t => t.TrimEnd('+') is { Length: > 0 and <= 3 } n && t.Length - n.Length <= 1
                && int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            ? curve
            : throw new FormatException("A curve is three turns joined by hyphens.");
    }
}

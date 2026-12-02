using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// A slice of <c>bg-heropower</c>: the Battlegrounds games of the mode and MMR range whose record holds the hero power
/// presses (<c>bg.hp</c>, sent for a game the app saw from the hero pick). Totals and order as
/// <see cref="OwnBgHeroSlice"/>; <see cref="Suppressed"/> counts the heroes not listed.
/// </summary>
public sealed record OwnBgHeroPowerSlice(int? Games, int? Installs, string Quality, int? Suppressed, IReadOnlyList<OwnBgHeroPowerRow> Rows);

/// <summary>
/// A hero played (card id) and its games of the slice: <see cref="Used"/> the share of them with a press,
/// <see cref="Uses"/> the presses a game (zeros included), <see cref="First"/> the turn of the first press among the games
/// with one, <see cref="Turns"/> for turns 1 to 12 the share of the games still playing on that turn that pressed on it
/// (null where none played on or the pool hid it), and the placement of its games. <see cref="Quality"/> reads
/// <see cref="Used"/>, <see cref="Uses"/> and <see cref="Placement"/>.
/// </summary>
public sealed record OwnBgHeroPowerRow(string Hero, int Games, int Installs, OwnRate? Used, OwnMean? Uses, OwnMean? First,
    IReadOnlyList<OwnRate?> Turns, OwnPlacement? Placement, string Quality);

public static partial class OwnBattlegrounds
{
    /// <summary>The rules of <c>bg-heropower</c> this version reads (metric <c>bg.heropower.records</c>).</summary>
    public const string HeroPowerRules = "bg-rec-heropower-1";

    /// <summary>The turns a row of <c>bg-heropower</c> gives a share for: 1 to 12.</summary>
    private const int HeroPowerTurns = 12;

    /// <summary>The hero power presses of one slice. An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.</summary>
    public static Task<OwnStatsAnswer<OwnBgHeroPowerSlice>> LoadHeroPowersAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-heropower", HeroPowerRules, query, data => HeroPowers(data, LastPlace(query)), cancellationToken);

    private static OwnBgHeroPowerSlice HeroPowers(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"), Rows(data, row => new OwnBgHeroPowerRow(
            Text(row, "hero"), Count(row, "games"), Count(row, "installs"), OwnStatsClient.Rate(row.GetProperty("used")), Presses(row.GetProperty("uses")),
            Turn(row.GetProperty("first")), PressTurns(row.GetProperty("turns")), Places(row.GetProperty("placement"), last), Text(row, "quality"))));

    /// <summary>Presses a game (<c>MEAN</c>); null as the client reads it, or below 0.</summary>
    private static OwnMean? Presses(JsonElement x) => OwnStatsClient.Mean(x) is { } m && !(m.Mean < 0) ? m : null;

    /// <summary>The twelve turns of a row, each a <c>RATE</c> or null; another length throws.</summary>
    private static IReadOnlyList<OwnRate?> PressTurns(JsonElement turns) =>
        turns.ValueKind == JsonValueKind.Array && turns.GetArrayLength() == HeroPowerTurns
            ? [.. turns.EnumerateArray().Select(OwnStatsClient.Rate)]
            : throw new FormatException("turns is a list of 12.");
}

using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// Which games a Battlegrounds view of Hearthpulse's own numbers counts: the mode (<c>solo</c> or <c>duos</c>), the MMR
/// range (one of <see cref="OwnBattlegrounds.MmrRanges"/>), the window (<c>patch</c>, <c>7d</c> or <c>30d</c>) and the
/// balance patch (an id from <see cref="OwnStatsAnswer{T}.Windows"/>, or <c>unknown</c>); the pool's newest patch as a
/// whole when those two are null.
/// </summary>
public sealed record OwnBgQuery(string Mode, string Mmr = "all", string? Window = null, string? Patch = null);

/// <summary>
/// A slice of <c>bg-heroes</c>: every Battlegrounds game of the mode and MMR range, the same games as the slices of the
/// other three views. <see cref="Games"/>, <see cref="Installs"/> and <see cref="Suppressed"/> are null in a slice of
/// fewer than five installations, which publishes no rows either; <see cref="Quality"/> is <c>ok</c> or
/// <c>small_sample</c>; <see cref="Suppressed"/> counts the heroes not listed. Rows come in the pool's order: the heroes
/// whose placement is precise enough to rank by it, then the others by <see cref="OwnBgHeroRow.Offered"/>, a row without
/// it last.
/// </summary>
public sealed record OwnBgHeroSlice(int? Games, int? Installs, string Quality, int? Suppressed, IReadOnlyList<OwnBgHeroRow> Rows);

/// <summary>
/// A hero (card id) of a slice: the games that offered it, the installations of the games it was offered or picked in,
/// the share of the offers that picked it, and the placement, top (top 4 solo, top 2 in Duos) and first places of the
/// games that picked it. A number is null below five installations among its own games, <see cref="Offered"/> with the
/// share it is the denominator of; <see cref="Quality"/> is <c>small_sample</c> when any of them has no value.
/// </summary>
public sealed record OwnBgHeroRow(string Hero, int? Offered, int Installs, OwnRate? Pick, OwnPlacement? Placement, OwnRate? Top, OwnRate? First, string Quality);

/// <summary>
/// A slice of <c>bg-trinkets</c>, every game of the mode and MMR range (a game without trinkets counts in the totals
/// only); totals and order as <see cref="OwnBgHeroSlice"/>.
/// </summary>
public sealed record OwnBgTrinketSlice(int? Games, int? Installs, string Quality, int? Suppressed, IReadOnlyList<OwnBgTrinketRow> Rows);

/// <summary>
/// A trinket (card id) of a slice: the games that offered it, the share of them that picked it, and the placement and
/// top places of the games that picked it. A trinket row names no installations.
/// </summary>
public sealed record OwnBgTrinketRow(string Trinket, int Offered, OwnRate? Pick, OwnPlacement? Placement, OwnRate? Top, string Quality);

/// <summary>
/// A slice of <c>bg-comps</c>, every game of the mode and MMR range (a game without a main tribe of the final board
/// counts in the totals only); totals as <see cref="OwnBgHeroSlice"/>; the comps precise enough to rank by placement
/// first, then the others by games.
/// </summary>
public sealed record OwnBgCompSlice(int? Games, int? Installs, string Quality, int? Suppressed, IReadOnlyList<OwnBgCompRow> Rows);

/// <summary>
/// A main tribe of the final board (a tribe id such as <c>MURLOC</c>, or <c>MIXED</c>): its games and installations,
/// its share of the slice's games with a comp, and the placement, top and first places of its games.
/// </summary>
public sealed record OwnBgCompRow(string Comp, int Games, int Installs, OwnRate? Share, OwnPlacement? Placement, OwnRate? Top, OwnRate? First, string Quality);

/// <summary>
/// A slice of <c>bg-tierups</c>, every game of the mode and MMR range (a game whose tier-ups are not a whole list counts
/// in the totals only): totals as <see cref="OwnBgHeroSlice"/>, no count of hidden rows (a tier under the threshold is
/// just absent), the tiers in order.
/// </summary>
public sealed record OwnBgTierUpSlice(int? Games, int? Installs, string Quality, IReadOnlyList<OwnBgTierUpRow> Rows);

/// <summary>
/// A tavern tier (2 to 7) and the games whose whole list of tier-ups (tier 2, 3, ... in a row) reached it: the mean turn
/// on which the tavern got to it (a round, 1 the first shop, 0 before it; never precise enough to rank) and the mean final
/// place of those games.
/// </summary>
public sealed record OwnBgTierUpRow(int Tier, int Games, int Installs, OwnMean? Turn, OwnMean? Placement, string Quality);

/// <summary>
/// Hearthpulse's own Battlegrounds numbers from game records (task pro-collection, package D1): heroes, trinkets, final
/// comps and tavern tier-ups per mode and MMR range, the views <c>bg-heroes</c>, <c>bg-trinkets</c>, <c>bg-comps</c> and
/// <c>bg-tierups</c> read through <see cref="OwnStatsClient"/>. An answer counted by rules this version does not read is
/// <see cref="OwnStatsState.Unsupported"/>, without its data; a value that cannot be true for the mode (a Duos place above
/// 4, a turn before 0) is hidden, never repaired.
/// </summary>
public static partial class OwnBattlegrounds
{
    /// <summary>The rules of <c>bg-heroes</c> this version reads (metric <c>bg.hero.records</c>).</summary>
    public const string HeroRules = "bg-rec-hero-1";

    /// <summary>The rules of <c>bg-trinkets</c> this version reads (metric <c>bg.trinket.records</c>).</summary>
    public const string TrinketRules = "bg-rec-trinket-1";

    /// <summary>The rules of <c>bg-comps</c> this version reads (metric <c>bg.comp.records</c>).</summary>
    public const string CompRules = "bg-rec-comp-1";

    /// <summary>The rules of <c>bg-tierups</c> this version reads (metric <c>bg.tierup.records</c>).</summary>
    public const string TierUpRules = "bg-rec-tierup-1";

    private static readonly string[] WindowNames = ["patch", "7d", "30d"];

    /// <summary>The modes the views take.</summary>
    public static IReadOnlyList<string> Modes { get; } = ["solo", "duos"];

    /// <summary>The MMR ranges the views take, every rating first.</summary>
    public static IReadOnlyList<string> MmrRanges { get; } = ["all", "0-3999", "4000-5999", "6000-7999", "8000+"];

    /// <summary>The heroes of one slice. An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.</summary>
    public static Task<OwnStatsAnswer<OwnBgHeroSlice>> LoadHeroesAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-heroes", HeroRules, query, data => Heroes(data, LastPlace(query)), cancellationToken);

    /// <summary>The trinkets of one slice. An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.</summary>
    public static Task<OwnStatsAnswer<OwnBgTrinketSlice>> LoadTrinketsAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-trinkets", TrinketRules, query, data => Trinkets(data, LastPlace(query)), cancellationToken);

    /// <summary>The final comps of one slice. An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.</summary>
    public static Task<OwnStatsAnswer<OwnBgCompSlice>> LoadCompsAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-comps", CompRules, query, data => Comps(data, LastPlace(query)), cancellationToken);

    /// <summary>The tavern tier-ups of one slice. An unknown mode, MMR range or window throws <see cref="ArgumentException"/>.</summary>
    public static Task<OwnStatsAnswer<OwnBgTierUpSlice>> LoadTierUpsAsync(OwnStatsClient client, OwnBgQuery query, CancellationToken cancellationToken = default) =>
        LoadAsync(client, "bg-tierups", TierUpRules, query, data => TierUps(data, LastPlace(query)), cancellationToken);

    private static async Task<OwnStatsAnswer<T>> LoadAsync<T>(OwnStatsClient client, string view, string rules, OwnBgQuery query,
        Func<JsonElement, T> parseData, CancellationToken cancellationToken) where T : class
    {
        ArgumentNullException.ThrowIfNull(client);
        var parameters = Parameters(query);
        var answer = await client.LoadAsync(view, parameters, parseData, cancellationToken).ConfigureAwait(false);
        if (answer.State != OwnStatsState.Ok || string.Equals(answer.RulesVersion, rules, StringComparison.Ordinal))
        {
            return answer;
        }

        // Numbers counted by other rules may mean something else under the same names: not shown.
        Diag.Info($"Own statistics: {view}: counted by rules this version does not read");
        return answer with { State = OwnStatsState.Unsupported, Period = null, Data = null };
    }

    /// <summary>The query as the pool takes it; an unknown mode, MMR range or window is the caller's mistake and throws.</summary>
    private static KeyValuePair<string, string>[] Parameters(OwnBgQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!Modes.Contains(query.Mode, StringComparer.Ordinal))
        {
            throw new ArgumentException("A Battlegrounds mode is solo or duos.", nameof(query));
        }

        if (!MmrRanges.Contains(query.Mmr, StringComparer.Ordinal))
        {
            throw new ArgumentException("An MMR range is one of OwnBattlegrounds.MmrRanges.", nameof(query));
        }

        if (query.Window is { } window && !WindowNames.Contains(window, StringComparer.Ordinal))
        {
            throw new ArgumentException("A window is patch, 7d or 30d.", nameof(query));
        }

        List<KeyValuePair<string, string>> parameters = [new("mode", query.Mode), new("mmr", query.Mmr)];
        if (query.Window is { } name)
        {
            parameters.Add(new("window", name));
        }

        if (query.Patch is { } patch)
        {
            parameters.Add(new("patch", patch));
        }

        return [.. parameters];
    }

    /// <summary>The last place of the query's mode: eight players solo, four teams in Duos.</summary>
    private static int LastPlace(OwnBgQuery query) => string.Equals(query.Mode, "duos", StringComparison.Ordinal) ? 4 : 8;

    private static OwnBgHeroSlice Heroes(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"), Rows(data, row => new OwnBgHeroRow(
            Text(row, "hero"), Total(row, "offered"), Count(row, "installs"), OwnStatsClient.Rate(row.GetProperty("pick")),
            Places(row.GetProperty("placement"), last), OwnStatsClient.Rate(row.GetProperty("top")), OwnStatsClient.Rate(row.GetProperty("first")),
            Text(row, "quality"))));

    private static OwnBgTrinketSlice Trinkets(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"), Rows(data, row => new OwnBgTrinketRow(
            Text(row, "trinket"), Count(row, "offered"), OwnStatsClient.Rate(row.GetProperty("pick")), Places(row.GetProperty("placement"), last),
            OwnStatsClient.Rate(row.GetProperty("top")), Text(row, "quality"))));

    private static OwnBgCompSlice Comps(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"), Rows(data, row => new OwnBgCompRow(
            Text(row, "comp"), Count(row, "games"), Count(row, "installs"), OwnStatsClient.Rate(row.GetProperty("share")),
            Places(row.GetProperty("placement"), last), OwnStatsClient.Rate(row.GetProperty("top")), OwnStatsClient.Rate(row.GetProperty("first")),
            Text(row, "quality"))));

    private static OwnBgTierUpSlice TierUps(JsonElement data, int last) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Rows(data, row => new OwnBgTierUpRow(
            Tier(row), Count(row, "games"), Count(row, "installs"), Turn(row.GetProperty("turn")), MeanPlace(row.GetProperty("placement"), last),
            Text(row, "quality"))));

    /// <summary>A <c>PLACEMENT</c> of a mode with <paramref name="last"/> places; null as the client reads it, or with a mean or a distribution of another mode.</summary>
    private static OwnPlacement? Places(JsonElement x, int last) =>
        OwnStatsClient.Placement(x) is { } p && !(p.Mean > last) && (p.Distribution is null || p.Distribution.Count == last) ? p : null;

    /// <summary>A mean place (<c>MEAN</c>); null as the client reads it, or with a mean outside 1..<paramref name="last"/>.</summary>
    private static OwnMean? MeanPlace(JsonElement x, int last) =>
        OwnStatsClient.Mean(x) is { } m && !(m.Mean < 1) && !(m.Mean > last) ? m : null;

    /// <summary>A mean turn (<c>MEAN</c>); null as the client reads it, or below turn 0.</summary>
    private static OwnMean? Turn(JsonElement x) => OwnStatsClient.Mean(x) is { } m && !(m.Mean < 0) ? m : null;

    private static int Tier(JsonElement row) =>
        Count(row, "tier") is var tier and >= 2 and <= 7 ? tier : throw new FormatException("A tavern tier is 2 to 7.");

    private static IReadOnlyList<T> Rows<T>(JsonElement data, Func<JsonElement, T> read) => [.. data.GetProperty("rows").EnumerateArray().Select(read)];

    /// <summary>
    /// A count the pool may hide (a slice's total, a hero's offered): null where it did; a missing key or anything but a
    /// whole count throws.
    /// </summary>
    private static int? Total(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : Count(x, name);

    private static int Count(JsonElement x, string name) =>
        x.GetProperty(name).GetInt32() is var count and >= 0 ? count : throw new FormatException($"{name} is not a count.");

    private static string Text(JsonElement x, string name) =>
        x.GetProperty(name).GetString() is { Length: > 0 } text ? text : throw new FormatException($"{name} is not a text.");
}

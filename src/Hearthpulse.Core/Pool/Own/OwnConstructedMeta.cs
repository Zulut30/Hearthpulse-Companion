using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// Hearthpulse's own Constructed meta from game records (TASK-2026-11-26-pro-collection C2, contract K5): the archetype
/// tier list (<c>constructed-archetypes</c>), the classes (<c>constructed-classes</c>) and the matchups
/// (<c>constructed-matchups</c>), each one slice of Ranked Standard or Wild at a time, read through
/// <see cref="OwnStatsClient"/>. The archetypes are the pool's, named by its own copy of the app's rules; the opponent's
/// archetype appears only here, as an aggregate. An answer computed under rules this app does not know, or numbers that
/// name no rules, is <see cref="OwnStatsState.Unsupported"/> without data: its numbers may mean something else.
/// </summary>
public static class OwnConstructedMeta
{
    /// <summary>The key of the tier list's view: its route and its copy files.</summary>
    public const string ArchetypesView = "constructed-archetypes";

    /// <summary>The key of the classes' view.</summary>
    public const string ClassesView = "constructed-classes";

    /// <summary>The key of the matchups' view.</summary>
    public const string MatchupsView = "constructed-matchups";

    // The rules of each metric this app knows (docs/analytics-metrics.json).
    private const string ArchetypesRules = "cons-arch-1";
    private const string ClassesRules = "cons-class-1";
    private const string MatchupsRules = "cons-matchup-1";

    /// <summary>The archetype tier list of one slice.</summary>
    public static Task<OwnStatsAnswer<OwnArchetypeSlice>> LoadArchetypesAsync(OwnStatsClient client, OwnConstructedMetaQuery query,
        CancellationToken cancellationToken = default) =>
        LoadAsync(client, ArchetypesView, ArchetypesRules, Parameters(query), ParseArchetypes, cancellationToken);

    /// <summary>The classes of one slice.</summary>
    public static Task<OwnStatsAnswer<OwnClassSlice>> LoadClassesAsync(OwnStatsClient client, OwnConstructedMetaQuery query,
        CancellationToken cancellationToken = default) =>
        LoadAsync(client, ClassesView, ClassesRules, Parameters(query), ParseClasses, cancellationToken);

    /// <summary>The matchups of one slice, archetype by archetype or class by class.</summary>
    public static Task<OwnStatsAnswer<OwnMatchupSlice>> LoadMatchupsAsync(OwnStatsClient client, OwnConstructedMetaQuery query,
        OwnMatchupGrouping by, CancellationToken cancellationToken = default)
    {
        var parameters = Parameters(query);
        parameters.Add(new("by", by == OwnMatchupGrouping.Class ? "class" : "archetype"));
        return LoadAsync(client, MatchupsView, MatchupsRules, parameters, ParseMatchups, cancellationToken);
    }

    /// <summary>
    /// The <c>data</c> of <c>constructed-archetypes</c>. Throws on a shape it does not know, which makes the whole answer
    /// offline; a number object the pool hid, or one that cannot be true, reads as null.
    /// </summary>
    public static OwnArchetypeSlice ParseArchetypes(JsonElement data) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Total(data, "suppressed"), Rows(data, row =>
            new OwnArchetypeRow(OptionalText(row, "arch"), Text(row, "cls"), Count(row, "games"), Count(row, "installs"), Rate(row, "winrate"),
                Rate(row, "shareClass"), Rate(row, "shareAll"), Rate(row, "first"), Rate(row, "coin"), Text(row, "quality"))));

    /// <summary>The <c>data</c> of <c>constructed-classes</c>; read as <see cref="ParseArchetypes"/>.</summary>
    public static OwnClassSlice ParseClasses(JsonElement data) =>
        new(Total(data, "games"), Total(data, "installs"), Text(data, "quality"), Rows(data, row =>
            new OwnClassRow(Text(row, "cls"), Count(row, "games"), Count(row, "installs"), Rate(row, "winrate"), Rate(row, "share"),
                Rate(row, "first"), Rate(row, "coin"), Text(row, "quality"))));

    /// <summary>The <c>data</c> of <c>constructed-matchups</c>; read as <see cref="ParseArchetypes"/>.</summary>
    public static OwnMatchupSlice ParseMatchups(JsonElement data) =>
        new(Total(data, "suppressed"), Rows(data, row =>
            new OwnMatchupRow(Text(row, "a"), Text(row, "b"), Count(row, "games"), Count(row, "installs"), Rate(row, "winrate"), Text(row, "quality"))));

    private static async Task<OwnStatsAnswer<T>> LoadAsync<T>(OwnStatsClient client, string view, string rules,
        List<KeyValuePair<string, string>> query, Func<JsonElement, T> parse, CancellationToken cancellationToken) where T : class
    {
        ArgumentNullException.ThrowIfNull(client);
        var answer = await client.LoadAsync(view, query, parse, cancellationToken).ConfigureAwait(false);
        // Numbers are shown only under the rules named here: an answer with data that names none may mean anything.
        var foreign = answer.State == OwnStatsState.Ok
            ? !string.Equals(answer.RulesVersion, rules, StringComparison.Ordinal)
            : answer.RulesVersion is { } named && !string.Equals(named, rules, StringComparison.Ordinal);
        return foreign ? answer with { State = OwnStatsState.Unsupported, Period = null, Data = null } : answer;
    }

    private static List<KeyValuePair<string, string>> Parameters(OwnConstructedMetaQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        List<KeyValuePair<string, string>> parameters = [new("fmt", query.Format), new("rank", query.Rank)];
        if (query.Window is { } window)
        {
            parameters.Add(new("window", window));
        }

        if (query.Patch is { } patch)
        {
            parameters.Add(new("patch", patch));
        }

        return parameters;
    }

    private static List<T> Rows<T>(JsonElement data, Func<JsonElement, T> row)
    {
        var rows = data.GetProperty("rows");
        if (rows.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("rows is not a list");
        }

        return rows.EnumerateArray().Select(row).ToList();
    }

    /// <summary>A total of the slice: null where the pool hid it.</summary>
    private static int? Total(JsonElement x, string name) =>
        x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : Count(x, name);

    /// <summary>A whole non-negative count.</summary>
    private static int Count(JsonElement x, string name) =>
        x.GetProperty(name).GetInt32() is var count and >= 0 ? count : throw new FormatException(name + " is negative");

    private static string Text(JsonElement x, string name) =>
        x.GetProperty(name).GetString() ?? throw new FormatException(name + " is null");

    private static string? OptionalText(JsonElement x, string name) => x.GetProperty(name).GetString();

    private static OwnRate? Rate(JsonElement x, string name) => OwnStatsClient.Rate(x.GetProperty(name));
}

/// <summary>
/// A slice of the Constructed views: format (<c>standard</c> or <c>wild</c>), rank bucket (<c>all</c>, <c>bronze</c> …
/// <c>legend</c>, <c>d4-1</c>, <c>d4-legend</c>), and the window (<c>patch</c>, <c>7d</c>, <c>30d</c>) and balance patch
/// (an id or <c>unknown</c>); null leaves those two to the pool: the newest patch, whole.
/// </summary>
public sealed record OwnConstructedMetaQuery(string Format, string Rank, string? Window = null, string? Patch = null);

/// <summary>How <see cref="OwnConstructedMeta.LoadMatchupsAsync"/> pairs the games.</summary>
public enum OwnMatchupGrouping
{
    /// <summary>The pool's archetype of the player's deck against the opponent's; games with either unknown are left out.</summary>
    Archetype,

    /// <summary>The player's class against the opponent's.</summary>
    Class,
}

/// <summary>
/// The archetype tier list of one slice. <see cref="Games"/>, <see cref="Installs"/> and <see cref="Suppressed"/> (rows
/// under five installations or hidden so that no subtraction gives them) are null in a slice of fewer than five
/// installations, <see cref="Quality"/> <c>small_sample</c>. Rows: rankable win rates first, highest first, then by games.
/// </summary>
public sealed record OwnArchetypeSlice(int? Games, int? Installs, string Quality, int? Suppressed, IReadOnlyList<OwnArchetypeRow> Rows);

/// <summary>
/// One archetype of a class; <see cref="Arch"/> null is the class's decks the pool does not recognise. Win rates count
/// W of W + L (a tie is a game, not a win rate), <see cref="First"/> going first, <see cref="Coin"/> with the Coin;
/// <see cref="ShareClass"/> is the games of the archetype among its class's, <see cref="ShareAll"/> among the slice's.
/// </summary>
public sealed record OwnArchetypeRow(string? Arch, string Cls, int Games, int Installs, OwnRate? Winrate, OwnRate? ShareClass, OwnRate? ShareAll,
    OwnRate? First, OwnRate? Coin, string Quality);

/// <summary>The classes of one slice; totals as in <see cref="OwnArchetypeSlice"/>, without a suppressed count: a class under the threshold is just absent.</summary>
public sealed record OwnClassSlice(int? Games, int? Installs, string Quality, IReadOnlyList<OwnClassRow> Rows);

/// <summary>One class: its win rates as in <see cref="OwnArchetypeRow"/>, <see cref="Share"/> its games among the slice's.</summary>
public sealed record OwnClassRow(string Cls, int Games, int Installs, OwnRate? Winrate, OwnRate? Share, OwnRate? First, OwnRate? Coin, string Quality);

/// <summary>
/// The matchups of one slice, cells in (<see cref="OwnMatchupRow.A"/>, <see cref="OwnMatchupRow.B"/>) order, not ranked;
/// <see cref="Suppressed"/> null in a slice of fewer than five installations.
/// </summary>
public sealed record OwnMatchupSlice(int? Suppressed, IReadOnlyList<OwnMatchupRow> Rows);

/// <summary>
/// The games of <see cref="A"/> (the recording player's archetype or class) against <see cref="B"/> (the opponent's):
/// <see cref="Winrate"/> is W of W + L from <see cref="A"/>'s side. B against A is another cell, from other players' games.
/// </summary>
public sealed record OwnMatchupRow(string A, string B, int Games, int Installs, OwnRate? Winrate, string Quality);

using System.Text.Json;
using Hearthpulse.Core.Data;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// Popular deck lists of Hearthpulse's own numbers: view <c>constructed-decks</c> of the stats pool, metric
/// <c>constructed.deck</c> (docs/analytics-metrics.md). A list is published from 50 games of 5 installations with its
/// canonical code: the class's default hero, the format, the main deck and the sideboard most installations played.
/// </summary>
public static class OwnDecks
{
    /// <summary>The view's key, the last segment of its route.</summary>
    public const string View = "constructed-decks";

    /// <summary>The metric's id in docs/analytics-metrics.json.</summary>
    public const string Metric = "constructed.deck";

    /// <summary>The rules this reader understands: an answer of other rules is not read as this one.</summary>
    public const string Rules = "cons-deck-1";

    /// <summary>
    /// The lists of one format, rank bucket and window, of every class or one. An answer of other rules is
    /// <see cref="OwnStatsState.Unsupported"/> without data: its numbers may mean something else.
    /// </summary>
    public static async Task<OwnStatsAnswer<OwnDeckSlice>> LoadAsync(OwnStatsClient client, OwnDecksQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(query);
        var answer = await client.LoadAsync(View, query.Parameters(), Parse, cancellationToken).ConfigureAwait(false);
        if (answer.State != OwnStatsState.Ok || answer.RulesVersion == Rules)
        {
            return answer;
        }

        Diag.Info($"Own statistics: {View}: rules {answer.RulesVersion}, this version reads {Rules}");
        return answer with { State = OwnStatsState.Unsupported, Period = null, Data = null };
    }

    /// <summary>
    /// The view's <c>data</c>, <c>{minGames, suppressed, rows}</c>. Throws on a shape it does not know, and on a row whose
    /// code does not read into the list its key names (the code a player would copy): the answer is then not this view's.
    /// </summary>
    public static OwnDeckSlice Parse(JsonElement data)
    {
        var rows = new List<OwnDeckRow>();
        foreach (var row in data.GetProperty("rows").EnumerateArray())
        {
            rows.Add(Row(row));
        }

        return new OwnDeckSlice(data.GetProperty("minGames").GetInt32(), OwnRead.Total(data, "suppressed"), rows);
    }

    private static OwnDeckRow Row(JsonElement row)
    {
        var key = OwnRead.Text(row, "key");
        var code = OwnRead.Text(row, "code");
        if (DeckRecords.CardListKey(code) != key)
        {
            throw new FormatException("a deck row whose code is not its list");
        }

        var vsClass = new Dictionary<string, OwnRate?>(StringComparer.Ordinal);
        foreach (var cell in row.GetProperty("vsClass").EnumerateObject())
        {
            vsClass[cell.Name] = OwnStatsClient.Rate(cell.Value);
        }

        return new OwnDeckRow(key, code, OwnRead.Text(row, "cls"), OwnRead.NullableText(row, "arch"), row.GetProperty("games").GetInt32(),
            row.GetProperty("installs").GetInt32(), OwnStatsClient.Rate(row.GetProperty("winrate")), OwnStatsClient.Mean(row.GetProperty("secs")),
            OwnStatsClient.Mean(row.GetProperty("turns")), vsClass, OwnRead.Text(row, "quality"));
    }
}

/// <summary>
/// What <see cref="OwnDecks.LoadAsync"/> asks for: <paramref name="Format"/> <c>standard</c> or <c>wild</c>, the rank
/// bucket (<c>all</c>, a league, <c>d4-1</c>, <c>d4-legend</c>), one class (<c>MAGE</c>) or every class, and the window
/// (<c>patch</c>, <c>7d</c>, <c>30d</c>) and balance patch (an id or <c>unknown</c>) - the newest patch when null.
/// </summary>
public sealed record OwnDecksQuery(string Format, string Rank = "all", string? Class = null, string? Window = null, string? Patch = null)
{
    internal IReadOnlyList<KeyValuePair<string, string>> Parameters() => OwnRead.Parameters(Format, Rank, Class, Window, Patch);
}

/// <summary>
/// One answer of <c>constructed-decks</c>: the games a list needs (<see cref="MinGames"/>, 50), how many lists of the slice
/// are not listed (null when the slice publishes nothing: fewer than 5 installations played it), and the listed lists.
/// </summary>
public sealed record OwnDeckSlice(int MinGames, int? Suppressed, IReadOnlyList<OwnDeckRow> Rows);

/// <summary>
/// A published list, field by field as the view's <c>data</c> names them: its key (<c>"&lt;dbf&gt;x&lt;copies&gt;,…"</c>,
/// <see cref="DeckRecords.CardListKey"/>), the code to copy (checked to read into that list), the class and the pool's
/// archetype (null: not recognised), its games and installations, the win rate, the mean length in seconds and in turns,
/// the win rate against each class (every class, null where too few played it) and <c>ok</c> or <c>small_sample</c>.
/// </summary>
public sealed record OwnDeckRow(string Key, string Code, string Cls, string? Arch, int Games, int Installs, OwnRate? Winrate,
    OwnMean? Secs, OwnMean? Turns, IReadOnlyDictionary<string, OwnRate?> VsClass, string Quality);

/// <summary>Reading helpers the views of C3 share: texts, totals and the query of a Constructed slice.</summary>
internal static class OwnRead
{
    /// <summary>A text the view always gives; a missing key or a value that is not text throws.</summary>
    public static string Text(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? throw new FormatException($"{name} is null");

    /// <summary>A text that may be null; a missing key or another kind of value throws.</summary>
    public static string? NullableText(JsonElement element, string name) => element.GetProperty(name).GetString();

    /// <summary>A total of the slice: null where the pool hid it; a missing key, text or a number that is not a whole int throws.</summary>
    public static int? Total(JsonElement element, string name) =>
        element.GetProperty(name) is { ValueKind: JsonValueKind.Null } ? null : element.GetProperty(name).GetInt32();

    /// <summary>The parameters of a Constructed slice, the optional ones only when given.</summary>
    public static List<KeyValuePair<string, string>> Parameters(string format, string rank, string? playerClass, string? window, string? patch)
    {
        var list = new List<KeyValuePair<string, string>> { new("fmt", format), new("rank", rank) };
        if (playerClass is { Length: > 0 })
        {
            list.Add(new("cls", playerClass));
        }

        if (window is { Length: > 0 })
        {
            list.Add(new("window", window));
        }

        if (patch is { Length: > 0 })
        {
            list.Add(new("patch", patch));
        }

        return list;
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// Hearthpulse's own mulligan guide (metric <c>mulligan.card</c>; docs/analytics-metrics.md): view
/// <c>constructed-mulligan</c> of the stats pool, HSReplay's six numbers per card of one slice over Ranked game records.
/// Never mixed into the external guide: the keep/replace call and the estimate of the hand do not read them.
/// </summary>
public static partial class OwnMulligan
{
    public const string View = "constructed-mulligan";

    public const string Metric = "mulligan.card";

    /// <summary>The rules this client reads; an answer of other rules is not trusted.</summary>
    public const string Rules = "mull-card-1";

    /// <summary>The pool lists no card made of fewer installations; a row below it is dropped here as well.</summary>
    public const int MinInstallations = 5;

    [GeneratedRegex("^[A-Za-z0-9_]{3,64}\\z")]
    private static partial Regex CardId();

    /// <summary>
    /// One slice of the guide. <see cref="OwnStatsAnswer{T}.Data"/> is the slice when the state is
    /// <see cref="OwnStatsState.Ok"/>; trust it only with <see cref="OwnStatsAnswer{T}.RulesVersion"/> equal to
    /// <see cref="Rules"/> (<see cref="SliceOf"/> does both). Never throws for what the pool, the network or the disk does.
    /// </summary>
    public static Task<OwnStatsAnswer<OwnMulliganSlice>> LoadAsync(OwnStatsClient client, OwnMulliganQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(query);
        return client.LoadAsync(View, query.Parameters(), Parse, cancellationToken);
    }

    /// <summary>
    /// The published slice of an answer, with what was asked, the period and the snapshot's time; null for any other state,
    /// another metric or other rules, and for a slice the pool hides or that lists no card (review m6: the overlay shows
    /// its numbers only where they exist).
    /// </summary>
    public static OwnMulliganSlice? SliceOf(OwnStatsAnswer<OwnMulliganSlice> answer, OwnMulliganQuery query)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer is { State: OwnStatsState.Ok, Metric: Metric, RulesVersion: Rules, Data: { Games: not null, Cards.Count: > 0 } data }
            ? data with { Query = query, Period = answer.Period, Published = answer.Published }
            : null;
    }

    /// <summary>
    /// The view's <c>data</c> (contract K5): <c>{games, installs, quality, base, suppressed, cards}</c>. Read without
    /// trusting the pool: a count that is not whole and non-negative is null, a number that cannot be true is null
    /// (<see cref="OwnStatsClient.Rate"/>), a card row without a card id or under <see cref="MinInstallations"/> is
    /// dropped. Throws on a shape it does not know (not an object, no list of cards): the client takes that for no answer.
    /// </summary>
    public static OwnMulliganSlice Parse(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("cards", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Not the data of the mulligan guide.");
        }

        var cards = new List<OwnMulliganCard>();
        foreach (var row in list.EnumerateArray())
        {
            if (Card(row) is { } card)
            {
                cards.Add(card);
            }
        }

        return new OwnMulliganSlice(Count(data, "games"), Count(data, "installs"), Quality(data), Rate(data, "base"), Count(data, "suppressed"), cards);
    }

    private static OwnMulliganCard? Card(JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object || Text(row, "card") is not { } id || !CardId().IsMatch(id)
            || Count(row, "installs") is not { } installs || installs < MinInstallations)
        {
            return null;
        }

        var delta = row.TryGetProperty("delta", out var d) && d.ValueKind == JsonValueKind.Object
            ? new OwnMulliganDelta(Difference(d, "opening"), Difference(d, "drawn"), Difference(d, "played"))
            : new OwnMulliganDelta(null, null, null);
        return new OwnMulliganCard(id, installs, Rate(row, "kept"), Rate(row, "opening"), Rate(row, "drawn"), Rate(row, "played"),
            Mean(row, "turnsHeld"), Mean(row, "turnPlayed"), delta, Quality(row));
    }

    private static OwnRate? Rate(JsonElement element, string name) => element.TryGetProperty(name, out var x) ? OwnStatsClient.Rate(x) : null;

    private static OwnMean? Mean(JsonElement element, string name) => element.TryGetProperty(name, out var x) ? OwnStatsClient.Mean(x) : null;

    /// <summary>A difference of two shares: -1..1, else null.</summary>
    private static double? Difference(JsonElement element, string name) =>
        element.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetDouble(out var value) && value is >= -1 and <= 1 ? value : null;

    private static int? Count(JsonElement element, string name) =>
        element.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var value) && value >= 0 ? value : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;

    /// <summary>"ok" or "small_sample"; anything else reads as a small sample.</summary>
    private static string Quality(JsonElement element) => Text(element, "quality") == OwnMulliganSlice.Ok ? OwnMulliganSlice.Ok : OwnMulliganSlice.SmallSample;
}

/// <summary>
/// What a slice of the guide is asked for: the format (<c>standard</c>, <c>wild</c>), the rank bucket (<c>all</c>,
/// <c>bronze</c> … <c>diamond</c>, <c>d4-1</c>, <c>legend</c>, <c>d4-legend</c>), the class (<c>MAGE</c>), the pool's
/// archetype within it (HSGuru's name; null for the class's slice), the coin (<c>any</c>, <c>first</c>, <c>coin</c>),
/// and the window (<c>patch</c>, <c>7d</c>, <c>30d</c>) and patch, null for the pool's newest.
/// </summary>
public sealed record OwnMulliganQuery(string Format, string Rank, string Class, string? Archetype = null, string Coin = "any", string? Window = null, string? Patch = null)
{
    /// <summary>The parameters of the request; the class in capitals, as the pool keeps it.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Parameters()
    {
        var list = new List<KeyValuePair<string, string>>
        {
            new("fmt", Format), new("rank", Rank), new("cls", Class.ToUpperInvariant()), new("coin", Coin),
        };
        if (Archetype is not null)
        {
            list.Add(new("arch", Archetype));
        }

        if (Window is not null)
        {
            list.Add(new("window", Window));
        }

        if (Patch is not null)
        {
            list.Add(new("patch", Patch));
        }

        return list;
    }
}

/// <summary>
/// One slice of the guide, the view's <c>data</c> (contract K5): totals null under the pool's thresholds or for a slice
/// nobody played; <see cref="Base"/> is the win rate the cards' deltas are measured against; cards with a rankable
/// opening win rate first. <see cref="Query"/>, <see cref="Period"/> and <see cref="Published"/> are set by
/// <see cref="OwnMulligan.SliceOf"/>; the guide in the game adds <see cref="Asked"/> and <see cref="ArchetypeName"/>.
/// </summary>
public sealed record OwnMulliganSlice(int? Games, int? Installs, string Quality, OwnRate? Base, int? Suppressed, IReadOnlyList<OwnMulliganCard> Cards)
{
    public const string Ok = "ok";

    public const string SmallSample = "small_sample";

    private IReadOnlyDictionary<string, OwnMulliganCard>? _byId;

    /// <summary>The slice these numbers are: format, rank bucket, class, the pool's archetype key or null, coin, window.</summary>
    public OwnMulliganQuery? Query { get; init; }

    /// <summary>
    /// The guide in the game: the deck's own slice, which it asked first; <see cref="Query"/> is wider when that slice had
    /// no value (any coin, then every rank, then the class). Null outside the game.
    /// </summary>
    public OwnMulliganQuery? Asked { get; init; }

    /// <summary>The name of <see cref="Query"/>'s archetype in the interface language; null for a class's slice or outside the game.</summary>
    public string? ArchetypeName { get; init; }

    public OwnPeriod? Period { get; init; }

    /// <summary>When the pool published these numbers (Unix milliseconds, UTC); null when it did not say.</summary>
    public long? Published { get; init; }

    /// <summary>Whether some card has a number with a value: a slice listing only counts shows nothing in the overlay.</summary>
    public bool HasValues => Cards.Any(c => c.Kept?.Value is not null || c.Opening?.Value is not null || c.Drawn?.Value is not null
        || c.Played?.Value is not null || c.TurnsHeld?.Mean is not null || c.TurnPlayed?.Mean is not null);

    /// <summary>The card's row, or null when the slice has none for it.</summary>
    public OwnMulliganCard? Card(string cardId) =>
        (_byId ??= Cards.GroupBy(c => c.Card, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal))
        .GetValueOrDefault(cardId);
}

/// <summary>
/// One card of a slice (contract K5; definitions in docs/analytics-metrics.md, <c>mulligan.card</c>), each number null
/// where the pool hid it: kept copies, the win rates in the opening hand, when drawn and when played, turns held, the turn
/// of the first play, and the three win rates minus the slice's base.
/// </summary>
public sealed record OwnMulliganCard(string Card, int Installs, OwnRate? Kept, OwnRate? Opening, OwnRate? Drawn, OwnRate? Played,
    OwnMean? TurnsHeld, OwnMean? TurnPlayed, OwnMulliganDelta Delta, string Quality);

/// <summary>A win rate minus the slice's base, as a fraction (0.039 = 3.9 points): an observed difference, not an effect of the card.</summary>
public sealed record OwnMulliganDelta(double? Opening, double? Drawn, double? Played);

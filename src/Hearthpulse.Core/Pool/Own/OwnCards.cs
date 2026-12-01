using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// The cards of a class in Hearthpulse's own numbers: view <c>constructed-cards</c> of the stats pool, metric
/// <c>constructed.card</c> (docs/analytics-metrics.md) - over the class's lists that 5 installations or more played, how
/// many of their games hold a card, how those games went, how often a deck copy was played and how the games went when it
/// was. One class an answer: a neutral card is asked for class by class.
/// </summary>
public static class OwnCards
{
    /// <summary>The view's key, the last segment of its route.</summary>
    public const string View = "constructed-cards";

    /// <summary>The metric's id in docs/analytics-metrics.json.</summary>
    public const string Metric = "constructed.card";

    /// <summary>The rules this reader understands: an answer of other rules is not read as this one.</summary>
    public const string Rules = "cons-card-1";

    /// <summary>
    /// The cards of one class, format, rank bucket and window. An answer of other rules is
    /// <see cref="OwnStatsState.Unsupported"/> without data: its numbers may mean something else.
    /// </summary>
    public static async Task<OwnStatsAnswer<OwnCardSlice>> LoadAsync(OwnStatsClient client, OwnCardsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(query);

        // The view answers 400 without a class: a query without one is the caller's mistake, never an offline pool.
        if (string.IsNullOrWhiteSpace(query.Class))
        {
            throw new ArgumentException("The cards are asked for one class.", nameof(query));
        }

        var answer = await client.LoadAsync(View, query.Parameters(), Parse, cancellationToken).ConfigureAwait(false);
        if (answer.State != OwnStatsState.Ok || answer.RulesVersion == Rules)
        {
            return answer;
        }

        Diag.Info($"Own statistics: {View}: rules {answer.RulesVersion}, this version reads {Rules}");
        return answer with { State = OwnStatsState.Unsupported, Period = null, Data = null };
    }

    /// <summary>The view's <c>data</c>, <c>{games, installs, quality, rows}</c>; throws on a shape it does not know.</summary>
    public static OwnCardSlice Parse(JsonElement data)
    {
        var rows = new List<OwnCardRow>();
        foreach (var row in data.GetProperty("rows").EnumerateArray())
        {
            rows.Add(new OwnCardRow(OwnRead.NullableText(row, "card"), row.GetProperty("dbf").GetInt32(),
                OwnStatsClient.Rate(row.GetProperty("decks")), OwnStatsClient.Rate(row.GetProperty("deckWinrate")),
                OwnStatsClient.Rate(row.GetProperty("played")), OwnStatsClient.Rate(row.GetProperty("playedWinrate")), OwnRead.Text(row, "quality")));
        }

        return new OwnCardSlice(OwnRead.Total(data, "games"), OwnRead.Total(data, "installs"), OwnRead.Text(data, "quality"), rows);
    }
}

/// <summary>
/// What <see cref="OwnCards.LoadAsync"/> asks for: <paramref name="Format"/> <c>standard</c> or <c>wild</c>, the class
/// (<c>MAGE</c>, required), the rank bucket, and the window and balance patch as <see cref="OwnDecksQuery"/> takes them.
/// </summary>
public sealed record OwnCardsQuery(string Format, string Class, string Rank = "all", string? Window = null, string? Patch = null)
{
    internal IReadOnlyList<KeyValuePair<string, string>> Parameters() => OwnRead.Parameters(Format, Rank, Class, Window, Patch);
}

/// <summary>
/// One answer of <c>constructed-cards</c>: the games of the lists it counts (each played by 5 installations or more, in
/// 10 games or more) and their installations, both null when the class publishes nothing; <c>ok</c> or
/// <c>small_sample</c>; and the cards of those lists.
/// </summary>
public sealed record OwnCardSlice(int? Games, int? Installs, string Quality, IReadOnlyList<OwnCardRow> Rows);

/// <summary>
/// A card of the class, field by field as the view's <c>data</c> names them: its card id (null when the pool's card map
/// does not know it) and dbf id; the share of the counted games whose list holds it and the win rate of those games; the
/// share of them in which a deck copy was played and the win rate when it was (both null for a card the pool does not
/// know); <c>ok</c> or <c>small_sample</c>.
/// </summary>
public sealed record OwnCardRow(string? Card, int Dbf, OwnRate? Decks, OwnRate? DeckWinrate, OwnRate? Played, OwnRate? PlayedWinrate, string Quality);

using System.Text.Json;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// One option of a source card's choices (view <c>constructed-choices</c>, metric <c>constructed.choice</c>): the
/// choices of the source that offered it, the share of them in which it was picked, and the win rate of the games in
/// which it was picked. <see cref="Quality"/> is <c>small_sample</c> when either number has no value.
/// </summary>
public sealed record OwnChoiceOption(string Card, int Offered, OwnRate? Picked, OwnRate? WinRate, string Quality);

/// <summary>
/// A source card's choices (Discover and the like): the kind most of them had, how many were counted, from how many
/// installations, and its options, the ordered ones (picked within ±5 points) first.
/// </summary>
public sealed record OwnChoiceSource(string Source, string Kind, int Offers, int Installs, IReadOnlyList<OwnChoiceOption> Options);

/// <summary>The <c>data</c> of <c>constructed-choices</c> for one format and rank bucket: the sources of five installations or more.</summary>
public sealed record OwnChoiceTable(IReadOnlyList<OwnChoiceSource> Sources);

/// <summary>An offered card of the player's open choice with Hearthpulse's own numbers for it from the same source card.</summary>
public sealed record OwnChoiceRow(string CardId, OwnRate? Picked, OwnRate? WinRate);

/// <summary>
/// What the own rows of a pick hint are counted from, for their label: the format and rank bucket asked for; the
/// pool's window, its publication and whether newer games wait, from the answer.
/// </summary>
public sealed record OwnChoiceSlice(string Format, string Rank)
{
    public OwnPeriod? Period { get; init; }

    /// <summary>When the pool published these numbers (Unix milliseconds, UTC); null when it did not say.</summary>
    public long? Published { get; init; }

    /// <summary>Newer games wait for the pool's next build of these numbers.</summary>
    public bool Stale { get; init; }
}

/// <summary>
/// Hearthpulse's own numbers of choices from a source card, computed by the stats pool from Ranked game records
/// (<c>GET /v2/analytics/records/constructed-choices?fmt=…&amp;rank=…</c>, rules <c>choice-1</c>). The overlay's pick hint
/// shows them beside the external numbers, never mixed with them.
/// </summary>
public static class OwnChoices
{
    public const string View = "constructed-choices";

    /// <summary>The rules this version reads; an answer of other rules is not shown (<see cref="OwnStatsState.Unsupported"/>).</summary>
    public const string Rules = "choice-1";

    /// <summary>The rank bucket of every Ranked game, the one with the most games.</summary>
    public const string AllRanks = "all";

    /// <summary>
    /// The table of one format (<c>standard</c>, <c>wild</c>) and rank bucket, in <paramref name="window"/> or, when it
    /// is null, the pool's newest window (the newest patch, whole). An answer of rules other than <see cref="Rules"/>
    /// comes back <see cref="OwnStatsState.Unsupported"/>, without data.
    /// </summary>
    public static async Task<OwnStatsAnswer<OwnChoiceTable>> LoadAsync(OwnStatsClient client, string fmt, string rank, OwnWindow? window = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        List<KeyValuePair<string, string>> query = [new("fmt", fmt), new("rank", rank)];
        if (window is not null)
        {
            query.Add(new("patch", window.Patch));
            query.Add(new("window", window.Window));
        }

        var answer = await client.LoadAsync(View, query, Parse, cancellationToken).ConfigureAwait(false);
        return answer.State == OwnStatsState.Ok && answer.RulesVersion != Rules
            ? answer with { State = OwnStatsState.Unsupported, Period = null, Data = null }
            : answer;
    }

    /// <summary>
    /// Reads the view's <c>data</c>, <c>{sources: [{source, kind, offers, installs, options: [{card, offered, picked,
    /// winrate, quality}]}]}</c>. A number object that cannot be true is null (<see cref="OwnStatsClient.Rate"/>); a
    /// missing field, a text that is not one or a negative count throws: then the answer is not the view's.
    /// </summary>
    public static OwnChoiceTable Parse(JsonElement data) =>
        new([.. data.GetProperty("sources").EnumerateArray().Select(source => new OwnChoiceSource(
            Text(source, "source"),
            Text(source, "kind"),
            Count(source, "offers"),
            Count(source, "installs"),
            [.. source.GetProperty("options").EnumerateArray().Select(option => new OwnChoiceOption(
                Text(option, "card"),
                Count(option, "offered"),
                OwnStatsClient.Rate(option.GetProperty("picked")),
                OwnStatsClient.Rate(option.GetProperty("winrate")),
                Text(option, "quality")))]))]);

    /// <summary>
    /// The own rows of an open choice: the offered cards in offer order, each once, that <paramref name="source"/> has
    /// with a picked share (a value, not only counts); empty when the source has none or is null.
    /// </summary>
    public static IReadOnlyList<OwnChoiceRow> RowsOf(OwnChoiceSource? source, IReadOnlyList<string> offered)
    {
        if (source is null)
        {
            return [];
        }

        var rows = new List<OwnChoiceRow>();
        foreach (var card in offered.Distinct(StringComparer.Ordinal))
        {
            if (source.Options.FirstOrDefault(o => string.Equals(o.Card, card, StringComparison.Ordinal)) is { Picked.Value: not null } option)
            {
                rows.Add(new OwnChoiceRow(card, option.Picked, option.WinRate));
            }
        }

        return rows;
    }

    private static string Text(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? throw new FormatException($"constructed-choices: {name} is not a text");

    private static int Count(JsonElement element, string name) =>
        element.GetProperty(name).GetInt32() is >= 0 and var count ? count : throw new FormatException($"constructed-choices: {name} is negative");
}

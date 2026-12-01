using System.Text.Json;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Core.Pool.Own;

/// <summary>
/// One class of an Arena kind in Hearthpulse's own numbers, from finished runs (view <c>arena-classes</c>, metric
/// <c>arena.class.runs</c>): its runs and the installations they came from, the share of the kind's runs, the share
/// with 7 wins or more, the win rate of their games and the mean wins per run. A number is null when too few
/// installations or runs are behind it.
/// </summary>
public sealed record OwnArenaClass(string Cls, int Runs, int Installs, OwnRate? Share, OwnRate? Seven, OwnRate? Winrate, OwnMean? Wins, string Quality);

/// <summary>
/// The classes of one Arena kind. <see cref="Runs"/>, <see cref="Installs"/> and <see cref="Suppressed"/> (classes left
/// out for too few installations) are null when the kind has too few installations to publish anything; then
/// <see cref="Rows"/> is empty and <see cref="Quality"/> is <c>small_sample</c>. Rows are in the pool's order: classes
/// whose mean wins is precise enough first, by mean wins, then the rest by runs.
/// </summary>
public sealed record OwnArenaClasses(int? Runs, int? Installs, int? Suppressed, string Quality, IReadOnlyList<OwnArenaClass> Rows);

/// <summary>
/// Arena classes by finished runs, the view <c>arena-classes</c> of the stats pool (rules <c>arena-run-1</c>,
/// docs/analytics-metrics.md), read through <see cref="OwnStatsClient"/>.
/// </summary>
public static class OwnArena
{
    /// <summary>The view's key, the last segment of its route.</summary>
    public const string View = "arena-classes";

    /// <summary>The rules this version reads; numbers of other rules are not shown.</summary>
    public const string Rules = "arena-run-1";

    /// <summary>
    /// The classes of <paramref name="kind"/> in <paramref name="window"/> (null: the newest patch, whole). An answer of
    /// rules this version does not know is <see cref="OwnStatsState.Unsupported"/>, without its data: its numbers may
    /// mean something else.
    /// </summary>
    public static async Task<OwnStatsAnswer<OwnArenaClasses>> LoadClassesAsync(OwnStatsClient client, ArenaKind kind, OwnWindow? window = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        List<KeyValuePair<string, string>> query = [new("kind", kind == ArenaKind.Underground ? "underground" : "arena")];
        if (window is not null)
        {
            query.Add(new("patch", window.Patch));
            query.Add(new("window", window.Window));
        }

        var answer = await client.LoadAsync(View, query, Parse, cancellationToken).ConfigureAwait(false);
        if (answer.State != OwnStatsState.Ok || answer.RulesVersion == Rules)
        {
            return answer;
        }

        Diag.Info($"Own statistics: {View}: the pool publishes rules this version does not read");
        return answer with { State = OwnStatsState.Unsupported, Period = null, Data = null };
    }

    /// <summary>
    /// The view's <c>data</c>; throws on a shape that is not the view's (no <c>rows</c> list), so the answer is offline.
    /// A row without a class or its counts is left out, a number that cannot be true is null: hidden, never repaired.
    /// </summary>
    internal static OwnArenaClasses Parse(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("rows", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Not the data of arena-classes.");
        }

        var rows = new List<OwnArenaClass>();
        foreach (var row in list.EnumerateArray())
        {
            if (Row(row) is { } read)
            {
                rows.Add(read);
            }
        }

        return new OwnArenaClasses(Count(data, "runs"), Count(data, "installs"), Count(data, "suppressed"), QualityOf(data), rows);
    }

    private static OwnArenaClass? Row(JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("cls", out var cls) || cls.ValueKind != JsonValueKind.String
            || cls.GetString() is not { Length: >= 4 and <= 14 } name || !name.All(char.IsAsciiLetterUpper)
            || Count(row, "runs") is not { } runs || Count(row, "installs") is not { } installs)
        {
            return null;
        }

        // A mean of 0..12 wins; its interval may reach past either end.
        var wins = row.TryGetProperty("wins", out var mean) ? OwnStatsClient.Mean(mean) : null;
        return new OwnArenaClass(name, runs, installs, Rate(row, "share"), Rate(row, "seven"), Rate(row, "winrate"),
            wins is null or { Mean: null or (>= 0 and <= 12) } ? wins : null, QualityOf(row));
    }

    private static OwnRate? Rate(JsonElement row, string name) => row.TryGetProperty(name, out var x) ? OwnStatsClient.Rate(x) : null;

    /// <summary>A whole non-negative number; null where it is null, missing or anything else.</summary>
    private static int? Count(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 0
            ? number
            : null;

    /// <summary><c>ok</c> only where the pool says so; anything else is a small sample.</summary>
    private static string QualityOf(JsonElement element) =>
        element.TryGetProperty("quality", out var quality) && quality.ValueKind == JsonValueKind.String && quality.ValueEquals("ok") ? "ok" : "small_sample";
}

using System.Buffers;
using System.Globalization;
using System.Text.Json;

namespace Hearthpulse.Core.Api;

/// <summary>
/// Lists the API serves in pages (<c>limit</c> and <c>offset</c>, the whole list's size in <c>meta.count</c>): read whole
/// or not at all, as tools/archetypes/server_dictionary.py reads the archetype catalogue for the stats pool.
/// </summary>
public sealed partial class HearthpulseData
{
    /// <summary>The most pages one list is read in: a list longer than that is a failed load, not an endless one.</summary>
    private const int MaxPages = 20;

    /// <summary>The error code of a list whose pages do not make the whole list.</summary>
    private const string CutShortCode = "CUT_SHORT";

    /// <summary>How a list is read in pages: <paramref name="Size"/> rows a page, each row named once in the whole list by its <paramref name="Key"/> field.</summary>
    private sealed record ListPages(int Size, string Key);

    /// <summary>
    /// Every page of a list as one answer with the first page's <c>meta</c>: pages are asked for at the rows held so far
    /// until the first page's <c>meta.count</c> (without one, until a short page). The first page's failure is the list's
    /// own (a 404 is remembered as usual); a list left cut short is a <c>CUT_SHORT</c> failure, so nothing is cached.
    /// </summary>
    private async Task<ApiResult> GetPagesAsync(string path, ListPages list, CancellationToken cancellationToken)
    {
        var pageSize = list.Size;
        var first = path + "&limit=" + pageSize.ToString(CultureInfo.InvariantCulture);
        var pages = new List<ApiResult>();
        var held = 0;
        while (true)
        {
            var page = await api.GetAsync(held == 0 ? first : first + "&offset=" + held.ToString(CultureInfo.InvariantCulture), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (page.Error is { } error)
            {
                // A later page's 404 does not mean the server has no list: it must not be remembered as an empty one.
                return pages.Count == 0 ? page : CutShort($"the page at offset {held} failed ({error.Code} {error.Message})", error.Status);
            }

            if (page.Data.ValueKind != JsonValueKind.Array)
            {
                return CutShort($"the page at offset {held} holds no list", 200);
            }

            var rows = page.Data.GetArrayLength();
            if (rows > 0 && pages.Count > 0 && pages[^1].Data.GetArrayLength() > 0 && JsonElement.DeepEquals(page.Data[0], pages[^1].Data[0]))
            {
                return CutShort($"the page at offset {held} repeats the one before it (the server does not page)", 200);
            }

            pages.Add(page);
            held += rows;
            if (rows == 0 || (MetaInt(pages[0].Meta, "count") is { } count ? held >= count : rows < pageSize) || pages.Count == MaxPages)
            {
                break;
            }
        }

        if (Gap(pages, list) is { } gap)
        {
            return CutShort(gap, 200);
        }

        return pages.Count == 1 ? pages[0] : ApiResult.Success(Join(pages), pages[0].Meta, pages[0].FetchedAt);
    }

    /// <summary>Why the pages are not the whole list, or null.</summary>
    private static string? Gap(List<ApiResult> pages, ListPages list)
    {
        var count = MetaInt(pages[0].Meta, "count");
        var snapshot = Str(pages[0].Meta, "fetched_at");
        var held = 0;
        foreach (var page in pages)
        {
            // A page given twice, or one left out, starts where the pages before it do not end.
            if (MetaInt(page.Meta, "offset") is { } offset && offset != held)
            {
                return $"a page starts at offset {offset}, the pages before it hold {held}";
            }

            // The list changed between two requests: its pages do not join up.
            if (MetaInt(page.Meta, "count") is { } other && count is { } total && other != total)
            {
                return $"the count changed from {total} to {other} between pages";
            }

            // meta.fetched_at is when the API collected the list it pages. Pages of two collections do not join up even
            // where the count and offsets agree: a row that moved across a page's edge comes twice, another not at all.
            if (Str(page.Meta, "fetched_at") is { } fetched && snapshot is not null && !string.Equals(fetched, snapshot, StringComparison.Ordinal))
            {
                return $"the pages come from different snapshots ({snapshot}, then {fetched})";
            }

            held += page.Data.GetArrayLength();
        }

        var cut = count switch
        {
            { } total when held < total => $"{held} of {total} rows",
            { } total when held > total => $"{held} rows for a count of {total} (a page given twice)",
            null when pages[^1].Data.GetArrayLength() >= list.Size => $"{held} rows and no count, the last page full at the limit of {list.Size}",
            _ => null,
        };

        // Last: the count tells a page given twice better than the first name it repeats.
        return cut ?? (Repeated(pages, list.Key) is { } name ? $"{list.Key} \"{name}\" is listed twice" : null);
    }

    /// <summary>
    /// The first name the rows give twice, or null. Names are compared as written: a row moved across a page's edge comes
    /// back with the very same name, while two spellings of a name are two rows of the server's list (readers take the first).
    /// </summary>
    private static string? Repeated(List<ApiResult> pages, string key)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in pages.SelectMany(p => p.Data.EnumerateArray()))
        {
            if (Str(row, key) is { Length: > 0 } name && !names.Add(name))
            {
                return name;
            }
        }

        return null;
    }

    private static ApiResult CutShort(string reason, int status) =>
        ApiResult.Failure(new ApiError(status, CutShortCode, "The list came back cut short: " + reason + "."));

    /// <summary>A whole number of the answer's <c>meta</c> (<c>count</c> is the whole list's size, not the page's), or null.</summary>
    private static int? MetaInt(JsonElement meta, string name) =>
        meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    /// <summary>The rows of every page as one list.</summary>
    private static JsonElement Join(List<ApiResult> pages)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var row in pages.SelectMany(p => p.Data.EnumerateArray()))
            {
                row.WriteTo(writer);
            }

            writer.WriteEndArray();
        }

        using var doc = JsonDocument.Parse(buffer.WrittenMemory);
        return doc.RootElement.Clone();
    }
}

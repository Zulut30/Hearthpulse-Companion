using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Api;

namespace Hearthpulse.Tests;

/// <summary>
/// The HSGuru archetype catalogue is read page by page (TASK-2026-11-26-pro-collection, A8): one answer of 500 held only
/// part of Wild's 688 archetypes, so the app had no lists, and no core cards, for the rest. A catalogue whose pages do not
/// join up into the whole list is not cached, and the older copy stays in use.
/// </summary>
public sealed class HearthpulseDataPagesTests : IDisposable
{
    private const int Size = HearthpulseData.ArchetypesPageSize;

    private const string OlderText = """{"data":[{"archetype":"Old One","games":900,"winrate":51.0,"decks":[]},{"archetype":"Old Two","games":800,"winrate":49.0,"decks":[]}]}""";

    private readonly string _cache = TestDataFolder.Scratch("hp-pages");

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task The_catalogue_is_read_page_by_page_until_its_count_and_cached_whole()
    {
        var server = new Catalog(2 * Size + 3);
        var data = Data(server);

        var archetypes = await data.LoadHsguruArchetypesAsync("wild");

        Assert.Equal(Enumerable.Range(0, 2 * Size + 3).Select(Catalog.Name), archetypes.Select(a => a.Name));
        var url = $"v1/hsguru/archetypes?format=wild&min_games=50&limit={Size}";
        Assert.Equal([url, $"{url}&offset={Size}", $"{url}&offset={2 * Size}"], server.Requests);
        // The cache holds the whole catalogue: the next load asks for nothing and still has the last page.
        Assert.Equal(Catalog.Name(2 * Size + 2), (await data.LoadHsguruArchetypesAsync("wild"))[^1].Name);
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task Without_a_count_pages_are_read_until_a_short_one()
    {
        var server = new Catalog(2 * Size + 3) { Answer = (_, page) => page with { Count = null } };

        var archetypes = await Data(server).LoadHsguruArchetypesAsync("wild_uncounted");

        Assert.Equal(Enumerable.Range(0, 2 * Size + 3).Select(Catalog.Name), archetypes.Select(a => a.Name));
        Assert.Equal(3, server.Requests.Count);
    }

    [Theory]
    [InlineData("offset", 3)]
    [InlineData("repeat", 2)]
    [InlineData("count", 3)]
    [InlineData("snapshot", 3)]
    [InlineData("overlap", 3)]
    [InlineData("extra", 3)]
    [InlineData("unlisted", 2)]
    public async Task Pages_that_do_not_join_up_into_the_whole_list_are_refused(string kind, int requests)
    {
        var server = new Catalog(2 * Size + 3)
        {
            Answer = (offset, page) => kind switch
            {
                // The second page's rows, said to start 100 rows early.
                "offset" when offset == Size => page with { Offset = Size - 100 },
                // A server that does not page: the first page for every offset, with no offset in its meta.
                "repeat" => page with { From = 0, Rows = Size, Offset = null },
                // The catalogue changed between two requests.
                "count" when offset == Size => page with { Count = page.Count + 1 },
                // The second page from the next collection, its count and offset as before.
                "snapshot" when offset == Size => page with { FetchedAt = Catalog.NextSnapshot },
                // Everything the meta says agrees, but a row moved across the edge: the first page's last archetype comes
                // again, and the second page's last one is lost.
                "overlap" when offset == Size => page with { From = Size - 1 },
                // The last page holds a whole page where the count leaves three rows.
                "extra" when offset == 2 * Size => page with { Rows = Size },
                "unlisted" when offset == Size => page with { Listed = false },
                _ => page,
            },
        };
        var reason = kind switch
        {
            "offset" => $"a page starts at offset {Size - 100}, the pages before it hold {Size}",
            "repeat" => $"the page at offset {Size} repeats the one before it (the server does not page)",
            "count" => $"the count changed from {2 * Size + 3} to {2 * Size + 4} between pages",
            "snapshot" => $"the pages come from different snapshots ({Catalog.Snapshot}, then {Catalog.NextSnapshot})",
            "overlap" => $"archetype \"{Catalog.Name(Size - 1)}\" is listed twice",
            "extra" => $"{3 * Size} rows for a count of {2 * Size + 3} (a page given twice)",
            _ => $"the page at offset {Size} holds no list",
        };
        var format = "wild_" + kind;

        Assert.Empty(await Data(server).LoadHsguruArchetypesAsync(format));

        Assert.Equal(requests, server.Requests.Count);
        Assert.False(File.Exists(Path.Combine(_cache, $"hsguru-archetypes-{format}.json")));
        Assert.Contains($"format={format}&min_games=50: CUT_SHORT The list came back cut short: {reason}.", TestDataFolder.ReadLog(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_of_full_pages_without_a_count_is_refused_after_twenty_pages()
    {
        var server = new Catalog(21 * Size + 3) { Answer = (_, page) => page with { Count = null } };
        const string format = "wild_endless";

        Assert.Empty(await Data(server).LoadHsguruArchetypesAsync(format));

        Assert.Equal(20, server.Requests.Count);
        Assert.False(File.Exists(Path.Combine(_cache, $"hsguru-archetypes-{format}.json")));
        Assert.Contains($"format={format}&min_games=50: CUT_SHORT The list came back cut short: {20 * Size} rows and no count, the last page full at the limit of {Size}.",
            TestDataFolder.ReadLog(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("missing")]
    public async Task A_catalogue_cut_short_is_not_cached_and_the_older_copy_stays(string kind)
    {
        // Wild on 2026-11-26: 688 archetypes. The second page comes back empty, or as a 404.
        var server = new Catalog(688) { Answer = (offset, page) => offset == 0 ? page : kind == "empty" ? page with { Rows = 0 } : null };
        var reason = kind == "empty" ? $"{Size} of 688 rows" : $"the page at offset {Size} failed (NOT_AVAILABLE Not Found)";
        var format = "wild_" + kind;
        var line = $"format={format}&min_games=50: CUT_SHORT The list came back cut short: {reason}.";

        Assert.Empty(await Data(server, "none").LoadHsguruArchetypesAsync(format));
        // Not even a remembered "nothing": a later page's 404 does not say the server has no catalogue.
        Assert.False(File.Exists(Path.Combine(_cache, "none", $"hsguru-archetypes-{format}.json")));
        Assert.Contains(line + " There is no older copy.", TestDataFolder.ReadLog(), StringComparison.Ordinal);

        var older = Older(format, "older");
        var kept = await Data(server, "older").LoadHsguruArchetypesAsync(format);

        Assert.Equal(["Old One", "Old Two"], kept.Select(a => a.Name));
        AssertKept(older);
        Assert.Contains(line + " The older copy stays in use.", TestDataFolder.ReadLog(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_first_page_the_server_does_not_have_is_remembered_as_no_catalogue()
    {
        var server = new Catalog(688) { Answer = (_, _) => null };
        var data = Data(server);
        const string format = "wild_gone";

        Assert.Empty(await data.LoadHsguruArchetypesAsync(format));
        Assert.Empty(await data.LoadHsguruArchetypesAsync(format));

        // As for a list of one answer: the 404 is cached, so the next load does not ask again.
        Assert.Single(server.Requests);
        Assert.Equal("""{"data":null}""", File.ReadAllText(Path.Combine(_cache, $"hsguru-archetypes-{format}.json")));
    }

    [Fact]
    public async Task A_young_cache_that_cannot_be_read_is_read_again_page_by_page()
    {
        // Zeros after a power cut: the file is young, so only the retry after the failed read asks the API.
        var server = new Catalog(688);
        const string format = "wild_zeros";
        var file = Path.Combine(_cache, $"hsguru-archetypes-{format}.json");
        Directory.CreateDirectory(_cache);
        File.WriteAllBytes(file, new byte[64]);

        var archetypes = await Data(server).LoadHsguruArchetypesAsync(format);

        Assert.Equal(Enumerable.Range(0, 688).Select(Catalog.Name), archetypes.Select(a => a.Name));
        var url = $"v1/hsguru/archetypes?format={format}&min_games=50&limit={Size}";
        Assert.Equal([url, $"{url}&offset={Size}"], server.Requests);
        using var cached = JsonDocument.Parse(File.ReadAllBytes(file));
        Assert.Equal(688, cached.RootElement.GetProperty("data").GetArrayLength());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_load_cancelled_between_pages_writes_nothing_and_the_older_copy_stays(bool withOlderCopy)
    {
        using var cancel = new CancellationTokenSource();
        var server = new Catalog(688)
        {
            Answer = (offset, page) =>
            {
                // Cancelled while the second page is on its way.
                if (offset == Size)
                {
                    cancel.Cancel();
                }

                return page;
            },
        };
        var format = withOlderCopy ? "wild_cancelled_older" : "wild_cancelled";
        var older = withOlderCopy ? Older(format) : null;

        // A cancelled load is not an empty catalogue, with or without an older copy.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Data(server).LoadHsguruArchetypesAsync(format, cancel.Token));

        Assert.Equal(2, server.Requests.Count);
        if (older is null)
        {
            Assert.Empty(Directory.Exists(_cache) ? Directory.GetFiles(_cache) : []);
        }
        else
        {
            AssertKept(older);
        }
    }

    private HearthpulseData Data(Catalog server, string? folder = null) =>
        new(new HearthpulseApi(new HttpClient(server), "https://api.test/"), folder is null ? _cache : Path.Combine(_cache, folder));

    /// <summary>The catalogue an older load cached, eight hours old: a load asks the API before it uses it.</summary>
    private string Older(string format, string? folder = null)
    {
        var path = Path.Combine(folder is null ? _cache : Path.Combine(_cache, folder), $"hsguru-archetypes-{format}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, OlderText);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - TimeSpan.FromHours(8));
        return path;
    }

    /// <summary>The older copy is untouched: the same bytes, and its own date, so the next load asks again; no temp file beside it.</summary>
    private static void AssertKept(string path)
    {
        Assert.Equal(OlderText, File.ReadAllText(path));
        Assert.True(File.GetLastWriteTimeUtc(path) < DateTime.UtcNow - TimeSpan.FromHours(7));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    /// <summary>
    /// One answer of the fake catalogue: <c>Rows</c> archetypes from <c>From</c> on (<c>data</c> is no list when not
    /// <c>Listed</c>), and what its meta says.
    /// </summary>
    private sealed record Page(int From, int Rows, int? Count, int? Offset, string? FetchedAt, bool Listed = true);

    /// <summary>
    /// A catalogue of <c>total</c> archetypes that pages by <c>limit</c> and <c>offset</c>, with <c>meta.count</c> and the
    /// <c>meta.fetched_at</c> of the collection it pages.
    /// </summary>
    private sealed class Catalog(int total) : HttpMessageHandler
    {
        public const string Snapshot = "2026-11-26T11:00:01.351668+00:00";

        public const string NextSnapshot = "2026-11-26T23:00:01.204417+00:00";

        public List<string> Requests { get; } = [];

        /// <summary>The answer to a request at an offset, from the one the catalogue would give; null answers 404.</summary>
        public Func<int, Page, Page?> Answer { get; init; } = (_, page) => page;

        public static string Name(int index) => "Archetype " + index.ToString("D4", CultureInfo.InvariantCulture);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            lock (Requests)
            {
                Requests.Add(uri.PathAndQuery.TrimStart('/'));
            }

            var offset = Query(uri, "offset") ?? 0;
            var limit = Query(uri, "limit") ?? 100;
            var answer = Answer(offset, new Page(offset, Math.Clamp(total - offset, 0, limit), total, offset, Snapshot));
            cancellationToken.ThrowIfCancellationRequested();
            if (answer is not { } page)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"detail":"Not Found"}""", Encoding.UTF8, "application/json") });
            }

            var rows = Enumerable.Range(page.From, page.Rows).Select(i => $$"""{"archetype":"{{Name(i)}}","games":100,"winrate":50.0,"decks":[]}""");
            var meta = new[]
            {
                page.Count is { } count ? $"\"count\":{count}" : null, $"\"limit\":{limit}", page.Offset is { } at ? $"\"offset\":{at}" : null,
                page.FetchedAt is { } fetched ? $"\"fetched_at\":\"{fetched}\"" : null,
            };
            var data = page.Listed ? "[" + string.Join(',', rows) + "]" : "null";
            var body = "{\"data\":" + data + ",\"meta\":{" + string.Join(',', meta.OfType<string>()) + "}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }

        private static int? Query(Uri uri, string name) =>
            uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == name)
                .Select(p => (int?)int.Parse(p[1], CultureInfo.InvariantCulture)).FirstOrDefault();
    }
}

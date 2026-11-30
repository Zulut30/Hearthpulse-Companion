using System.Globalization;
using System.Net;
using System.Text;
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

    [Theory]
    [InlineData("offset", 3)]
    [InlineData("repeat", 2)]
    [InlineData("count", 3)]
    public async Task A_page_that_starts_elsewhere_or_repeats_the_one_before_is_refused(string kind, int requests)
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
                _ => page,
            },
        };
        var reason = kind switch
        {
            "offset" => $"a page starts at offset {Size - 100}, the pages before it hold {Size}",
            "repeat" => $"the page at offset {Size} repeats the one before it (the server does not page)",
            _ => $"the count changed from {2 * Size + 3} to {2 * Size + 4} between pages",
        };
        var format = "wild_" + kind;

        Assert.Empty(await Data(server).LoadHsguruArchetypesAsync(format));

        Assert.Equal(requests, server.Requests.Count);
        Assert.False(File.Exists(Path.Combine(_cache, $"hsguru-archetypes-{format}.json")));
        Assert.Contains($"format={format}&min_games=50: CUT_SHORT The list came back cut short: {reason}.", TestDataFolder.ReadLog(), StringComparison.Ordinal);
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
        var name = $"hsguru-archetypes-{format}.json";

        Assert.Empty(await Data(server, "none").LoadHsguruArchetypesAsync(format));
        // Not even a remembered "nothing": a later page's 404 does not say the server has no catalogue.
        Assert.False(File.Exists(Path.Combine(_cache, "none", name)));
        Assert.Contains($"format={format}&min_games=50: CUT_SHORT The list came back cut short: {reason}.", TestDataFolder.ReadLog(), StringComparison.Ordinal);

        var older = Path.Combine(_cache, "older", name);
        Directory.CreateDirectory(Path.GetDirectoryName(older)!);
        const string text = """{"data":[{"archetype":"Old One","games":900,"winrate":51.0,"decks":[]},{"archetype":"Old Two","games":800,"winrate":49.0,"decks":[]}]}""";
        File.WriteAllText(older, text);
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow - TimeSpan.FromHours(8));

        var kept = await Data(server, "older").LoadHsguruArchetypesAsync(format);

        Assert.Equal(["Old One", "Old Two"], kept.Select(a => a.Name));
        Assert.Equal(text, File.ReadAllText(older));
        // It keeps its own date, so the next load asks again.
        Assert.True(File.GetLastWriteTimeUtc(older) < DateTime.UtcNow - TimeSpan.FromHours(7));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(older)!, "*.tmp"));
    }

    private HearthpulseData Data(Catalog server, string? folder = null) =>
        new(new HearthpulseApi(new HttpClient(server), "https://api.test/"), folder is null ? _cache : Path.Combine(_cache, folder));

    /// <summary>One answer of the fake catalogue: <c>Rows</c> archetypes from <c>From</c> on, and what its meta says.</summary>
    private sealed record Page(int From, int Rows, int? Count, int? Offset);

    /// <summary>A catalogue of <c>total</c> archetypes that pages by <c>limit</c> and <c>offset</c>, with <c>meta.count</c>.</summary>
    private sealed class Catalog(int total) : HttpMessageHandler
    {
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
            if (Answer(offset, new Page(offset, Math.Clamp(total - offset, 0, limit), total, offset)) is not { } page)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"detail":"Not Found"}""", Encoding.UTF8, "application/json") });
            }

            var rows = Enumerable.Range(page.From, page.Rows).Select(i => $$"""{"archetype":"{{Name(i)}}","games":100,"winrate":50.0,"decks":[]}""");
            var meta = new[] { page.Count is { } count ? $"\"count\":{count}" : null, $"\"limit\":{limit}", page.Offset is { } at ? $"\"offset\":{at}" : null };
            var body = "{\"data\":[" + string.Join(',', rows) + "],\"meta\":{" + string.Join(',', meta.OfType<string>()) + "}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }

        private static int? Query(Uri uri, string name) =>
            uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == name)
                .Select(p => (int?)int.Parse(p[1], CultureInfo.InvariantCulture)).FirstOrDefault();
    }
}

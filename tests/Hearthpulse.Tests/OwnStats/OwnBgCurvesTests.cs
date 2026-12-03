using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Pool.Own;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// The app reads the pool's <c>bg-curves</c> view (rules <c>bg-rec-curve-2</c>) as the pool writes it. The golden file
/// (<c>server/pool/test/golden/bg-curves.json</c>, the answers <c>view-bg-curves.test.mjs</c> checks against its hand
/// calculation) is served by a fake pool and read field by field; the hand-calculated numbers are checked again on the
/// app's side. Also: the request, an answer under rules this version does not read, a pool without the view, values
/// that cannot be true, and a shape the view does not know.
/// </summary>
public sealed class OwnBgCurvesTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";

    private readonly string _cache = TestDataFolder.Scratch("ownbgcurves");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task Every_golden_answer_reads_field_by_field()
    {
        using var golden = Golden();
        foreach (var (query, text, data) in Answers(golden))
        {
            var slice = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(text), query));
            Assert.Equal((NullableInt(data, "games"), NullableInt(data, "installs"), Text(data, "quality"), NullableInt(data, "suppressed")),
                (slice.Games, slice.Installs, slice.Quality, slice.Suppressed));
            var curves = data.GetProperty("curves").EnumerateArray().ToList();
            Assert.Equal(curves.Count, slice.Curves.Count);
            for (var i = 0; i < curves.Count; i++)
            {
                var (json, row) = (curves[i], slice.Curves[i]);
                Assert.Equal((Text(json, "curve"), Int(json, "games"), Int(json, "installs"), Text(json, "quality")), (row.Curve, row.Games, row.Installs, row.Quality));
                Assert.Equal((Rate(json.GetProperty("share")), Rate(json.GetProperty("top")), Rate(json.GetProperty("first"))), (row.Share, row.Top, row.First));
                SamePlacement(json.GetProperty("placement"), row.Placement);
            }
        }
    }

    // The worked example of view-bg-curves.test.mjs, by hand (the comment there counts every game).
    [Fact]
    public async Task The_numbers_are_the_hand_calculation_of_the_worked_example()
    {
        using var golden = Golden();
        var solo = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(AnswerOf(golden, "solo", "all")), new OwnBgQuery("solo")));
        Assert.Equal((55, 10, "ok", 0), (solo.Games!.Value, solo.Installs!.Value, solo.Quality, solo.Suppressed!.Value));
        Assert.Equal(["2-3-5", "2-4-6"], solo.Curves.Select(c => c.Curve));

        // 2-3-5: half of the 40 games that reached tier 4, 2nd and 4th, all of them in the top 4.
        var a = solo.Curves[0];
        Assert.Equal((20, 10, new OwnRate(20, 40, 0.5, 0.352, 0.648, false)), (a.Games, a.Installs, a.Share));
        Assert.Equal((20, 3.0, false), (a.Placement!.N, a.Placement.Mean, a.Placement.Rankable));
        Assert.Equal((1.0, 0.0), (a.Top!.Value, a.First!.Value));
        // 2-4-6: 6th and 3rd, half in the top 4.
        Assert.Equal(new OwnRate(10, 20, 0.5, 0.299, 0.701, false), solo.Curves[1].Top);

        // Duos: four places, top is the top 2.
        var duos = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(AnswerOf(golden, "duos", "all")), new OwnBgQuery("duos")));
        var curve = Assert.Single(duos.Curves);
        Assert.Equal([5, 0, 0, 5], curve.Placement!.Distribution!);
        Assert.Equal((0.5, 0.5), (curve.Top!.Value, curve.First!.Value));
        var high = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(AnswerOf(golden, "solo", "8000+")), new OwnBgQuery("solo", "8000+")));
        Assert.Equal(((int?)null, "small_sample", 0), (high.Games, high.Quality, high.Curves.Count));
    }

    [Fact]
    public async Task The_request_names_the_view_mode_range_window_and_patch()
    {
        using var golden = Golden();
        var pool = new FakePool(AnswerOf(golden, "solo", "all"));
        await OwnBattlegrounds.LoadCurvesAsync(Client(pool), new OwnBgQuery("solo", "0-3999", "30d", "unknown"));
        Assert.Equal([Pool + "/v2/analytics/records/bg-curves?mmr=0-3999&mode=solo&patch=unknown&window=30d"], pool.Requests);
    }

    [Fact]
    public async Task Numbers_counted_by_rules_this_version_does_not_read_are_not_shown()
    {
        using var golden = Golden();
        var text = AnswerOf(golden, "solo", "all").Replace("\"rulesVersion\":\"bg-rec-curve-2\"", "\"rulesVersion\":\"bg-rec-curve-1\"", StringComparison.Ordinal);
        var answer = await OwnBattlegrounds.LoadCurvesAsync(Client(text), new OwnBgQuery("solo"));
        Assert.Equal((OwnStatsState.Unsupported, "bg-rec-curve-1"), (answer.State, answer.RulesVersion));
        Assert.Null(answer.Data);
    }

    // A pool from before the view (or one that withholds it): nothing to show, no error, no data.
    [Fact]
    public async Task The_pool_that_does_not_publish_the_view_is_unsupported()
    {
        var pool = new FakePool("{\"ok\":false,\"error\":\"unknown_view\"}", HttpStatusCode.NotFound);
        var answer = await OwnBattlegrounds.LoadCurvesAsync(Client(pool), new OwnBgQuery("solo"));
        Assert.Equal(OwnStatsState.Unsupported, answer.State);
        Assert.Null(answer.Data);
        Assert.Single(pool.Requests);
    }

    [Fact]
    public async Task A_Duos_place_past_4th_is_hidden_and_the_row_stays()
    {
        using var golden = Golden();
        var text = ReplaceFirst(AnswerOf(golden, "duos", "all"), "\"mean\":2.5,\"low\":1.52", "\"mean\":4.5,\"low\":1.52");
        var row = Assert.Single(Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(text), new OwnBgQuery("duos"))).Curves);
        Assert.Null(row.Placement);
        Assert.Equal(new OwnRate(10, 10, 1, 0.722, 1, false), row.Share);
    }

    public static TheoryData<string, string> NotTheViewsShape => new()
    {
        { "\"curve\":\"2-3-5\"", "\"curve\":\"2-3\"" },
        { "\"curve\":\"2-3-5\"", "\"curve\":\"2-x-5\"" },
        { "\"curve\":\"2-3-5\"", "\"curve\":\"2-3-5++\"" },
        { "\"curve\":\"2-3-5\"", "\"curve\":\"2-+-5\"" },
        { "\"games\":20,", "\"games\":-1," },
        { "\"curves\":[", "\"curves\":{\"x\":0},\"c\":[" },
        { "\"curves\":[", "\"rows\":[" },
    };

    [Fact]
    public async Task A_late_turn_is_read_with_its_plus()
    {
        using var golden = Golden();
        var text = ReplaceFirst(AnswerOf(golden, "solo", "all"), "\"curve\":\"2-3-5\"", "\"curve\":\"4+-7+-9+\"");
        Assert.Equal("4+-7+-9+", Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(text), new OwnBgQuery("solo"))).Curves[0].Curve);
    }

    [Theory]
    [MemberData(nameof(NotTheViewsShape))]
    public async Task A_shape_the_view_does_not_know_is_offline(string from, string to)
    {
        using var golden = Golden();
        var original = AnswerOf(golden, "solo", "all");
        var text = ReplaceFirst(original, from, to);
        Assert.NotEqual(original, text);
        Assert.Equal(OwnStatsState.Offline, (await OwnBattlegrounds.LoadCurvesAsync(Client(text), new OwnBgQuery("solo"))).State);
    }

    private static T Ok<T>(OwnStatsAnswer<T> answer) where T : class
    {
        Assert.Equal(OwnStatsState.Ok, answer.State);
        return answer.Data!;
    }

    private static JsonDocument Golden() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "bg-curves.json")));

    /// <summary>The golden answers: the query each was asked with, the envelope as the route writes it (one line) and its data.</summary>
    private static IEnumerable<(OwnBgQuery Query, string Text, JsonElement Data)> Answers(JsonDocument golden)
    {
        var answers = golden.RootElement.GetProperty("answers").EnumerateArray().ToList();
        Assert.NotEmpty(answers);
        foreach (var entry in answers)
        {
            var query = entry.GetProperty("query");
            var mmr = query.TryGetProperty("mmr", out var range) ? range.GetString()! : "all";
            var answer = entry.GetProperty("answer");
            yield return (new OwnBgQuery(query.GetProperty("mode").GetString()!, mmr), JsonSerializer.Serialize(answer), answer.GetProperty("data"));
        }
    }

    private static string AnswerOf(JsonDocument golden, string mode, string mmr) =>
        Answers(golden).Single(a => a.Query.Mode == mode && a.Query.Mmr == mmr).Text;

    private static string ReplaceFirst(string text, string from, string to)
    {
        var at = text.IndexOf(from, StringComparison.Ordinal);
        return at < 0 ? text : string.Concat(text.AsSpan(0, at), to, text.AsSpan(at + from.Length));
    }

    private static OwnRate? Rate(JsonElement json) => json.ValueKind == JsonValueKind.Null ? null
        : new OwnRate(Int(json, "num"), Int(json, "den"), Number(json, "value"), Number(json, "low"), Number(json, "high"), json.GetProperty("rankable").GetBoolean());

    private static void SamePlacement(JsonElement json, OwnPlacement? placement)
    {
        Assert.NotNull(placement);
        Assert.Equal((Int(json, "n"), Number(json, "mean"), Number(json, "low"), Number(json, "high"), json.GetProperty("rankable").GetBoolean()),
            (placement.N, placement.Mean, placement.Low, placement.High, placement.Rankable));
        Assert.Equal(json.GetProperty("dist").EnumerateArray().Select(e => e.GetInt32()), placement.Distribution!);
    }

    private static string Text(JsonElement x, string name) => x.GetProperty(name).GetString()!;

    private static int Int(JsonElement x, string name) => x.GetProperty(name).GetInt32();

    private static int? NullableInt(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : x.GetProperty(name).GetInt32();

    private static double? Number(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : x.GetProperty(name).GetDouble();

    private OwnStatsClient Client(string body) => Client(new FakePool(body));

    private OwnStatsClient Client(FakePool pool) => new(new HttpClient(pool), () => Pool, Path.Combine(_cache, Guid.NewGuid().ToString("N")), _time);

    /// <summary>Answers every request with one body and status and keeps the address of each request, as sent (escaped).</summary>
    private sealed class FakePool(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.RequestUri!.AbsoluteUri);
            }

            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) });
        }
    }
}

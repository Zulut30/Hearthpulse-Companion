using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Pool.Own;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// AC13c of TASK-2026-12-02-bg-overlay-redesign (C2, contract K5): the app reads the pool's <c>bg-curves</c> view as the
/// pool writes it. The golden file (<c>server/pool/test/golden/bg-curves.json</c>, the answers
/// <c>view-bg-curves.test.mjs</c> checks against its hand calculation) is served by a fake pool and read field by field;
/// the hand-calculated numbers are checked again on the app's side. Also: the request, an answer under rules this version
/// does not read, values that cannot be true, and a shape the view does not know. The pool does not publish the view
/// now (review M2 of C2, round 4): its 404 <c>unknown_view</c> is read as unsupported; the golden comes from the withheld
/// module, for the package that returns it.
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
            var tiers = data.GetProperty("tiers").EnumerateArray().ToList();
            Assert.Equal(tiers.Count, slice.Tiers.Count);
            for (var i = 0; i < tiers.Count; i++)
            {
                var (json, row) = (tiers[i], slice.Tiers[i]);
                Assert.Equal((Int(json, "tier"), Int(json, "turn"), Int(json, "games"), Int(json, "installs"), Text(json, "quality")),
                    (row.Tier, row.Turn, row.Games, row.Installs, row.Quality));
                Assert.Equal(Rate(json.GetProperty("share")), row.Share);
                SamePlacement(json.GetProperty("placement"), row.Placement);
            }

            var curves = data.GetProperty("curves").EnumerateArray().ToList();
            Assert.Equal(curves.Count, slice.Curves.Count);
            for (var i = 0; i < curves.Count; i++)
            {
                var (json, row) = (curves[i], slice.Curves[i]);
                Assert.Equal((Text(json, "curve"), Int(json, "games"), Int(json, "installs"), Text(json, "quality")), (row.Curve, row.Games, row.Installs, row.Quality));
                Assert.Equal(Rate(json.GetProperty("share")), row.Share);
                SamePlacement(json.GetProperty("placement"), row.Placement);
            }
        }
    }

    // The worked example of view-bg-curves.test.mjs, by hand (the comment there counts every game).
    [Fact]
    public async Task The_numbers_are_the_hand_calculation_of_AC13c()
    {
        using var golden = Golden();
        var solo = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(AnswerOf(golden, "solo", "all")), new OwnBgQuery("solo")));
        Assert.Equal((35, 10, "ok", 0), (solo.Games!.Value, solo.Installs!.Value, solo.Quality, solo.Suppressed!.Value));
        Assert.Equal([(2, 2), (3, 3), (3, 4), (4, 5), (4, 6), (5, 7)], solo.Tiers.Select(t => (t.Tier, t.Turn)));

        // "3 on 3": half of the 20 games that reached tier 3, all of them 2nd.
        var threeOnThree = solo.Tiers.Single(t => t.Tier == 3 && t.Turn == 3);
        Assert.Equal((10, 10, new OwnRate(10, 20, 0.5, 0.299, 0.701, false)), (threeOnThree.Games, threeOnThree.Installs, threeOnThree.Share));
        Assert.Equal((10, 2.0, true), (threeOnThree.Placement!.N, threeOnThree.Placement.Mean, threeOnThree.Placement.Rankable));

        // Tier 5 on turn 7: every game that reached tier 5.
        Assert.Equal(new OwnRate(10, 10, 1, 0.722, 1, false), solo.Tiers[^1].Share);

        // The pool publishes no curves (review M2 of C2).
        Assert.Empty(solo.Curves);

        // Duos: four places.
        var duos = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(AnswerOf(golden, "duos", "all")), new OwnBgQuery("duos")));
        Assert.All(duos.Tiers, t => Assert.Equal([5, 0, 0, 5], t.Placement!.Distribution!));
        var high = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(AnswerOf(golden, "solo", "8000+")), new OwnBgQuery("solo", "8000+")));
        Assert.Equal(((int?)null, "small_sample", 0, 0), (high.Games, high.Quality, high.Tiers.Count, high.Curves.Count));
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
        var text = AnswerOf(golden, "solo", "all").Replace("\"rulesVersion\":\"bg-rec-curve-1\"", "\"rulesVersion\":\"bg-rec-curve-2\"", StringComparison.Ordinal);
        var answer = await OwnBattlegrounds.LoadCurvesAsync(Client(text), new OwnBgQuery("solo"));
        Assert.Equal((OwnStatsState.Unsupported, "bg-rec-curve-2"), (answer.State, answer.RulesVersion));
        Assert.Null(answer.Data);
    }

    // What the pool answers while the view is withheld: nothing to show, no error, no data.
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
        var rows = Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(text), new OwnBgQuery("duos"))).Tiers;
        Assert.Null(rows[0].Placement);
        Assert.Equal(new OwnRate(10, 10, 1, 0.722, 1, false), rows[0].Share);
        Assert.NotNull(rows[1].Placement);
    }

    public static TheoryData<string, string> NotTheViewsShape => new()
    {
        { "\"tier\":2,", "\"tier\":7," },
        { "\"tier\":2,", "\"tier\":1," },
        { "\"turn\":2,", "\"turn\":-1," },
        { "\"curves\":[]", "\"curves\":[" + CurveRow("2-3") + "]" },
        { "\"curves\":[]", "\"curves\":[" + CurveRow("2-x-5") + "]" },
        { "\"curves\":[", "\"curves\":{\"x\":0},\"c\":[" },
        { "\"tiers\":[", "\"rows\":[" },
    };

    // The pool publishes no curves now; the later package that does is read as the tier rows are.
    [Fact]
    public async Task A_curve_row_is_read_when_the_pool_publishes_one()
    {
        using var golden = Golden();
        var text = ReplaceFirst(AnswerOf(golden, "solo", "all"), "\"curves\":[]", "\"curves\":[" + CurveRow("2-3-5") + "]");
        var curve = Assert.Single(Ok(await OwnBattlegrounds.LoadCurvesAsync(Client(text), new OwnBgQuery("solo"))).Curves);
        Assert.Equal(("2-3-5", 10, 5, new OwnRate(10, 20, 0.5, 0.299, 0.701, false)), (curve.Curve, curve.Games, curve.Installs, curve.Share));
        Assert.Equal([0, 10, 0, 0, 0, 0, 0, 0], curve.Placement!.Distribution!);
    }

    /// <summary>A curve row as the view wrote it before review M2: 10 games of 5 installations, all 2nd.</summary>
    private static string CurveRow(string curve) =>
        "{\"curve\":\"" + curve + "\",\"games\":10,\"installs\":5,\"share\":{\"num\":10,\"den\":20,\"value\":0.5,\"low\":0.299,\"high\":0.701,\"rankable\":false},"
        + "\"placement\":{\"n\":10,\"mean\":2,\"low\":2,\"high\":2,\"dist\":[0,10,0,0,0,0,0,0],\"rankable\":true},\"quality\":\"ok\"}";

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

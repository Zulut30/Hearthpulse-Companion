using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// AC11b of TASK-2026-12-02-bg-overlay-redesign (C1, contract K5): the app reads the pool's view <c>bg-timewarp</c> as
/// the pool writes it. The golden file (<c>server/pool/test/golden/bg-timewarp.json</c>, the answers
/// <c>view-bg-timewarp.test.mjs</c> checks against its hand calculation) is served by a fake pool and read field by
/// field; the hand-calculated numbers are checked again on the app's side. Also: the request, an answer under rules this
/// version does not read, a place that cannot be true for the mode, and a shape the view does not know.
/// </summary>
public sealed class OwnBgTimewarpTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";
    private const string A = "BG34_Giant_001";
    private const string B = "BG34_Giant_002";

    private readonly string _cache = TestDataFolder.Scratch("ownbgtw");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task Every_golden_answer_reads_field_by_field()
    {
        using var golden = Golden();
        var answers = golden.RootElement.GetProperty("answers").EnumerateArray().ToList();
        Assert.Equal(2, answers.Count);
        foreach (var entry in answers)
        {
            var mode = entry.GetProperty("query").GetProperty("mode").GetString()!;
            var answer = entry.GetProperty("answer");
            var data = answer.GetProperty("data");
            var slice = Ok(await OwnBattlegrounds.LoadTimewarpAsync(Client(JsonSerializer.Serialize(answer)), new OwnBgQuery(mode)));
            Assert.Equal((NullableInt(data, "games"), NullableInt(data, "installs"), Text(data, "quality"), NullableInt(data, "suppressed")),
                (slice.Games, slice.Installs, slice.Quality, slice.Suppressed));
            var rows = data.GetProperty("rows").EnumerateArray().ToList();
            Assert.Equal(rows.Count, slice.Rows.Count);
            for (var i = 0; i < rows.Count; i++)
            {
                var (json, row) = (rows[i], slice.Rows[i]);
                Assert.Equal((Text(json, "card"), Text(json, "tribe"), Int(json, "offered"), Int(json, "installs"), Text(json, "quality")),
                    (row.Card, row.Tribe, row.Offered, row.Installs, row.Quality));
                SameRate(json.GetProperty("pick"), row.Pick);
                SamePlacement(json.GetProperty("placement"), row.Placement);
            }
        }
    }

    // The worked example of view-bg-timewarp.test.mjs, by hand (its comments count every game).
    [Fact]
    public async Task The_numbers_are_the_hand_calculation_of_AC11b()
    {
        var solo = Ok(await OwnBattlegrounds.LoadTimewarpAsync(Client(AnswerOf("solo")), new OwnBgQuery("solo")));
        Assert.Equal((31, 11, "ok", 3), (solo.Games!.Value, solo.Installs!.Value, solo.Quality, solo.Suppressed!.Value));
        Assert.Equal([$"{A} ALL", $"{A} BEAST", $"{B} ALL", "BG34_Giant_003 ALL", "BG34_Giant_004 ALL", $"{A} MIXED", $"{B} BEAST", $"{B} MIXED",
            "BG34_Giant_003 BEAST", "BG34_Giant_004 MIXED"], solo.Rows.Select(r => $"{r.Card} {r.Tribe}"));

        // A for every board: offered in all 31 games, taken in 20 (places 2 ×10, 1 ×10): the only rows precise enough to rank.
        var all = solo.Rows[0];
        Assert.Equal((31, 11, "ok"), (all.Offered, all.Installs, all.Quality));
        Assert.Equal(new OwnRate(20, 31, 0.645, 0.469, 0.789, false), all.Pick);
        Assert.Equal((20, (double?)1.5, true), (all.Placement!.N, all.Placement.Mean, all.Placement.Rankable));
        Assert.Equal(new[] { 10, 10, 0, 0, 0, 0, 0, 0 }, all.Placement.Distribution!);
        // A on 4 Beasts: taken in its 10 games, always 2nd. A on a mixed board, never taken: no share and no place.
        Assert.Equal((10, (double?)2, true), (solo.Rows[1].Placement!.N, solo.Rows[1].Placement!.Mean, solo.Rows[1].Placement!.Rankable));
        Assert.Equal(("MIXED", (OwnRate?)null, (OwnPlacement?)null, "small_sample"), (solo.Rows[5].Tribe, solo.Rows[5].Pick, solo.Rows[5].Placement, solo.Rows[5].Quality));
        // B for every board: 10 of 20 taken, mean 7th, not precise enough to rank.
        Assert.Equal(((OwnRate?)new OwnRate(10, 20, 0.5, 0.299, 0.701, false), (double?)7, false),
            (solo.Rows[2].Pick, solo.Rows[2].Placement!.Mean, solo.Rows[2].Placement!.Rankable));

        var duos = Ok(await OwnBattlegrounds.LoadTimewarpAsync(Client(AnswerOf("duos")), new OwnBgQuery("duos")));
        Assert.Equal(((int?)null, (int?)null, "small_sample", (int?)null, 0), (duos.Games, duos.Installs, duos.Quality, duos.Suppressed, duos.Rows.Count));
    }

    [Fact]
    public async Task The_request_names_the_view_mode_range_window_and_patch()
    {
        var pool = new FakePool(AnswerOf("solo"));
        await OwnBattlegrounds.LoadTimewarpAsync(Client(pool), new OwnBgQuery("solo"));
        await OwnBattlegrounds.LoadTimewarpAsync(Client(pool), new OwnBgQuery("duos", "6000-7999", "7d", "p1"));
        Assert.Equal([
            Pool + "/v2/analytics/records/bg-timewarp?mmr=all&mode=solo",
            Pool + "/v2/analytics/records/bg-timewarp?mmr=6000-7999&mode=duos&patch=p1&window=7d",
        ], pool.Requests);
        await Assert.ThrowsAsync<ArgumentException>(() => OwnBattlegrounds.LoadTimewarpAsync(Client(pool), new OwnBgQuery("Solo")));
        Assert.Equal(2, pool.Requests.Count);
    }

    [Fact]
    public async Task Numbers_counted_by_rules_this_version_does_not_read_are_not_shown()
    {
        var text = AnswerOf("solo").Replace("\"rulesVersion\":\"bg-rec-timewarp-1\"", "\"rulesVersion\":\"bg-rec-timewarp-2\"", StringComparison.Ordinal);
        var answer = await OwnBattlegrounds.LoadTimewarpAsync(Client(text), new OwnBgQuery("solo"));
        Assert.Equal((OwnStatsState.Unsupported, "bg-rec-timewarp-2", (OwnBgTimewarpSlice?)null), (answer.State, answer.RulesVersion, answer.Data));
    }

    [Fact]
    public async Task A_place_past_the_last_of_the_mode_is_hidden_and_the_row_stays()
    {
        // The solo answer read as a Duos one: B's mean of 7th and A's eight places are no places of four teams.
        var rows = Ok(await OwnBattlegrounds.LoadTimewarpAsync(Client(AnswerOf("solo")), new OwnBgQuery("duos"))).Rows;
        Assert.Null(rows[2].Placement);
        Assert.Equal(new OwnRate(10, 20, 0.5, 0.299, 0.701, false), rows[2].Pick);
        Assert.Null(rows[0].Placement);
    }

    [Theory]
    [InlineData("\"tribe\":\"ALL\"", "\"tribe\":null")]
    [InlineData("\"card\":\"BG34_Giant_001\"", "\"card\":\"\"")]
    [InlineData("\"offered\":31,", "\"offered\":\"31\",")]
    [InlineData("\"offered\":31,", "\"offered\":null,")]
    [InlineData("\"installs\":11,\"pick\"", "\"pick\"")]
    [InlineData("\"suppressed\":3,", "\"suppressed\":-3,")]
    public async Task A_shape_the_view_does_not_know_is_offline(string from, string to)
    {
        var original = AnswerOf("solo");
        var at = original.IndexOf(from, StringComparison.Ordinal);
        Assert.True(at >= 0, from);
        var text = string.Concat(original.AsSpan(0, at), to, original.AsSpan(at + from.Length));
        Assert.Equal(OwnStatsState.Offline, (await OwnBattlegrounds.LoadTimewarpAsync(Client(text), new OwnBgQuery("solo"))).State);
    }

    private static T Ok<T>(OwnStatsAnswer<T> answer) where T : class
    {
        Assert.Equal(OwnStatsState.Ok, answer.State);
        return answer.Data!;
    }

    [Fact]
    public async Task The_half_width_of_a_golden_row_is_half_its_interval_and_null_without_a_place()
    {
        var solo = await OwnBattlegrounds.LoadTimewarpAsync(Client(AnswerOf("solo")), new OwnBgQuery("solo"));
        var stats = new TimewarpStats(solo.State, false, "https://pool.test", solo.Data!.Rows);
        // A on 4 Beasts: always 2nd, its own row (2-2); B for every board, mean 7th (6.347-7.653, not rankable); C never
        // taken: no place.
        Assert.Equal(((double?)0, false), (stats.Card(A, "A", 3, 0, new BgTableTribe("BEAST", 4, 6)).HalfWidth, stats.Card(A, "A", 3, 0, new BgTableTribe("BEAST", 4, 6)).AllTribes));
        Assert.Equal(((double?)0.653, true), (stats.Card(B, "B", 3, 1, null).HalfWidth, stats.Card(B, "B", 3, 1, null).AllTribes));
        Assert.Null(stats.Card("BG34_Giant_003", "C", 3, 2, null).HalfWidth);
    }

    private static JsonDocument Golden() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "bg-timewarp.json")));

    /// <summary>The golden envelope of a mode as the pool sends it (one line, as the route writes it).</summary>
    private static string AnswerOf(string mode)
    {
        using var golden = Golden();
        var entry = golden.RootElement.GetProperty("answers").EnumerateArray()
            .Single(a => a.GetProperty("query").GetProperty("mode").GetString() == mode);
        return JsonSerializer.Serialize(entry.GetProperty("answer"));
    }

    private static void SameRate(JsonElement json, OwnRate? rate)
    {
        if (json.ValueKind == JsonValueKind.Null)
        {
            Assert.Null(rate);
            return;
        }

        Assert.Equal(new OwnRate(Int(json, "num"), Int(json, "den"), Number(json, "value"), Number(json, "low"), Number(json, "high"),
            json.GetProperty("rankable").GetBoolean()), rate);
    }

    private static void SamePlacement(JsonElement json, OwnPlacement? placement)
    {
        if (json.ValueKind == JsonValueKind.Null)
        {
            Assert.Null(placement);
            return;
        }

        Assert.NotNull(placement);
        Assert.Equal((Int(json, "n"), Number(json, "mean"), Number(json, "low"), Number(json, "high"), json.GetProperty("rankable").GetBoolean()),
            (placement.N, placement.Mean, placement.Low, placement.High, placement.Rankable));
        var dist = json.GetProperty("dist");
        Assert.Equal(dist.ValueKind == JsonValueKind.Null ? null : dist.EnumerateArray().Select(e => e.GetInt32()).ToArray(), placement.Distribution?.ToArray());
    }

    private static string Text(JsonElement x, string name) => x.GetProperty(name).GetString()!;

    private static int Int(JsonElement x, string name) => x.GetProperty(name).GetInt32();

    private static int? NullableInt(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : x.GetProperty(name).GetInt32();

    private static double? Number(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : x.GetProperty(name).GetDouble();

    private OwnStatsClient Client(string body) => Client(new FakePool(body));

    private OwnStatsClient Client(FakePool pool) => new(new HttpClient(pool), () => Pool, Path.Combine(_cache, Guid.NewGuid().ToString("N")), _time);

    /// <summary>Answers every request with one body and keeps the address of each request, as sent (escaped).</summary>
    private sealed class FakePool(string body) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.RequestUri!.AbsoluteUri);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) });
        }
    }
}

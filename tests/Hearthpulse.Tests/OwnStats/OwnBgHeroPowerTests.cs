using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Pool.Own;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// AC13b of TASK-2026-12-02-bg-overlay-redesign (C2, contract K5): the app reads the pool's <c>bg-heropower</c> view as
/// the pool writes it. The golden file (<c>server/pool/test/golden/bg-heropower.json</c>, the answers
/// <c>view-bg-heropower.test.mjs</c> checks against its hand calculation) is served by a fake pool and read field by
/// field; the hand-calculated numbers are checked again on the app's side. Also: the request, an answer under rules this
/// version does not read, values that cannot be true, and a shape the view does not know.
/// </summary>
public sealed class OwnBgHeroPowerTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";

    private readonly string _cache = TestDataFolder.Scratch("ownbghp");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task Every_golden_answer_reads_field_by_field()
    {
        using var golden = Golden();
        foreach (var (query, text, data) in Answers(golden))
        {
            var slice = Ok(await OwnBattlegrounds.LoadHeroPowersAsync(Client(text), query));
            Assert.Equal((NullableInt(data, "games"), NullableInt(data, "installs"), Text(data, "quality"), NullableInt(data, "suppressed")),
                (slice.Games, slice.Installs, slice.Quality, slice.Suppressed));
            var rows = data.GetProperty("rows").EnumerateArray().ToList();
            Assert.Equal(rows.Count, slice.Rows.Count);
            for (var i = 0; i < rows.Count; i++)
            {
                var (json, row) = (rows[i], slice.Rows[i]);
                Assert.Equal((Text(json, "hero"), Int(json, "games"), Int(json, "installs"), Text(json, "quality")), (row.Hero, row.Games, row.Installs, row.Quality));
                Assert.Equal(Rate(json.GetProperty("used")), row.Used);
                Assert.Equal(Mean(json.GetProperty("uses")), row.Uses);
                Assert.Equal(Mean(json.GetProperty("first")), row.First);
                Assert.Equal(json.GetProperty("turns").EnumerateArray().Select(Rate), row.Turns);
                SamePlacement(json.GetProperty("placement"), row.Placement);
            }
        }
    }

    // The worked example of view-bg-heropower.test.mjs, by hand (the comment there counts every game).
    [Fact]
    public async Task The_numbers_are_the_hand_calculation_of_AC13b()
    {
        using var golden = Golden();
        var solo = Ok(await OwnBattlegrounds.LoadHeroPowersAsync(Client(AnswerOf(golden, "solo", "all")), new OwnBgQuery("solo")));
        Assert.Equal((30, 10, "ok", 0), (solo.Games!.Value, solo.Installs!.Value, solo.Quality, solo.Suppressed!.Value));
        Assert.Equal(["TB_BaconShop_HERO_02", "TB_BaconShop_HERO_01"], solo.Rows.Select(r => r.Hero));

        // H1: 10 of its 20 games pressed, 4 times each (turns 2, 4, 4, 7); the others never, and ended after turn 3.
        var h1 = solo.Rows[1];
        Assert.Equal((20, 10), (h1.Games, h1.Installs));
        Assert.Equal(new OwnRate(10, 20, 0.5, 0.299, 0.701, false), h1.Used);
        Assert.Equal(new OwnMean(20, 2, 1.101, 2.899, false), h1.Uses);
        Assert.Equal(new OwnMean(10, 2, 2, 2, false), h1.First);
        Assert.Equal(12, h1.Turns.Count);
        Assert.Equal(new OwnRate(10, 20, 0.5, 0.299, 0.701, false), h1.Turns[1]);
        Assert.Equal(new OwnRate(10, 10, 1, 0.722, 1, false), h1.Turns[3]);
        Assert.Equal(new OwnRate(0, 10, 0, 0, 0.278, false), h1.Turns[4]);
        Assert.All(h1.Turns.Skip(8), Assert.Null);
        Assert.Equal((20, 4.5, 3.376, 5.624, false), (h1.Placement!.N, h1.Placement.Mean, h1.Placement.Low, h1.Placement.High, h1.Placement.Rankable));
        Assert.Equal([0, 10, 0, 0, 0, 0, 10, 0], h1.Placement.Distribution!);

        // H2: always 1st, so first in the order; one press each, on turn 1.
        Assert.True(solo.Rows[0].Placement!.Rankable);
        Assert.Equal(new OwnRate(10, 10, 1, 0.722, 1, false), solo.Rows[0].Turns[0]);

        // Duos: four places.
        var duos = Ok(await OwnBattlegrounds.LoadHeroPowersAsync(Client(AnswerOf(golden, "duos", "all")), new OwnBgQuery("duos")));
        Assert.Equal([5, 0, 0, 5], Assert.Single(duos.Rows).Placement!.Distribution!);
        var high = Ok(await OwnBattlegrounds.LoadHeroPowersAsync(Client(AnswerOf(golden, "solo", "8000+")), new OwnBgQuery("solo", "8000+")));
        Assert.Equal(((int?)null, (int?)null, "small_sample", (int?)null, 0), (high.Games, high.Installs, high.Quality, high.Suppressed, high.Rows.Count));
    }

    [Fact]
    public async Task The_request_names_the_view_mode_range_window_and_patch()
    {
        using var golden = Golden();
        var pool = new FakePool(AnswerOf(golden, "solo", "all"));
        await OwnBattlegrounds.LoadHeroPowersAsync(Client(pool), new OwnBgQuery("duos", "8000+", "7d", "p1"));
        Assert.Equal([Pool + "/v2/analytics/records/bg-heropower?mmr=8000%2B&mode=duos&patch=p1&window=7d"], pool.Requests);
    }

    [Fact]
    public async Task Numbers_counted_by_rules_this_version_does_not_read_are_not_shown()
    {
        using var golden = Golden();
        var text = AnswerOf(golden, "solo", "all").Replace("\"rulesVersion\":\"bg-rec-heropower-1\"", "\"rulesVersion\":\"bg-rec-heropower-2\"", StringComparison.Ordinal);
        var answer = await OwnBattlegrounds.LoadHeroPowersAsync(Client(text), new OwnBgQuery("solo"));
        Assert.Equal((OwnStatsState.Unsupported, "bg-rec-heropower-2"), (answer.State, answer.RulesVersion));
        Assert.Null(answer.Data);
    }

    [Fact]
    public async Task A_press_count_or_a_turn_below_0_and_a_place_the_mode_has_not_are_hidden_and_the_row_stays()
    {
        using var golden = Golden();
        var text = ReplaceFirst(ReplaceFirst(AnswerOf(golden, "solo", "all"),
            """{"n":10,"mean":1,"low":1,"high":1,"rankable":false}""", """{"n":10,"mean":-1,"low":-1,"high":-1,"rankable":false}"""),
            """{"n":10,"mean":1,"low":1,"high":1,"rankable":false}""", """{"n":10,"mean":-2,"low":-2,"high":-2,"rankable":false}""");
        var row = Ok(await OwnBattlegrounds.LoadHeroPowersAsync(Client(text), new OwnBgQuery("solo"))).Rows[0];
        Assert.Equal(((OwnMean?)null, (OwnMean?)null), (row.Uses, row.First));
        Assert.Equal(new OwnRate(10, 10, 1, 0.722, 1, false), row.Used);

        // A Duos placement past 4th.
        var duos = ReplaceFirst(AnswerOf(golden, "duos", "all"), "\"mean\":2.5,\"low\":1.52", "\"mean\":4.5,\"low\":1.52");
        Assert.Null(Assert.Single(Ok(await OwnBattlegrounds.LoadHeroPowersAsync(Client(duos), new OwnBgQuery("duos"))).Rows).Placement);
    }

    public static TheoryData<string, string> NotTheViewsShape => new()
    {
        { "\"games\":20,", "\"games\":null," },
        { "\"hero\":\"TB_BaconShop_HERO_02\"", "\"hero\":null" },
        { "\"turns\":[", "\"turns\":[null," },
        { "\"turns\":[", "\"turns\":{\"x\":0},\"t\":[" },
        { "\"suppressed\":0,", "\"suppressed\":0.5," },
    };

    [Theory]
    [MemberData(nameof(NotTheViewsShape))]
    public async Task A_shape_the_view_does_not_know_is_offline(string from, string to)
    {
        using var golden = Golden();
        var original = AnswerOf(golden, "solo", "all");
        var text = ReplaceFirst(original, from, to);
        Assert.NotEqual(original, text);
        Assert.Equal(OwnStatsState.Offline, (await OwnBattlegrounds.LoadHeroPowersAsync(Client(text), new OwnBgQuery("solo"))).State);
    }

    private static T Ok<T>(OwnStatsAnswer<T> answer) where T : class
    {
        Assert.Equal(OwnStatsState.Ok, answer.State);
        return answer.Data!;
    }

    private static JsonDocument Golden() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "bg-heropower.json")));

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

    private static OwnMean? Mean(JsonElement json) => json.ValueKind == JsonValueKind.Null ? null
        : new OwnMean(Int(json, "n"), Number(json, "mean"), Number(json, "low"), Number(json, "high"), json.GetProperty("rankable").GetBoolean());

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

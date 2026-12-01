using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Stats;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// AC17 of TASK-2026-11-26-pro-collection (package E1), the app's side: <see cref="OwnArena"/> reads the view
/// <c>arena-classes</c> as the pool publishes it. The pool's answers are its golden file
/// (<c>server/pool/test/golden/arena-classes.json</c>, written and checked by <c>view-arena-classes.test.mjs</c>): every
/// field of every row is read as the file has it, and the numbers the node test works out by hand are pinned here too.
/// </summary>
public sealed class OwnArenaTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";
    private const string Patch = "b255790";

    private static readonly string GoldenFile = Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "arena-classes.json");

    private readonly string _cache = TestDataFolder.Scratch("ownarena");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Theory]
    [InlineData("arena", ArenaKind.Arena, null)]
    [InlineData("underground", ArenaKind.Underground, null)]
    [InlineData("unknown", ArenaKind.Arena, "unknown")]
    public async Task Every_field_of_the_pools_golden_answers_is_read_as_the_file_has_it(string name, ArenaKind kind, string? patch)
    {
        using var golden = JsonDocument.Parse(File.ReadAllText(GoldenFile));
        Assert.Equal(OwnArena.Rules, golden.RootElement.GetProperty("rules").GetString());
        var envelope = golden.RootElement.GetProperty("answers").GetProperty(name);
        var pool = new FakePool(envelope.GetRawText());

        var answer = await OwnArena.LoadClassesAsync(Client(pool), kind, patch is null ? null : new OwnWindow(patch, "30d"));

        Assert.Equal(OwnStatsState.Ok, answer.State);
        Assert.Equal(("arena.class.runs", OwnArena.Rules), (answer.Metric, answer.RulesVersion));
        var data = envelope.GetProperty("data");
        var read = answer.Data!;
        Assert.Equal<(int?, int?, int?, string?)>((Int(data, "runs"), Int(data, "installs"), Int(data, "suppressed"), data.GetProperty("quality").GetString()),
            (read.Runs, read.Installs, read.Suppressed, read.Quality));
        var rows = data.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(rows.Count, read.Rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            Assert.Equal(new OwnArenaClass(row.GetProperty("cls").GetString()!, row.GetProperty("runs").GetInt32(), row.GetProperty("installs").GetInt32(),
                Rate(row.GetProperty("share")), Rate(row.GetProperty("seven")), Rate(row.GetProperty("winrate")), Mean(row.GetProperty("wins")),
                row.GetProperty("quality").GetString()!), read.Rows[i]);
        }
    }

    [Fact]
    public async Task The_numbers_the_node_test_works_out_by_hand_reach_the_app()
    {
        using var golden = JsonDocument.Parse(File.ReadAllText(GoldenFile));
        var answers = golden.RootElement.GetProperty("answers");

        var arena = await OwnArena.LoadClassesAsync(Client(new FakePool(answers.GetProperty("arena").GetRawText())), ArenaKind.Arena);
        Assert.Equal(new OwnPeriod("arena", Patch, 255790, 255790, "patch", 20773, 20783), arena.Period);
        var d = arena.Data!;
        Assert.Equal<(int?, int?, int?, string)>((50, 29, 2, "ok"), (d.Runs, d.Installs, d.Suppressed, d.Quality));
        // Mean wins: PRIEST 7 and WARRIOR 3 are precise enough to be ordered; MAGE and HUNTER follow by runs.
        Assert.Equal(["PRIEST", "WARRIOR", "MAGE", "HUNTER"], d.Rows.Select(r => r.Cls));
        var mage = d.Rows.Single(r => r.Cls == "MAGE");
        Assert.Equal((12, 6), (mage.Runs, mage.Installs));
        Assert.Equal(new OwnMean(12, 6.25, 4.145, 8.355, false), mage.Wins);
        Assert.Equal<(int, int, double?)>((6, 12, 0.5), (mage.Seven!.Num, mage.Seven.Den, mage.Seven.Value));
        Assert.Equal<(int, int, double?)>((75, 108, 0.694), (mage.Winrate!.Num, mage.Winrate.Den, mage.Winrate.Value));
        Assert.Equal<(int, int, double?)>((12, 50, 0.24), (mage.Share!.Num, mage.Share.Den, mage.Share.Value));
        Assert.Equal(new OwnMean(10, 7, 7, 7, true), d.Rows.Single(r => r.Cls == "PRIEST").Wins);
        // HUNTER, six runs: the share of runs with 7+ wins and the mean wins have no value under 10 runs.
        var hunter = d.Rows.Single(r => r.Cls == "HUNTER");
        Assert.Equal(new OwnRate(2, 6, null, null, null, false), hunter.Seven);
        Assert.Equal(new OwnMean(6, null, null, null, false), hunter.Wins);
        Assert.Equal("small_sample", hunter.Quality);

        var underground = await OwnArena.LoadClassesAsync(Client(new FakePool(answers.GetProperty("underground").GetRawText())), ArenaKind.Underground);
        var demonHunter = Assert.Single(underground.Data!.Rows);
        Assert.Equal(("DEMONHUNTER", 10, 65, 109), (demonHunter.Cls, demonHunter.Runs, demonHunter.Winrate!.Num, demonHunter.Winrate.Den));
        Assert.Equal(new OwnMean(10, 6.5, 3.834, 9.166, false), demonHunter.Wins);

        // A kind of fewer than five installations: published, with nothing in it.
        var unknown = await OwnArena.LoadClassesAsync(Client(new FakePool(answers.GetProperty("unknown").GetRawText())), ArenaKind.Arena, new OwnWindow("unknown", "30d"));
        Assert.Equal(OwnStatsState.Ok, unknown.State);
        Assert.Equal<(int?, int?, int?, string)>((null, null, null, "small_sample"), (unknown.Data!.Runs, unknown.Data.Installs, unknown.Data.Suppressed, unknown.Data.Quality));
        Assert.Empty(unknown.Data.Rows);
    }

    [Fact]
    public async Task The_request_names_the_kind_and_the_window_and_nothing_else()
    {
        var pool = new FakePool(Envelope("""{"runs":null,"installs":null,"quality":"small_sample","suppressed":null,"rows":[]}"""));
        await OwnArena.LoadClassesAsync(Client(pool), ArenaKind.Underground, new OwnWindow(Patch, "7d"));
        await OwnArena.LoadClassesAsync(Client(pool), ArenaKind.Arena);

        Assert.Equal(
        [
            Pool + "/v2/analytics/records/arena-classes?kind=underground&patch=b255790&window=7d",
            Pool + "/v2/analytics/records/arena-classes?kind=arena",
        ], pool.Requests);
    }

    [Fact]
    public async Task Numbers_of_rules_this_version_does_not_read_are_not_shown()
    {
        using var golden = JsonDocument.Parse(File.ReadAllText(GoldenFile));
        var envelope = JsonNode.Parse(golden.RootElement.GetProperty("answers").GetProperty("arena").GetRawText())!;
        envelope["rulesVersion"] = "arena-run-2";

        var answer = await OwnArena.LoadClassesAsync(Client(new FakePool(envelope.ToJsonString())), ArenaKind.Arena);

        Assert.Equal(OwnStatsState.Unsupported, answer.State);
        Assert.Null(answer.Data);
        Assert.Null(answer.Period);
        Assert.Equal("arena-run-2", answer.RulesVersion);
    }

    [Fact]
    public async Task An_answer_without_numbers_keeps_its_state()
    {
        var body = Envelope("null").Replace("\"available\":true,\"reason\":null", "\"available\":false,\"reason\":\"rebuilding\"", StringComparison.Ordinal);
        var answer = await OwnArena.LoadClassesAsync(Client(new FakePool(body)), ArenaKind.Arena);
        Assert.Equal(OwnStatsState.Rebuilding, answer.State);
        Assert.Null(answer.Data);
    }

    [Fact]
    public async Task A_row_that_cannot_be_true_is_left_out_and_a_number_that_cannot_be_true_is_hidden()
    {
        const string Good = "\"runs\":12,\"installs\":6,\"share\":{\"num\":12,\"den\":50,\"value\":0.24,\"low\":0.143,\"high\":0.375,\"rankable\":false},\"quality\":\"ok\"";
        var data = "{\"runs\":50,\"installs\":29,\"quality\":\"ok\",\"suppressed\":0,\"rows\":["
            + "{\"cls\":\"MAGE\"," + Good + ",\"seven\":{\"num\":13,\"den\":12,\"value\":1.08,\"low\":0.9,\"high\":1,\"rankable\":false},"
            + "\"wins\":{\"n\":12,\"mean\":13.5,\"low\":12,\"high\":15,\"rankable\":false}},"
            + "{\"cls\":\"mage\"," + Good + "},"
            + "{\"cls\":\"PRIEST\",\"installs\":6,\"quality\":\"ok\"},"
            + "{\"runs\":12,\"installs\":6},"
            + "{\"cls\":\"ROGUE\",\"runs\":-1,\"installs\":6},"
            + "{\"cls\":\"WARRIOR\"," + Good.Replace("\"ok\"", "\"great\"", StringComparison.Ordinal) + ",\"wins\":{\"n\":12,\"mean\":0,\"low\":-0.5,\"high\":0.5,\"rankable\":false}}]}";

        var answer = await OwnArena.LoadClassesAsync(Client(new FakePool(Envelope(data))), ArenaKind.Arena);

        Assert.Equal(OwnStatsState.Ok, answer.State);
        Assert.Equal(["MAGE", "WARRIOR"], answer.Data!.Rows.Select(r => r.Cls));
        var mage = answer.Data.Rows[0];
        Assert.Equal(new OwnRate(12, 50, 0.24, 0.143, 0.375, false), mage.Share);
        Assert.Null(mage.Seven);
        Assert.Null(mage.Wins);
        Assert.Null(mage.Winrate);
        var warrior = answer.Data.Rows[1];
        Assert.Equal(new OwnMean(12, 0, -0.5, 0.5, false), warrior.Wins);
        Assert.Equal("small_sample", warrior.Quality);
    }

    [Theory]
    [InlineData("""{"runs":50,"rows":{}}""")]
    [InlineData("""{"runs":50}""")]
    [InlineData("""[]""")]
    public async Task Data_that_is_not_the_views_shape_is_offline(string data)
    {
        var answer = await OwnArena.LoadClassesAsync(Client(new FakePool(Envelope(data))), ArenaKind.Arena);
        Assert.Equal(OwnStatsState.Offline, answer.State);
        Assert.Null(answer.Data);
    }

    private OwnStatsClient Client(FakePool pool) => new(new HttpClient(pool), () => Pool, _cache, _time);

    /// <summary>A published answer of the view in the envelope of contract K4, with <paramref name="data"/>.</summary>
    private static string Envelope(string data) =>
        """{"v":2,"source":"game_records","view":"arena-classes","metric":"arena.class.runs","rulesVersion":"arena-run-1","derivers":{},"available":true,"reason":null,"published":1795694400000,"stale":false,"thresholds":{"minInstalls":5,"minGames":10},"period":{"line":"arena","patch":"b255790","builds":[255790,255790],"window":"patch","fromDay":20773,"toDay":20783},"windows":[{"patch":"b255790","window":"patch"}],"data":"""
        + data + "}";

    private static int? Int(JsonElement element, string name) =>
        element.GetProperty(name).ValueKind == JsonValueKind.Null ? null : element.GetProperty(name).GetInt32();

    private static double? Double(JsonElement element, string name) =>
        element.GetProperty(name).ValueKind == JsonValueKind.Null ? null : element.GetProperty(name).GetDouble();

    /// <summary>A RATE object of the file as the record it should read as.</summary>
    private static OwnRate? Rate(JsonElement x) => x.ValueKind == JsonValueKind.Null ? null
        : new OwnRate(x.GetProperty("num").GetInt32(), x.GetProperty("den").GetInt32(), Double(x, "value"), Double(x, "low"), Double(x, "high"),
            x.GetProperty("rankable").GetBoolean());

    private static OwnMean? Mean(JsonElement x) => x.ValueKind == JsonValueKind.Null ? null
        : new OwnMean(x.GetProperty("n").GetInt32(), Double(x, "mean"), Double(x, "low"), Double(x, "high"), x.GetProperty("rankable").GetBoolean());

    private sealed class FakePool(string body) : HttpMessageHandler
    {
        /// <summary>The address of each request, as sent.</summary>
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request.RequestUri!.AbsoluteUri);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}

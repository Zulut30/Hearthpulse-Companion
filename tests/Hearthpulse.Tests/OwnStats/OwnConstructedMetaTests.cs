using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Pool.Own;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// <see cref="OwnConstructedMeta"/> (task pro-collection, package C2, AC13): the archetype tier list, the classes and the
/// matchups as the app reads them. The bodies are the pool's own answers to the AC13 records, the golden files the node
/// tests of the three views check (<c>server/pool/test/golden/constructed-*.json</c>, remade with
/// <c>HP_REGEN_GOLDEN=1 node --test server/pool/test/view-constructed-*.test.mjs</c>); the numbers asserted here are
/// the hand calculation of those tests. Then the requests, an answer under rules this app does not know, a hidden slice
/// and data of a shape the app does not know.
/// </summary>
public sealed class OwnConstructedMetaTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";

    private static readonly OwnConstructedMetaQuery AllRanks = new("standard", "all");

    private readonly string _cache = TestDataFolder.Scratch("ownmeta");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task The_tier_list_of_the_pool_reads_into_the_hand_calculation_of_AC13()
    {
        var (query, body) = Assert.Single(Golden(OwnConstructedMeta.ArchetypesView));
        Assert.Equal(("standard", "all"), (query["fmt"], query["rank"]));
        var pool = new FakePool(body);

        var answer = await OwnConstructedMeta.LoadArchetypesAsync(Client(pool), AllRanks);

        Assert.Equal(OwnStatsState.Ok, answer.State);
        Assert.Equal(("constructed.archetype", "cons-arch-1"), (answer.Metric, answer.RulesVersion));
        Assert.Equal(new OwnPeriod("constructed", "34.2.0", 255790, 255790, "patch", 20773, 20783), answer.Period);
        Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-archetypes?fmt=standard&rank=all"], pool.Requests);
        var data = answer.Data!;
        Assert.Equal((70, 15, "ok", 0), (data.Games, data.Installs, data.Quality, data.Suppressed));
        // Spell Mage: 15 of 20, 20 of its class's 40, 20 of all 70, going first 5 of 10, with the Coin 10 of 10.
        Assert.Equal(new OwnArchetypeRow("Spell Mage", "MAGE", 20, 5, Rate(15, 20, 0.75), Rate(20, 40, 0.5), Rate(20, 70, 0.286),
            Rate(5, 10, 0.5), Rate(10, 10, 1), "ok"), Numbers(data.Rows[0]));
        // The unrecognised MAGE decks are the class's row without an archetype.
        Assert.Equal((null, "MAGE", 5, 20), (data.Rows[1].Arch, data.Rows[1].Cls, data.Rows[1].Winrate!.Num, data.Rows[1].Winrate!.Den));
        // Control Priest: the five ties are games, not win rates (10 of 15). Its decided games going first and with the
        // Coin are hidden by the pool's nesting check (the 5 with the Coin are under 10 games); a null number makes the
        // row small_sample.
        Assert.Equal((10, 15, 0.667), (data.Rows[2].Winrate!.Num, data.Rows[2].Winrate!.Den, data.Rows[2].Winrate!.Value));
        Assert.Equal(((OwnRate?)null, (OwnRate?)null, "small_sample"), (data.Rows[2].First, data.Rows[2].Coin, data.Rows[2].Quality));
        // ROGUE's games going first and with the Coin are hidden the same way.
        Assert.Equal(("ROGUE", null, null, null, "small_sample"), (data.Rows[3].Cls, data.Rows[3].Arch, data.Rows[3].First, data.Rows[3].Coin, data.Rows[3].Quality));
        AssertMirrors(body, answer.Data!);
    }

    [Fact]
    public async Task The_classes_of_the_pool_read_into_the_hand_calculation_of_AC13()
    {
        var (_, body) = Assert.Single(Golden(OwnConstructedMeta.ClassesView));

        var answer = await OwnConstructedMeta.LoadClassesAsync(Client(new FakePool(body)), AllRanks);

        Assert.Equal((OwnStatsState.Ok, "constructed.class", "cons-class-1"), (answer.State, answer.Metric, answer.RulesVersion));
        var data = answer.Data!;
        Assert.Equal((70, 15, "ok"), (data.Games, data.Installs, data.Quality));
        Assert.Equal(["MAGE", "PRIEST", "ROGUE"], data.Rows.Select(r => r.Cls));
        Assert.Equal(new OwnClassRow("MAGE", 40, 5, Rate(20, 40, 0.5), Rate(40, 70, 0.571), Rate(10, 20, 0.5), Rate(10, 20, 0.5), "ok"), Numbers(data.Rows[0]));
        AssertMirrors(body, answer.Data!);
    }

    [Fact]
    public async Task The_matchups_of_the_pool_read_into_the_hand_calculation_of_AC13_by_archetype_and_by_class()
    {
        var answers = Golden(OwnConstructedMeta.MatchupsView);
        Assert.Equal(["archetype", "class"], answers.Select(a => a.Query["by"]));
        foreach (var (query, body) in answers)
        {
            var pool = new FakePool(body);
            var by = query["by"] == "class" ? OwnMatchupGrouping.Class : OwnMatchupGrouping.Archetype;

            var answer = await OwnConstructedMeta.LoadMatchupsAsync(Client(pool), AllRanks, by);

            Assert.Equal((OwnStatsState.Ok, "cons-matchup-1"), (answer.State, answer.RulesVersion));
            Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-matchups?by=" + query["by"] + "&fmt=standard&rank=all"], pool.Requests);
            AssertMirrors(body, answer.Data!);
        }

        // By archetype: Spell Mage against Control Warrior is hidden by the pool (suppressed); by class, ROGUE against
        // PALADIN (ROGUE minus it is 5 games) and the two ROGUE pairs of fewer than five installations. MAGE against
        // PALADIN: 10 of 30. PRIEST's cells and Control Priest's, the same records, are hidden too: PRIEST's decided
        // games minus those against PALADIN are the 5 against WARRIOR, and that cell has no tie, so its games are its
        // decided games.
        var (archetypes, classes) = (await Load(answers[0].Body, OwnMatchupGrouping.Archetype), await Load(answers[1].Body, OwnMatchupGrouping.Class));
        Assert.Equal((3, 1), (archetypes.Suppressed, archetypes.Rows.Count));
        Assert.Equal(new OwnMatchupRow("Spell Mage", "Aggro Paladin", 10, 5, Rate(5, 10, 0.5), "ok"), Numbers(archetypes.Rows[0]));
        Assert.Equal((5, 2), (classes.Suppressed, classes.Rows.Count));
        Assert.Equal(new OwnMatchupRow("MAGE", "PALADIN", 30, 5, Rate(10, 30, 0.333), "ok"), Numbers(classes.Rows[0]));
        Assert.Equal(new OwnMatchupRow("MAGE", "WARRIOR", 10, 5, Rate(10, 10, 1), "ok"), Numbers(classes.Rows[1]));
    }

    [Fact]
    public async Task A_slice_window_and_patch_go_to_the_pool_in_name_order_and_only_when_chosen()
    {
        var (_, body) = Golden(OwnConstructedMeta.MatchupsView)[1];
        var pool = new FakePool(body);
        var client = Client(pool);

        await OwnConstructedMeta.LoadMatchupsAsync(client, new("wild", "d4-legend", "7d", "34.2.0"), OwnMatchupGrouping.Class);
        await OwnConstructedMeta.LoadClassesAsync(client, new("standard", "d4-1", Patch: "unknown"));

        Assert.Equal([
            "GET " + Pool + "/v2/analytics/records/constructed-matchups?by=class&fmt=wild&patch=34.2.0&rank=d4-legend&window=7d",
            "GET " + Pool + "/v2/analytics/records/constructed-classes?fmt=standard&patch=unknown&rank=d4-1",
        ], pool.Requests);
    }

    [Fact]
    public async Task Numbers_of_other_rules_are_not_shown_they_may_mean_something_else()
    {
        var (_, body) = Assert.Single(Golden(OwnConstructedMeta.ClassesView));

        var answer = await OwnConstructedMeta.LoadClassesAsync(Client(new FakePool(body.Replace("\"cons-class-1\"", "\"cons-class-2\"", StringComparison.Ordinal))), AllRanks);

        Assert.Equal(OwnStatsState.Unsupported, answer.State);
        Assert.Equal("cons-class-2", answer.RulesVersion);
        Assert.Null(answer.Data);
        Assert.Null(answer.Period);
    }

    [Fact]
    public async Task Numbers_that_name_no_rules_are_not_shown_either()
    {
        var (_, body) = Assert.Single(Golden(OwnConstructedMeta.ClassesView));
        var envelope = JsonNode.Parse(body)!.AsObject();
        Assert.True(envelope.Remove("rulesVersion"));

        var answer = await OwnConstructedMeta.LoadClassesAsync(Client(new FakePool(envelope.ToJsonString())), AllRanks);

        Assert.Equal(OwnStatsState.Unsupported, answer.State);
        Assert.Null(answer.RulesVersion);
        Assert.Null(answer.Data);
        Assert.Null(answer.Period);
    }

    [Fact]
    public async Task A_slice_of_fewer_than_five_installations_is_published_with_no_totals_and_no_rows()
    {
        var hidden = """{"games":null,"installs":null,"quality":"small_sample","suppressed":null,"rows":[]}""";
        var (_, body) = Assert.Single(Golden(OwnConstructedMeta.ArchetypesView));

        var answer = await OwnConstructedMeta.LoadArchetypesAsync(Client(new FakePool(WithData(body, hidden))), AllRanks);

        Assert.Equal(OwnStatsState.Ok, answer.State);
        Assert.Equal((null, null, "small_sample", null, 0), (answer.Data!.Games, answer.Data.Installs, answer.Data.Quality, answer.Data.Suppressed, answer.Data.Rows.Count));
    }

    [Theory]
    [InlineData("""{"suppressed":0}""")]
    [InlineData("""{"suppressed":0,"rows":{}}""")]
    [InlineData("""{"suppressed":0,"rows":[{"a":"MAGE","games":10,"installs":5,"winrate":null,"quality":"ok"}]}""")]
    [InlineData("""{"suppressed":0,"rows":[{"a":"MAGE","b":"PALADIN","games":-1,"installs":5,"winrate":null,"quality":"ok"}]}""")]
    [InlineData("""{"suppressed":0,"rows":[{"a":"MAGE","b":"PALADIN","games":10.5,"installs":5,"winrate":null,"quality":"ok"}]}""")]
    [InlineData("""{"suppressed":0,"rows":[{"a":"MAGE","b":"PALADIN","games":10,"installs":5,"quality":"ok"}]}""")]
    [InlineData("""{"suppressed":0,"rows":[{"a":"MAGE","b":"PALADIN","games":10,"installs":5,"winrate":null,"quality":null}]}""")]
    [InlineData("""{"suppressed":"2","rows":[]}""")]
    [InlineData("""{"suppressed":0,"rows":[7]}""")]
    public async Task Data_of_a_shape_the_app_does_not_know_makes_the_answer_offline(string data)
    {
        var (_, body) = Golden(OwnConstructedMeta.MatchupsView)[0];

        var answer = await OwnConstructedMeta.LoadMatchupsAsync(Client(new FakePool(WithData(body, data))), AllRanks, OwnMatchupGrouping.Archetype);

        Assert.Equal(OwnStatsState.Offline, answer.State);
        Assert.Null(answer.Data);
    }

    [Fact]
    public async Task A_number_that_cannot_be_true_is_hidden_and_the_rest_of_the_row_stays()
    {
        const string data = """{"suppressed":0,"rows":[{"a":"MAGE","b":"PALADIN","games":10,"installs":5,"winrate":{"num":11,"den":10,"value":1.1,"low":0.9,"high":1,"rankable":false},"quality":"ok"}]}""";
        var (_, body) = Golden(OwnConstructedMeta.MatchupsView)[1];

        var answer = await OwnConstructedMeta.LoadMatchupsAsync(Client(new FakePool(WithData(body, data))), AllRanks, OwnMatchupGrouping.Class);

        Assert.Equal(new OwnMatchupRow("MAGE", "PALADIN", 10, 5, null, "ok"), Assert.Single(answer.Data!.Rows));
    }

    /// <summary>The answers of a view's golden file: the query of each and its body as the pool serves it.</summary>
    private static List<(Dictionary<string, string> Query, string Body)> Golden(string view)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", view + ".json")));
        Assert.Equal(view, doc.RootElement.GetProperty("view").GetString());
        return doc.RootElement.GetProperty("answers").EnumerateArray()
            .Select(a => (a.GetProperty("query").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal),
                a.GetProperty("answer").GetRawText()))
            .ToList();
    }

    private async Task<OwnMatchupSlice> Load(string body, OwnMatchupGrouping by) =>
        (await OwnConstructedMeta.LoadMatchupsAsync(Client(new FakePool(body)), AllRanks, by)).Data!;

    private OwnStatsClient Client(FakePool pool) => new(new HttpClient(pool), () => Pool, _cache, _time);

    /// <summary>A golden answer with other data, the rest of the envelope as it is.</summary>
    private static string WithData(string body, string data)
    {
        var at = body.IndexOf("\"data\":", StringComparison.Ordinal);
        Assert.True(at > 0 && body.EndsWith('}'));
        return body[..at] + "\"data\":" + data + "}";
    }

    /// <summary>A rate whose interval the comparison ignores: the hand calculation names the counts and the value.</summary>
    private static OwnRate Rate(int num, int den, double value) => new(num, den, value, null, null, false);

    private static OwnArchetypeRow Numbers(OwnArchetypeRow row) => row with
    {
        Winrate = Bare(row.Winrate), ShareClass = Bare(row.ShareClass), ShareAll = Bare(row.ShareAll), First = Bare(row.First), Coin = Bare(row.Coin),
    };

    private static OwnClassRow Numbers(OwnClassRow row) => row with
    {
        Winrate = Bare(row.Winrate), Share = Bare(row.Share), First = Bare(row.First), Coin = Bare(row.Coin),
    };

    private static OwnMatchupRow Numbers(OwnMatchupRow row) => row with { Winrate = Bare(row.Winrate) };

    private static OwnRate? Bare(OwnRate? rate) => rate is null ? null : rate with { Low = null, High = null, Rankable = false };

    /// <summary>
    /// Every field of the golden data is in the record the app reads, value for value: the mapping of contract K6 (names in
    /// PascalCase, <c>RATE</c> to <see cref="OwnRate"/>), whatever the hand calculation above does not name.
    /// </summary>
    private static void AssertMirrors(string body, object data)
    {
        using var doc = JsonDocument.Parse(body);
        var json = doc.RootElement.GetProperty("data");
        var fields = json.EnumerateObject().Where(p => p.Name != "rows").Select(p => p.Name).ToList();
        Assert.All(fields, name => Assert.Equal(Value(json.GetProperty(name)), Property(data, name)));
        var rows = (System.Collections.IList)Property(data, "rows")!;
        Assert.Equal(json.GetProperty("rows").GetArrayLength(), rows.Count);
        var i = 0;
        foreach (var row in json.GetProperty("rows").EnumerateArray())
        {
            var read = rows[i++]!;
            foreach (var field in row.EnumerateObject())
                Assert.Equal(Value(field.Value), Property(read, field.Name));
        }
    }

    private static object? Property(object target, string name) =>
        target.GetType().GetProperty(char.ToUpperInvariant(name[0]) + name[1..])!.GetValue(target);

    /// <summary>A JSON value as the record holds it: a count as int, a text as string, a RATE as <see cref="OwnRate"/>.</summary>
    private static object? Value(JsonElement x) => x.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.Number => x.GetInt32(),
        JsonValueKind.String => x.GetString(),
        JsonValueKind.Object => new OwnRate(x.GetProperty("num").GetInt32(), x.GetProperty("den").GetInt32(), Double(x, "value"), Double(x, "low"), Double(x, "high"),
            x.GetProperty("rankable").GetBoolean()),
        _ => throw new InvalidOperationException(x.ValueKind.ToString()),
    };

    private static double? Double(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : x.GetProperty(name).GetDouble();

    /// <summary>Answers every request with one body and records the address of each.</summary>
    private sealed class FakePool(string body) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add($"{request.Method} {request.RequestUri!.AbsoluteUri}");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) });
        }
    }
}

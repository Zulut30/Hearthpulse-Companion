using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Pool.Own;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// AC16 of TASK-2026-11-26-pro-collection (D1): the app reads the pool's Battlegrounds views (<c>bg-heroes</c>,
/// <c>bg-trinkets</c>, <c>bg-comps</c>, <c>bg-tierups</c>) as the pool writes them. Each view's golden file
/// (<c>server/pool/test/golden/&lt;view&gt;.json</c>, the answers <c>view-&lt;view&gt;.test.mjs</c> checks against its
/// hand calculation) is served by a fake pool and read field by field; the hand-calculated numbers of AC16 are checked
/// again on the app's side. Also: the request, an answer under rules this version does not read, values that cannot be
/// true for the mode, and a shape the view does not know.
/// </summary>
public sealed class OwnBattlegroundsTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";

    private readonly string _cache = TestDataFolder.Scratch("ownbg");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task Every_golden_hero_answer_reads_field_by_field()
    {
        using var golden = Golden("bg-heroes");
        foreach (var (query, text, data) in Answers(golden))
        {
            var slice = Ok(await OwnBattlegrounds.LoadHeroesAsync(Client(text), query));
            SameTotals(data, slice.Games, slice.Installs, slice.Quality, slice.Suppressed);
            SameRows(data, slice.Rows, (json, row) =>
            {
                Assert.Equal((Text(json, "hero"), NullableInt(json, "offered"), Int(json, "installs"), Text(json, "quality")), (row.Hero, row.Offered, row.Installs, row.Quality));
                SameRate(json.GetProperty("pick"), row.Pick);
                SamePlacement(json.GetProperty("placement"), row.Placement);
                SameRate(json.GetProperty("top"), row.Top);
                SameRate(json.GetProperty("first"), row.First);
            });
        }
    }

    [Fact]
    public async Task Every_golden_trinket_answer_reads_field_by_field()
    {
        using var golden = Golden("bg-trinkets");
        foreach (var (query, text, data) in Answers(golden))
        {
            var slice = Ok(await OwnBattlegrounds.LoadTrinketsAsync(Client(text), query));
            SameTotals(data, slice.Games, slice.Installs, slice.Quality, slice.Suppressed);
            SameRows(data, slice.Rows, (json, row) =>
            {
                Assert.Equal((Text(json, "trinket"), Int(json, "offered"), Text(json, "quality")), (row.Trinket, row.Offered, row.Quality));
                SameRate(json.GetProperty("pick"), row.Pick);
                SamePlacement(json.GetProperty("placement"), row.Placement);
                SameRate(json.GetProperty("top"), row.Top);
            });
        }
    }

    [Fact]
    public async Task Every_golden_comp_answer_reads_field_by_field()
    {
        using var golden = Golden("bg-comps");
        foreach (var (query, text, data) in Answers(golden))
        {
            var slice = Ok(await OwnBattlegrounds.LoadCompsAsync(Client(text), query));
            SameTotals(data, slice.Games, slice.Installs, slice.Quality, slice.Suppressed);
            SameRows(data, slice.Rows, (json, row) =>
            {
                Assert.Equal((Text(json, "comp"), Int(json, "games"), Int(json, "installs"), Text(json, "quality")), (row.Comp, row.Games, row.Installs, row.Quality));
                SameRate(json.GetProperty("share"), row.Share);
                SamePlacement(json.GetProperty("placement"), row.Placement);
                SameRate(json.GetProperty("top"), row.Top);
                SameRate(json.GetProperty("first"), row.First);
            });
        }
    }

    [Fact]
    public async Task Every_golden_tier_up_answer_reads_field_by_field()
    {
        using var golden = Golden("bg-tierups");
        foreach (var (query, text, data) in Answers(golden))
        {
            var slice = Ok(await OwnBattlegrounds.LoadTierUpsAsync(Client(text), query));
            Assert.False(data.TryGetProperty("suppressed", out _), "bg-tierups has no count of hidden rows (K5)");
            SameTotals(data, slice.Games, slice.Installs, slice.Quality, null);
            SameRows(data, slice.Rows, (json, row) =>
            {
                Assert.Equal((Int(json, "tier"), Int(json, "games"), Int(json, "installs"), Text(json, "quality")), (row.Tier, row.Games, row.Installs, row.Quality));
                SameMean(json.GetProperty("turn"), row.Turn);
                SameMean(json.GetProperty("placement"), row.Placement);
            });
        }
    }

    // The worked examples of view-bg-*.test.mjs, by hand (the comments there count every game).
    [Fact]
    public async Task The_hero_numbers_are_the_hand_calculation_of_AC16()
    {
        using var golden = Golden("bg-heroes");
        var solo = Ok(await OwnBattlegrounds.LoadHeroesAsync(Client(AnswerOf(golden, "solo", "all")), new OwnBgQuery("solo")));
        Assert.Equal((40, 10, "ok", 1), (solo.Games!.Value, solo.Installs!.Value, solo.Quality, solo.Suppressed!.Value));
        Assert.Equal(["TB_BaconShop_HERO_03", "TB_BaconShop_HERO_01", "TB_BaconShop_HERO_02", "TB_BaconShop_HERO_04", "TB_BaconShop_HERO_05",
            "TB_BaconShop_HERO_06", "TB_BaconShop_HERO_07"], solo.Rows.Select(r => r.Hero));

        // H1: picked in 10 of the 20 games that offered it; its places, those of every game that picked it (one without an offer).
        var h1 = solo.Rows[1];
        Assert.Equal((20, 10, new OwnRate(10, 20, 0.5, 0.299, 0.701, false)), (h1.Offered, h1.Installs, h1.Pick));
        Assert.Equal((20, 3.25, 2.447, 4.053, false), (h1.Placement!.N, h1.Placement.Mean, h1.Placement.Low, h1.Placement.High, h1.Placement.Rankable));
        Assert.Equal([5, 5, 0, 0, 10, 0, 0, 0], h1.Placement.Distribution!);
        Assert.Equal(new OwnRate(10, 20, 0.5, 0.299, 0.701, false), h1.Top);
        Assert.Equal(new OwnRate(5, 20, 0.25, 0.112, 0.469, false), h1.First);
        Assert.Equal("ok", h1.Quality);

        // H3: always 4th, rankable, so first in the order. H7: five offers, its share keeps the counts and has no value.
        Assert.True(solo.Rows[0].Placement!.Rankable);
        Assert.Equal((4.0, 4.0, 4.0), (solo.Rows[0].Placement!.Mean!.Value, solo.Rows[0].Placement!.Low!.Value, solo.Rows[0].Placement!.High!.Value));
        var h7 = solo.Rows[^1];
        Assert.Equal((5, new OwnRate(0, 5, null, null, null, false), (OwnPlacement?)null, "small_sample"), (h7.Offered, h7.Pick, h7.Placement, h7.Quality));

        // Duos: the record placed 6 counts nowhere; places 1-4, top 2.
        var duos = Ok(await OwnBattlegrounds.LoadHeroesAsync(Client(AnswerOf(golden, "duos", "all")), new OwnBgQuery("duos")));
        Assert.Equal((10, 5), (duos.Games!.Value, duos.Installs!.Value));
        var d1 = duos.Rows[0];
        Assert.Equal((2.3, 1.581, 3.019), (d1.Placement!.Mean!.Value, d1.Placement.Low!.Value, d1.Placement.High!.Value));
        Assert.Equal([3, 3, 2, 2], d1.Placement.Distribution!);
        Assert.Equal(new OwnRate(6, 10, 0.6, 0.313, 0.832, false), d1.Top);
        Assert.Equal(new OwnRate(3, 10, 0.3, 0.108, 0.603, false), d1.First);
    }

    [Fact]
    public async Task The_trinket_comp_and_tier_up_numbers_are_the_hand_calculation_of_AC16()
    {
        // Every view's slice is every game of the mode and MMR range (review M1): the trinkets' and the tier-ups' 40, the
        // comps' 45; the games without trinkets, a comp or a whole list of tier-ups count in the totals only.
        using var trinkets = Golden("bg-trinkets");
        var t = Ok(await OwnBattlegrounds.LoadTrinketsAsync(Client(AnswerOf(trinkets, "solo", "all")), new OwnBgQuery("solo")));
        Assert.Equal((40, 10, 1), (t.Games!.Value, t.Installs!.Value, t.Suppressed!.Value));
        // T2: the five games whose list lost it still offered it: 10 of 20, not 10 of 15.
        var t2 = Assert.Single(t.Rows, r => r.Trinket == "BG30_MagicItem_402");
        Assert.Equal((20, new OwnRate(10, 20, 0.5, 0.299, 0.701, false), 7.0), (t2.Offered, t2.Pick, t2.Placement!.Mean!.Value));
        Assert.Equal(4.5, Assert.Single(t.Rows, r => r.Trinket == "BG30_MagicItem_405").Placement!.Mean);

        using var comps = Golden("bg-comps");
        var c = Ok(await OwnBattlegrounds.LoadCompsAsync(Client(AnswerOf(comps, "solo", "all")), new OwnBgQuery("solo")));
        Assert.Equal((45, 10), (c.Games!.Value, c.Installs!.Value));
        Assert.Equal(["MECH", "MURLOC", "MIXED"], c.Rows.Select(r => r.Comp));
        var murloc = c.Rows[1];
        Assert.Equal((15, 5, new OwnRate(15, 35, 0.429, 0.28, 0.591, false)), (murloc.Games, murloc.Installs, murloc.Share));
        Assert.Equal((2.667, 1.776, 3.557), (murloc.Placement!.Mean!.Value, murloc.Placement.Low!.Value, murloc.Placement.High!.Value));
        Assert.Equal([5, 5, 0, 0, 5, 0, 0, 0], murloc.Placement.Distribution!);
        Assert.Equal((new OwnRate(10, 15, 0.667, 0.417, 0.848, false), new OwnRate(5, 15, 0.333, 0.152, 0.583, false)), (murloc.Top, murloc.First));

        using var tiers = Golden("bg-tierups");
        var u = Ok(await OwnBattlegrounds.LoadTierUpsAsync(Client(AnswerOf(tiers, "solo", "all")), new OwnBgQuery("solo")));
        Assert.Equal((40, 10), (u.Games!.Value, u.Installs!.Value));
        Assert.Equal([2, 3, 4, 5, 6], u.Rows.Select(r => r.Tier));
        Assert.Equal(new OwnMean(20, 2.5, 2.275, 2.725, false), u.Rows[0].Turn);
        Assert.Equal(new OwnMean(20, 3.5, 2.332, 4.668, false), u.Rows[0].Placement);
        Assert.Equal((new OwnMean(10, 8, 8, 8, false), new OwnMean(10, 1, 1, 1, true)), (u.Rows[3].Turn, u.Rows[3].Placement));
    }

    [Fact]
    public async Task A_slice_of_fewer_than_five_installations_reads_as_null_totals_without_rows()
    {
        using var golden = Golden("bg-heroes");
        var hidden = Ok(await OwnBattlegrounds.LoadHeroesAsync(Client(AnswerOf(golden, "solo", "8000+")), new OwnBgQuery("solo", "8000+")));
        Assert.Equal(((int?)null, (int?)null, "small_sample", (int?)null), (hidden.Games, hidden.Installs, hidden.Quality, hidden.Suppressed));
        Assert.Empty(hidden.Rows);
    }

    [Fact]
    public async Task The_request_names_the_view_mode_range_window_and_patch_and_nothing_else()
    {
        using var golden = Golden("bg-heroes");
        var pool = new FakePool(AnswerOf(golden, "solo", "all"));
        await OwnBattlegrounds.LoadHeroesAsync(Client(pool), new OwnBgQuery("solo"));
        await OwnBattlegrounds.LoadTrinketsAsync(Client(pool), new OwnBgQuery("duos", "8000+", "7d", "p1"));
        await OwnBattlegrounds.LoadCompsAsync(Client(pool), new OwnBgQuery("solo", "0-3999", "30d"));
        await OwnBattlegrounds.LoadTierUpsAsync(Client(pool), new OwnBgQuery("duos", Patch: "unknown"));
        Assert.Equal([
            Pool + "/v2/analytics/records/bg-heroes?mmr=all&mode=solo",
            Pool + "/v2/analytics/records/bg-trinkets?mmr=8000%2B&mode=duos&patch=p1&window=7d",
            Pool + "/v2/analytics/records/bg-comps?mmr=0-3999&mode=solo&window=30d",
            Pool + "/v2/analytics/records/bg-tierups?mmr=all&mode=duos&patch=unknown",
        ], pool.Requests);
    }

    [Theory]
    [InlineData("solos", "all", null)]
    [InlineData("Duos", "all", null)]
    [InlineData("solo", "9000+", null)]
    [InlineData("solo", "all", "1y")]
    public async Task A_mode_range_or_window_the_views_do_not_take_is_the_callers_mistake_and_nothing_is_asked(string mode, string mmr, string? window)
    {
        var pool = new FakePool("{}");
        await Assert.ThrowsAsync<ArgumentException>(() => OwnBattlegrounds.LoadHeroesAsync(Client(pool), new OwnBgQuery(mode, mmr, window)));
        Assert.Empty(pool.Requests);
    }

    [Fact]
    public async Task Numbers_counted_by_rules_this_version_does_not_read_are_not_shown()
    {
        using var golden = Golden("bg-comps");
        var text = AnswerOf(golden, "solo", "all").Replace("\"rulesVersion\":\"bg-rec-comp-1\"", "\"rulesVersion\":\"bg-rec-comp-2\"", StringComparison.Ordinal);
        var answer = await OwnBattlegrounds.LoadCompsAsync(Client(text), new OwnBgQuery("solo"));
        Assert.Equal((OwnStatsState.Unsupported, "bg-rec-comp-2"), (answer.State, answer.RulesVersion));
        Assert.Null(answer.Data);
        Assert.Null(answer.Period);
    }

    [Fact]
    public async Task A_place_or_a_turn_that_cannot_be_true_for_the_mode_is_hidden()
    {
        using var heroes = Golden("bg-heroes");
        // A Duos placement over eight places, or with a mean past 4th: hidden, the rest of the row stays.
        var eight = """{"n":10,"mean":2.3,"low":1.581,"high":3.019,"dist":[3,3,2,2,0,0,0,0],"rankable":false}""";
        var past = """{"n":10,"mean":4.5,"low":4,"high":5,"dist":[0,0,5,5],"rankable":false}""";
        foreach (var placement in new[] { eight, past })
        {
            var text = AnswerOf(heroes, "duos", "all").Replace(
                """{"n":10,"mean":2.3,"low":1.581,"high":3.019,"dist":[3,3,2,2],"rankable":false}""", placement, StringComparison.Ordinal);
            var row = Ok(await OwnBattlegrounds.LoadHeroesAsync(Client(text), new OwnBgQuery("duos"))).Rows[0];
            Assert.Null(row.Placement);
            Assert.Equal(new OwnRate(6, 10, 0.6, 0.313, 0.832, false), row.Top);
        }

        // A turn before the first, or a mean place under 1st: hidden.
        using var tiers = Golden("bg-tierups");
        var turn = AnswerOf(tiers, "solo", "all").Replace("""{"n":20,"mean":2.5,"low":2.275,"high":2.725,"rankable":false}""",
            """{"n":20,"mean":-1,"low":-2,"high":0,"rankable":false}""", StringComparison.Ordinal);
        var first = Ok(await OwnBattlegrounds.LoadTierUpsAsync(Client(turn), new OwnBgQuery("solo"))).Rows[0];
        Assert.Null(first.Turn);
        Assert.NotNull(first.Placement);
        var place = AnswerOf(tiers, "solo", "all").Replace("""{"n":20,"mean":3.5,"low":2.332,"high":4.668,"rankable":false}""",
            """{"n":20,"mean":0.5,"low":0,"high":1,"rankable":false}""", StringComparison.Ordinal);
        Assert.Null(Ok(await OwnBattlegrounds.LoadTierUpsAsync(Client(place), new OwnBgQuery("solo"))).Rows[0].Placement);

        // QA Q3: a Duos mean place past 4th is hidden as well; 4th itself is a place of the mode and stays.
        var duos = """{"n":10,"mean":2.5,"low":1.52,"high":3.48,"rankable":false}""";
        foreach (var (mean, shown) in new[] { ("4.5", false), ("4", true) })
        {
            var text = ReplaceFirst(AnswerOf(tiers, "duos", "all"), duos, $$"""{"n":10,"mean":{{mean}},"low":4,"high":5,"rankable":false}""");
            var rows = Ok(await OwnBattlegrounds.LoadTierUpsAsync(Client(text), new OwnBgQuery("duos"))).Rows;
            Assert.Equal(shown, rows[0].Placement is not null);
            Assert.Equal((new OwnMean(10, 2.5, 1.52, 3.48, false), new OwnMean(10, 2, 2, 2, false)), (rows[1].Placement, rows[0].Turn));
        }
    }

    [Fact]
    public async Task An_offered_count_the_pool_hid_with_its_share_reads_as_null_and_the_row_stays()
    {
        // Review m1: under five installations among the games that offered the hero, or hidden by the pool's nesting check,
        // offered is null like the share it is the denominator of.
        using var golden = Golden("bg-heroes");
        var text = ReplaceFirst(AnswerOf(golden, "solo", "all"), "\"offered\":20,", "\"offered\":null,");
        var rows = Ok(await OwnBattlegrounds.LoadHeroesAsync(Client(text), new OwnBgQuery("solo"))).Rows;
        Assert.Equal(("TB_BaconShop_HERO_03", (int?)null, 10), (rows[0].Hero, rows[0].Offered, rows[0].Installs));
        Assert.Equal((int?)20, rows[1].Offered);
    }

    public static TheoryData<string, string, string> NotTheViewsShape => new()
    {
        { "bg-heroes", "\"offered\":20,", string.Empty },
        { "bg-heroes", "\"offered\":20,", "\"offered\":-1," },
        { "bg-heroes", "\"offered\":20,", "\"offered\":\"20\"," },
        { "bg-heroes", "\"hero\":\"TB_BaconShop_HERO_03\"", "\"hero\":null" },
        { "bg-heroes", "\"suppressed\":1,", "\"suppressed\":1.5," },
        { "bg-trinkets", "\"rows\":[", "\"rows\":{\"x\":0},\"list\":[" },
        { "bg-comps", "\"quality\":\"ok\",\"suppressed\"", "\"suppressed\"" },
        { "bg-tierups", "\"tier\":2,", "\"tier\":8," },
        { "bg-tierups", "\"tier\":2,", "\"tier\":1," },
    };

    [Theory]
    [MemberData(nameof(NotTheViewsShape))]
    public async Task A_shape_the_view_does_not_know_is_offline(string view, string from, string to)
    {
        using var golden = Golden(view);
        var original = AnswerOf(golden, "solo", "all");
        var text = ReplaceFirst(original, from, to);
        Assert.NotEqual(original, text);
        var query = new OwnBgQuery("solo");
        var client = Client(text);
        var state = view switch
        {
            "bg-heroes" => (await OwnBattlegrounds.LoadHeroesAsync(client, query)).State,
            "bg-trinkets" => (await OwnBattlegrounds.LoadTrinketsAsync(client, query)).State,
            "bg-comps" => (await OwnBattlegrounds.LoadCompsAsync(client, query)).State,
            _ => (await OwnBattlegrounds.LoadTierUpsAsync(client, query)).State,
        };
        Assert.Equal(OwnStatsState.Offline, state);
    }

    private static T Ok<T>(OwnStatsAnswer<T> answer) where T : class
    {
        Assert.Equal(OwnStatsState.Ok, answer.State);
        return answer.Data!;
    }

    private static JsonDocument Golden(string view) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", view + ".json")));

    /// <summary>
    /// The golden answers of a view: the query each was asked with, the envelope as the pool sends it (one line, as the
    /// route writes it) and its data.
    /// </summary>
    private static IEnumerable<(OwnBgQuery Query, string Text, JsonElement Data)> Answers(JsonDocument golden)
    {
        var answers = golden.RootElement.GetProperty("answers").EnumerateArray().ToList();
        Assert.NotEmpty(answers);
        foreach (var entry in answers)
        {
            var query = entry.GetProperty("query");
            var mode = query.GetProperty("mode").GetString()!;
            var mmr = query.TryGetProperty("mmr", out var range) ? range.GetString()! : "all";
            var answer = entry.GetProperty("answer");
            yield return (new OwnBgQuery(mode, mmr), JsonSerializer.Serialize(answer), answer.GetProperty("data"));
        }
    }

    private static string AnswerOf(JsonDocument golden, string mode, string mmr) =>
        Answers(golden).Single(a => a.Query.Mode == mode && a.Query.Mmr == mmr).Text;

    private static string ReplaceFirst(string text, string from, string to)
    {
        var at = text.IndexOf(from, StringComparison.Ordinal);
        return at < 0 ? text : string.Concat(text.AsSpan(0, at), to, text.AsSpan(at + from.Length));
    }

    private static void SameTotals(JsonElement data, int? games, int? installs, string quality, int? suppressed)
    {
        Assert.Equal((NullableInt(data, "games"), NullableInt(data, "installs"), Text(data, "quality")), (games, installs, quality));
        if (data.TryGetProperty("suppressed", out _))
        {
            Assert.Equal(NullableInt(data, "suppressed"), suppressed);
        }
    }

    private static void SameRows<T>(JsonElement data, IReadOnlyList<T> rows, Action<JsonElement, T> same)
    {
        var json = data.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(json.Count, rows.Count);
        for (var i = 0; i < json.Count; i++)
        {
            same(json[i], rows[i]);
        }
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

    private static void SameMean(JsonElement json, OwnMean? mean)
    {
        if (json.ValueKind == JsonValueKind.Null)
        {
            Assert.Null(mean);
            return;
        }

        Assert.Equal(new OwnMean(Int(json, "n"), Number(json, "mean"), Number(json, "low"), Number(json, "high"), json.GetProperty("rankable").GetBoolean()), mean);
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
        if (dist.ValueKind == JsonValueKind.Null)
        {
            Assert.Null(placement.Distribution);
        }
        else
        {
            Assert.Equal(dist.EnumerateArray().Select(e => e.GetInt32()), placement.Distribution!);
        }
    }

    private static string Text(JsonElement x, string name) => x.GetProperty(name).GetString()!;

    private static int Int(JsonElement x, string name) => x.GetProperty(name).GetInt32();

    private static int? NullableInt(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : x.GetProperty(name).GetInt32();

    private static double? Number(JsonElement x, string name) => x.GetProperty(name).ValueKind == JsonValueKind.Null ? null : x.GetProperty(name).GetDouble();

    private OwnStatsClient Client(string body) => Client(new FakePool(body));

    /// <summary>A reader with copies of its own: a second answer to the same request is read, not the first one's copy.</summary>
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

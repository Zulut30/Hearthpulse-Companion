using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Pool.Own;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// <see cref="OwnDecks"/>, the reader of view <c>constructed-decks</c> (task pro-collection, package C3, AC14). The pool's
/// answer is the golden file <c>server/pool/test/golden/constructed-decks.json</c>, which
/// <c>view-constructed-decks.test.mjs</c> checks is the route's answer for the AC14 scene; the numbers below are the hand
/// calculation of that test. The codes are read by the app's own <see cref="DeckString"/>.
/// </summary>
public sealed class OwnDecksTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";

    private static readonly string Golden = File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "constructed-decks.json"));

    private static readonly JsonElement Codes = JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "fixtures", "deckcodes.json")));

    private readonly string _cache = TestDataFolder.Scratch("owndecks");

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task The_golden_answer_reads_into_the_numbers_worked_out_by_hand()
    {
        var pool = new FakePool(Golden);

        var answer = await OwnDecks.LoadAsync(Client(pool), new OwnDecksQuery("wild", "gold"));

        Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-decks?fmt=wild&rank=gold"], pool.Requests);
        Assert.Equal(OwnStatsState.Ok, answer.State);
        Assert.Equal((OwnDecks.Metric, OwnDecks.Rules), (answer.Metric!, answer.RulesVersion!));
        Assert.Equal(new OwnPeriod("constructed", "b255790", 255790, 255790, "patch", 20773, 20783), answer.Period);
        var slice = answer.Data!;
        Assert.Equal((50, 2), (slice.MinGames, slice.Suppressed));
        Assert.Equal(["WARRIOR", "DEMONHUNTER"], slice.Rows.Select(r => r.Class));

        var dh = slice.Rows[1];
        Assert.Equal((Key("dh-standard"), "Test Demon Hunter", 50, 5, "ok"), (dh.Key, dh.Archetype, dh.Games, dh.Installs, dh.Quality));
        Assert.Equal(new OwnRate(29, 49, 0.592, 0.452, 0.718, false), dh.WinRate);
        Assert.Equal(new OwnMean(50, 435, 410.873, 459.127, false), dh.Secs);
        Assert.Equal(new OwnMean(50, 8, 7.604, 8.396, false), dh.Turns);
        Assert.Equal(11, dh.VsClass.Count);
        Assert.Equal(new OwnRate(10, 20, 0.5, 0.299, 0.701, false), dh.VsClass["PRIEST"]);
        Assert.Equal(new OwnRate(3, 5, null, null, null, false), dh.VsClass["ROGUE"]);
        Assert.All(dh.VsClass.Where(c => c.Key is not ("PRIEST" or "ROGUE")), c => Assert.Null(c.Value));

        var warrior = slice.Rows[0];
        Assert.Equal((58, 7, (string?)null), (warrior.Games, warrior.Installs, warrior.Archetype));
        Assert.Equal(new OwnRate(32, 58, 0.552, 0.425, 0.673, false), warrior.WinRate);
        Assert.Equal(warrior.WinRate, warrior.VsClass["DRUID"]);
    }

    [Fact]
    public void The_app_reads_each_published_code_into_its_list_with_the_class_default_hero_and_the_sideboard_most_installations_played()
    {
        var slice = Parse(Golden);
        var dh = DeckString.TryDecode(slice.Rows[1].Code);
        Assert.NotNull(dh);
        Assert.Equal([HeroDbf("DEMONHUNTER")], dh.HeroDbfIds);
        Assert.Equal("Wild", dh.Format);
        Assert.Equal(Key("dh-standard"), DeckRecords.CardListKey(slice.Rows[1].Code));
        Assert.Empty(dh.Sideboard);

        // Installations 21-26 played the fixture's band and modules, installation 27 another band in more games.
        var warrior = DeckString.TryDecode(slice.Rows[0].Code);
        Assert.NotNull(warrior);
        Assert.Equal([HeroDbf("WARRIOR")], warrior.HeroDbfIds);
        Assert.Equal(Key("warrior-wild-etc-zilliax"), DeckRecords.CardListKey(slice.Rows[0].Code));
        Assert.False(warrior.SideboardUnread);
        Assert.Equal(Case("warrior-wild-etc-zilliax").GetProperty("sideboard").GetString(),
            string.Join(',', warrior.Sideboard.OrderBy(c => c.Key).Select(c => $"{c.Key}x{c.Value}")));
    }

    [Fact]
    public async Task An_answer_of_other_rules_is_unsupported_and_carries_no_numbers()
    {
        var answer = await OwnDecks.LoadAsync(Client(new FakePool(Golden.Replace("\"cons-deck-1\"", "\"cons-deck-2\"", StringComparison.Ordinal))),
            new OwnDecksQuery("wild", "gold"));

        Assert.Equal(OwnStatsState.Unsupported, answer.State);
        Assert.Equal("cons-deck-2", answer.RulesVersion);
        Assert.Null(answer.Data);
        Assert.Null(answer.Period);
    }

    [Fact]
    public async Task A_row_whose_code_is_not_its_list_makes_the_answer_offline()
    {
        var slice = Parse(Golden);
        var other = Golden.Replace(slice.Rows[1].Code, Case("dh-one-card-swapped").GetProperty("code").GetString()!, StringComparison.Ordinal);

        var answer = await OwnDecks.LoadAsync(Client(new FakePool(other)), new OwnDecksQuery("wild", "gold"));

        Assert.Equal(OwnStatsState.Offline, answer.State);
    }

    [Fact]
    public void A_slice_that_publishes_nothing_has_no_count_of_hidden_lists_and_no_rows()
    {
        using var doc = JsonDocument.Parse("""{"minGames":50,"suppressed":null,"rows":[]}""");

        var slice = OwnDecks.Parse(doc.RootElement);

        Assert.Equal((50, (int?)null, 0), (slice.MinGames, slice.Suppressed, slice.Rows.Count));
    }

    [Fact]
    public async Task The_query_names_the_class_window_and_patch_only_when_given()
    {
        var pool = new FakePool(Golden);
        var client = Client(pool);

        await OwnDecks.LoadAsync(client, new OwnDecksQuery("standard", "d4-1", "MAGE", "7d", "b255790"));
        await OwnDecks.LoadAsync(client, new OwnDecksQuery("wild"));

        Assert.Equal([
            "GET " + Pool + "/v2/analytics/records/constructed-decks?cls=MAGE&fmt=standard&patch=b255790&rank=d4-1&window=7d",
            "GET " + Pool + "/v2/analytics/records/constructed-decks?fmt=wild&rank=all",
        ], pool.Requests);
    }

    private OwnStatsClient Client(FakePool pool) =>
        new(new HttpClient(pool), () => Pool, _cache, new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero)));

    private static OwnDeckSlice Parse(string envelope)
    {
        using var doc = JsonDocument.Parse(envelope);
        return OwnDecks.Parse(doc.RootElement.GetProperty("data"));
    }

    private static JsonElement Case(string name) =>
        Codes.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);

    private static string Key(string name) => Case(name).GetProperty("key").GetString()!;

    /// <summary>The dbf id of a class's default hero, as the fixture records it from HearthstoneJSON.</summary>
    private static int HeroDbf(string playerClass) => Codes.GetProperty("heroes").GetProperty(playerClass).GetProperty("dbf").GetInt32();

    /// <summary>Answers every request with <paramref name="body"/> and keeps the method and address of each.</summary>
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

using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Pool.Own;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests.OwnStats;

/// <summary>
/// <see cref="OwnCards"/>, the reader of view <c>constructed-cards</c> (task pro-collection, package C3, AC14). The pool's
/// answer is the golden file <c>server/pool/test/golden/constructed-cards.json</c>, which
/// <c>view-constructed-cards.test.mjs</c> checks is the route's answer for its scene; the numbers below are the hand
/// calculation of that test.
/// </summary>
public sealed class OwnCardsTests : IDisposable
{
    private const string Pool = "https://pool.test/stats";

    private static readonly string Golden = File.ReadAllText(Path.Combine(RepoFiles.Root, "server", "pool", "test", "golden", "constructed-cards.json"));

    private readonly string _cache = TestDataFolder.Scratch("owncards");

    public void Dispose() => TestDataFolder.TryDelete(_cache);

    [Fact]
    public async Task The_golden_answer_reads_into_the_numbers_worked_out_by_hand()
    {
        var pool = new FakePool(Golden);

        var answer = await OwnCards.LoadAsync(Client(pool), new OwnCardsQuery("wild", "DEMONHUNTER", "gold"));

        Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-cards?cls=DEMONHUNTER&fmt=wild&rank=gold"], pool.Requests);
        Assert.Equal(OwnStatsState.Ok, answer.State);
        Assert.Equal((OwnCards.Metric, OwnCards.Rules), (answer.Metric!, answer.RulesVersion!));
        var slice = answer.Data!;
        Assert.Equal((50, 11, "ok", 19), (slice.Games, slice.Installs, slice.Quality, slice.Rows.Count));

        // X, in every game: won 23 of the 49 without the tie; a deck copy played in 29 of the 49 games that list their
        // plays, the tie among them, and 17 of the other 28 won.
        var x = slice.Rows.Single(r => r.Dbf == 97377);
        Assert.Equal(("CORE_YOP_001", "ok"), (x.Card, x.Quality));
        Assert.Equal(new OwnRate(50, 50, 1, 0.929, 1, true), x.Decks);
        Assert.Equal(new OwnRate(23, 49, 0.469, 0.337, 0.606, false), x.DeckWinrate);
        Assert.Equal(new OwnRate(29, 49, 0.592, 0.452, 0.718, false), x.Played);
        Assert.Equal(new OwnRate(17, 28, 0.607, 0.424, 0.764, false), x.PlayedWinrate);

        // A, in one list: played in 6 games, all won - too few for a value, the counts stay.
        var a = slice.Rows.Single(r => r.Dbf == 102227);
        Assert.Equal(new OwnRate(30, 50, 0.6, 0.462, 0.724, false), a.Decks);
        Assert.Equal(new OwnRate(6, 29, 0.207, 0.098, 0.384, false), a.Played);
        Assert.Equal(new OwnRate(6, 6, null, null, null, false), a.PlayedWinrate);
        Assert.Equal("small_sample", a.Quality);

        // B, never played: its games played are no 5 installations', so no share played and no win rate when played.
        var b = slice.Rows.Single(r => r.Dbf == 127067);
        Assert.Null(b.Played);
        Assert.Null(b.PlayedWinrate);

        // The cards in every game (rankable share) first, then A and B by games.
        Assert.All(slice.Rows.Take(17), r => Assert.True(r.Decks!.Rankable));
        Assert.Equal([102227, 127067], slice.Rows.Skip(17).Select(r => r.Dbf));
    }

    [Fact]
    public async Task An_answer_of_other_rules_is_unsupported_and_carries_no_numbers()
    {
        var answer = await OwnCards.LoadAsync(Client(new FakePool(Golden.Replace("\"cons-card-1\"", "\"cons-card-2\"", StringComparison.Ordinal))),
            new OwnCardsQuery("wild", "DEMONHUNTER", "gold"));

        Assert.Equal(OwnStatsState.Unsupported, answer.State);
        Assert.Null(answer.Data);
        Assert.Null(answer.Period);
    }

    [Fact]
    public void A_slice_that_publishes_nothing_and_a_card_the_pool_does_not_know_read_as_null()
    {
        using var hidden = JsonDocument.Parse("""{"games":null,"installs":null,"quality":"small_sample","rows":[]}""");
        var slice = OwnCards.Parse(hidden.RootElement);
        Assert.Equal(((int?)null, (int?)null, "small_sample", 0), (slice.Games, slice.Installs, slice.Quality, slice.Rows.Count));

        using var unknown = JsonDocument.Parse("""
            {"games":10,"installs":5,"quality":"small_sample","rows":[{"card":null,"dbf":999999,
             "decks":{"num":10,"den":10,"value":1,"low":0.722,"high":1,"rankable":false},
             "deckWinrate":{"num":10,"den":10,"value":1,"low":0.722,"high":1,"rankable":false},
             "played":null,"playedWinrate":null,"quality":"small_sample"}]}
            """);
        var row = Assert.Single(OwnCards.Parse(unknown.RootElement).Rows);
        Assert.Equal(((string?)null, 999999, (OwnRate?)null, (OwnRate?)null), (row.Card, row.Dbf, row.Played, row.PlayedWinrate));
        Assert.Equal(10, row.Decks!.Num);
    }

    [Fact]
    public async Task The_query_names_the_window_and_patch_only_when_given()
    {
        var pool = new FakePool(Golden);

        await OwnCards.LoadAsync(Client(pool), new OwnCardsQuery("standard", "MAGE", "legend", "30d", "unknown"));

        Assert.Equal(["GET " + Pool + "/v2/analytics/records/constructed-cards?cls=MAGE&fmt=standard&patch=unknown&rank=legend&window=30d"], pool.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task A_query_without_a_class_is_refused_before_any_request(string playerClass)
    {
        var pool = new FakePool(Golden);

        // Sent without cls, the pool would answer 400 and the client would keep it an hour as offline (review n6, QA Q5).
        await Assert.ThrowsAsync<ArgumentException>(() => OwnCards.LoadAsync(Client(pool), new OwnCardsQuery("wild", playerClass)));

        Assert.Empty(pool.Requests);
    }

    private OwnStatsClient Client(FakePool pool) =>
        new(new HttpClient(pool), () => Pool, _cache, new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero)));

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

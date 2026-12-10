using System.Net;
using System.Text.Json.Nodes;
using Hearthpulse.Core;
using Hearthpulse.Core.GameStats;

namespace Hearthpulse.Tests;

/// <summary>How the game record sender treats the pool's answers: a batch too large together, and a Retry-After.</summary>
public sealed partial class GameStatsTests
{
    [Fact]
    public async Task A_batch_too_large_together_goes_again_one_record_at_a_time_and_only_a_record_too_large_alone_is_dropped()
    {
        var settings = new AppSettings { PoolEndpoint = Endpoint, PoolSecret = new string('5', 64) };
        var queues = new GameStatsQueues(_folder);
        var queue = queues.For(Endpoint)!;
        for (var i = 0; i < 3; i++)
        {
            queue.Add(Record(i));
        }

        // The pool takes one record at a time, except record 1, too large on its own.
        var pool = new ScriptedPool(body => body["games"]!.AsArray().Count > 1 || (string?)body["games"]![0]!["id"] == (string?)Record(1)["id"]
            ? (HttpStatusCode.RequestEntityTooLarge, null)
            : (HttpStatusCode.OK, null));
        using var http = new HttpClient(pool);
        var history = TestHistory.At(Path.Combine(_folder, "h.db"));
        using var uploader = new GameStatsUploader(settings, http, history, () => null, () => null, null, queues) { Delay = TimeSpan.Zero };

        Assert.True(await uploader.PassAsync(CancellationToken.None));

        Assert.Equal([3, 1, 1, 1], pool.Batches);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task A_refusal_of_a_bad_batch_drops_it_without_sending_it_again()
    {
        var settings = new AppSettings { PoolEndpoint = Endpoint, PoolSecret = new string('5', 64) };
        var queues = new GameStatsQueues(_folder);
        var queue = queues.For(Endpoint)!;
        queue.Add(Record('a'));
        queue.Add(Record('b'));
        var pool = new ScriptedPool(_ => (HttpStatusCode.BadRequest, null));
        using var http = new HttpClient(pool);
        var history = TestHistory.At(Path.Combine(_folder, "h.db"));
        using var uploader = new GameStatsUploader(settings, http, history, () => null, () => null, null, queues) { Delay = TimeSpan.Zero };

        Assert.True(await uploader.PassAsync(CancellationToken.None));

        Assert.Equal([2], pool.Batches);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task The_pools_retry_after_holds_back_the_next_pass_until_it_ran_out()
    {
        var settings = new AppSettings { PoolEndpoint = Endpoint, PoolSecret = new string('5', 64) };
        var queues = new GameStatsQueues(_folder);
        var queue = queues.For(Endpoint)!;
        queue.Add(Record('a'));
        var full = true;
        // The daily budget's answer: 503 with Retry-After 3600.
        var pool = new ScriptedPool(_ => full ? (HttpStatusCode.ServiceUnavailable, TimeSpan.FromHours(1)) : (HttpStatusCode.OK, null));
        using var http = new HttpClient(pool);
        var history = TestHistory.At(Path.Combine(_folder, "h.db"));
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        using var uploader = new GameStatsUploader(settings, http, history, () => null, () => null, null, queues) { Delay = TimeSpan.Zero, UtcNow = () => now };

        Assert.False(await uploader.PassAsync(CancellationToken.None));
        full = false;

        // A kick half an hour later (a game ended) sends nothing: the pool asked for an hour.
        now = now.AddMinutes(30);
        Assert.False(await uploader.PassAsync(CancellationToken.None));
        Assert.Single(pool.Batches);
        Assert.Equal(1, queue.Count);

        now = now.AddMinutes(31);
        Assert.True(await uploader.PassAsync(CancellationToken.None));
        Assert.Equal(2, pool.Batches.Count);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public async Task The_send_reads_the_pools_retry_after_and_status()
    {
        var pool = new ScriptedPool(_ => (HttpStatusCode.ServiceUnavailable, TimeSpan.FromSeconds(3600)));
        using var http = new HttpClient(pool);

        var reply = await GameStatsClient.SendAsync(http, Endpoint, new string('1', 32), [Record('a')]);

        Assert.Equal(new GameStatsReply(GameStatsAnswer.Later, 503, TimeSpan.FromSeconds(3600)), reply);
    }

    /// <summary>Answers each request with what <paramref name="answer"/> gives for its body; keeps how many records each held.</summary>
    private sealed class ScriptedPool(Func<JsonNode, (HttpStatusCode Status, TimeSpan? RetryAfter)> answer) : HttpMessageHandler
    {
        public List<int> Batches { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            Batches.Add(body["games"]!.AsArray().Count);
            var (status, retryAfter) = answer(body);
            var response = new HttpResponseMessage(status) { Content = new StringContent("{\"ok\":true,\"stored\":1}") };
            if (retryAfter is { } wait)
            {
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(wait);
            }

            return response;
        }
    }
}

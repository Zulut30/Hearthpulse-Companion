using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Pool;

namespace Hearthpulse.Core.GameStats;

/// <summary>What the stats pool answered to a batch of game records.</summary>
public enum GameStatsAnswer
{
    /// <summary>Stored (or already there).</summary>
    Stored,

    /// <summary>Refused for good (a bad record, too big): the batch is dropped, never retried.</summary>
    Refused,

    /// <summary>Not now (offline, rate limit, the day's budget, a server error): the batch waits and is retried.</summary>
    Later,
}

/// <summary>
/// The stats pool's game record API (server/pool/src/events.js, docs/game-stats.md): <c>POST /v1/events</c> takes
/// 1-20 records of one install, <c>POST /v1/events/forget</c> deletes every record that install sent.
/// </summary>
public static class GameStatsClient
{
    /// <summary>Records sent in one request (the server takes up to 20).</summary>
    public const int MaxBatch = 20;

    /// <summary>
    /// Game records go out: on by default, unless the player turned them off in Settings → Data
    /// (<see cref="AppSettings.GameStatsOff"/>, always kept), once the pool is set up (docs/game-stats.md).
    /// </summary>
    public static bool Sharing(AppSettings settings) => !settings.GameStatsOff && PoolClient.Available(settings);

    /// <summary>
    /// The install's id for its records: a keyed hash of the pool secret, never shown and never linked to an account.
    /// It lets the player have every record they sent deleted (<see cref="ForgetAsync"/>). Asking for it makes the
    /// secret when there is none yet, so callers ask only while sharing is on: a refusal never makes one.
    /// </summary>
    public static string InstallId(AppSettings settings) => Hash("game-stats-install", PoolClient.Secret(settings));

    /// <summary>The record id of a game: a keyed hash of its history key, so a record sent twice is stored once.</summary>
    public static string RecordId(string gameKey, AppSettings settings) => Hash("game-stats|" + gameKey, PoolClient.Secret(settings));

    private static string Hash(string text, string secret)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(mac, 0, 16).ToLowerInvariant();
    }

    internal static JsonObject Body(string installId, IEnumerable<JsonObject> records) => new()
    {
        ["v"] = GameStatsRecord.Version,
        ["iid"] = installId,
        ["games"] = new JsonArray(records.Select(r => (JsonNode?)r.DeepClone()).ToArray()),
    };

    /// <summary>Sends one batch of records.</summary>
    public static async Task<GameStatsAnswer> SubmitAsync(HttpClient http, string endpoint, string installId, IReadOnlyList<JsonObject> records, CancellationToken cancellationToken = default) =>
        (await SendAsync(http, endpoint, installId, records, cancellationToken).ConfigureAwait(false)).Answer;

    /// <summary>Sends one batch of records; the reply also carries the status and the pool's <c>Retry-After</c>.</summary>
    internal static async Task<GameStatsReply> SendAsync(HttpClient http, string endpoint, string installId, IReadOnlyList<JsonObject> records, CancellationToken cancellationToken = default)
    {
        if (records.Count is 0 or > MaxBatch)
        {
            return new(records.Count == 0 ? GameStatsAnswer.Stored : GameStatsAnswer.Refused, 0, null);
        }

        try
        {
            using var response = await http.PostAsJsonAsync(endpoint + "/v1/events", Body(installId, records), cancellationToken).ConfigureAwait(false);
            var answer = AnswerOf(response.StatusCode);
            if (answer == GameStatsAnswer.Stored)
            {
                // The pool drops a record that fails its checks and stores the rest: its count is the one that matters.
                var stored = await StoredAsync(response, cancellationToken).ConfigureAwait(false);
                Diag.Info(stored is { } n && n != records.Count
                    ? $"Game stats: sent {records.Count} game(s), the pool kept {n}"
                    : $"Game stats: sent {records.Count} game(s)");
            }
            else
            {
                Diag.Info($"Game stats: the pool answered {(int)response.StatusCode} to {records.Count} game(s)");
            }

            var retryAfter = response.Headers.RetryAfter switch
            {
                { Delta: { } delta } => delta,
                { Date: { } date } => date.UtcDateTime - DateTime.UtcNow,
                _ => (TimeSpan?)null,
            };
            return new(answer, (int)response.StatusCode, retryAfter);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Diag.Info($"Game stats: not sent now ({ex.GetType().Name})");
            return new(GameStatsAnswer.Later, 0, null);
        }
    }

    /// <summary>The pool's <c>{"ok":true,"stored":N}</c>; null when the answer has no such count.</summary>
    private static async Task<int?> StoredAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var json = await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken).ConfigureAwait(false);
            return json?["stored"] is JsonValue value && value.TryGetValue<int>(out var stored) ? stored : null;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException or HttpRequestException)
        {
            return null;
        }
    }

    internal static GameStatsAnswer AnswerOf(HttpStatusCode status) => (int)status switch
    {
        >= 200 and < 300 => GameStatsAnswer.Stored,
        400 or 413 or 422 => GameStatsAnswer.Refused,
        _ => GameStatsAnswer.Later,
    };

    /// <summary>Asks the pool to delete every record this install sent; true once it answered so.</summary>
    public static async Task<bool> ForgetAsync(HttpClient http, string endpoint, string installId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(endpoint + "/v1/events/forget", new { iid = installId }, cancellationToken).ConfigureAwait(false);
            Diag.Info($"Game stats: asked the pool to delete this PC's games: {(int)response.StatusCode}");
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Diag.Info($"Game stats: deleting the sent games waits ({ex.GetType().Name})");
            return false;
        }
    }
}

/// <summary>What the pool answered to one batch: the outcome, the HTTP status (0 without an answer) and how long it asked to wait.</summary>
internal readonly record struct GameStatsReply(GameStatsAnswer Answer, int Status, TimeSpan? RetryAfter);

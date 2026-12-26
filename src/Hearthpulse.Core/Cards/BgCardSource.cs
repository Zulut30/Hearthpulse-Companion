using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Hearthpulse.Core.Cards;

/// <summary>
/// One card from the hsbg.cards community Battlegrounds database: tavern tier, stats, text, keywords,
/// golden/related ids and the site's image paths, keyed by Hearthstone card id (<see cref="ExternalId"/>).
/// </summary>
public sealed record BgCard(
    int Id,
    string ExternalId,
    string Name,
    string Text,
    int ManaCost,
    int Attack,
    int Health,
    int TechLevel,
    string CardType,
    string SpellSchool,
    IReadOnlyList<string> MinionTypes,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> Categories,
    bool IsTimewarped,
    bool IsHero,
    bool IsHeroSkin,
    bool IsDuosOnly,
    int GoldenDbfId,
    int ParentId,
    string Image,
    string ImageGold)
{
    /// <summary>A tavern-pool card: current-patch pool minion or tavern spell, not a token.</summary>
    public bool IsPoolCard => Categories.Contains("tavern") && TechLevel > 0
                              && !IsTimewarped && !IsHero && !IsHeroSkin && !Categories.Contains("token");

    public bool IsMinion => string.Equals(CardType, "minion", StringComparison.OrdinalIgnoreCase);

    public bool IsSpell => string.Equals(CardType, "spell", StringComparison.OrdinalIgnoreCase);
}

/// <summary>How the supplement stands: the date of the copy in use, and whether the site could be used when last asked.</summary>
/// <param name="CopyDate">When the copy was last read from the site (UTC); null without a copy.</param>
public sealed record BgCardSourceState(DateTime? CopyDate, bool Unavailable);

/// <summary>
/// Battlegrounds card metadata from hsbg.cards (community project, anonymous API, 120 requests/minute).
/// Supplements HearthstoneJSON: fills missing tavern tiers, text, races, keywords and golden ids, and adds
/// current-patch pool cards the card feed does not know yet. Cached on disk; never throws.
/// </summary>
public sealed class BgCardDb
{
    public const string Attribution = "BG card data: hsbg.cards";

    private const string Root = "https://hsbg.cards/";
    private const string ListUrl = "https://hsbg.cards/api/v1/cards?limit={0}&offset={1}&pool=current";
    private const int PageSize = 100;
    private const int MaxPages = 20;
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(12);

    private readonly Dictionary<string, BgCard> _byExternalId;
    private readonly Dictionary<int, BgCard> _byId;

    private BgCardDb(IReadOnlyList<BgCard> cards, BgCardSourceState? source = null)
    {
        Cards = cards;
        Source = source;
        _byExternalId = new Dictionary<string, BgCard>(StringComparer.OrdinalIgnoreCase);
        _byId = new Dictionary<int, BgCard>();
        foreach (var card in cards)
        {
            _byExternalId[card.ExternalId] = card;
            if (card.Id > 0)
            {
                _byId[card.Id] = card;
            }
        }
    }

    public static BgCardDb Empty { get; } = new(Array.Empty<BgCard>());

    public IReadOnlyList<BgCard> Cards { get; }

    public int Count => Cards.Count;

    /// <summary>How the site answered and how old the copy is; null for cards that were not loaded from it.</summary>
    public BgCardSourceState? Source { get; }

    public BgCard? Get(string? cardId) =>
        cardId is { Length: > 0 } && _byExternalId.TryGetValue(cardId, out var card) ? card : null;

    public BgCard? Get(int dbfId) => _byId.GetValueOrDefault(dbfId);

    /// <summary>Absolute URL of the site's card image (prefers the normal art, then the golden art).</summary>
    public string? ImageUrl(string? cardId, bool golden = false)
    {
        if (Get(cardId) is not { } card)
        {
            return null;
        }

        var path = golden ? card.ImageGold.Length > 0 ? card.ImageGold : card.Image : card.Image;
        return path.Length == 0 ? null : Root.TrimEnd('/') + path;
    }

    /// <summary>
    /// Loads from cache, refreshing from hsbg.cards when stale. Never throws, except <see cref="OperationCanceledException"/>
    /// once <paramref name="cancellationToken"/> is cancelled (a timeout is a failed download like any other). A site that
    /// cannot be used (<see cref="BgCardRetry"/>) is asked again later and later; until then the kept copy serves.
    /// </summary>
    public static Task<BgCardDb> LoadAsync(HttpClient http, CancellationToken cancellationToken = default) =>
        LoadAsync(http, TimeProvider.System, cancellationToken);

    internal static async Task<BgCardDb> LoadAsync(HttpClient http, TimeProvider time, CancellationToken cancellationToken = default)
    {
        var name = Path.Combine(AppPaths.Cache, "bgcards.hsbg.json");
        var now = time.GetUtcNow().UtcDateTime;
        var pause = BgCardRetry.Read(now);
        string? problem = null;
        // An isolated run has no network: nothing is asked and nothing is said about the site.
        if (!Isolation.On && IsStale(name, now) && pause.Until <= now)
        {
            problem = await RefreshAsync(http, name, cancellationToken).ConfigureAwait(false);
            pause = problem is null ? BgCardRetry.Clear() : await BgCardRetry.PostponeAsync(pause, now, cancellationToken).ConfigureAwait(false);
        }

        var file = new FileInfo(PackedCache.Named(name));
        var source = new BgCardSourceState(file.Exists ? file.LastWriteTimeUtc : null, Unavailable: pause.Failures > 0);
        var cards = file.Exists ? await ReadAsync(file.FullName, cancellationToken).ConfigureAwait(false) : [];
        if (problem is not null)
        {
            // One line and no stack: the site is somebody else's, and the kept copy goes on.
            var copy = cards.Count > 0
                ? string.Create(CultureInfo.InvariantCulture, $"using the copy of {source.CopyDate:yyyy-MM-dd} ({cards.Count} cards)")
                : "no copy kept, HearthstoneJSON alone is used";
            Diag.Info($"BG card supplement: hsbg.cards not used ({problem}); {copy}, next try after {pause.Until.ToLocalTime():yyyy-MM-dd HH:mm}");
        }

        return new BgCardDb(cards, Isolation.On ? null : source);
    }

    private static bool IsStale(string name, DateTime now)
    {
        var file = new FileInfo(PackedCache.Named(name));
        return !file.Exists || now - file.LastWriteTimeUtc > MaxAge;
    }

    private static async Task<IReadOnlyList<BgCard>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stream = PackedCache.Open(path);
            await using var streamScope = stream.ConfigureAwait(false);
            return ParseList(stream);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Diag.Error("BG card supplement unreadable", ex);
            return [];
        }
    }

    /// <summary>Downloads the list into the cache; what went wrong in a few words, or null.</summary>
    private static async Task<string?> RefreshAsync(HttpClient http, string name, CancellationToken cancellationToken)
    {
        var items = new List<string>();
        var offset = 0;
        var total = int.MaxValue;
        string? problem = "more pages than expected";
        for (var page = 0; page < MaxPages; page++)
        {
            var url = string.Format(CultureInfo.InvariantCulture, ListUrl, PageSize, offset);
            var (doc, failure) = await GetJsonAsync(http, url, cancellationToken).ConfigureAwait(false);
            using var answer = doc;
            // A third-party answer of another shape ends the download; it must not escape from a "never throws" load.
            if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                problem = failure ?? "an answer of another shape";
                break;
            }

            var count = 0;
            foreach (var item in data.EnumerateArray())
            {
                items.Add(item.GetRawText());
                count++;
            }

            if (doc.RootElement.TryGetProperty("pagination", out var pagination) && pagination.ValueKind == JsonValueKind.Object)
            {
                if (pagination.TryGetProperty("total", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out var totalValue))
                {
                    total = totalValue;
                }

                if (pagination.TryGetProperty("nextOffset", out var next) && next.ValueKind == JsonValueKind.Number
                    && next.TryGetInt32(out var nextOffset) && nextOffset > offset)
                {
                    offset = nextOffset;
                }
                else
                {
                    offset += count;
                }
            }
            else
            {
                offset += count;
            }

            if (count < PageSize || offset >= total)
            {
                problem = items.Count == 0 ? "an empty list" : null;
                break;
            }
        }

        // A partial page set would poison the cache for half a day: keep the previous copy instead.
        if (items.Count == 0 || (problem is not null && File.Exists(PackedCache.Named(name))))
        {
            return problem;
        }

        try
        {
            var bytes = Encoding.UTF8.GetBytes("[" + string.Join(',', items) + "]");
            await PackedCache.ReplaceAsync(name, bytes, cancellationToken).ConfigureAwait(false);
            Diag.Info($"BG card supplement refreshed ({items.Count} cards)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Our disk, not the site: nothing to wait for.
            Diag.Error("BG card supplement not saved", ex);
        }

        return problem;
    }

    private static async Task<(JsonDocument? Answer, string? Failure)> GetJsonAsync(HttpClient http, string url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"HTTP {(int)response.StatusCode}"));
            }

            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var streamScope = stream.ConfigureAwait(false);
            return (await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (null, Reason(ex));
        }
    }

    /// <summary>The innermost message on one line: for a refused certificate it names what is wrong with it.</summary>
    private static string Reason(Exception ex)
    {
        if (ex is TaskCanceledException)
        {
            return "timeout";
        }

        var inner = ex;
        while (inner.InnerException is { } next)
        {
            inner = next;
        }

        return inner.Message.ReplaceLineEndings(" ");
    }

    /// <summary>
    /// Parses the cached bulk array, a paged <c>{"data":[...]}</c> response, or a single <c>{"data":{...}}</c>
    /// card response. Malformed entries are skipped.
    /// </summary>
    public static BgCardDb Parse(Stream json) => ParseList(json) is { Count: > 0 } cards ? new BgCardDb(cards) : Empty;

    private static List<BgCard> ParseList(Stream json)
    {
        // A file is read into an array of its exact size: JsonDocument.Parse(Stream) rents a power-of-two buffer from
        // the shared pool (2 MB for the 1 MB cache file) on the large object heap, which then stays pooled.
        using var doc = json.CanSeek ? JsonDocument.Parse(ReadToEnd(json)) : JsonDocument.Parse(json);
        var root = doc.RootElement;
        var result = new List<BgCard>();
        switch (root.ValueKind)
        {
            case JsonValueKind.Array:
                ParseItems(root, result);
                break;
            case JsonValueKind.Object when root.TryGetProperty("data", out var data):
                if (data.ValueKind == JsonValueKind.Array)
                {
                    ParseItems(data, result);
                }
                else if (data.ValueKind == JsonValueKind.Object && ParseCard(data, out var single))
                {
                    result.Add(single);
                }

                break;
        }

        return result;
    }

    private static ReadOnlyMemory<byte> ReadToEnd(Stream json)
    {
        var bytes = new byte[json.Length - json.Position];
        json.ReadExactly(bytes);
        // Parse(Stream) skips a byte order mark; Parse(ReadOnlyMemory) does not.
        return bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? bytes.AsMemory(3) : bytes;
    }

    private static void ParseItems(JsonElement array, List<BgCard> result)
    {
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object && ParseCard(item, out var card))
            {
                result.Add(card);
            }
        }
    }

    private static bool ParseCard(JsonElement e, out BgCard card)
    {
        card = null!;
        var externalId = Str(e, "externalId").Trim();
        var id = Int(e, "id");
        if (externalId.Length == 0)
        {
            return false;
        }

        card = new BgCard(
            id,
            externalId,
            Str(e, "name").Trim(),
            Str(e, "text"),
            Int(e, "manaCost"),
            Int(e, "attack"),
            Int(e, "health"),
            Int(e, "tier"),
            Str(e, "cardType"),
            Str(e, "spellSchool"),
            StrArray(e, "minionTypes"),
            StrArray(e, "keywords"),
            StrArray(e, "categories"),
            Bool(e, "isTimewarped"),
            Bool(e, "isHero"),
            Bool(e, "isHeroSkin"),
            Bool(e, "isDuosOnly"),
            Int(e, "dbfIdGold"),
            Int(e, "parentId"),
            Str(e, "image"),
            Str(e, "imageGold"));
        return true;
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string> StrArray(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var list = new List<string>(v.GetArrayLength());
        foreach (var item in v.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s)
            {
                list.Add(s);
            }
        }

        return list;
    }
}

using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>
/// The pool's numbers behind the Timewarped tavern's letters: <c>bg-timewarp</c> of the game's mode, every MMR, the newest
/// patch, loaded off the log thread once a game (copies of <see cref="OwnStatsClient"/> live six hours), and once more a
/// minute after a load of the game that got no answer.
/// </summary>
public sealed class TimewarpStatsSource(OwnStatsClient? own)
{
    /// <summary>How long after a load that got no answer the game's one retry waits.</summary>
    internal static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private readonly Lock _gate = new();
    private (int Game, bool Duos, string Address)? _asked;

    // Loads started for _asked (at most two), whether one runs, and when the last one ended without the pool's answer.
    private int _tries;
    private bool _loading;
    private DateTimeOffset? _failedAt;
    private TimewarpStats? _solo;
    private TimewarpStats? _duos;

    // The Timewarped minions of the last card data, and the pool list of the last answer, card data and board key.
    private (CardDb Cards, IReadOnlyList<(string Id, string Name, int Tier)> List)? _cardList;
    private (TimewarpStats Stats, CardDb Cards, string? Key, IReadOnlyList<BgTimewarpCard> Pool)? _pool;

    /// <summary>Raised on a worker thread when an answer arrived (the session builds its view again).</summary>
    public event Action? Changed;

    /// <summary>Starts a load off the caller's thread. Tests run it on theirs, or hold it.</summary>
    internal Action<Func<Task>> Start { get; init; } = static load => Task.Run(load).Forget("Timewarped tavern statistics");

    /// <summary>The clock of the retry; tests advance their own.</summary>
    internal TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>
    /// The numbers of the mode for game <paramref name="game"/> (a number that changes with every game): the first ask of
    /// a game starts the load, and an ask <see cref="RetryAfter"/> after a load of the game that got no answer starts
    /// one more; until an answer is in, the mode's last answer from the same pool, else <see cref="OwnStatsState.Loading"/>
    /// while a load runs and <see cref="OwnStatsState.Offline"/> after.
    /// </summary>
    internal TimewarpStats Get(int game, bool duos)
    {
        if (own is null || own.Address is not { Length: > 0 } address)
        {
            return TimewarpStats.Unanswered(OwnStatsState.NotConfigured, duos);
        }

        lock (_gate)
        {
            var key = (game, duos, address);
            if (_asked != key)
            {
                _asked = key;
                _tries = 0;
                Begin(own, key);
            }
            else if (!_loading && _tries < 2 && _failedAt is { } failed && Time.GetUtcNow() - failed >= RetryAfter)
            {
                Diag.Info($"Timewarped tavern: Hearthpulse statistics for {(duos ? "Duos" : "solo")} asked again");
                Begin(own, key);
            }

            return (duos ? _duos : _solo) is { } last && last.Address == address
                ? last
                : TimewarpStats.Unanswered(_loading ? OwnStatsState.Loading : OwnStatsState.Offline, duos);
        }
    }

    private void Begin(OwnStatsClient client, (int Game, bool Duos, string Address) key)
    {
        _tries++;
        _loading = true;
        _failedAt = null;
        Start(() => LoadAsync(client, key));
    }

    /// <summary>The load for <paramref name="key"/> ended; one without the pool's answer allows the game's retry.</summary>
    private void Ended((int Game, bool Duos, string Address) key, bool answered)
    {
        if (_asked == key)
        {
            _loading = false;
            _failedAt = answered ? null : Time.GetUtcNow();
        }
    }

    /// <summary>
    /// Every Timewarped minion of the pool with its numbers for <paramref name="table"/>: by tier, then letter, then
    /// place. Made again only for another answer, card data or board key, so a snapshot of the same board gets the same
    /// list.
    /// </summary>
    internal IReadOnlyList<BgTimewarpCard> PoolOf(TimewarpStats stats, CardDb cards, BgTableTribe? table)
    {
        var key = table?.Key;
        lock (_gate)
        {
            if (_pool is { } p && ReferenceEquals(p.Stats, stats) && ReferenceEquals(p.Cards, cards) && p.Key == key)
            {
                return p.Pool;
            }

            if (_cardList is not { } list || !ReferenceEquals(list.Cards, cards))
            {
                _cardList = list = (cards, TimewarpMinions(cards));
            }

            var pool = list.List.Select(c => stats.Card(c.Id, c.Name, c.Tier, -1, table))
                .OrderBy(c => c.Tier)
                .ThenBy(c => LetterRank(c.Letter))
                .ThenBy(c => c.Placement ?? double.MaxValue)
                .ThenBy(c => c.Name, StringComparer.CurrentCulture)
                .ThenBy(c => c.CardId, StringComparer.Ordinal)
                .ToList();
            _pool = (stats, cards, key, pool);
            return pool;
        }
    }

    /// <summary>
    /// The Timewarped minions of the current pool, a normal copy each: hsbg's list, or the card data's
    /// <c>battlegroundsTimewarpCard</c> flag while hsbg has none. Names from the card data of the app's language.
    /// </summary>
    private static IReadOnlyList<(string Id, string Name, int Tier)> TimewarpMinions(CardDb cards)
    {
        var hsbg = cards.BgCards.Cards.Where(b => b.IsTimewarped && b.IsMinion && b.ExternalId.Length > 0).ToList();
        if (hsbg.Count > 0)
        {
            return hsbg.Select(b => (Id: b.ExternalId, Name: cards.NameOr(b.ExternalId, b.Name),
                    Tier: cards.Get(b.ExternalId)?.TechLevel is > 0 and var tier ? tier : b.TechLevel))
                .Where(c => c.Tier > 0)
                .ToList();
        }

        return cards.All.Where(c => c.IsTimewarp && c.Type == "MINION" && c.BattlegroundsNormalDbfId == 0 && c.TechLevel > 0)
            .Select(c => (Id: c.Id, Name: c.Name, Tier: c.TechLevel))
            .ToList();
    }

    private static int LetterRank(string? letter) => letter switch
    {
        "S" => 0,
        "A" => 1,
        "B" => 2,
        "C" => 3,
        "D" => 4,
        _ => 5,
    };

    private async Task LoadAsync(OwnStatsClient client, (int Game, bool Duos, string Address) key)
    {
        var (_, duos, address) = key;
        try
        {
            var answer = await OwnBattlegrounds.LoadTimewarpAsync(client, new OwnBgQuery(duos ? "duos" : "solo")).ConfigureAwait(false);
            var stats = new TimewarpStats(answer.State, duos, address, answer.State == OwnStatsState.Ok ? answer.Data?.Rows ?? [] : []);
            lock (_gate)
            {
                if (duos)
                {
                    _duos = stats;
                }
                else
                {
                    _solo = stats;
                }

                Ended(key, answer.State != OwnStatsState.Offline);
            }

            Diag.Info($"Timewarped tavern: Hearthpulse statistics for {(duos ? "Duos" : "solo")}: {answer.State}, {stats.Rows} rows");
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                Ended(key, answered: false);
            }

            Diag.Error("Timewarped tavern statistics not loaded", ex);
        }

        Changed?.Invoke();
    }
}

/// <summary>
/// One answer of <c>bg-timewarp</c> as the overlay reads it: its state, mode and pool, and its rows by card and board
/// tribe (<c>ALL</c> for every board).
/// </summary>
internal sealed class TimewarpStats
{
    private const string AllTribes = "ALL";

    private static readonly OwnStatsState[] States = Enum.GetValues<OwnStatsState>();
    private static readonly TimewarpStats[] Empty = [.. States.SelectMany(s => new[] { new TimewarpStats(s, false, string.Empty, []), new TimewarpStats(s, true, string.Empty, []) })];

    private readonly Dictionary<(string Card, string Tribe), OwnBgTimewarpRow> _rows = [];

    public TimewarpStats(OwnStatsState state, bool duos, string address, IReadOnlyList<OwnBgTimewarpRow> rows)
    {
        State = state;
        Duos = duos;
        Address = address;
        foreach (var row in rows)
        {
            _rows.TryAdd((row.Card, row.Tribe), row);
        }
    }

    public OwnStatsState State { get; }

    public bool Duos { get; }

    /// <summary>The pool the answer came from; empty for none.</summary>
    public string Address { get; }

    public int Rows => _rows.Count;

    /// <summary>A state without an answer (no pool set up, not in yet): one instance a state and mode, so a list made of it is kept.</summary>
    public static TimewarpStats Unanswered(OwnStatsState state, bool duos) => Empty[(Array.IndexOf(States, state) * 2) + (duos ? 1 : 0)];

    /// <summary>
    /// The card with its numbers for <paramref name="table"/>: the row of the board's key when it has a mean place, else
    /// the row of every board (<see cref="BgTimewarpCard.AllTribes"/>); no letter without a mean place.
    /// </summary>
    public BgTimewarpCard Card(string cardId, string name, int tier, int slot, BgTableTribe? table)
    {
        var own = table is null ? null : _rows.GetValueOrDefault((cardId, table.Key));
        var row = own?.Placement?.Mean is not null ? own : _rows.GetValueOrDefault((cardId, AllTribes)) ?? own;
        var placement = row?.Placement;
        var mean = placement?.Mean;
        return new BgTimewarpCard(cardId, name, tier, slot, mean is { } m ? BgTimewarp.LetterOf(m, Duos) : null, mean, row?.Pick?.Value,
            placement?.N ?? 0, placement?.Rankable ?? false, row is not null && row.Tribe == AllTribes)
        {
            HalfWidth = placement is { Mean: not null, Low: { } low, High: { } high } ? Math.Round((high - low) / 2, 4, MidpointRounding.AwayFromZero) : null,
        };
    }
}

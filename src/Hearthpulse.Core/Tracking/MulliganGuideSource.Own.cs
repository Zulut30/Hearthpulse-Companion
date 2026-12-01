using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// Hearthpulse's own mulligan numbers for the deck being played (<see cref="OwnFor"/>, and on the guide that is out,
/// <see cref="GuideArchetype.Own"/>): the slice of the deck's archetype by the pool's own rule, else its class; asked
/// as soon as the deck is known, with or without an external guide. When that slice has no value the next wider one
/// is shown (any coin, then every rank, then the class). Asked again every <see cref="PairsRefresh"/> as the pairs are;
/// dropped at once when the slice or the pool's address changes or the pool no longer publishes them.
/// </summary>
public sealed partial class MulliganGuideSource
{
    /// <summary>What <see cref="_own"/> belongs to: the deck's key, the slice asked and the pool's address; null without one.</summary>
    private string? _ownKey;
    private OwnMulliganSlice? _own;
    private string? _ownFormat;
    private DateTime? _ownFetchedAt;
    private long? _ownRefreshedAt;
    private DateTimeOffset? _ownObservedAt;
    private int _ownRun;
    private Task _ownWork = Task.CompletedTask;

    /// <summary>The deck, meta, cards, class and format the archetype below was worked out for: once per deck, not per update.</summary>
    private (DeckDefinition Deck, ConstructedMeta? Meta, CardDb Cards, string Class, string Format)? _ownArchetypeOf;
    private MetaArchetype? _ownArchetype;

    /// <summary>
    /// The coin of the deck's last mulligan (QA Q5): the tracker says it only during the mulligan, and the slice of that
    /// game stays the coin's until the deck's next mulligan says another.
    /// </summary>
    private (string DeckKey, bool First)? _ownCoin;

    /// <summary>What the log last said of the own numbers (review m5): one line for each new outcome.</summary>
    private string? _ownLogged;

    /// <summary>The reader of Hearthpulse's own numbers; null (tests, renders) leaves every guide without them.</summary>
    public OwnStatsClient? Own { get; init; }

    /// <summary>Completes when every own lookup started so far has finished, applied or discarded (for tests).</summary>
    internal Task OwnWork
    {
        get
        {
            lock (_gate)
            {
                return _ownWork;
            }
        }
    }

    /// <summary>
    /// Hearthpulse's own numbers for this deck in this format when <see cref="For"/> was last asked about it, whether or
    /// not an external guide is out; null until the pool publishes a value for the deck's slice or a wider one, and for
    /// any other deck or format.
    /// </summary>
    public OwnMulliganSlice? OwnFor(DeckDefinition deck, string formatType)
    {
        lock (_gate)
        {
            return ReferenceEquals(deck, _deck) && _ownFormat is not null && _ownFormat == FormatOf(formatType) ? _own : null;
        }
    }

    /// <summary>
    /// The deck's archetype by the pool's rule, as a game record names it (GameRecords.Build, <c>DeckArchetype</c>): the
    /// meta of the game's format and a deck of the game's class (a reconnect keeps an earlier game's deck); null otherwise
    /// or when its core cards match none.
    /// </summary>
    internal static MetaArchetype? OwnArchetype(DeckDefinition deck, string playerClass, string formatType, ConstructedMeta? meta, CardDb cards) =>
        ArchetypeGuess.FitsFormat(meta, formatType) && GameRecords.DeckFits(deck, playerClass, cards)
            ? ConstructedStats.ArchetypeOf(deck.Code, playerClass, meta, cards)
            : null;

    /// <summary>
    /// The pool's slice of a deck: the archetype key within the class (null: the class), the bucket of the rank filter
    /// (<see cref="OwnRank"/>), the coin (<c>first</c>, <c>coin</c>, or <c>any</c> while it is not known), the pool's
    /// newest window.
    /// </summary>
    internal static OwnMulliganQuery OwnQuery(string? archetype, string format, string playerClass, string rank, bool? goingFirst) =>
        new(format, OwnRank(rank), playerClass.ToUpperInvariant(), archetype, goingFirst switch { true => "first", false => "coin", null => "any" });

    /// <summary>The pool's rank bucket of a filter rank (<see cref="MulliganGuide.Ranks"/>): all, diamond 4-1, legend (top legend too).</summary>
    internal static string OwnRank(string rank) => rank switch
    {
        "all" => "all",
        "diamond" => "d4-1",
        _ => "legend",
    };

    /// <summary>The slices tried in turn, the first with a value shown: the deck's own, any coin, every rank, the class.</summary>
    internal static IReadOnlyList<OwnMulliganQuery> OwnChain(OwnMulliganQuery asked)
    {
        var chain = new List<OwnMulliganQuery> { asked };
        foreach (var wider in new Func<OwnMulliganQuery, OwnMulliganQuery>[] { q => q with { Coin = "any" }, q => q with { Rank = "all" }, q => q with { Archetype = null } })
        {
            if (wider(chain[^1]) is var next && next != chain[^1])
            {
                chain.Add(next);
            }
        }

        return chain;
    }

    private static string? FormatOf(string? formatType) => formatType switch { "FT_STANDARD" => "standard", "FT_WILD" => "wild", _ => null };

    /// <summary>A slice in the log: "Spell Mage · legend · coin", "class · all · any".</summary>
    private static string Describe(OwnMulliganQuery query) => $"{query.Archetype ?? "class"} · {query.Rank} · {query.Coin}";

    /// <summary>
    /// Under the gate: drops the own numbers that belong to another deck, slice or pool, and starts a lookup when they are
    /// due. Nothing is asked without a pool.
    /// </summary>
    private void RefreshOwn(string format, string formatType, string playerClass, DeckDefinition deck, CardDb cards, ConstructedMeta? meta, bool? goingFirst)
    {
        if (Own is not { } own)
        {
            return;
        }

        if (goingFirst is { } first)
        {
            _ownCoin = (_key!, first);
        }

        var coin = goingFirst ?? (_ownCoin is { } last && last.DeckKey == _key ? last.First : null);
        if (_ownArchetypeOf is not { } of || !ReferenceEquals(of.Deck, deck) || !ReferenceEquals(of.Meta, meta) || !ReferenceEquals(of.Cards, cards)
            || of.Class != playerClass || of.Format != formatType)
        {
            _ownArchetypeOf = (deck, meta, cards, playerClass, formatType);
            _ownArchetype = OwnArchetype(deck, playerClass, formatType, meta, cards);
        }

        _ownFormat = format;
        var address = own.Address;
        var query = address.Length > 0 ? OwnQuery(_ownArchetype?.Key, format, playerClass, _rank ?? _rankFilter, coin) : null;
        var key = query is null ? null : _key + "|" + query.Archetype + "|" + query.Coin + "|" + address;
        var now = Time.GetUtcNow();
        var clockMovedBack = _ownObservedAt is { } observed && now < observed;
        _ownObservedAt = now;
        if (key != _ownKey || clockMovedBack)
        {
            _ownKey = key;
            _ownRefreshedAt = null;
            _ownFetchedAt = null;
            SetOwn(null);
        }

        // As for the pairs: elapsed time, not a UTC deadline; a backwards wall clock dropped the numbers above.
        var timestamp = Time.GetTimestamp();
        if (key is null || query is null || (_ownRefreshedAt is { } refreshed && Time.GetElapsedTime(refreshed, timestamp) < PairsRefresh))
        {
            return;
        }

        _ownRefreshedAt = timestamp;
        var run = ++_ownRun;
        var name = _ownArchetype?.Name;
        var work = Task.Run(() => LoadOwnAsync(own, key, run, query, format, name));
        _ownWork = Task.WhenAll(_ownWork, work);
    }

    /// <summary>Under the gate: the own numbers of the deck, also on the guide that is out. True when they changed.</summary>
    private bool SetOwn(OwnMulliganSlice? found)
    {
        var changed = !ReferenceEquals(_own, found);
        _own = found;
        if (_result is { } guide && !ReferenceEquals(guide.Own, found))
        {
            _result = guide with { Own = found };
        }

        return changed;
    }

    private async Task LoadOwnAsync(OwnStatsClient own, string key, int run, OwnMulliganQuery asked, string format, string? archetypeName)
    {
        try
        {
            OwnMulliganSlice? found = null;
            DateTime? fetchedAt = null;
            var state = OwnStatsState.Offline;
            foreach (var query in OwnChain(asked))
            {
                var answer = await OwnMulligan.LoadAsync(own, query).ConfigureAwait(false);
                state = answer.State;
                if (OwnMulligan.SliceOf(answer, query) is { HasValues: true } slice)
                {
                    found = slice with { Asked = asked, ArchetypeName = query.Archetype is null ? null : archetypeName };
                    fetchedAt = answer.FetchedAt;
                    break;
                }

                // A wider slice is in the same snapshot: only a published answer whose slice has no value is worth widening.
                if (answer is not { State: OwnStatsState.Ok, Metric: OwnMulligan.Metric, RulesVersion: OwnMulligan.Rules })
                {
                    break;
                }
            }

            var outcome = found is null
                ? $"none for {Describe(asked)} or wider ({state})"
                : $"{found.Cards.Count} card{(found.Cards.Count == 1 ? string.Empty : "s")}, {Describe(found.Query!)} · {found.Period?.Window} {found.Period?.Patch}"
                  + (found.Query == asked ? string.Empty : $", wider than {Describe(asked)}");
            bool changed;
            bool log;
            lock (_gate)
            {
                // The deck, the slice or the pool changed meanwhile, or a later lookup was started: this answer is nobody's.
                // The same copy of the same slice answering again brings nothing new.
                if (key != _ownKey || run != _ownRun || (found is not null && _own?.Query == found.Query && fetchedAt == _ownFetchedAt))
                {
                    return;
                }

                _ownFetchedAt = fetchedAt;
                changed = SetOwn(found);
                log = outcome != _ownLogged;
                _ownLogged = outcome;
            }

            if (log)
            {
                Diag.Info($"Mulligan guide: Hearthpulse statistics for {format} {asked.Class}: {outcome}");
            }

            if (changed)
            {
                Changed?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Diag.Error("Own mulligan numbers not loaded", ex);
        }
    }
}

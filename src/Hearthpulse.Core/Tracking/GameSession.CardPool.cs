using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// The card pool panel: which generator's pool to show (see <see cref="CardPoolTracker"/>), and the card under the mouse,
/// read from the game only while the hover mode (<see cref="CardPoolHover"/>) lets a card in hand show its pool.
/// </summary>
public sealed partial class GameSession
{
    /// <summary>How often the card under the mouse is read while it can matter; a hover usually lasts well over 300 ms.</summary>
    internal static readonly TimeSpan HoverInterval = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan HoverIdle = TimeSpan.FromSeconds(10);

    private readonly CardPoolTracker _cardPool = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, MatchRule?> _matchRules = new(StringComparer.Ordinal);

    // The related cards of each card (RelatedCards), for the card data, catalog and interface language they were built
    // with; read from the publish thread and the UI (RelatedCardsOf), so swapped whole.
    private volatile RelatedCache? _related;
    private readonly Lock _cardPoolGate = new();
    private CardPoolCatalog _cardPoolCatalog = CardPoolCatalog.Empty;
    private WikiPoolSource? _cardPoolWiki;
    private DiscoverChoiceSource? _discoverPicks;
    private Cards.DeckDefinition? _wikiPrefetched;
    private (CardPoolCatalog Catalog, Cards.CardDb Cards, Constructed.ConstructedMeta? Meta)? _cardPoolInputs;
    private volatile bool _cardPoolEnabled = true;
    private volatile CardPoolHover _cardPoolHover = CardPoolHover.Always;
    private volatile bool _cardPoolControl;
    private volatile bool _cardPoolHoverPossible;
    private Thread? _hoverThread;

    // Wakes the hover thread when Ctrl goes down, so the first read does not wait out its interval.
    private readonly SemaphoreSlim _hoverWake = new(0, 1);

    /// <summary>
    /// Whether the card under the mouse is being read from the game now: reading the client is on (the "Read data from
    /// the game client" setting, <see cref="SetGameMemoryEnabled"/>), a card in your hand could show something on hover and
    /// the hover mode allows it now (with Ctrl: only while Ctrl is held). Internal for tests and the bench.
    /// </summary>
    internal bool HoverReadsWanted => _gameMemoryEnabled && _cardPoolHoverPossible && HoverReadAllowed;

    /// <summary>Whether this machine can read the card under the mouse (Windows and Linux); tests that drive a fake reader say yes.</summary>
    internal bool HoverSupported { get; set; } = HearthstoneMemory.IsSupported;

    /// <summary>Reads the card under the mouse; null reads it from game memory. Tests put a fake here.</summary>
    internal Func<string?>? HoverReader { get; set; }

    /// <summary>The reads run on their own thread; tests that call <see cref="ReadHover"/> themselves turn it off.</summary>
    internal bool HoverThreadEnabled { get; set; } = true;

    /// <summary>The hover mode lets the card under the mouse be read now: always, or with Ctrl only while it is held.</summary>
    private bool HoverReadAllowed => _cardPoolHover switch
    {
        CardPoolHover.Always => true,
        CardPoolHover.Ctrl => _cardPoolControl,
        _ => false,
    };

    /// <summary>The collectible card catalog pools are cut from; the host passes it after loading.</summary>
    public void SetCardPoolCatalog(CardPoolCatalog catalog)
    {
        lock (_cardPoolGate)
        {
            _cardPoolCatalog = catalog;
            _matchRules.Clear();
        }

        _dirty = true;
    }

    /// <summary>Hearthstone Wiki pools (the first source of a pool); the host passes it once at start-up.</summary>
    public void SetCardPoolWiki(WikiPoolSource? wiki)
    {
        lock (_cardPoolGate)
        {
            if (_cardPoolWiki is { } previous)
            {
                previous.Changed -= MarkDirty;
            }

            _cardPoolWiki = wiki;
            if (wiki is not null)
            {
                wiki.Changed += MarkDirty;
            }

            _cardPool.Engine = null;
        }

        _dirty = true;
    }

    /// <summary>The Hearthpulse API's card choices for the pick hint of an open choice; the host passes it once at start-up.</summary>
    public void SetDiscoverPicks(DiscoverChoiceSource? picks)
    {
        lock (_cardPoolGate)
        {
            if (_discoverPicks is { } previous)
            {
                previous.Changed -= MarkDirty;
            }

            _discoverPicks = picks;
            if (picks is not null)
            {
                picks.Changed += MarkDirty;
            }
        }

        _dirty = true;
    }

    /// <summary>The "Show card pool" setting: off stops the memory hover reads and hides the pool.</summary>
    public void SetCardPoolEnabled(bool enabled)
    {
        _cardPoolEnabled = enabled;
        _dirty = true;
    }

    /// <summary>
    /// When a card in hand shows its pool (<see cref="AppSettings.CardPoolHover"/>) and whether the player's own Discover
    /// shows its pool by itself (<see cref="AppSettings.CardPoolOnDiscover"/>).
    /// </summary>
    public void SetCardPoolModes(CardPoolHover hover, bool onDiscover)
    {
        _cardPoolHover = hover;
        _cardPool.OnDiscover = onDiscover;
        ForgetHoverUnlessAllowed();
        _dirty = true;
    }

    /// <summary>
    /// Ctrl is held over the game (the overlay reads the key on its tick, false while it is hidden). In the "with Ctrl"
    /// mode the card under the mouse is read only while it is held: the first read follows at once, and letting go
    /// forgets the card, so the next publish drops its pool (the overlay keeps it a moment, OverlayViewModel.CardPool).
    /// </summary>
    public void SetCardPoolControl(bool held)
    {
        if (_cardPoolControl == held)
        {
            return;
        }

        _cardPoolControl = held;
        ForgetHoverUnlessAllowed();
        _dirty = true;
        if (HoverReadsWanted)
        {
            EnsureHoverThread();
            if (_hoverWake.CurrentCount == 0)
            {
                _hoverWake.Release();
            }
        }
    }

    /// <summary>A card read while the hover mode allowed it is not shown once it no longer does.</summary>
    private void ForgetHoverUnlessAllowed()
    {
        if (!HoverReadAllowed && _cardPool.SetHovered(null))
        {
            _dirty = true;
        }
    }

    /// <summary>
    /// Shows the pool of <paramref name="cardId"/> on the overlay until called with null - for hover over deck and
    /// hand rows. Generators without a known pool show nothing.
    /// </summary>
    public void ShowCardPool(string? cardId)
    {
        _cardPool.Request(cardId);
        _dirty = true;
    }

    /// <summary>Adds the current pool to a Constructed view; called while publishing.</summary>
    private ConstructedView WithCardPool(ConstructedView view, GameState game)
    {
        // Memory is read only when a hover can show something, and with Ctrl only while it is held (HoverReadsWanted).
        var engine = _cardPoolEnabled ? CardPoolEngineNow() : null;
        var context = CardPoolTracker.ContextOf(game, _cards);
        _cardPoolHoverPossible = _gameMemoryEnabled && engine is not null && _cardPoolHover != CardPoolHover.Off && HoverSupported
                                 && context.IsSupported && (_cardPool.HandHasPool(game, _cards) || HandHasMatchList(game));
        if (HoverReadsWanted)
        {
            EnsureHoverThread();
        }

        if (engine is null)
        {
            return view;
        }

        _cardPool.Engine = engine;
        PrefetchWiki(engine, game);
        try
        {
            // The hovered card in hand with a pool or a "this game" list; its related cards (tokens, cards it names) are
            // the card preview's, not a reason to open the panel (2026-11-26).
            var hovered = _cardPool.HoverCard(game, id => CardPoolTracker.Computed(engine.Build(id, context, PoolTrigger.Hover)) is not null
                                                          || MatchRuleOf(id) is not null);
            var pool = _cardPool.BuildView(game, _cards, hovered);
            // The hovered card's look back at this game, above its own pool; never over another card's pool (a Discover).
            var list = hovered is not null && (pool is null || pool.SourceCardId == hovered) && MatchRuleOf(hovered) is { } rule
                ? MatchLists.Build(hovered, rule, game, _constructed.Counters, _cards)
                : null;
            var picks = PicksOf(game, pool);
            // A Discover whose pool the catalog cannot answer shows only its pick hint, and nothing without one.
            pool = pool is { Uncomputed: not null } && picks is null ? null : pool;
            return view with { CardPool = pool, CardPoolAnchor = _cardPool.AnchorOf(game, pool), MatchList = list, DiscoverPicks = picks };
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            Diag.Error("Building the card pool failed", ex);
            return view;
        }
    }

    /// <summary>Whether a card in your hand looks back at this game (then the card under the mouse is worth reading).</summary>
    private bool HandHasMatchList(GameState game) =>
        game.Controlled(game.LocalPlayerId, "HAND").Any(card => card.CardId.Length > 0 && MatchRuleOf(card.CardId) is not null);

    /// <summary>
    /// The related cards of any card by id, from the card data and the pool catalog only (no game state), in the
    /// interface language, cost then name; empty when it has none or more than 12. Thread-safe, cached.
    /// </summary>
    public IReadOnlyList<MatchListRow> RelatedCardsOf(string cardId) =>
        cardId is { Length: > 0 } && RelatedOf(cardId) is { } list ? list.Rows : [];

    /// <summary>The related cards of a card (<see cref="RelatedCards"/>), cached; null when it has none.</summary>
    private MatchListView? RelatedOf(string cardId)
    {
        CardPoolCatalog catalog;
        lock (_cardPoolGate)
        {
            catalog = _cardPoolCatalog;
        }

        var cards = _cards;
        var language = Loc.Instance.Language;
        var cache = _related;
        if (cache is null || !ReferenceEquals(cache.Cards, cards) || !ReferenceEquals(cache.Catalog, catalog) || cache.Language != language)
        {
            cache = new RelatedCache(cards, catalog, language);
            _related = cache;
        }

        return cache.Lists.GetOrAdd(cardId, static (id, c) => RelatedCards.Of(id, c.Cards, c.Catalog), cache);
    }

    /// <summary>Related lists by card id, for one card data, catalog and interface language.</summary>
    private sealed record RelatedCache(CardDb Cards, CardPoolCatalog Catalog, string Language)
    {
        public System.Collections.Concurrent.ConcurrentDictionary<string, MatchListView?> Lists { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// The rule of a card, from its English text: the pool catalog's, or the card data's in an English client. Cached;
    /// cards whose text the catalog does not have (an uncollectible card in a non-English client) have none.
    /// </summary>
    private MatchRule? MatchRuleOf(string cardId) => _matchRules.GetOrAdd(cardId, static (id, self) =>
    {
        // A card known by its id (Ectoplasm) needs no English text.
        if (MatchLists.RuleOf(id) is { } byId)
        {
            return byId;
        }

        CardPoolCatalog catalog;
        lock (self._cardPoolGate)
        {
            catalog = self._cardPoolCatalog;
        }

        var english = catalog.Get(id) is { } known ? (known.Text, known.Name)
            : self._cards.Locale.StartsWith("en", StringComparison.OrdinalIgnoreCase) && self._cards.Get(id) is { } card ? (card.Text, card.Name)
            : (Text: string.Empty, Name: string.Empty);
        return english.Text.Length == 0 ? null : MatchLists.Parse(english.Text, english.Name);
    }, this);

    /// <summary>
    /// The pick hint while the player's own choice is open and its pool is up (computed or not): the API's numbers and,
    /// beside them or alone, Hearthpulse's own rows (<see cref="DiscoverPicksView.Own"/>), from memory: the first publish
    /// of a choice starts loading them, so a choice never waits on the server. Null outside a choice, in other formats
    /// and when neither has numbers for the offered cards.
    /// </summary>
    private DiscoverPicksView? PicksOf(GameState game, CardPoolView? pool)
    {
        if (pool?.Trigger != PoolTrigger.Choice || _discoverPicks is not { } source || _cardPool.OpenChoice is not { } open
            || DiscoverPicks.FormatOf(game.FormatType) is not { } format)
        {
            return null;
        }

        var external = source.TryGet(format, open.Source, _cards) is { } choices ? DiscoverPicks.Build(choices, open.Source, open.Offered, _cards) : null;
        var (own, slice) = source.TryGetOwn(format, open.Source, open.Offered);
        return DiscoverPicks.WithOwn(external, open.Source, own, slice);
    }

    private CardPoolEngine? CardPoolEngineNow()
    {
        lock (_cardPoolGate)
        {
            var inputs = (_cardPoolCatalog, _cards, _constructed.Meta);
            if (_cardPoolCatalog.Count == 0)
            {
                return null;
            }

            if (_cardPoolInputs is not { } previous || !ReferenceEquals(previous.Catalog, inputs.Item1)
                || !ReferenceEquals(previous.Cards, inputs.Item2) || !ReferenceEquals(previous.Meta, inputs.Item3)
                || _cardPool.Engine is null)
            {
                _cardPoolInputs = inputs;
                _cardPool.Engine = new CardPoolEngine(_cardPoolCatalog.WithRaces(_cards), _cards, CardPoolEngine.MetaGames(_constructed.Meta, _cards), _cardPoolWiki);
            }

            return _cardPool.Engine;
        }
    }

    /// <summary>Asks for the wiki pools of the deck's generators once per deck, so they are on disk before they are played.</summary>
    private void PrefetchWiki(CardPoolEngine engine, GameState game)
    {
        if (_cardPoolWiki is not { } wiki || _constructed.Deck is not { } deck || ReferenceEquals(deck, _wikiPrefetched) || game.FormatType != "FT_STANDARD")
        {
            return;
        }

        _wikiPrefetched = deck;
        foreach (var dbfId in deck.Cards.Keys)
        {
            if (_cards.Get(dbfId)?.Id is { } id && engine.Parse(id).Status is PoolParseStatus.Pool or PoolParseStatus.Uncomputed)
            {
                wiki.Request(id);
            }
        }
    }

    // The card under the mouse is read from game memory on its own thread: the log thread must never wait on it.
    // It runs only while a pool can be shown and ends on its own (after HoverIdle without a read); the next publish or
    // Ctrl press that wants it starts it again.
    private void EnsureHoverThread()
    {
        lock (_cardPoolGate)
        {
            if (_hoverThread is { IsAlive: true } || !HoverThreadEnabled)
            {
                return;
            }

            _hoverThread = new Thread(HoverLoop) { IsBackground = true, Name = "Hearthpulse card hover" };
            _hoverThread.Start();
        }
    }

    private void HoverLoop()
    {
        var idleSince = DateTime.UtcNow;
        while (true)
        {
            var now = DateTime.UtcNow;
            try
            {
                if (ReadHover())
                {
                    idleSince = now;
                }
                else if (now - idleSince > HoverIdle)
                {
                    break;
                }
            }
            catch (Exception ex)
            {
                Diag.Error("Reading the card under the mouse failed", ex);
                Thread.Sleep(TimeSpan.FromSeconds(5));
            }

            _hoverWake.Wait(HoverInterval);
        }

        lock (_cardPoolGate)
        {
            _hoverThread = null;
        }
    }

    /// <summary>
    /// One read of the card under the mouse when the hover may read it now (<see cref="HoverReadsWanted"/>) during a
    /// Constructed game; otherwise nothing is read and the card is forgotten.
    /// </summary>
    /// <returns>Whether the card was read.</returns>
    internal bool ReadHover()
    {
        var read = HoverReadsWanted && Current.Constructed is not null;
        var hovered = read ? (HoverReader ?? ReadHoveredFromGame)() : null;
        // Ctrl may have come up while the game was read: that card is not shown. Nor when reading the client was turned off
        // meanwhile: the switch sets its flag before it forgets the card, so checking after this one closes the race.
        if (_cardPool.SetHovered(HoverReadAllowed ? hovered : null))
        {
            _dirty = true;
        }

        if (!_gameMemoryEnabled && _cardPool.SetHovered(null))
        {
            _dirty = true;
        }

        return read;
    }

    /// <summary>
    /// The card under the mouse from game memory: attaching is MemoryPoller's job, so only once it is done, and never with
    /// reading the client off (<see cref="CanReadClient"/>).
    /// </summary>
    private string? ReadHoveredFromGame() => CanReadClient ? _memory.GetHoveredCardId() : null;
}

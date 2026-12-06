#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The player's collection on the own deck page (docs/collection.md, "In the interface"): the deck's build label and
/// the collection's status line. The collection stays on this machine: nothing here hands it to a client that talks
/// to the network.
/// </summary>
public sealed partial class MainViewModel
{
    private CardCollection? _collection;
    private bool _collectionReadable = HearthstoneMemory.IsSupported;

    /// <summary>
    /// Whether this system can read the collection from the game client at all (Windows). The host leaves the default;
    /// a test sets it to see the other system's empty state.
    /// </summary>
    public bool CollectionReadable
    {
        get => _collectionReadable;
        set
        {
            if (Set(ref _collectionReadable, value))
            {
                RaiseCollectionStatus();
            }
        }
    }

    /// <summary>
    /// This system can read the client, but reading it is turned off (Settings → Data): the texts say so and where to
    /// turn it back on, instead of waiting for a read that will not come.
    /// </summary>
    private bool CollectionReadOff => _collectionReadable && !Settings.ReadGameMemory;

    /// <summary>The known collection is a saved one: not read from the game client that is running now.</summary>
    public bool CollectionSaved => _collection is { Confirmed: false };

    /// <summary>
    /// Where the collection's numbers come from and of what time, or why there are none: read from the game today at
    /// 14:05; a saved collection of a date; none yet; not read; a system without the read; reading the client off.
    /// </summary>
    public string CollectionStatus
    {
        get
        {
            if (_collection is not { } collection)
            {
                return Loc.T(!_collectionReadable ? "Collection.Status.Unsupported" : CollectionReadOff ? "Collection.Status.Off"
                    : HearthstoneRunning ? "Collection.Status.NotRead" : "Collection.Status.None");
            }

            var read = collection.ReadAt.Kind == DateTimeKind.Local ? collection.ReadAt : DateTime.SpecifyKind(collection.ReadAt, DateTimeKind.Utc).ToLocalTime();
            if (collection.Confirmed)
            {
                return Loc.F("Collection.Status.Confirmed", Loc.F(read.Date == DateTime.Today ? "Collection.When.Today" : "Collection.When.Date", read));
            }

            // A saved collection is always named with its full date: it is "as of then", whoever's it was.
            return Loc.F(
                !_collectionReadable ? "Collection.Status.SavedUnsupported" : CollectionReadOff ? "Collection.Status.SavedOff"
                : HearthstoneRunning ? "Collection.Status.SavedNotRead" : "Collection.Status.Saved",
                Loc.F("Collection.When.Date", read));
        }
    }

    /// <summary>
    /// The newest known collection, from the host on the UI thread (it listens to <c>GameSession.CollectionChanged</c>,
    /// which is raised on another thread, and reads <c>GameSession.Collection</c> after dispatching). Null: none known.
    /// <paramref name="readFailing"/>: the running client gave no collection to several reads in a row
    /// (<c>GameSession.CollectionReadFailing</c>).
    /// </summary>
    public void SetCollection(CardCollection? collection, bool readFailing = false)
    {
        SetReadFailing(ref _collectionReadFailing, readFailing);
        if (ReferenceEquals(_collection, collection))
        {
            return;
        }

        _collection = collection;
        RaiseCollectionStatus();
        Raise(nameof(CollectionSaved));
        CollectionPageInputsChanged();
    }

    /// <summary>
    /// Opens the deck page on a deck the history does not have (the UI render check: the collection block on a made-up
    /// deck). It stays open through rebuilds of the deck list (new stats, a history read) until the page is closed.
    /// </summary>
    internal void OpenSampleDeck(Hearthpulse.Core.Stats.DeckFamily deck)
    {
        _sampleDeck = deck;
        OpenDeckPage(deck.Key);
    }

    /// <summary>The collection block of the own deck page for a deck code (null or empty: a deck known by its name only).</summary>
    internal DeckCollectionView DeckCollectionFor(string? deckCode)
    {
        var status = CollectionStatus;
        if (_collection is not { } collection)
        {
            return new DeckCollectionView(status, null, string.Empty);
        }

        var cost = DeckCost.For(DeckString.TryDecode(deckCode ?? string.Empty), collection, _cards);
        return DeckBuildViews.Of(cost, _cards) is { } build
            ? new DeckCollectionView(status, build, string.Empty)
            : new DeckCollectionView(status, null, Loc.T(DeckGapText(cost)));
    }

    /// <summary>Why a deck has no label, by what the deck cost says is missing to tell (<see cref="DeckCost.Gap"/>).</summary>
    internal static string DeckGapText(DeckCost cost) => (cost.State, cost.Gap) switch
    {
        (DeckBuild.Unknown, DeckCostGap.EmptyDeck) => "Collection.Deck.NoCode",
        (DeckBuild.Unknown, DeckCostGap.NoCardData) => "Collection.Deck.NoCardData",
        (DeckBuild.Unknown, DeckCostGap.UnknownCard) => "Collection.Deck.UnknownCards",
        (DeckBuild.Unknown, DeckCostGap.UnknownRarity) => "Collection.Deck.UnknownRarity",
        (DeckBuild.Unknown, DeckCostGap.UnreadableSideboard) => "Collection.Deck.UnreadableSideboard",
        // No gap named, or a state whose numbers are missing: nothing more precise can be said.
        _ => "Collection.Deck.Unpriced",
    };

    /// <summary>The Hearthstone client started or closed, or the system's ability changed: the status line names another next step.</summary>
    private void RaiseCollectionStatus()
    {
        Raise(nameof(CollectionStatus));
        _deckPage?.RefreshCollection();
        RaiseCollectionPageStatus();
    }

    /// <summary>The card data changed: every price was made from the old one.</summary>
    private void OnCollectionCardsChanged()
    {
        _deckPage?.RefreshCollection();
        CollectionPageInputsChanged();
    }
}

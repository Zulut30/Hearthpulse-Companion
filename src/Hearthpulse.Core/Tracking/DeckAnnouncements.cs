using System.Globalization;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Logix.Logs;
using Logix.Power;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// The deck of the player's games as Decks.log tells it: the client lists the collection's decks at log-in ("Deck
/// Contents Received:") and names the one it starts a game with ("Finding Game With Deck:", "Starting Arena Game With
/// Deck:"). Some games come without a word (a Tavern Brawl that deals the deck, a reconnect): the last named deck is then
/// only a guess, kept while the cards the player draws agree with it (<see cref="Agrees"/>).
/// </summary>
internal sealed class DeckAnnouncements
{
    /// <summary>Drawn cards the deck does not hold before a guess is dropped: one may be a card the client shows under another id.</summary>
    private const int StrangersToDrop = 2;

    private readonly Dictionary<long, string> _collection = [];
    private bool _naming;
    private string _name = string.Empty;
    private long _id;
    private TimeSpan? _namedAt;

    /// <summary>The deck named last; null before any.</summary>
    public DeckDefinition? Last { get; private set; }

    /// <summary>A line of Decks.log.</summary>
    public void Feed(string line)
    {
        if (DecksLog.DecksContent(line) is not { } content)
        {
            return;
        }

        if (content.StartsWith("### ", StringComparison.Ordinal))
        {
            _name = content[4..].Trim();
        }
        else if (content.StartsWith("# Deck ID: ", StringComparison.Ordinal))
        {
            _ = long.TryParse(content.AsSpan(11), CultureInfo.InvariantCulture, out _id);
        }
        else if (content.EndsWith(':'))
        {
            _naming = content.EndsWith("With Deck:", StringComparison.Ordinal);
            _name = string.Empty;
            _id = 0;
        }
        else if (!content.StartsWith('#'))
        {
            Deck(content, TimeOf(line));
            _name = string.Empty;
            _id = 0;
        }
    }

    /// <summary>
    /// The deck for the game that starts now, and whether the client named it for this very game: at most
    /// <see cref="DeckRecords.MaxQueue"/> before and for no game since. Otherwise it is a guess.
    /// </summary>
    public (DeckDefinition? Deck, bool Named) Take(DateTime gameStart)
    {
        var named = _namedAt is { } at && Since(at, gameStart.TimeOfDay) <= DeckRecords.MaxQueue;
        _namedAt = null;
        return (Last, named);
    }

    /// <summary>A game that started then was played already: a deck named for it is not named for the next one.</summary>
    public void Played(DateTime gameStart)
    {
        if (_namedAt is { } at && Since(at, gameStart.TimeOfDay) <= DeckRecords.MaxQueue)
        {
            _namedAt = null;
        }
    }

    /// <summary>
    /// A guessed deck goes with the game: its class is the player's, and the cards that left the player's starting deck
    /// are its cards.
    /// </summary>
    public static bool Agrees(DeckDefinition deck, GameState game, CardDb cards)
    {
        if (!GameRecords.DeckFits(deck, GameRecords.StartingHero(game, game.LocalPlayerEntity, cards).Class, cards))
        {
            return false;
        }

        HashSet<string>? strangers = null;
        foreach (var entity in game.Entities.Values)
        {
            if (entity.IsOriginalDeckCard && !entity.InDeck && entity.InitialController == game.LocalPlayerId
                && cards.Get(entity.FirstCardId) is { } card && !deck.Cards.ContainsKey(card.DbfId))
            {
                (strangers ??= new HashSet<string>(StringComparer.Ordinal)).Add(card.Id);
            }
        }

        return strangers is null || strangers.Count < StrangersToDrop;
    }

    private void Deck(string code, TimeSpan? at)
    {
        if (!_naming)
        {
            if (_id != 0 && _name.Length > 0)
            {
                _collection[_id] = _name;
            }

            return;
        }

        _naming = false;
        var name = _name.Length > 0 ? _name : _collection.GetValueOrDefault(_id, string.Empty);
        if (DeckString.TryDecode(code, name, _id) is { } deck)
        {
            Last = deck;
            _namedAt = at;
        }
    }

    private static TimeSpan Since(TimeSpan earlier, TimeSpan later) =>
        later >= earlier ? later - earlier : later - earlier + TimeSpan.FromDays(1);

    /// <summary>The time of day of a line ("I 12:21:51.2461640 ...").</summary>
    private static TimeSpan? TimeOf(string line)
    {
        var parts = line.Split(' ', 3);
        return parts.Length == 3 && TimeSpan.TryParse(parts[1], CultureInfo.InvariantCulture, out var time) ? time : null;
    }
}

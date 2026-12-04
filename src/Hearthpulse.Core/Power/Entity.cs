using System.Globalization;

namespace Hearthpulse.Core.Power;

/// <summary>An entity from the Power.log stream: a card, hero, player or the game itself.</summary>
public sealed class Entity
{
    private readonly Dictionary<string, string> _tags = new(StringComparer.Ordinal);

    public Entity(int id)
    {
        Id = id;
    }

    public int Id { get; }

    public string CardId
    {
        get => _cardId;
        internal set
        {
            _cardId = value;
            if (FirstCardId.Length == 0)
            {
                FirstCardId = value;
            }
        }
    }

    private string _cardId = string.Empty;

    /// <summary>
    /// The first card id the entity showed: for a deck card, the card it was drawn as, even after it transformed in hand
    /// (CHANGE_ENTITY, e.g. a Corrupt or Forge upgrade).
    /// </summary>
    public string FirstCardId { get; private set; } = string.Empty;

    /// <summary>Localised name as printed by the client, when known.</summary>
    public string Name { get; internal set; } = string.Empty;

    public IReadOnlyDictionary<string, string> Tags => _tags;

    public string Zone => GetString(GameTag.Zone);

    public int Controller => GetInt(GameTag.Controller);

    public string CardType => GetString(GameTag.CardType);

    public int ZonePosition => GetInt(GameTag.ZonePosition);

    public bool IsMinion => CardType == "MINION";

    public bool IsHero => CardType == "HERO";

    public bool InPlay => Zone == "PLAY";

    public bool InHand => Zone == "HAND";

    public bool InDeck => Zone == "DECK";

    public int Attack => GetInt(GameTag.Atk);

    public int Health => GetInt(GameTag.Health) - GetInt(GameTag.Damage);

    // Tracking metadata, maintained by GameState.
    public int CreatedTurn { get; internal set; }

    public string InitialZone { get; internal set; } = string.Empty;

    public int InitialController { get; internal set; }

    public int EnteredHandTurn { get; internal set; } = -1;

    /// <summary>
    /// True when the card last entered the hand as part of its controller's opening hand (the deal, the Coin, a mulligan
    /// replacement). Real logs set TURN to 1 before the deal, so <see cref="EnteredHandTurn"/> alone cannot tell.
    /// </summary>
    public bool EnteredOpeningHand { get; internal set; }

    public int LeftHandTurn { get; internal set; } = -1;

    /// <summary>
    /// The turn the card last came into play (created there, played, summoned, returned to the board). A Rush minion's
    /// first turn: real logs leave it not EXHAUSTED, yet it can attack only minions.
    /// </summary>
    public int EnteredPlayTurn { get; internal set; } = -1;

    public bool Mulliganed { get; internal set; }

    public bool WasRevealed { get; internal set; }

    /// <summary>
    /// True after HIDE_ENTITY until the card is shown again: the client shows a card back, and <see cref="CardId"/> is
    /// only what an earlier reveal left behind (an opponent's Start of Game card shown from the deck, then drawn).
    /// </summary>
    public bool HiddenAgain { get; internal set; }

    /// <summary>
    /// True while the tag lines of the entity's SHOW_ENTITY or CHANGE_ENTITY are read: a tag still to come can change what
    /// the card is (an opponent's quest gets QUEST=1 after ZONE=SECRET). <see cref="IPowerListener.OnEntityRevealed"/>
    /// follows with all of them in.
    /// </summary>
    public bool Revealing { get; internal set; }

    /// <summary>True once a <c>FULL_ENTITY - Creating</c> line created it (not only a reference to its id).</summary>
    internal bool Announced { get; set; }

    /// <summary>Created under an id an earlier card of this game had (handed out again after a rewind).</summary>
    internal bool ReusesId { get; set; }

    /// <summary>True when the card was part of the starting deck (not generated mid-game).</summary>
    public bool IsOriginalDeckCard =>
        CreatedTurn == 0
        && (InitialZone is "DECK" or "HAND")
        && GetInt(GameTag.Creator) == 0
        && CardId != "GAME_005";

    public int GetInt(string tag)
    {
        if (!_tags.TryGetValue(tag, out var value))
        {
            return 0;
        }

        return int.TryParse(value, CultureInfo.InvariantCulture, out var result) ? result : GameTag.EnumValue(tag, value);
    }

    public string GetString(string tag) => _tags.TryGetValue(tag, out var value) ? value : string.Empty;

    public bool Has(string tag) => GetInt(tag) != 0;

    internal string SetTag(string tag, string value)
    {
        var previous = GetString(tag);
        _tags[tag] = value;
        return previous;
    }

    public override string ToString() => $"#{Id} {CardId} {Name} [{Zone}] c={Controller}";
}

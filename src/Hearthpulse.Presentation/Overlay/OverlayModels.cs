using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <param name="Changed">The card's count moved in the latest deck change (drawn, returned, shuffled in): the row flashes once.</param>
public sealed record DeckTile(string CardId, string Name, int Cost, string Count, bool ShowCount, bool Empty, string Rarity, string Chance, bool Created, bool Changed = false) : IImmutableView
{
    /// <summary>Legendary rows draw the name and the star in the legendary colour.</summary>
    public bool Legendary => Rarity == "LEGENDARY";
}

public sealed record PlayedTile(string CardId, string Name, int Cost, string Count, string Turn, bool Created) : IImmutableView;

/// <summary>
/// A tavern tier shield of the minion pool (the hub "bg-hub" on its Library tab), a toggle: <see cref="IsSelected"/> while the
/// list shows the tier (any number are), <see cref="IsCurrent"/> the player's own ("yours" under it), <see cref="Locked"/> a
/// tier this lobby does not reach (tier 7 without it): faded, its minions still browsable.
/// </summary>
public sealed record TierButton(int Tier, bool IsCurrent, bool IsSelected, bool Locked) : IImmutableView
{
    /// <summary>The tab in words ("Tier 3"), for UI Automation.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>"Tier 3, yours" or "Tier 7 isn't in this lobby"; empty for the other tabs.</summary>
    public string Tip { get; init; } = string.Empty;
}

/// <summary>One fight with an opponent on the leaderboard popup: its result ("Win", "Loss", "Tie") as a coloured dot.</summary>
public sealed record CombatDot(string Result) : IImmutableView;

/// <summary>The tier medal above one hero portrait during hero selection (design section 2): the letter and the number, nothing else.</summary>
/// <param name="Tier">S to D; empty without numbers.</param>
/// <param name="Place">The average place, lobby-adjusted once four tribes are known ("3.62"); "no data" without numbers.</param>
public sealed record HeroPickCard(string CardId, string Name, string Tier, string Place, bool Recommended, bool HasMeta) : IImmutableView
{
    /// <summary>
    /// The medal's tooltip: the place in this lobby and overall, the player's own results, the comps the lobby allows,
    /// what the tier letters mean, how often players pick the hero and where the numbers come from.
    /// </summary>
    public string TierTip { get; init; } = string.Empty;
}

/// <summary>Compact stats badge drawn above one trinket during a trinket choice.</summary>
/// <param name="Note">"no data" for a trinket without numbers; empty otherwise (its pick rate is in <see cref="TierTip"/>).</param>
public sealed record TrinketBadge(string CardId, string Name, string Tier, string Place, string Note, bool Recommended, bool HasMeta) : IImmutableView
{
    /// <summary>
    /// What the tier letters mean, how often players pick the trinket and where the numbers come from: the source, its
    /// date and the sample (a lower bound is said to be one), in the tier badge's tooltip.
    /// </summary>
    public string TierTip { get; init; } = string.Empty;

    /// <summary>The date of the numbers ("data from 15 Nov") while they are late (<see cref="Delay"/>); empty otherwise.</summary>
    public string Updated { get; init; } = string.Empty;

    /// <summary>
    /// "update delayed" while the data API's collector of these numbers is late, else empty: a warning line of its own
    /// under <see cref="Updated"/>, so the narrow badge never cuts it off.
    /// </summary>
    public string Delay { get; init; } = string.Empty;
}

/// <summary>
/// One Discover option slot, above its card: rank among the options, community average placement around this
/// turn, the advisor's reasons and the Dark Gift it carries. <see cref="Rank"/> is 0 when pick suggestions are not
/// "Mark the best" (no ranking is shown then). No tavern tier: the game shows it on the card.
/// </summary>
public sealed record DiscoverBadge(int Rank, string Label, string Gift, string Placement, string PlacementNote, bool Best, bool HasData) : IImmutableView;

/// <summary>
/// One group of the minion pool: a tribe's minions under its glyph (<see cref="Tribe"/>, ALL for minions of every
/// tribe), or the neutral minions and the tavern spells without one.
/// </summary>
public sealed record BrowserGroup(string Title, IReadOnlyList<BrowserCard> Cards) : IImmutableView
{
    /// <summary>The tribe key the group's glyph is drawn from; empty for neutral minions and tavern spells.</summary>
    public string Tribe { get; init; } = string.Empty;

    public bool HasTribe => Tribe.Length > 0;

    /// <summary>The player's pinned minions, on top of the list whatever the tier: the band carries the pin glyph.</summary>
    public bool Pinned { get; init; }
}

/// <summary>A minion or tavern spell of the Library: name and card id (the card shows on hover), and a minion's pin.</summary>
public sealed record BrowserCard(string CardId, string Name) : IImmutableView
{
    /// <summary>A minion, which has a pin button; tavern spells have none.</summary>
    public bool CanPin { get; init; }

    /// <summary>The player pinned it: listed on top of the Library and marked in the tavern.</summary>
    public bool Pinned { get; init; }

    /// <summary>Its tavern tier, shown in the pinned group and while several tiers are listed; 0 otherwise.</summary>
    public int Tier { get; init; }

    /// <summary><see cref="Tier"/> is shown.</summary>
    public bool ShowsTier => Tier > 0;

    /// <summary>"Pin" or "Unpin" with its name: the pin button's tooltip and automation name.</summary>
    public string PinTip { get; init; } = string.Empty;

    /// <summary>The pin button's glyph: filled when pinned, outlined otherwise (the strategies' pin).</summary>
    public string PinGlyph => Pinned ? "\U000F0403" : "\U000F0931";
}

/// <summary>
/// One minion of an opponent's last seen board in the leaderboard popup, drawn as the game draws it on the board by its
/// <see cref="Face"/> (<see cref="TokenGeometry"/>): the portrait in its frame, gold when golden, its attack and health
/// (green above the card's base), its tavern tier (the card's, 0 when unknown), each keyword it had when the board was seen
/// as that keyword's own effect and the card's printed Deathrattle. No card text.
/// </summary>
public sealed record LobbyMinion(string CardId, string Name, int Attack, int Health, bool Golden, int Tier) : IImmutableView
{
    /// <summary>An empty token slot of <see cref="LobbyPopup.Slots"/>: not drawn.</summary>
    public static LobbyMinion None { get; } = new(string.Empty, string.Empty, 0, 0, false, 0);

    /// <summary>A minion of the board, not an empty slot.</summary>
    public bool Shown => CardId.Length > 0;

    /// <summary>The keywords the minion had when its board was seen, GameTag names of <see cref="BgIconSet.Keywords"/>.</summary>
    public IReadOnlyList<string> Keywords { get; init; } = [];

    /// <summary>What the token draws: the keywords as marks, the base stats and printed Deathrattle from the card data.</summary>
    public Hearthpulse.Core.Battlegrounds.MinionFace Face { get; init; } = Hearthpulse.Core.Battlegrounds.MinionFace.None;

    public bool HasTier => Tier > 0;

    /// <summary>Attack as the token's gem writes it, short from 1000 (<see cref="StatNumber.Short"/>); the whole number is in <see cref="Spoken"/>.</summary>
    public string AttackText => StatNumber.Short(Attack);

    public string HealthText => StatNumber.Short(Health);

    public bool Taunt => Has("TAUNT");

    public bool DivineShield => Has("DIVINE_SHIELD");

    /// <summary>Two gusts a side; <see cref="Windfury"/>'s one gives way to them.</summary>
    public bool MegaWindfury => Has("MEGA_WINDFURY");

    public bool Windfury => !MegaWindfury && Has("WINDFURY");

    public bool Reborn => Has("REBORN");

    public bool Poisonous => Has("POISONOUS");

    /// <summary>The poison vial, as Poisonous's; a minion that is Poisonous as well shows that one.</summary>
    public bool Venomous => !Poisonous && Has("VENOMOUS");

    public bool Stealth => Has("STEALTH");

    /// <summary>The token in words for UI Automation: "Golden Murloc, 4/4, Taunt, Divine Shield, Deathrattle".</summary>
    public string Spoken => string.Join(", ", new[]
    {
        Golden ? Hearthpulse.Core.Localization.Loc.F("Overlay.BgLeaderboard.Golden", Name) : Name,
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Attack}/{Health}"),
    }.Concat(Keywords.Select(k => BgIconSet.Name("keyword", k)))
     .Concat(Face.Has(Hearthpulse.Core.Battlegrounds.FaceMarks.Deathrattle) ? [Hearthpulse.Core.Localization.Loc.T("Match.Keyword.DEATHRATTLE")] : []));

    private bool Has(string keyword) => Keywords.Contains(keyword, StringComparer.Ordinal);
}

/// <summary>
/// A chip of the minion pool's tribe filter: a lobby tribe with its glyph and plural name ("Beasts"), or "All tribes"
/// with an empty <see cref="Key"/>; a toggle, <see cref="Selected"/> while the pool's filter has the tribe (any number of
/// them), or for "All tribes" while it has none.
/// </summary>
public sealed record TribeChip(string Key, string Name, bool Selected) : IImmutableView;

/// <summary>
/// A minion tribe in words (every main tribe and the Library's tribe names): <see cref="Name"/> as the game names
/// one minion, <see cref="Plural"/> for a count of them ("Murlocs: 3"). No glyph: the tribe is always written out.
/// </summary>
public sealed record TribeIcon(string Key, string Name, string Plural) : IImmutableView;

/// <summary>
/// The opponent under the mouse on the leaderboard ("lobby-popup"): what the game's leaderboard shows (place, health,
/// next opponent, out) and what the player's own fights with them revealed - the last one, the board last seen and how
/// long ago, its main tribe. Triples are left to the game's own popup. <see cref="Summary"/> is the header in words
/// ("Place 4 · 32 HP") for UI Automation; the popup draws <see cref="Place"/>, <see cref="Health"/>, <see cref="Armor"/>
/// and <see cref="Tier"/> as numbers.
/// </summary>
public sealed record LobbyPopup(
    string HeroCardId,
    string HeroName,
    string Summary,
    bool NextOpponent,
    bool Dead,
    IReadOnlyList<LobbyMinion> Board) : IImmutableView
{
    /// <summary>The most minions a board holds: the popup has this many token slots.</summary>
    public const int SlotCount = 7;

    /// <summary>The leaderboard place, 0 when not known.</summary>
    public int Place { get; init; }

    /// <summary>The tavern tier the leaderboard shows, 0 before it is read.</summary>
    public int Tier { get; init; }

    public bool HasTier => Tier > 0;

    /// <summary>"Out · place 7" for a player who is out (just "Out" with no place); empty while in.</summary>
    public string OutText { get; init; } = string.Empty;

    /// <summary>Health and armor are shown while the player is in; out, the place stands in for them.</summary>
    public bool Alive => !Dead;

    /// <summary>
    /// <see cref="Board"/> in <see cref="SlotCount"/> fixed slots, <see cref="LobbyMinion.None"/> past its end: the panel keeps
    /// one token per slot and only rebinds it when another opponent is hovered.
    /// </summary>
    public IReadOnlyList<LobbyMinion> Slots => Board.Take(SlotCount).Concat(Enumerable.Repeat(LobbyMinion.None, SlotCount)).Take(SlotCount).ToArray();

    public int Health { get; init; }

    public int Armor { get; init; }

    public bool HasPlace => Place > 0;

    /// <summary>First place: its circle has the gold of the first.</summary>
    public bool FirstPlace => Place == 1;

    public bool HasArmor => Armor > 0;

    /// <summary>Ten health or less while still in: drawn in the danger colour, as on the lobby panels.</summary>
    public bool LowHealth => !Dead && Health <= 10;

    /// <summary>The main tribe of the board last seen (a <c>Races.ById</c> name) for its icon; empty with <see cref="Tribe"/>.</summary>
    public string TribeKey { get; init; } = string.Empty;

    /// <summary>The board was seen three turns ago or earlier: its tokens fade.</summary>
    public bool Stale { get; init; }

    /// <summary>The player's last fight with this opponent, from the player's side ("won, dealt 6"); empty before the first one.</summary>
    public string LastResult { get; init; } = string.Empty;

    /// <summary>Win, Loss or Tie of <see cref="LastResult"/> (the player's result), colouring it; empty with it.</summary>
    public string ResultKey { get; init; } = string.Empty;

    /// <summary>Every fight with this opponent so far, oldest first; shown once there are two or more.</summary>
    public IReadOnlyList<CombatDot> History { get; init; } = [];

    /// <summary>"Board seen 2 turns ago"; empty before a board was seen.</summary>
    public string LastSeen { get; init; } = string.Empty;

    /// <summary>The tribe most of the last seen board has ("Elementals: 2 of 6"); empty when no tribe has two minions.</summary>
    public string Tribe { get; init; } = string.Empty;

    /// <summary>In place of the board: "Board not seen yet" or "No minions on the board"; empty when there is a board.</summary>
    public string BoardNote { get; init; } = string.Empty;

    public bool HasFight => LastResult.Length > 0;
}

/// <param name="Last">The player's last fight with this opponent from the player's side ("Won, +6"); empty for the player's own row and before a fight.</param>
/// <param name="LastKey">Win, Loss or Tie of <paramref name="Last"/>, colouring it.</param>
public sealed record LobbyRow(
    int Place,
    string HeroCardId,
    string Name,
    int Health,
    int Tier,
    int Triples,
    string Last,
    string LastKey,
    bool Next,
    bool Dead,
    bool You) : IImmutableView
{
    /// <summary>The tribe most of the last seen board has (see <c>OverlayViewModel.MainTribe</c>); null before a board was seen.</summary>
    public TribeIcon? Tribe { get; init; }

    /// <summary>How many minions of <see cref="Tribe"/> that board had.</summary>
    public int TribeCount { get; init; }

    /// <summary>How many minions that board had.</summary>
    public int BoardCount { get; init; }

    /// <summary>Ten health or less while still in: drawn in the danger colour.</summary>
    public bool LowHealth => !Dead && Health <= 10;
}

/// <summary>
/// The badge beside one leaderboard tile (design section 3), from that player's <see cref="LobbyRow"/>: the tavern tier
/// shield and, once a board was seen and a tribe has two minions on it, that tribe's medallion (<see cref="TribeKey"/>;
/// <see cref="Tribe"/> says it in words, "Quilboar: 4 of 7", for UI Automation). <see cref="Stale"/>: that board was seen
/// three turns ago or earlier. <see cref="Left"/>, <see cref="Top"/> and <see cref="Height"/> are the strip beside the tile
/// in overlay units (<see cref="LeaderboardGeometry"/>); the badge centres on it.
/// </summary>
public sealed record BgBadge(int Place, double Left, double Top, double Height, int Tier, string TribeKey, string Tribe, bool Stale) : IImmutableView
{
    public bool HasTribe => TribeKey.Length > 0;
}

public sealed record PlaceChip(int Place, bool Top) : IImmutableView;

/// <summary>One counter chip in the overlay: value, optional progress toward a goal, and the cards for its tooltip.</summary>
public sealed record CounterChip(string Id, string Title, string Value, double Progress, bool HasProgress, string? IconCardId, string Tooltip, bool Expanded, IReadOnlyList<string> Details) : IImmutableView
{
    /// <summary>Goals of up to this many steps are drawn as segments; longer ones as a bar.</summary>
    private const int MaxSegments = 10;

    /// <summary>Tooltip lists stop here and say how many more there are.</summary>
    private const int MaxCards = 8;

    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// The chip names itself next to its art. A Battlegrounds chip is art and number alone unless its art is missing or
    /// shared with another chip in the row (<see cref="WithTitles"/>); the tooltip and the accessible name always carry it.
    /// </summary>
    public bool ShowsTitle { get; init; } = true;

    /// <summary>The goal in steps, done ones first ("1/4": one lit of four); empty when the goal is drawn as a bar or there is none.</summary>
    public IReadOnlyList<bool> Segments { get; init; } = [];

    /// <summary>The parts of the goal, marked done or not (C'Thun's abilities).</summary>
    public IReadOnlyList<CounterTipCard> Parts { get; init; } = [];

    /// <summary>What was counted.</summary>
    public IReadOnlyList<CounterTipCard> Counted { get; init; } = [];

    /// <summary>"+3 more" under a cut list of counted cards, or empty.</summary>
    public string MoreCounted { get; init; } = string.Empty;

    /// <summary>The player's cards that need the count.</summary>
    public IReadOnlyList<CounterTipCard> Related { get; init; } = [];

    public string MoreRelated { get; init; } = string.Empty;

    public bool HasBar => HasProgress && Segments.Count == 0;

    /// <summary>
    /// Value equality that also compares the lists (a record compares them by reference). The overlay builds new chips
    /// on every snapshot; equal content must not count as a change, or every counter chip is rebuilt ten times a second.
    /// </summary>
    public bool Equals(CounterChip? other) =>
        ReferenceEquals(this, other)
        || (other is not null
            && Id == other.Id && Title == other.Title && Value == other.Value && Progress.Equals(other.Progress)
            && HasProgress == other.HasProgress && IconCardId == other.IconCardId && Tooltip == other.Tooltip
            && Expanded == other.Expanded && Description == other.Description && ShowsTitle == other.ShowsTitle
            && MoreCounted == other.MoreCounted && MoreRelated == other.MoreRelated
            && Details.SequenceEqual(other.Details) && Segments.SequenceEqual(other.Segments)
            && Parts.SequenceEqual(other.Parts) && Counted.SequenceEqual(other.Counted) && Related.SequenceEqual(other.Related));

    public override int GetHashCode() => HashCode.Combine(Id, Value, Progress, Expanded, Tooltip);

    public static CounterChip From(Hearthpulse.Core.Tracking.Counters.CounterView c, bool expanded)
    {
        var segments = c is { Goal: > 0 and <= MaxSegments, Progress: { } progress }
            ? Enumerable.Range(0, c.Goal.Value).Select(i => i < Math.Round(progress * c.Goal.Value)).ToList()
            : [];
        var hasCards = c.Parts.Count + c.Counted.Count + c.RelatedCards.Count > 0;
        return new CounterChip(
            c.Id,
            c.Title,
            c.Value,
            c.Progress ?? 0,
            c.Progress is not null,
            c.IconCardId,
            c.Details.Count == 0 ? c.Description : c.Description + Environment.NewLine + string.Join(Environment.NewLine, c.Details),
            expanded && (c.Details.Count > 0 || hasCards),
            c.Details)
        {
            Description = c.Description,
            Segments = segments,
            Parts = c.Parts.Select(p => new CounterTipCard(p.CardId, p.Name, string.Empty, true, p.Done == true)).ToList(),
            Counted = c.Counted.Take(MaxCards).Select(p => new CounterTipCard(p.CardId, p.Name, Count(p.Count), false, true)).ToList(),
            MoreCounted = More(c.Counted.Count),
            // Copies only matter when there are several.
            Related = c.RelatedCards.Take(MaxCards).Select(p => new CounterTipCard(p.CardId, p.Name, p.Count > 1 ? Count(p.Count) : string.Empty, false, true)).ToList(),
            MoreRelated = More(c.RelatedCards.Count),
        };
    }

    /// <summary>A row of chips where only those whose art does not tell them apart name themselves.</summary>
    public static IReadOnlyList<CounterChip> WithTitles(IReadOnlyList<CounterChip> chips) =>
        chips.Select(c => c with { ShowsTitle = c.IconCardId is null || chips.Count(o => o.IconCardId == c.IconCardId) > 1 }).ToList();

    private static string Count(int n) => "×" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string More(int count) => count > MaxCards ? Hearthpulse.Core.Localization.Loc.F("Overlay.Counter.More", count - MaxCards) : string.Empty;
}

/// <summary>A card strip in a counter's tooltip: art, name, count, and for a part of the goal whether it is done.</summary>
public sealed record CounterTipCard(string CardId, string Name, string Count, bool IsPart, bool Done) : IImmutableView;


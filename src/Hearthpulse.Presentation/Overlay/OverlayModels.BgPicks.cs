using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The capsule above one tavern minion (design section 6): marks instead of words. <see cref="Left"/> is the left edge
/// of the minion's slot (one step of the row wide) inside the tavern row, in overlay units; the capsule is centred in it.
/// </summary>
/// <param name="Copies">Copies of the minion the player has: 1 a pair (two of three dots filled), 2 a triple (three gold dots).</param>
/// <param name="Tribe">The board's main tribe when the minion fits it (a synergy), as a <c>Races.ById</c> name; empty otherwise.</param>
/// <param name="BestStats">"Mark the best": nothing else to say but the best stats on offer.</param>
/// <param name="Best">"Mark the best": the best buy, a gold capsule with a star.</param>
/// <param name="Placement">How the players who bought it placed ("4.12"); empty without data.</param>
public sealed record ShopBadge(double Left, int Copies, string Tribe, bool BestStats, bool Best, string Placement) : IImmutableView
{
    /// <summary>One copy: the dots say one more makes a triple.</summary>
    public bool Pair => Copies == 1;

    /// <summary>Two copies: buying it makes a triple.</summary>
    public bool Triple => Copies >= 2;

    /// <summary>The minion belongs to a strategy the player pinned, or is pinned in the Library: the pin mark, in the strategy colour.</summary>
    public bool Strategy { get; init; }

    /// <summary>A rule between the marks and the place: both are on the capsule.</summary>
    public bool Divided => Placement.Length > 0 && (Best || Copies > 0 || Tribe.Length > 0 || BestStats || Strategy);

    /// <summary>The marks in words, one line each: the capsule's tooltip.</summary>
    public string Tip { get; init; } = string.Empty;

    /// <summary>The marks as the tags' words ("Pair · Board synergy · 4.12"): the capsule's name for UI Automation.</summary>
    public string Label { get; init; } = string.Empty;
}

/// <summary>
/// The highlight of a tavern minion's card (design section 6, task AC12): a gold frame round the card when its purchase
/// makes a triple (<see cref="Triple"/>), corner brackets in the strategy colour just outside it when it belongs to a
/// pinned strategy (<see cref="Strategy"/>). <see cref="Left"/> is the box's left edge inside the tavern row, in overlay
/// units, so its centre is the minion's.
/// </summary>
public sealed record ShopGlow(double Left, bool Triple = true, bool Strategy = false) : IImmutableView;

/// <summary>
/// The tier medal over one option of the Timewarped tavern (design section 11, task AC11c): the letter and the average
/// place of the players who took the card at the player's board tribe. <see cref="Left"/> is the left edge of the
/// option's slot (one step of the tavern row wide); the medal is centred in it.
/// </summary>
/// <param name="Letter">S to D; empty below the thresholds or without numbers (<see cref="Value"/> then says which).</param>
/// <param name="Value">The average place ("3.62"), or "not enough data" / "no data".</param>
/// <param name="AllTribes">The numbers are of every board, the player's tribe has none of its own: marked beside the medal.</param>
/// <param name="Rough">The place may be off by more than 0.3: the medal is dimmed.</param>
/// <param name="Best">"Mark the best": the advisor's pick, with the medal's ribbon.</param>
public sealed record TimewarpMark(double Left, string Letter, string Value, bool AllTribes, bool Rough, bool Best) : IImmutableView
{
    /// <summary>The numbers in words and what qualifies them: the medal's tooltip.</summary>
    public string Tip { get; init; } = string.Empty;
}

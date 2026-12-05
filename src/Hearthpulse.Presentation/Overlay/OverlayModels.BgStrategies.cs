using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>A key card of a strategy: its portrait, its card on hover.</summary>
/// <param name="Caption">What the card preview says under the card ("Core card", "Supporting card").</param>
public sealed record StrategyCard(string CardId, string Name, string Caption) : IImmutableView;

/// <summary>
/// One strategy of the tier list, one line: tier letter, tribe icons, name, a few key cards and the pin. A press on the
/// line opens the whole strategy under it (<see cref="Expanded"/>): its description, when to commit, the abbreviations
/// of its title, every core and supporting card.
/// </summary>
/// <param name="Letter">S to D; empty without a tier (the medal then shows a dash).</param>
/// <param name="Blocked">Why a pinned strategy cannot be built in this lobby; empty when it can.</param>
public sealed record StrategyRow(string Id, string Letter, string Name, IReadOnlyList<StrategyCard> Cards, bool Pinned, string Blocked) : IImmutableView
{
    /// <summary>
    /// Everything about it in words while it is closed: difficulty and place, when to commit, the source's tip, the cards,
    /// and that a press opens it. Null while open: the line under it says it all.
    /// </summary>
    public string? Tip { get; init; }

    /// <summary>The tribes it is built around, as race keys for the tribe icon; <c>MIXED</c> for a strategy of no one tribe.</summary>
    public IReadOnlyList<string> Tribes { get; init; } = [];

    /// <summary>The whole strategy is open under the line.</summary>
    public bool Expanded { get; init; }

    /// <summary>"Open strategy" or "Close strategy" with its name: the line's automation name.</summary>
    public string ToggleName { get; init; } = string.Empty;

    /// <summary>Difficulty, place and tribes in one line ("Easy · place 4.12 · Dragons"); empty without any.</summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>The source's description of how to play it; empty without one.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>"When to commit: ..."; empty when the source does not say.</summary>
    public string When { get; init; } = string.Empty;

    /// <summary>What the abbreviations of the title mean ("APM: ..."), one line each.</summary>
    public IReadOnlyList<string> Terms { get; init; } = [];

    /// <summary>Every core card this game's pool has, lowest tavern tier first.</summary>
    public IReadOnlyList<StrategyCard> CoreCards { get; init; } = [];

    /// <summary>Every supporting card this game's pool has, lowest tavern tier first.</summary>
    public IReadOnlyList<StrategyCard> AddonCards { get; init; } = [];

    public bool HasCoreCards => CoreCards.Count > 0;

    public bool HasAddonCards => AddonCards.Count > 0;

    /// <summary>The chevron at the end of the line: down while closed, up while open.</summary>
    public string ChevronGlyph => Expanded ? "\U000F0143" : "\U000F0140";

    /// <summary>"Pin strategy" or "Unpin strategy" with its name: the pin button's tooltip and automation name.</summary>
    public string PinTip { get; init; } = string.Empty;

    /// <summary>The pin button's glyph: filled when pinned, outlined otherwise.</summary>
    public string PinGlyph => Pinned ? "\U000F0403" : "\U000F0931";

    /// <summary>A pinned strategy this lobby cannot build: dimmed, with <see cref="Blocked"/> under it.</summary>
    public bool IsBlocked => Blocked.Length > 0;
}

/// <summary>A section of the tier list under its title band: the pinned strategies, or one tier letter's strategies.</summary>
/// <param name="Letter">The tier letter; empty for the pinned group and for strategies without a tier.</param>
/// <param name="Title">The band's text: "Pinned", "Tier S" or "No tier".</param>
public sealed record StrategyGroup(string Letter, string Title, bool Pinned, IReadOnlyList<StrategyRow> Rows) : IImmutableView;

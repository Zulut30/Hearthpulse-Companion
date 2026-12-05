using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>A card of a strategy page: its portrait and name, its card on hover.</summary>
/// <param name="Caption">What the card preview says under the card ("Core card", "Supporting card").</param>
public sealed record StrategyCard(string CardId, string Name, string Caption) : IImmutableView
{
    /// <summary>The card's tavern tier from the card data; 0 when unknown (listed last).</summary>
    public int Tier { get; init; }

    /// <summary>A core card of the strategy; else a supporting one.</summary>
    public bool Core { get; init; }

    /// <summary>"Core" or "Support" beside the name; empty when the page has cards of one role only.</summary>
    public string Tag { get; init; } = string.Empty;

    public bool HasTag => Tag.Length > 0;
}

/// <summary>The cards of one tavern tier on a strategy page, under the tier's shield and title.</summary>
/// <param name="Tier">1 to 7; 0 for the cards whose tier the card data does not know.</param>
/// <param name="Title">"Tier 3", or "Unknown tier".</param>
/// <param name="First">The first group of the page: no space above it.</param>
public sealed record StrategyCardTier(int Tier, string Title, bool First, IReadOnlyList<StrategyCard> Cards) : IImmutableView
{
    public bool HasShield => Tier > 0;
}

/// <summary>
/// One strategy of the tier list, one line: tier letter, tribe emblems, name, a chevron and the pin. A press on the line
/// opens its page (<see cref="StrategyPage"/>) in place of the list.
/// </summary>
/// <param name="Letter">S to D; empty without a tier (the medal then shows a dash).</param>
/// <param name="Blocked">Why a pinned strategy cannot be built in this lobby; empty when it can.</param>
public sealed record StrategyRow(string Id, string Letter, string Name, bool Pinned, string Blocked) : IImmutableView
{
    /// <summary>The tribes it is built around, as race keys for the tribe emblem; <c>MIXED</c> for a strategy of no one tribe.</summary>
    public IReadOnlyList<string> Tribes { get; init; } = [];

    /// <summary>"Open strategy" with its whole name: the line's automation name.</summary>
    public string OpenName { get; init; } = string.Empty;

    /// <summary>"Pin strategy" or "Unpin strategy" with its name: the pin button's tooltip and automation name.</summary>
    public string PinTip { get; init; } = string.Empty;

    /// <summary>The pin button's glyph: filled when pinned, outlined otherwise.</summary>
    public string PinGlyph => Pinned ? "\U000F0403" : "\U000F0931";

    /// <summary>A pinned strategy this lobby cannot build: dimmed, with <see cref="Blocked"/> under it.</summary>
    public bool IsBlocked => Blocked.Length > 0;
}

/// <summary>
/// The page of one strategy, in place of the list: its line's head (<see cref="Row"/>), the facts, then sections with
/// titles: how to play it, when to commit, its cards by tavern tier; the abbreviations of its name at the bottom. A
/// section without data is left out.
/// </summary>
public sealed record StrategyPage(StrategyRow Row) : IImmutableView
{
    /// <summary>Difficulty and place, what of them the source gives ("Easy · place 4.12"); empty without either.</summary>
    public string Facts { get; init; } = string.Empty;

    /// <summary>The source's description of how to play it; empty without one.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>When to commit to it, as the source says it; empty when it does not.</summary>
    public string When { get; init; } = string.Empty;

    /// <summary>Its cards this game's pool has, by tavern tier, lowest first; the unknown tier last.</summary>
    public IReadOnlyList<StrategyCardTier> CardTiers { get; init; } = [];

    /// <summary>What the abbreviations of the name mean ("APM: ..."), one line each.</summary>
    public IReadOnlyList<string> Terms { get; init; } = [];

    public bool HasFacts => Facts.Length > 0;

    public bool HasDescription => Description.Length > 0;

    public bool HasWhen => When.Length > 0;

    public bool HasCards => CardTiers.Count > 0;

    /// <summary>Nothing but the head to show: one line says so.</summary>
    public bool NoDetails => !HasDescription && !HasWhen && !HasCards;
}

/// <summary>A section of the tier list under its title band: the pinned strategies, or one tier letter's strategies.</summary>
/// <param name="Letter">The tier letter; empty for the pinned group and for strategies without a tier.</param>
/// <param name="Title">The band's text: "Pinned", "Tier S" or "No tier".</param>
public sealed record StrategyGroup(string Letter, string Title, bool Pinned, IReadOnlyList<StrategyRow> Rows) : IImmutableView;

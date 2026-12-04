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
/// One strategy of the tier list, one line: tier letter, name, a few key cards and the pin. Difficulty, place, when to
/// commit and every card are in <see cref="Tip"/>.
/// </summary>
/// <param name="Letter">S to D; empty without a tier (the medal then shows a dash).</param>
/// <param name="Blocked">Why a pinned strategy cannot be built in this lobby; empty when it can.</param>
public sealed record StrategyRow(string Id, string Letter, string Name, IReadOnlyList<StrategyCard> Cards, bool Pinned, string Blocked) : IImmutableView
{
    /// <summary>Everything about it in words: difficulty and place, when to commit, the source's tip, the core and supporting cards.</summary>
    public string Tip { get; init; } = string.Empty;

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

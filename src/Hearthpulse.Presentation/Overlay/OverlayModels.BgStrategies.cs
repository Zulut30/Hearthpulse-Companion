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
/// One strategy of the tier list: tribe, name, key cards, the numbers the data has, and its pin. <see cref="Letter"/> shows
/// on the row only in the pinned group (<see cref="ShowLetter"/>); in a tier group the group's header carries it.
/// </summary>
/// <param name="Tribe">The main tribe as a race key; empty without a clear one.</param>
/// <param name="Line">Difficulty and average place in one line ("Medium · 4.12 place"); empty without either.</param>
/// <param name="More">"+3" when the strategy has more core cards than the row shows; empty otherwise.</param>
/// <param name="Blocked">Why a pinned strategy cannot be built in this lobby; empty when it can.</param>
public sealed record StrategyRow(
    string Id, string Letter, bool ShowLetter, string Tribe, string Name, string Line, IReadOnlyList<StrategyCard> Cards, string More,
    bool Pinned, string Blocked) : IImmutableView
{
    /// <summary>Everything about it in words: when to commit, the source's tip, the core and supporting cards.</summary>
    public string Tip { get; init; } = string.Empty;

    /// <summary>"Pin strategy" or "Unpin strategy" with its name: the pin button's tooltip and automation name.</summary>
    public string PinTip { get; init; } = string.Empty;

    /// <summary>The pin button's glyph: filled when pinned, outlined otherwise.</summary>
    public string PinGlyph => Pinned ? "\U000F0403" : "\U000F0931";

    /// <summary>The row has a line under the cards (difficulty, place).</summary>
    public bool HasLine => Line.Length > 0;

    /// <summary>A pinned strategy this lobby cannot build: dimmed, with <see cref="Blocked"/> under it.</summary>
    public bool IsBlocked => Blocked.Length > 0;
}

/// <summary>A section of the tier list: the pinned strategies, or one tier letter's strategies.</summary>
/// <param name="Letter">The tier letter on the header; empty for the pinned group and for strategies without a tier.</param>
/// <param name="Title">"Pinned", "No tier", or the count of strategies in the tier ("3 strategies").</param>
public sealed record StrategyGroup(string Letter, string Title, bool Pinned, IReadOnlyList<StrategyRow> Rows) : IImmutableView
{
    /// <summary>The header shows the tier medal.</summary>
    public bool HasLetter => Letter.Length > 0;
}

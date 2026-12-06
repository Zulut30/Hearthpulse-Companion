#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Tracking;
using Hearthpulse.Core.Updates;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

public sealed record GameRow(
    string When,
    string Mode,
    string HeroCardId,
    string Hero,
    string Result,
    string ResultKey,
    string Detail,
    string Rating,
    int RatingValue,
    string Key = "") : IImmutableView
{
    /// <summary>
    /// "·" between a game's facts, held to the fact before it by a no-break space: details that wrap (Avalonia's
    /// narrow rows) never start a line with it.
    /// </summary>
    public const string Separator = "\u00A0· ";

    /// <summary>The mode and the game's details on one line: "Battlegrounds · Tier 5 · 11 turns" (<see cref="Separator"/>).</summary>
    public string Summary => Detail.Length > 0 ? MainViewModel.Unbroken(Mode) + Separator + Detail : Mode;
}

public sealed record HeroRow(string CardId, string Name, int Games, string AveragePlace, double AverageValue, string Top4, string Wins, string Net, int NetValue, string Tier) : IImmutableView;

/// <summary>Caption rules the deck rows and the replay library's cards share.</summary>
internal static class RowText
{
    /// <summary>
    /// The name already says the class: "Warrior", "Priest 2" (a deck the player never named is named after its class), so
    /// the line under it leaves the class out. A longer word ("Priests of ...") is not the class.
    /// </summary>
    public static bool NameHasClass(string name, string className) =>
        className.Length > 0
        && name.StartsWith(className, StringComparison.CurrentCultureIgnoreCase)
        && (name.Length == className.Length || !char.IsLetter(name[className.Length]));
}

/// <summary>A deck in "Your decks": a family of versions or a single one (<see cref="Key"/> is the family key).</summary>
public sealed record DeckRow(
    string Key,
    string Name,
    string Class,
    int Games,
    string Record,
    string WinRate,
    double WinFraction,
    string LastPlayed,
    string? DeckCode,
#if HEARTHPULSE_WPF
    string ClassKey = "",
#endif
    string Meta = "",
    string Versions = "") : IImmutableView
{
    /// <summary>Too few games to tell: the win bar is faded.</summary>
    public bool Few => Games < Hearthpulse.Core.Stats.DeckDetails.SmallSample;

    /// <summary>"Warrior · 10 Nov" under the name; the date alone when the name already says the class.</summary>
    public string Caption => Class.Length == 0 || RowText.NameHasClass(Name, Class) ? LastPlayed : $"{Class} · {LastPlayed}";
}

public sealed record StatTile(string Label, string Value, string Detail, int Sign = 0) : IImmutableView;

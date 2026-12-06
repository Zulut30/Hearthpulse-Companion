using System.Globalization;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The community Constructed stats the main window reads: the archetype of the player's own decks, the deck page's
/// comparison, the card page and My stats. The window shows no tier list of its own (the site has them).
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Community stats by format key ("standard", "wild"), as the host loaded them.</summary>
    private readonly Dictionary<string, ConstructedMeta> _constructedMetas = new(StringComparer.Ordinal);

    /// <summary>
    /// Raised when the page's format ("standard", "wild") has no stats yet. The host loads them once and calls
    /// <see cref="SetConstructedMeta"/>.
    /// </summary>
    public event Action<string>? ConstructedMetaRequested;

    /// <summary>The stats of the format the page shows, null without any: for a render scene to put back what it replaced.</summary>
    public ConstructedMeta? ShownConstructedMeta => PageMeta;

    /// <summary>The stats of the format the page shows.</summary>
    private ConstructedMeta? PageMeta => ConstructedMetaFor(_ctFormat);

    /// <summary>Stats of one format from the host; null when they could not be loaded (what is shown stays).</summary>
    public void SetConstructedMeta(ConstructedMeta? meta)
    {
        if (meta is null)
        {
            return;
        }

        _constructedMetas[meta.Format] = meta;
        RebuildConstructedStats();

        // Your own decks show the archetype they belong to, and the deck page compares with it.
        RebuildDecks();
        RebuildCard();
    }

    /// <summary>The class's default hero, for its portrait.</summary>
    internal static string ClassHero(string heroClass) => heroClass.ToUpperInvariant() switch
    {
        "WARRIOR" => "HERO_01",
        "SHAMAN" => "HERO_02",
        "ROGUE" => "HERO_03",
        "PALADIN" => "HERO_04",
        "HUNTER" => "HERO_05",
        "DRUID" => "HERO_06",
        "WARLOCK" => "HERO_07",
        "MAGE" => "HERO_08",
        "PRIEST" => "HERO_09",
        "DEMONHUNTER" => "HERO_10",
        "DEATHKNIGHT" => "HERO_11",
        _ => string.Empty,
    };

    /// <summary>Win rates within a point of 50 % stay plain; the rest go green or red (hearthpulse.net's colour scale).</summary>
    internal static int WinSign(double winRate) => winRate >= 0.51 ? 1 : winRate <= 0.49 ? -1 : 0;

    private static string ConstructedNote(ConstructedMeta? meta) => meta is null ? Loc.T("Stats.Ct.NoteNoMeta") : string.Empty;

    partial void OnConstructedFormatChanged() => Raise(nameof(ConstructedWild));

    // The deck page, the card page and My stats follow the page's format; the overlay keeps the game's.
    partial void OnConstructedFormatShown() => RequestPageMeta();

    /// <summary>Asks the host for the page's format stats while it has none.</summary>
    private void RequestPageMeta()
    {
        if (PageMeta is null && ConstructedMeta.FormatKeyOf(_ctFormat) is { } key)
        {
            ConstructedMetaRequested?.Invoke(key);
        }
    }

    /// <summary>"Quest Priest · 58% in the meta" for one of your decks (its format's stats), or empty when it matches no archetype.</summary>
    private string DeckMeta(string? deckCode, string? heroClass, string format) =>
        ConstructedStats.ArchetypeOf(deckCode, heroClass, ConstructedMetaFor(format), _cards) is { } archetype
            ? Loc.F("Main.Meta.DeckInMeta", archetype.Name, archetype.WinRate.ToString("P0", CultureInfo.CurrentCulture))
            : string.Empty;
}

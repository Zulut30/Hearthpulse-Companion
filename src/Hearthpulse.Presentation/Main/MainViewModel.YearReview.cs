using System.Globalization;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Share;
using Hearthpulse.Core.Stats;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Share;
#else
using Hearthpulse.UI.Main.Share;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// "Hearthpulse 2026 in review" (proposal A3): a page of its own (a window opened from Home's banner, so the sidebar and
/// its Ctrl+1…8 stay as they are) from December 1 to January 31 (any day with <c>HEARTHPULSE_YEAR_REVIEW=1</c>), built
/// from local history only, and its share picture.
/// </summary>
public sealed partial class MainViewModel
{
    private YearCard? _yearReview;
    private int _yearGeneration;

    /// <summary>
    /// The year the page shows today, or null while the page is hidden. Today comes from
    /// <see cref="Core.Isolation.Now"/>: an isolated run (the visual baselines) draws Home without the banner in December
    /// and January too.
    /// </summary>
    public int? ReviewYear { get; } = YearInReview.ShownYear(Core.Isolation.Now, YearInReview.Forced());

    /// <summary>Home shows the "your year is ready" banner (December and January, or the dev flag).</summary>
    public bool ShowYearReview => ReviewYear is not null;

    /// <summary>The banner's line: "Your 2026 in review is ready: …".</summary>
    public string YearReviewBanner => ReviewYear is { } year ? Loc.F("Growth.Year.Banner", year) : string.Empty;

    /// <summary>The page's content, null until <see cref="RefreshYearReviewAsync"/> has run once.</summary>
    public YearCard? YearReview { get => _yearReview; private set => Set(ref _yearReview, value); }

    /// <summary>Reads the year's games off the UI thread and fills <see cref="YearReview"/>; a newer call wins.</summary>
    public async Task RefreshYearReviewAsync()
    {
        if (ReviewYear is not { } year)
        {
            return;
        }

        var generation = ++_yearGeneration;
        var archetypes = DeckArchetypes();
        try
        {
            var data = await Task.Run(() => YearData(year, archetypes)).ConfigureAwait(true);
            if (generation == _yearGeneration)
            {
                YearReview = YearCardOf(data);
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            Core.Diag.Error("Year in review failed", ex);
        }
    }

    /// <summary>The year page's model, its history read off the UI thread; null while the page is hidden.</summary>
    public async Task<ShareViewModel?> YearShareAsync()
    {
        await RefreshYearReviewAsync().ConfigureAwait(true);
        return YearShare();
    }

    /// <summary>The share window of the year in review; null while the page is hidden.</summary>
    public ShareViewModel? YearShare()
    {
        if (ReviewYear is not { } year)
        {
            return null;
        }

        var card = YearReview is { } shown && shown.Title == Loc.F("Growth.Year.Title", year) ? shown : YearCardOf(YearData(year, DeckArchetypes()));
        return new ShareViewModel(ShareKind.Year, card, card.Title, Loc.F("Growth.Year.FileName", year), Settings, OwnBattleTag(_history.Recent(1)));
    }

    private YearInReviewData YearData(int year, Func<GameRecord, string?> deckArchetype)
    {
        var from = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Local);
        var games = _history.Since(from);
        return YearInReview.Build(games, year, _history.PlayedCardCounts(from, from.AddYears(1)), _cards.BaseHeroId, deckArchetype);
    }

    /// <summary>
    /// The archetype of a Ranked or Casual game that saved none (rows from before the column), matched in the loaded
    /// meta of its format; the metas are copied here, on the UI thread, for the reading off it.
    /// </summary>
    private Func<GameRecord, string?> DeckArchetypes()
    {
        var metas = new Dictionary<string, ConstructedMeta>(_constructedMetas, StringComparer.Ordinal);
        var cards = _cards;
        var known = new Dictionary<(string Code, string Class, string Format), string?>();
        return game =>
        {
            if (game.Mode is not ("Ranked" or "Casual") || string.IsNullOrEmpty(game.DeckCode))
            {
                return null;
            }

            var key = (game.DeckCode, game.PlayerClass, game.Format);
            if (!known.TryGetValue(key, out var archetype))
            {
                archetype = ConstructedMeta.FormatKeyOf(game.Format) is { } format && metas.TryGetValue(format, out var meta)
                    ? ConstructedStats.ArchetypeOf(game.DeckCode, game.PlayerClass, meta, cards)?.Key
                    : null;
                known[key] = archetype;
            }

            return archetype;
        };
    }

    /// <summary>
    /// The page and picture of a year: the games as the lead number with the time and the busiest month beside it, then
    /// a section per kind of play that has games (the one with more first) and the card of the year.
    /// </summary>
    internal YearCard YearCardOf(YearInReviewData data)
    {
        var title = Loc.F("Growth.Year.Title", data.Year);
        var year = data.Year.ToString(CultureInfo.InvariantCulture);
        var kicker = Loc.T("Growth.Year.Kicker");
        if (data.IsEmpty)
        {
            return new YearCard(title, Loc.T("Growth.Year.Subtitle"), year, kicker, null, [], [], Loc.F("Growth.Year.Empty", data.Year));
        }

        var lead = new ShareStat(Loc.P("Growth.Year.GamesLead", data.Games), Number(data.Games));
        var highlights = new List<ShareStat>();
        if (data.TimePlayed > TimeSpan.Zero)
        {
            var time = data.TimePlayed.TotalHours >= 1
                ? Loc.F("Growth.Year.HoursValue", Math.Round(data.TimePlayed.TotalHours))
                : Loc.F("Growth.Year.MinutesValue", Math.Max(1, Math.Round(data.TimePlayed.TotalMinutes)));
            highlights.Add(new(Loc.T("Growth.Year.Hours"), time));
        }

        if (data.BestMonth is { } month)
        {
            highlights.Add(new(Loc.T("Growth.Year.BestMonth"), Loc.DateCulture.TextInfo.ToTitleCase(Loc.DateCulture.DateTimeFormat.GetMonthName(month))));
        }

        var sections = new List<YearSection>();
        var decks = DeckSection(data);
        var battlegrounds = BattlegroundsSection(data);
        if (decks is not null && battlegrounds is not null && data.BattlegroundsGames > data.Record.Games)
        {
            (decks, battlegrounds) = (battlegrounds, decks);
        }

        sections.AddRange(new[] { decks, battlegrounds }.OfType<YearSection>());
        if (data.TopCard is { } card)
        {
            sections.Add(new YearSection(Loc.T("Growth.Year.Section.Card"), string.Empty, card, _cards.NameOf(card),
                Loc.P("Growth.Year.TopCardPlays", data.TopCardPlays), string.Empty, []));
        }

        return new YearCard(title, Loc.T("Growth.Year.Subtitle"), year, kicker, lead, highlights, sections, Loc.F("Growth.Year.Empty", data.Year));
    }

    /// <summary>Games with a deck: the favourite class and deck, the win rate with wins and losses, the best rank and streak.</summary>
    private YearSection? DeckSection(YearInReviewData data)
    {
        if (data.Record.Games == 0)
        {
            return null;
        }

        var stats = new List<ShareStat>();
        if (data.Record.WinRate is { } winRate)
        {
            stats.Add(new(Loc.T("Growth.Year.WinRate"), winRate.ToString("P0", CultureInfo.CurrentCulture),
                Loc.F("Growth.Year.RecordLine", Loc.P("Growth.Year.Wins", data.Record.Wins), Loc.P("Growth.Year.Losses", data.Record.Losses))));
        }

        if (data.BestRank is { } rank)
        {
            stats.Add(new(Loc.T("Growth.Year.BestRank"), rank.Display));
        }

        if (data.BestWinStreak >= 2)
        {
            stats.Add(new(Loc.T("Growth.Year.BestStreak"), Number(data.BestWinStreak), Loc.P("Growth.Recap.StreakValue", data.BestWinStreak), 1));
        }

        var deck = data.FavouriteDeckArchetype is { } archetype ? ArchetypeNames.DisplaySaved(archetype) : data.FavouriteDeck;
        return new YearSection(
            Loc.T("Growth.Year.Section.Decks"),
            Loc.P("Widgets.Ladder.Games", data.Record.Games),
            data.FavouriteClass is { } heroClass ? ClassHero(heroClass) : string.Empty,
            data.FavouriteClass is { } name ? ConstructedMeta.ClassName(name) : string.Empty,
            data.FavouriteClass is null ? string.Empty : Loc.F("Growth.Year.FavouriteClassLine", Loc.P("Widgets.Ladder.Games", data.FavouriteClassGames)),
            deck is null ? string.Empty : Loc.F("Growth.Year.FavouriteDeckLine", deck, Loc.P("Widgets.Ladder.Games", data.FavouriteDeckGames)),
            stats);
    }

    /// <summary>Battlegrounds solo: the favourite hero, the top-4 share of the placed games, the average place, the highest rating.</summary>
    private YearSection? BattlegroundsSection(YearInReviewData data)
    {
        if (data.BattlegroundsGames == 0)
        {
            return null;
        }

        var stats = new List<ShareStat>();
        if (data.TopRate is { } top)
        {
            stats.Add(new(Loc.T("Growth.Year.TopRate"), top.ToString("P0", CultureInfo.CurrentCulture), Loc.P("Growth.Year.TopRateDetail", data.BattlegroundsPlaced)));
        }

        if (data.AveragePlacement is { } place)
        {
            stats.Add(new(Loc.T("Growth.Year.AveragePlace"), place.ToString("0.0", CultureInfo.CurrentCulture)));
        }

        if (data.BestRating is { } rating)
        {
            stats.Add(new(Loc.T("Growth.Year.BestRating"), Number(rating)));
        }

        return new YearSection(
            Loc.T("Growth.Year.Section.Battlegrounds"),
            Loc.P("Widgets.Ladder.Games", data.BattlegroundsGames),
            data.FavouriteHero ?? string.Empty,
            data.FavouriteHero is { } hero ? _cards.NameOf(hero) : string.Empty,
            data.FavouriteHero is null ? string.Empty : Loc.F("Growth.Year.FavouriteHeroLine", Loc.P("Widgets.Ladder.Games", data.FavouriteHeroGames)),
            string.Empty,
            stats);
    }
}

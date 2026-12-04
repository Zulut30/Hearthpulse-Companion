using System.Globalization;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Share;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The year in review's numbers and its card: the top-4 share and the games it is of, a year counted in local time, the
/// favourite deck named by its archetype or the player's own name (never the class name the client gave it), and the
/// card's lead number, sections and win/loss line.
/// </summary>
public sealed class YearInReviewTests
{
    private static readonly DateTime Noon = new(2026, 6, 10, 12, 0, 0, DateTimeKind.Local);

    private static int _key;

    private static GameRecord Game(string result = "Win", string playerClass = "WARRIOR", string? deck = null, string? archetype = null, string mode = "Ranked") => new()
    {
        Key = "y" + Interlocked.Increment(ref _key).ToString(CultureInfo.InvariantCulture),
        StartedAt = Noon,
        EndedAt = Noon.AddMinutes(10),
        Mode = mode,
        Result = result,
        PlayerClass = playerClass,
        DeckName = deck,
        DeckArchetype = archetype,
        DeckCode = deck is null ? null : "CODE-" + deck,
        Format = "FT_STANDARD",
    };

    private static GameRecord Bg(int place) => Game(place is > 0 and <= 4 ? "Win" : "Loss", "NEUTRAL", mode: "Battlegrounds") with { Placement = place, HeroCardId = "BG_HERO" };

    [Fact]
    public void The_top_4_share_is_of_the_placed_games_and_says_how_many_they_are()
    {
        var year = YearInReview.Build([Bg(1), Bg(3), Bg(6), Bg(5), Bg(0), Bg(0)], 2026);

        Assert.Equal(6, year.BattlegroundsGames);
        Assert.Equal(4, year.BattlegroundsPlaced);
        Assert.Equal(0.5, year.TopRate!.Value, 6);
        Assert.Equal(3.75, year.AveragePlacement!.Value, 6);
    }

    [Fact]
    public void Wins_and_losses_count_only_games_with_a_deck_and_add_up_with_battlegrounds_to_the_year()
    {
        GameRecord[] games = [Game("Win"), Game("Loss"), Game("Loss"), Game("Tie"), Bg(2), Bg(7)];

        var year = YearInReview.Build(games, 2026);

        Assert.Equal(6, year.Games);
        Assert.Equal(new WinLoss(4, 1, 2), year.Record);
        Assert.Equal(year.Games, year.Record.Games + year.BattlegroundsGames);
    }

    [Fact]
    public void A_game_saved_in_utc_counts_in_the_local_year_it_started()
    {
        var newYear = new DateTime(2027, 1, 1, 0, 30, 0, DateTimeKind.Local);
        var game = Game() with { StartedAt = newYear.ToUniversalTime(), EndedAt = newYear.AddMinutes(10).ToUniversalTime() };

        Assert.Equal(1, YearInReview.Build([game], 2027).Games);
        Assert.Equal(0, YearInReview.Build([game], 2026).Games);
    }

    [Theory]
    [InlineData("Воин", true)]
    [InlineData("Рыцарь смерти3", true)]
    [InlineData("Mage2", true)]
    [InlineData("Demon Hunter", true)]
    [InlineData("Custom Warrior", true)]
    [InlineData(" охотник на демонов 2 ", true)]
    [InlineData("Aggro Paladin", false)]
    [InlineData("Воин-дракон", false)]
    [InlineData("R2D2", false)]
    public void A_deck_named_after_its_class_by_the_client_is_told_apart(string name, bool classDefault)
    {
        Assert.Equal(classDefault, FavouriteDecks.IsClassDefault(name));
    }

    [Fact]
    public void A_deck_the_client_named_after_its_class_is_never_the_favourite_deck()
    {
        GameRecord[] games =
        [
            Game(deck: "Воин"), Game(deck: "Воин"), Game(deck: "Воин2"), Game(deck: "Воин3"),
            Game(deck: "Мой контроль"), Game(deck: "Мой контроль"),
        ];

        var year = YearInReview.Build(games, 2026);

        Assert.Equal(("Мой контроль", null, 2), (year.FavouriteDeck, year.FavouriteDeckArchetype, year.FavouriteDeckGames));
    }

    [Fact]
    public void Versions_of_one_archetype_are_one_favourite_deck_and_older_rows_are_matched_through_the_resolver()
    {
        GameRecord[] games =
        [
            Game(deck: "Квест2", archetype: "Quest Warrior"),
            Game(deck: "Квест3", archetype: "Quest Warrior"),
            Game(deck: "Воин"),
            Game(deck: "Мой контроль"), Game(deck: "Мой контроль"),
        ];

        var year = YearInReview.Build(games, 2026, deckArchetype: g => g.DeckName == "Воин" ? "Quest Warrior" : null);

        Assert.Equal((null, "Quest Warrior", "WARRIOR", 3), (year.FavouriteDeck, year.FavouriteDeckArchetype, year.FavouriteDeckClass, year.FavouriteDeckGames));
    }

    [Fact]
    public void With_only_class_named_decks_there_is_no_favourite_deck()
    {
        var year = YearInReview.Build([Game(deck: "Воин"), Game(deck: "Warrior2")], 2026);

        Assert.Null(year.FavouriteDeck);
        Assert.Null(year.FavouriteDeckArchetype);
        Assert.Equal("WARRIOR", year.FavouriteClass);
    }

    [Fact]
    public void The_card_leads_with_the_games_and_groups_the_rest_by_kind_of_play()
    {
        GameRecord[] games =
        [
            Game("Win", deck: "Воин"), Game("Win", deck: "Воин"), Game("Loss", deck: "Воин2"),
            Bg(3), Bg(0),
        ];
        var data = YearInReview.Build(games, 2026);
        var vm = new MainViewModel(HistoryStore.InMemory(), new Core.AppSettings(), TestDataFolder.App);

        var card = vm.YearCardOf(data);

        Assert.False(card.IsEmpty);
        Assert.Equal("2026", card.Year);
        Assert.Equal(("5", Loc.P("Growth.Year.GamesLead", 5)), (card.Lead!.Value, card.Lead.Label));
        Assert.Equal(new[] { Loc.T("Growth.Year.Section.Decks"), Loc.T("Growth.Year.Section.Battlegrounds") }, card.Sections.Select(s => s.Title));

        var decks = card.Sections[0];
        Assert.Equal(Loc.P("Widgets.Ladder.Games", 3), decks.Count);
        Assert.Equal(string.Empty, decks.Note);
        var winRate = Assert.Single(decks.Stats, s => s.Label == Loc.T("Growth.Year.WinRate"));
        Assert.Equal(Loc.F("Growth.Year.RecordLine", Loc.P("Growth.Year.Wins", 2), Loc.P("Growth.Year.Losses", 1)), winRate.Detail);
        Assert.Equal(decks.Stats.Count, decks.Columns);

        var top = Assert.Single(card.Sections[1].Stats, s => s.Label == Loc.T("Growth.Year.TopRate"));
        Assert.Equal(Loc.P("Growth.Year.TopRateDetail", 1), top.Detail);
        Assert.Equal(3.0.ToString("0.0", CultureInfo.CurrentCulture), Assert.Single(card.Sections[1].Stats, s => s.Label == Loc.T("Growth.Year.AveragePlace")).Value);
        Assert.Equal(2, card.Sections[1].Columns);
        Assert.Equal(Loc.P("Widgets.Ladder.Games", 2), card.Sections[1].Count);
    }

    [Fact]
    public void Battlegrounds_comes_first_when_it_has_more_games()
    {
        var data = YearInReview.Build([Game(), Bg(1), Bg(2)], 2026);
        var vm = new MainViewModel(HistoryStore.InMemory(), new Core.AppSettings(), TestDataFolder.App);

        Assert.Equal(Loc.T("Growth.Year.Section.Battlegrounds"), vm.YearCardOf(data).Sections[0].Title);
    }

    [Fact]
    public void An_empty_year_has_no_lead_and_no_sections()
    {
        var vm = new MainViewModel(HistoryStore.InMemory(), new Core.AppSettings(), TestDataFolder.App);

        var card = vm.YearCardOf(YearInReview.Build([], 2026));

        Assert.True(card.IsEmpty);
        Assert.Empty(card.Sections);
        Assert.Equal(Loc.F("Growth.Year.Empty", 2026), card.Empty);
    }
}

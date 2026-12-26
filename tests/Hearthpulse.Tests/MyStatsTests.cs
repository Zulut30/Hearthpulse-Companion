using System.Text.Json;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Logix.Power;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>Aggregates behind the My Stats pages (Battlegrounds, Standard/Wild, Arena).</summary>
public sealed class MyStatsTests
{
    private static readonly DateTime Now = new(2026, 10, 23, 18, 0, 0);
    private static int _key;

    private static GameRecord Bg(int place, int? before, int? after, string hero = "TB_BaconShop_HERO_72", DateTime? at = null,
        string mode = "Battlegrounds", string? offered = null, string? combats = null, string? board = null)
    {
        var start = at ?? Now.AddHours(-1);
        return new GameRecord
        {
            Key = $"bg{++_key}",
            StartedAt = start,
            EndedAt = start.AddMinutes(20),
            Mode = mode,
            HeroCardId = hero,
            Placement = place,
            RatingBefore = before,
            RatingAfter = after,
            OfferedHeroes = offered,
            CombatResults = combats,
            FinalBoard = board,
        };
    }

    private static GameRecord Ranked(string result, int turns = 8, bool? first = null, string? rank = null, int? stars = null,
        string cls = "MAGE", string opp = "PRIEST", DateTime? at = null, string mode = "Ranked", string? deck = null, long? deckId = null)
    {
        var start = at ?? Now.AddHours(-1);
        return new GameRecord
        {
            Key = $"c{++_key}",
            StartedAt = start,
            EndedAt = start.AddMinutes(10),
            Mode = mode,
            Format = "FT_STANDARD",
            Result = result,
            Turns = turns,
            WentFirst = first,
            Rank = rank,
            RankStarLevel = stars,
            PlayerClass = cls,
            OpponentClass = opp,
            DeckName = deck,
            DeckId = deckId,
        };
    }

    [Fact]
    public void Periods_keep_games_from_their_start_oldest_first()
    {
        var games = new[]
        {
            Ranked("Win", at: Now.AddDays(-40)),
            Ranked("Win", at: Now.AddDays(-25)),
            Ranked("Loss", at: Now.AddDays(-3)),
            Ranked("Win", at: new DateTime(2026, 10, 1, 0, 30, 0)),
        };

        Assert.Equal(4, StatsFilter.Apply(games, StatsPeriod.All, Now).Count);
        Assert.Single(StatsFilter.Apply(games, StatsPeriod.Week, Now));
        Assert.Equal(3, StatsFilter.Apply(games, StatsPeriod.Month, Now).Count);
        var season = StatsFilter.Apply(games, StatsPeriod.Season, Now);
        Assert.Equal(2, season.Count);
        Assert.True(season[0].StartedAt < season[1].StartedAt);
    }

    [Fact]
    public void Battlegrounds_summary_counts_places_rating_and_time()
    {
        var games = new[] { Bg(1, 6000, 6080), Bg(4, 6080, 6075), Bg(8, 6075, null), Bg(4, null, null) };

        var summary = BattlegroundsStats.Summary(games, duos: false);

        Assert.Equal(4, summary.Games);
        Assert.Equal(6080, summary.HighestRating);
        Assert.Equal(4.25, summary.AveragePlacement);
        Assert.Equal(TimeSpan.FromMinutes(80), summary.TimePlayed);
        Assert.Equal(new[] { 1, 0, 0, 2, 0, 0, 0, 1 }, summary.PlacementCounts);
        Assert.Equal(75, summary.NetRating);
        Assert.Equal(4, BattlegroundsStats.Summary([Bg(2, null, null, mode: "Duos")], duos: true).PlacementCounts.Count);
    }

    /// <summary>
    /// The owner's page, 2026-12-25: "6 728, +1 887 for all time" over a line from about 1 000. Games played while the
    /// rating was not read (or the app was closed) moved it too, so the change is the line's end less its start.
    /// </summary>
    [Fact]
    public void Battlegrounds_rating_change_counts_what_moved_between_the_games_that_were_read()
    {
        var games = new[] { Bg(3, 966, 1180), Bg(6, null, null), Bg(2, 2966, 3223), Bg(1, null, null), Bg(8, 6953, 6868), Bg(7, 6868, 6728) }
            .Select((g, i) => g with { StartedAt = g.StartedAt.AddDays(i) }).Reverse().ToList();

        Assert.Equal(6728 - 966, BattlegroundsStats.Summary(games, duos: false).NetRating);
        Assert.Equal(50, BattlegroundsStats.Summary([Bg(1, null, 6000), Bg(1, null, 6050, at: Now)], duos: false).NetRating);
        Assert.Null(BattlegroundsStats.Summary([Bg(1, null, 6000)], duos: false).NetRating);
    }

    [Fact]
    public void Summary_of_no_games_has_no_averages()
    {
        var summary = BattlegroundsStats.Summary([], duos: false);
        Assert.Null(summary.HighestRating);
        Assert.Null(summary.AveragePlacement);
        Assert.Null(summary.NetRating);
    }

    [Fact]
    public void Rating_timeline_takes_a_missing_rating_after_from_the_next_game()
    {
        var games = new[]
        {
            Bg(3, 6000, 6040, at: Now.AddHours(-3)),
            Bg(7, 6040, null, at: Now.AddHours(-2)),
            Bg(1, 6010, 6090, at: Now.AddHours(-1)),
            Bg(5, null, null, at: Now),
        };

        var points = BattlegroundsStats.RatingTimeline(games);

        Assert.Equal(new[] { 6040, 6010, 6090 }, points.Select(p => p.Rating));
        Assert.Equal(new int?[] { 40, -30, 80 }, points.Select(p => p.Delta));
    }

    [Fact]
    public void Final_board_and_combats_read_back_from_the_saved_json()
    {
        var board = JsonSerializer.Serialize(new[] { new { id = "BG28_300", atk = 12, hp = 9, gold = true }, new { id = "BG21_008", atk = 3, hp = 2, gold = false } });
        var game = Bg(2, null, null, board: board, combats: """[{"turn":2,"result":"Win","opponent":"TB_BaconShop_HERO_08","taken":0,"dealt":4}]""");

        var minions = BattlegroundsStats.FinalBoard(game);
        Assert.Equal(2, minions.Count);
        Assert.Equal(new BgBoardMinion("BG28_300", 12, 9, true), minions[0]);
        Assert.False(minions[1].Golden);
        Assert.Equal(new BgCombatResult(2, "Win", "TB_BaconShop_HERO_08", 0, 4), Assert.Single(BattlegroundsStats.Combats(game)));

        Assert.Empty(BattlegroundsStats.FinalBoard(game with { FinalBoard = "not json" }));
        Assert.Empty(BattlegroundsStats.Combats(game with { CombatResults = null }));
    }

    [Fact]
    public void Hero_stats_group_skins_and_measure_pick_rate_and_combats()
    {
        static string Base(string id) => id.Replace("_SKIN_A", string.Empty, StringComparison.Ordinal);
        var games = new[]
        {
            Bg(1, 6000, 6060, "HERO_A", offered: "HERO_A,HERO_B,HERO_C,HERO_D",
                combats: """[{"turn":1,"result":"Win"},{"turn":2,"result":"Loss"}]"""),
            Bg(5, 6060, 6040, "HERO_A_SKIN_A", offered: "HERO_A_SKIN_A,HERO_B,HERO_E,HERO_F",
                combats: """[{"turn":1,"result":"Win"},{"turn":2,"result":"Tie"}]"""),
            Bg(3, 6040, null, "HERO_B", offered: "HERO_B,HERO_C,HERO_G,HERO_H"),
            Bg(2, null, null, "HERO_A"),
        };
        var global = new BgHeroGlobal(4.1, null, null, 0.2);

        var heroes = BattlegroundsStats.Heroes(games, Base, duos: false, id => id == "HERO_A" ? global : null);

        var a = heroes.Single(h => h.HeroCardId == "HERO_A");
        Assert.Equal(3, a.Games);
        Assert.Equal(40, a.NetRating);
        Assert.Equal(8 / 3.0, a.AveragePlacement, 6);
        Assert.Equal(new[] { 1, 1, 0, 0, 1, 0, 0, 0 }, a.PlacementCounts);
        Assert.Equal(1.0, a.CombatWinRate[1]);
        Assert.Equal(0.0, a.CombatWinRate[2]);
        Assert.Equal(2, a.Offered);
        Assert.Equal(1.0, a.PickRate);
        Assert.Same(global, a.Global);

        // HERO_B was offered three times and picked once.
        var b = heroes.Single(h => h.HeroCardId == "HERO_B");
        Assert.Equal(1 / 3.0, b.PickRate!.Value, 6);
        Assert.Null(b.NetRating);
        Assert.Null(b.Global);

        Assert.Equal("HERO_A", BattlegroundsStats.Sort(heroes, BgHeroSort.Games)[0].HeroCardId);
        Assert.Equal("HERO_A", BattlegroundsStats.Sort(heroes, BgHeroSort.AveragePlacement)[0].HeroCardId);
        Assert.Single(BattlegroundsStats.Sort(heroes, BgHeroSort.Games, minGames: 2));
    }

    [Fact]
    public void Duos_heroes_are_not_compared_with_solo_community_numbers()
    {
        var heroes = BattlegroundsStats.Heroes([Bg(2, null, null, mode: "Duos")], id => id, duos: true, _ => new BgHeroGlobal(4, null, null, null));
        var hero = Assert.Single(heroes);
        Assert.Null(hero.Global);
        Assert.Equal(4, hero.PlacementCounts.Count);
    }

    [Fact]
    public void Hero_meta_keeps_the_placement_distribution_and_has_no_invented_combat_win_rate()
    {
        using var doc = JsonDocument.Parse("""
            [{"hero":"Patchwerk","id":"TB_BaconShop_HERO_72","avg_placement":4.16,"pick_rate_value":25.0,
              "placement_distribution":["15.00%","13.00%","17.00%","11.00%","12.00%","11.00%","11.00%","10.00%"]}]
            """);

        var hero = Hearthpulse.Core.Api.HearthpulseData.ParseHeroes(doc.RootElement)["TB_BaconShop_HERO_72"];
        var global = BattlegroundsStats.GlobalOf(hero)!;

        Assert.Equal(8, global.PlacementShares!.Count);
        Assert.Equal(0.15, global.PlacementShares[0], 6);
        // The API's hero list has no per-turn combat win rate: none is shown rather than zeros.
        Assert.Null(global.CombatWinRate);
        Assert.Equal(0.25, global.PickRate);
        Assert.Equal(4.16, global.AveragePlacement);
    }

    [Theory]
    [InlineData("Bronze 10", 1)]
    [InlineData("Platinum 5", 36)]
    [InlineData("Diamond 1", 50)]
    [InlineData("Legend", 51)]
    public void Rank_text_maps_to_star_level(string rank, int stars) =>
        Assert.Equal(stars, ConstructedStats.RankOf(Ranked("Win", rank: rank))!.Value.StarLevel);

    [Fact]
    public void Rank_prefers_saved_numbers_and_reads_legend_ranks()
    {
        Assert.Equal((51, (int?)1204), ConstructedStats.RankOf(Ranked("Win", rank: "Legend 1,204")));
        Assert.Equal((12, (int?)null), ConstructedStats.RankOf(Ranked("Win", rank: "Platinum 5", stars: 12)));
        Assert.Null(ConstructedStats.RankOf(Ranked("Win", rank: "Unranked")));
        Assert.Null(ConstructedStats.RankOf(Ranked("Win")));
    }

    [Fact]
    public void Constructed_summary_splits_play_and_coin()
    {
        var games = new[]
        {
            Ranked("Win", 6, first: true, rank: "Gold 3", at: Now.AddHours(-3)),
            Ranked("Loss", 10, first: false, rank: "Gold 2", at: Now.AddHours(-2)),
            Ranked("Win", 8, first: false, rank: "Gold 3", at: Now.AddHours(-1)),
            Ranked("Win", 9, first: null, mode: "Casual"),
        };

        var summary = ConstructedStats.Summary(games);

        // Turns 0 is a game recorded without them: it does not pull the average down, and alone it gives none.
        Assert.Equal(8.25, ConstructedStats.Summary([.. games, Ranked("Win", 0)]).AverageTurns);
        Assert.Null(ConstructedStats.Summary([Ranked("Win", 0)]).AverageTurns);
        Assert.Equal(new WinLoss(4, 3, 1), summary.Record);
        Assert.Equal(0.75, summary.Record.WinRate);
        Assert.Equal(new WinLoss(1, 1, 0), summary.OnPlay);
        Assert.Equal(new WinLoss(2, 1, 1), summary.OnCoin);
        Assert.Equal(8.25, summary.AverageTurns);
        Assert.Equal(TimeSpan.FromMinutes(10), summary.AverageDuration);
        Assert.Equal("Gold 3", summary.LatestRank);
        Assert.Equal("Gold 2", summary.BestRank);
        Assert.Equal(3, ConstructedStats.RankTimeline(games).Count);
    }

    [Fact]
    public void The_streak_counts_the_newest_games_with_one_result()
    {
        var games = new[]
        {
            Ranked("Win", at: Now.AddHours(-5)),
            Ranked("Loss", at: Now.AddHours(-4)),
            Ranked("Win", at: Now.AddHours(-3)),
            Ranked("Tie", at: Now.AddHours(-2)),
            Ranked("Win", at: Now.AddHours(-1)),
            Ranked(GameRecord.AbandonedResult, at: Now),
        };

        Assert.Equal((2, "Win"), ConstructedStats.Streak(games));
        Assert.Equal((1, "Loss"), ConstructedStats.Streak(games.Take(2)));
        Assert.Equal((0, string.Empty), ConstructedStats.Streak([Ranked("Tie"), Ranked(GameRecord.AbandonedResult)]));
        Assert.Equal((0, string.Empty), ConstructedStats.Streak([]));
    }

    [Fact]
    public void Length_buckets_cover_every_game_length()
    {
        var buckets = ConstructedStats.ByLength([Ranked("Win", 4), Ranked("Loss", 7), Ranked("Win", 7), Ranked("Loss", 15)]);

        Assert.Equal(5, buckets.Count);
        Assert.Equal(new WinLoss(1, 1, 0), buckets[0].Record);
        Assert.Equal(new WinLoss(2, 1, 1), buckets[1].Record);
        Assert.Equal(WinLoss.Empty, buckets[2].Record);
        Assert.Equal(new WinLoss(1, 0, 1), buckets[4].Record);
    }

    [Fact]
    public void Groups_by_class_and_opponent_and_deck()
    {
        var games = new[]
        {
            Ranked("Win", cls: "MAGE", opp: "PRIEST", deck: "Spell Mage"),
            Ranked("Loss", cls: "MAGE", opp: "WARLOCK", deck: "Spell Mage"),
            Ranked("Win", cls: "ROGUE", opp: "PRIEST", deck: "Cycle Rogue"),
        };

        var classes = ConstructedStats.ByPlayerClass(games);
        Assert.Equal("MAGE", classes[0].Key);
        Assert.Equal(new WinLoss(2, 1, 1), classes[0].Record);
        Assert.Null(classes[0].GlobalWinRate);

        var opponents = ConstructedStats.ByOpponentClass(games);
        Assert.Equal(new WinLoss(2, 2, 0), opponents.Single(o => o.Key == "PRIEST").Record);

        var decks = ConstructedStats.Decks(games);
        Assert.Equal(2, decks.Count);
        Assert.Equal(new WinLoss(2, 1, 1), decks.Single(d => d.Name == "Spell Mage").Record);
    }

    [Fact]
    public void Arena_runs_follow_the_deck_id_or_the_loss_limit()
    {
        GameRecord Arena(string result, int hour, string cls = "MAGE", long? deck = null) =>
            Ranked(result, cls: cls, at: Now.AddHours(hour), mode: "Arena", deckId: deck) with { GameType = "GT_ARENA" };

        var games = new[]
        {
            // Run 1 (no deck ids): 2 wins then 3 losses ends it.
            Arena("Win", -20), Arena("Loss", -19), Arena("Win", -18), Arena("Loss", -17), Arena("Loss", -16),
            // Run 2: same class, a new run because the first one ended; its later games name deck 7 (an update
            // started saving ids mid-run), which does not split it.
            Arena("Win", -15), Arena("Win", -14), Arena("Win", -10, deck: 7), Arena("Loss", -9, deck: 7),
            // Run 3: a different deck id is a new run even with the same class.
            Arena("Win", -8, deck: 8),
        };

        var runs = ArenaStats.Runs(games);

        Assert.Equal(3, runs.Count);
        Assert.Equal((2, 3, true), (runs[0].Wins, runs[0].Losses, runs[0].Finished));
        Assert.Equal((3, 1, false), (runs[1].Wins, runs[1].Losses, runs[1].Finished));
        Assert.Equal(7, runs[1].DeckId);
        Assert.Equal(8, runs[2].DeckId);
        Assert.Single(runs[2].Games);

        var summary = ArenaStats.Summary(runs);
        Assert.Equal(3, summary.Runs);
        Assert.Equal(2, summary.AverageWins);
        Assert.Equal(3, summary.BestWins);
        Assert.Equal(new WinLoss(10, 6, 4), summary.Record);

        var mage = Assert.Single(ArenaStats.ByClass(runs));
        Assert.Equal(3, mage.Runs);
        Assert.Equal(2, mage.AverageWins);
    }

    [Fact]
    public void Arena_games_without_a_deck_id_join_the_run_of_the_same_deck()
    {
        GameRecord Arena(string result, int hour, long? deck) =>
            Ranked(result, cls: "PALADIN", at: Now.AddHours(hour), mode: "Arena", deckId: deck) with { GameType = "GT_ARENA" };

        // 4-1 with deck 7, then an imported game without an id, then 7 again: one 7-3 run that ends at 3 losses.
        var runs = ArenaStats.Runs(
        [
            Arena("Win", -10, 7), Arena("Win", -9, 7), Arena("Loss", -8, 7), Arena("Win", -7, 7), Arena("Win", -6, 7),
            Arena("Win", -5, null), Arena("Loss", -4, null), Arena("Win", -3, 7), Arena("Win", -2, 7), Arena("Loss", -1, 7),
        ]);

        var run = Assert.Single(runs);
        Assert.Equal((7, 3, true), (run.Wins, run.Losses, run.Finished));
        Assert.Equal(7, run.DeckId);
    }
}

/// <summary>The final board's badges in the rating chart's hover card: numbers that fit a 60-unit column in both languages.</summary>
[Collection(nameof(GlobalLanguage))]
public sealed class MyStatsBoardTests
{
    [Theory]
    [InlineData(0, "0", "0")]
    [InlineData(186, "186", "186")]
    [InlineData(1240, "1240", "1240")]
    [InlineData(9999, "9999", "9999")]
    [InlineData(10_000, "10k", "10к")]
    [InlineData(12_500, "12.5k", "12,5к")]
    [InlineData(9800, "9800", "9800")]
    [InlineData(99_960, "100k", "100к")]
    [InlineData(125_400, "125k", "125к")]
    [InlineData(-12_000, "-12k", "-12к")]
    [InlineData(int.MinValue, "-2147484k", "-2147484к")]
    public void Board_stats_are_whole_up_to_9999_and_in_thousands_from_10000(int value, string english, string russian)
    {
        try
        {
            Loc.Instance.SetLanguage(Loc.English);
            Assert.Equal(english, Hearthpulse.UI.Main.BoardMinionRow.Stat(value));
            Loc.Instance.SetLanguage(Loc.Russian);
            Assert.Equal(russian, Hearthpulse.UI.Main.BoardMinionRow.Stat(value));
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Fact]
    public void A_board_minion_has_its_own_attack_and_health_texts_and_the_full_numbers_in_its_tip()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var minion = new Hearthpulse.UI.Main.BoardMinionRow("BG21_001", "Cord Puller", 12_500, 9800, Golden: true);
        Assert.Equal("12.5k", minion.AttackText);
        Assert.Equal("9800", minion.HealthText);
        Assert.Equal("Cord Puller: 12,500 attack, 9,800 health", minion.Tip);
        Assert.Equal(new Hearthpulse.Core.Battlegrounds.MinionFace("BG21_001", 12_500, 9800, true), minion.Face);
    }

    [Fact]
    public void A_board_minion_face_built_from_cards_keeps_base_stats_and_printed_deathrattle()
    {
        var cards = Hearthpulse.Core.Cards.CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            [{"id":"BG21_001","dbfId":1001,"name":"Cord Puller","type":"MINION","attack":1,"health":1,"mechanics":["DEATHRATTLE"]}]
            """)));
        var face = Hearthpulse.Core.Battlegrounds.MinionFaces.Build(cards, "BG21_001", 5, 4, true, Hearthpulse.Core.Battlegrounds.FaceMarks.None);
        var minion = new Hearthpulse.UI.Main.BoardMinionRow("BG21_001", "Cord Puller", 5, 4, Golden: true) { Face = face };

        Assert.Equal(Hearthpulse.Core.Battlegrounds.StatTone.Buffed, minion.Face.AttackTone);
        Assert.Equal(Hearthpulse.Core.Battlegrounds.StatTone.Buffed, minion.Face.HealthTone);
        Assert.True(minion.Face.Has(Hearthpulse.Core.Battlegrounds.FaceMarks.Deathrattle));
    }

    [Fact]
    public void Final_board_saves_and_reads_keyword_marks_and_ignores_unknown_fields()
    {
        var parser = new PowerParser(new DateOnly(2026, 11, 20));
        var tracker = new BattlegroundsTracker { Cards = CardDb.Empty };
        parser.AddListener(tracker);
        string[] lines =
        [
            "D 21:00:00.0000000 GameState.DebugPrintPower() - CREATE_GAME",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     GameEntity EntityID=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -         tag=CARDTYPE value=GAME",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     Player EntityID=2 PlayerID=1 GameAccountId=[hi=144115198130930503 lo=1]",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -         tag=CONTROLLER value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -         tag=HERO_ENTITY value=10",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     Player EntityID=3 PlayerID=2 GameAccountId=[hi=0 lo=0]",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -         tag=CONTROLLER value=2",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -         tag=BACON_DUMMY_PLAYER value=1",
            "D 21:00:00.0000000 GameState.DebugPrintGame() - GameType=GT_BATTLEGROUNDS",
            "D 21:00:00.0000000 GameState.DebugPrintGame() - PlayerID=1, PlayerName=Me#1234",
            "D 21:00:00.0000000 GameState.DebugPrintGame() - PlayerID=2, PlayerName=Bob",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - FULL_ENTITY - Creating ID=10 CardID=TB_BaconShop_HERO_41",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CONTROLLER value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CARDTYPE value=HERO",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE value=PLAY",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=PLAYER_ID value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - FULL_ENTITY - Creating ID=20 CardID=BG28_300",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CONTROLLER value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CARDTYPE value=MINION",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE value=PLAY",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE_POSITION value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ATK value=12",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=HEALTH value=9",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=PREMIUM value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=TAUNT value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=DIVINE_SHIELD value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=REBORN value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - FULL_ENTITY - Creating ID=21 CardID=BG21_008",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CONTROLLER value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CARDTYPE value=MINION",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE value=PLAY",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE_POSITION value=2",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ATK value=3",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=HEALTH value=2",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=WINDFURY value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=MEGA_WINDFURY value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=POISONOUS value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=VENOMOUS value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=STEALTH value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - FULL_ENTITY - Creating ID=22 CardID=BG25_001",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CONTROLLER value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CARDTYPE value=MINION",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE value=PLAY",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE_POSITION value=3",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ATK value=4",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=HEALTH value=5",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - FULL_ENTITY - Creating ID=30 CardID=BG25_001",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CONTROLLER value=2",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=CARDTYPE value=MINION",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE value=PLAY",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ZONE_POSITION value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=ATK value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() -     tag=HEALTH value=1",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=BOARD_VISUAL_STATE value=2 ",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - BLOCK_START BlockType=ATTACK Entity=[entityName=X id=20 zone=PLAY zonePos=1 cardId=BG28_300 player=1] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - BLOCK_END",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - TAG_CHANGE Entity=Me#1234 tag=PLAYSTATE value=WON ",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - TAG_CHANGE Entity=10 tag=PLAYER_LEADERBOARD_PLACE value=1 ",
            "D 21:00:00.0000000 GameState.DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE ",
        ];
        foreach (var line in lines)
        {
            parser.Feed(line);
        }

        var record = GameRecords.Build(parser.Game!, tracker, CardDb.Empty, null, "test")!;
        Assert.NotNull(record.FinalBoard);
        using (var doc = JsonDocument.Parse(record.FinalBoard))
        {
            // Plain minions omit "marks" so the JSON stays backward-compatible.
            Assert.False(doc.RootElement[2].TryGetProperty("marks", out _));
        }

        var parsed = BattlegroundsStats.FinalBoard(record);
        Assert.Equal(3, parsed.Count);
        Assert.Equal(FaceMarks.Taunt | FaceMarks.DivineShield | FaceMarks.Reborn, parsed[0].Marks);
        Assert.Equal(FaceMarks.MegaWindfury | FaceMarks.Poisonous | FaceMarks.Stealth, parsed[1].Marks);
        Assert.Equal(FaceMarks.None, parsed[2].Marks);

        // Old records without "marks" read as FaceMarks.None; unknown fields and unknown mark names are ignored.
        var mixed = new GameRecord
        {
            Key = "bg-mixed",
            StartedAt = new DateTime(2026, 11, 20, 21, 0, 0),
            EndedAt = new DateTime(2026, 11, 20, 21, 20, 0),
            Mode = "Battlegrounds",
            HeroCardId = "TB_BaconShop_HERO_41",
            Placement = 1,
            FinalBoard = """
                [
                  {"id":"BG28_300","atk":12,"hp":9,"gold":true},
                  {"id":"BG21_008","atk":3,"hp":2,"gold":false,"marks":["WINDFURY","VENOMOUS","FUTURE_MARK",42],"futureField":true}
                ]
                """,
        };
        var mixedBoard = BattlegroundsStats.FinalBoard(mixed);
        Assert.Equal(FaceMarks.None, mixedBoard[0].Marks);
        Assert.Equal(FaceMarks.Windfury | FaceMarks.Venomous, mixedBoard[1].Marks);

        // Existing consumers (pool and profile) ignore the new field cleanly.
        var pool = Hearthpulse.Core.Pool.PoolDetails.FromHistory(record with { TavernTier = 5 }, null);
        Assert.NotNull(pool);
        Assert.Equal(3, pool.Board.Count);
    }

    [Fact]
    public async Task Bg_rating_chart_passes_final_board_marks_and_printed_deathrattle_to_minion_faces()
    {
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            [{"id":"BG21_001","dbfId":1001,"name":"Cord Puller","type":"MINION","attack":1,"health":1,"mechanics":["DEATHRATTLE"]}]
            """)));
        var history = HistoryStore.InMemory();
        history.Add(new GameRecord
        {
            Key = "bg-marks-chart",
            StartedAt = new DateTime(2026, 11, 20, 21, 0, 0),
            EndedAt = new DateTime(2026, 11, 20, 21, 20, 0),
            Mode = "Battlegrounds",
            HeroCardId = "TB_BaconShop_HERO_41",
            Placement = 1,
            RatingBefore = 6000,
            RatingAfter = 6080,
            FinalBoard = """
                [{"id":"BG21_001","atk":14,"hp":12,"gold":true,"marks":["TAUNT","DIVINE_SHIELD","REBORN"]}]
                """,
        });
        var vm = new Hearthpulse.UI.Main.MainViewModel(history, new AppSettings(), TestDataFolder.App)
        {
            Background = Hearthpulse.UI.Infrastructure.BackgroundWork.Inline,
            SaveSettings = _ => { },
        };
        vm.SetCards(cards);
        await vm.RefreshAsync();

        var point = Assert.IsType<Hearthpulse.UI.Main.BgGamePoint>(Assert.Single(vm.BgRatingChart));
        var minion = Assert.Single(point.Board);
        Assert.Equal(
            FaceMarks.Taunt | FaceMarks.DivineShield | FaceMarks.Reborn | FaceMarks.Deathrattle,
            minion.Face.Marks);
    }
}

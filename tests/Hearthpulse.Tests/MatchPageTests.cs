using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.ReplayRecorderTests;

namespace Hearthpulse.Tests;

/// <summary>The match page model both apps bind to: header, steps from either side, decks, Battlegrounds rounds.</summary>
public sealed class MatchPageTests : IDisposable
{
    private readonly ReplayStore _store = new(Path.Combine(Path.GetTempPath(), $"hp-match-page-{Guid.NewGuid():N}"));

    public void Dispose()
    {
        if (Directory.Exists(_store.Directory))
        {
            Directory.Delete(_store.Directory, recursive: true);
        }
    }

    private static GameRecord Game(string? replay, string mode = "Ranked") => new()
    {
        Key = "20261023123000|velox#21276|GT_RANKED",
        StartedAt = new DateTime(2026, 10, 23, 12, 30, 0),
        EndedAt = new DateTime(2026, 10, 23, 12, 41, 5),
        Mode = mode,
        PlayerName = "velox#21276",
        OpponentName = "Rival#1234",
        PlayerClass = "PRIEST",
        OpponentClass = "WARRIOR",
        Result = "Win",
        Turns = 9,
        WentFirst = false,
        Replay = replay,
    };

    [Fact]
    public void A_game_without_a_replay_says_why()
    {
        var page = MatchPage.Load(Game(null), _store, CardDb.Empty, null);
        Assert.Contains("before Hearthpulse recorded replays", page.Missing);
        Assert.Null(page.Step(0, ReplayPlayer.Local));
        Assert.Equal("Priest vs Warrior", page.Header.Title);
        Assert.Equal("Rival", page.Header.Opponent.Name);
        Assert.Contains(page.Header.Facts, f => f.Value == "You had the Coin");

        var gone = MatchPage.Load(Game("missing.hpr"), _store, CardDb.Empty, null);
        Assert.Contains("gone", gone.Missing);
    }

    [Fact]
    public void The_table_turns_around_and_their_hand_stays_card_backs()
    {
        Record(out var recorder,
        [
            .. Card(62, "", "DECK", 2, ""),
            Zone(62, "HAND"),
            .. Card(66, "BE_012", "PLAY", 1, "MINION", "tag=ATK value=3", "tag=HEALTH value=2"),
        ]);
        var name = _store.Save(Game(null).Key, recorder.Text(new ReplayHeader { OpponentRank = "Gold 2" }));
        var page = MatchPage.Load(Game(name), _store, CardDb.Empty, null);

        Assert.Null(page.Missing);
        Assert.Equal("Gold 2", page.Header.Opponent.Rank);
        var last = page.FrameCount - 1;
        var mine = page.Step(last, ReplayPlayer.Local)!;
        Assert.True(mine.Bottom.IsLocal);
        Assert.Equal("BE_012", Assert.Single(mine.Bottom.Board).CardId);
        // The Battlegrounds token's face is not for Constructed minions.
        Assert.Null(mine.Bottom.Board[0].Face);
        var back = Assert.Single(mine.Top.Hand);
        Assert.True(back.CardBack);
        Assert.Null(back.CardId);
        Assert.Equal(string.Empty, back.Name);

        var theirs = page.Step(last, ReplayPlayer.Opponent)!;
        Assert.False(theirs.Bottom.IsLocal);
        Assert.True(theirs.Top.IsLocal);
        Assert.Contains(page.Actions(last), a => a.Current);
    }

    [Fact]
    public void Analysis_reads_health_board_mana_key_cards_and_the_mulligan()
    {
        string[] events =
        [
            "T 1 L 0",
            "E 1 L PLAY 0 HERO_09 HERO HEALTH=30",
            "E 2 O PLAY 0 HERO_08 HERO HEALTH=30",
            "E 3 L HAND 1 CS2_029 SPELL COST=4",
            "E 4 L HAND 2 BE_012 MINION ATK=3 COST=2 HEALTH=2",
            "S BEGIN_MULLIGAN",
            "V L MULLIGAN_STATE INPUT",
            "C MULLIGAN - CS2_029,BE_012",
            "c BE_012",
            "V L MULLIGAN_STATE DEALING",
            "X 3",
            "E 5 L HAND 1 CS2_182 MINION ATK=4 COST=4 HEALTH=5",
            "V L MULLIGAN_STATE DONE",
            "S MAIN_READY",
            "V L RESOURCES 2",
            "B",
            "E 4 L PLAY 1 BE_012 MINION ATK=3 COST=2 HEALTH=2",
            "P 4 -",
            "V L RESOURCES_USED 2",
            "A 4 2",
            "V 2 DAMAGE 3",
            "T 2 O 30",
            "V O RESOURCES 2",
            "B",
            "E 6 O PLAY 1 CS2_120 MINION ATK=2 COST=2 HEALTH=3",
            "P 6 -",
            "V O RESOURCES_USED 1",
            "A 6 4",
            "V 4 DAMAGE 2",
            "V 6 DAMAGE 3",
            "E 4 L GRAVEYARD 0 BE_012 MINION ATK=3 COST=2 HEALTH=2",
            "E 6 O GRAVEYARD 0 CS2_120 MINION ATK=2 COST=2 HEALTH=3",
            "T 3 L 60",
            "V L RESOURCES 3",
            "V L RESOURCES_USED 0",
            "R WON",
        ];
        var replay = MatchReplay.Parse(ReplayFile.Write(new ReplayHeader(), events))!;
        var analysis = MatchAnalysis.Build(Game(null), replay, CardDb.Empty, null);

        Assert.Equal("3", analysis.Tiles[0].Value);
        Assert.Equal([30.0, 30.0], analysis.LocalHealth.Take(2).Select(h => h!.Value));
        Assert.Equal([27.0, 27.0], analysis.OpponentHealth.Take(2).Select(h => h!.Value));
        Assert.Equal([1.0], analysis.LocalMana);
        Assert.Equal([0.5], analysis.OpponentMana);
        Assert.Equal(("2/2", "1/2"), (analysis.TurnRows[0].Mana, analysis.TurnRows[1].Mana));
        Assert.Equal("1 · You", analysis.TurnRows[0].Label);
        var key = Assert.Single(analysis.KeyCards, k => k.Local);
        Assert.Equal("BE_012", key.CardId);
        Assert.Equal("Turn 1 · +5 board", key.Reason);
        Assert.Equal("BE_012", replay.Frames[key.Frame].Action.CardId);
        Assert.Equal(["Replaced", "Kept"], analysis.Mulligan.Select(m => m.Choice));
        Assert.Equal(["CS2_182"], analysis.MulliganReceived);
        Assert.Contains("community meta", analysis.MulliganNote);
        Assert.Empty(analysis.Meta);

        // The match page stars that one action in the turn's list, with the reason as its tooltip; the header says won.
        var page = MatchPage.Load(Game(_store.Save(Game(null).Key, ReplayFile.Write(new ReplayHeader(), events))), _store, CardDb.Empty, null);
        Assert.True(page.Header.Won);
        Assert.False(page.Header.Lost);
        var marked = Assert.Single(page.Actions(key.Frame), a => a.Key);
        Assert.Equal((key.Frame, "BE_012", true, "Turn 1 · +5 board"), (marked.Frame, marked.CardId, marked.Local, marked.KeyReason));
        Assert.All(page.Actions(key.Frame).Where(a => !a.Key), a => Assert.Null(a.KeyReason));
    }

    [Fact]
    public void Your_deck_counts_draws_from_the_deck_only_and_says_which_cards_were_not_drawn()
    {
        // Torch (CATA_585) "returns to your hand" after it is played: the copy back in the hand is a new card there, not a
        // second draw (a real game read "drawn ×3" for a deck of two Torches, only one of them ever drawn).
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            [
              {"id":"HERO_01","dbfId":7,"name":"Garrosh Hellscream","type":"HERO","cardClass":"WARRIOR","set":"CORE"},
              {"id":"CATA_585","dbfId":123164,"name":"Torch","cost":1,"type":"SPELL","cardClass":"WARRIOR","set":"CATACLYSM","collectible":true,"rarity":"RARE"},
              {"id":"EX1_391","dbfId":1659,"name":"Slam","cost":2,"type":"SPELL","cardClass":"WARRIOR","set":"EXPERT1","collectible":true,"rarity":"COMMON"}
            ]
            """)));
        var code = DeckString.Encode(new Dictionary<string, int> { ["CATA_585"] = 2, ["EX1_391"] = 1 }, "WARRIOR", "Standard", cards);
        Assert.NotNull(code);
        Record(out var recorder,
        [
            .. Card(41, "CATA_585", "DECK", 1, "SPELL"),
            Zone(41, "HAND", "CATA_585", player: 1),
            Zone(41, "PLAY", "CATA_585", player: 1),
            .. Card(42, "CATA_585", "HAND", 1, "SPELL", "tag=CREATOR value=41"),
            Zone(41, "GRAVEYARD", "CATA_585", player: 1),
        ]);
        var game = Game(null) with { PlayerClass = "WARRIOR", DeckCode = code };
        var name = _store.Save(game.Key, recorder.Text(new ReplayHeader()));
        var replay = MatchReplay.Parse(recorder.Text(new ReplayHeader()))!;
        Assert.Equal(new ShownCard("CATA_585", 3, 1), Assert.Single(replay.LocalDrawn));
        Assert.Equal(2, replay.LocalHandEntries.Count(e => e.CardId == "CATA_585"));

        var page = MatchPage.Load(game with { Replay = name }, _store, cards, null);

        var torch = Assert.Single(page.LocalDeck, r => r.CardId == "CATA_585");
        Assert.Equal(("×2", "drawn", true), (torch.Count, torch.Note, torch.Used));
        var slam = Assert.Single(page.LocalDeck, r => r.CardId == "EX1_391");
        Assert.Equal((string.Empty, "not drawn", false), (slam.Count, slam.Note, slam.Used));
    }

    [Fact]
    public void Battlegrounds_rounds_and_lobby_are_shown()
    {
        var data = new BattlegroundsReplayData
        {
            Rounds = [new BattlegroundsRound { Turn = 4, Tier = 3, Health = 28, Board = [new ReplayMinion("BG_X", 4, 5, false)], Result = "Loss", DamageTaken = 6 }],
            Lobby = [new BattlegroundsLobbyHero("TB_BaconShop_HERO_08", 3, true), new BattlegroundsLobbyHero("TB_BaconShop_HERO_01", 1, false)],
        };
        var game = Game(null, "Battlegrounds") with { Placement = 3, HeroCardId = "TB_BaconShop_HERO_08" };
        var name = _store.Save(game.Key, ReplayFile.WriteBattlegrounds(new ReplayHeader(), data));
        var page = MatchPage.Load(game with { Replay = name }, _store, CardDb.Empty, null);

        Assert.True(page.IsBattlegrounds);
        Assert.Equal("3rd place", page.Header.Result);
        var round = Assert.Single(page.Rounds);
        Assert.Equal(("Lost · 6 damage", "Loss"), (round.Result, round.ResultKey));
        Assert.Equal(4, Assert.Single(round.Board).Attack);
        Assert.Equal(["3rd", "1st"], page.Lobby.Select(l => l.Place));
    }

    [Fact]
    public void Battlegrounds_round_minions_and_offers_carry_token_faces()
    {
        var data = new BattlegroundsReplayData
        {
            Rounds =
            [
                new BattlegroundsRound
                {
                    Turn = 6, Tier = 4, Health = 25,
                    Board = [new ReplayMinion("BGS_071", 574, 527, false), new ReplayMinion("BGS_071", 6, 4, true), new ReplayMinion("BG99_NEW", 9, 9, false)],
                    OpponentHero = "TB_BaconShop_HERO_01",
                    OpponentBoard = [new ReplayMinion("BG19_010", 3, 3, false)],
                    Shop = ["BG19_010", "BG28_810", "TB_BaconUps_123"],
                    Result = "Win", DamageDealt = 4,
                },
            ],
        };
        var game = Game(null, "Battlegrounds") with { Placement = 2, HeroCardId = "TB_BaconShop_HERO_08" };
        var name = _store.Save(game.Key, ReplayFile.WriteBattlegrounds(new ReplayHeader(), data));
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            [
              {"id":"BGS_071","dbfId":1001,"name":"Deflect-o-Bot","attack":3,"health":2,"type":"MINION","techLevel":3,"battlegroundsPremiumDbfId":1002},
              {"id":"TB_BaconUps_123","dbfId":1002,"name":"Deflect-o-Bot","attack":6,"health":4,"type":"MINION","techLevel":3,"battlegroundsNormalDbfId":1001},
              {"id":"BG19_010","dbfId":1003,"name":"Sinrunner Blanchy","attack":3,"health":3,"type":"MINION","techLevel":4,"mechanics":["DEATHRATTLE"]},
              {"id":"BG28_810","dbfId":1004,"name":"Tavern Spell","type":"BATTLEGROUND_SPELL","techLevel":1}
            ]
            """)));
        var page = MatchPage.Load(game with { Replay = name }, _store, cards, null);

        var round = Assert.Single(page.Rounds);
        Assert.Equal(
            [("BGS_071", false, StatTone.Buffed, StatTone.Buffed), ("BGS_071", true, StatTone.Plain, StatTone.Plain), ("BG99_NEW", false, StatTone.Plain, StatTone.Plain)],
            round.Board.Select(c => (c.Face!.CardId, c.Face.Golden, c.Face.AttackTone, c.Face.HealthTone)));
        var theirs = Assert.Single(round.OpponentBoard).Face!;
        Assert.Equal((3, 3, FaceMarks.Deathrattle), (theirs.Attack, theirs.Health, theirs.Marks));
        // Offers: printed stats, no tier on the token; a spell has no face.
        var offer = round.Shop[0].Face!;
        Assert.Equal((3, 3, 0, StatTone.Plain, true), (offer.Attack, offer.Health, offer.Tier, offer.AttackTone, offer.Has(FaceMarks.Deathrattle)));
        Assert.Null(round.Shop[1].Face);
        Assert.False(round.Shop[1].ShowStats);
        // A golden offer comes under the golden card's own id: golden frame, its printed stats plain.
        var golden = round.Shop[2].Face!;
        Assert.Equal((true, 6, 4, StatTone.Plain, StatTone.Plain), (golden.Golden, golden.Attack, golden.Health, golden.AttackTone, golden.HealthTone));
    }
}

using System.Globalization;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Tests.ReplayRecorderTests;

namespace Hearthpulse.Tests;

/// <summary>
/// The created flag of the opponent's plays (TASK-2026-11-26-pro-collection A7): <c>oplays</c> rows are
/// <c>[turn, card, created]</c>, 1 for a card that was not in the opponent's starting deck, so the pool guesses the
/// opponent's archetype from the cards <see cref="ArchetypeGuess"/> reads in the app.
/// </summary>
public sealed partial class GameStatsTests
{
    private const string TheirPlay =
        "DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={0} zone=HAND zonePos=1 cardId= player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ";

    private static readonly CardDb PriestCards = CardDb.Parse("enUS", new MemoryStream("""
        [
          {"id":"HERO_11","dbfId":78065,"type":"HERO","cardClass":"DEATHKNIGHT"},
          {"id":"HERO_09","dbfId":813,"type":"HERO","cardClass":"PRIEST"},
          {"id":"CARD_A","dbfId":1001,"type":"SPELL","cost":1,"cardClass":"DEATHKNIGHT"},
          {"id":"CARD_B","dbfId":1002,"type":"MINION","cost":2,"cardClass":"DEATHKNIGHT"},
          {"id":"CARD_C","dbfId":1003,"type":"MINION","cost":3,"cardClass":"DEATHKNIGHT"},
          {"id":"CARD_D","dbfId":1004,"type":"MINION","cost":4,"cardClass":"DEATHKNIGHT"},
          {"id":"GAME_005","dbfId":1746,"type":"SPELL","cost":0},
          {"id":"PRIEST_X","dbfId":2001,"type":"MINION","cardClass":"PRIEST"},
          {"id":"PRIEST_Y","dbfId":2002,"type":"MINION","cardClass":"PRIEST"},
          {"id":"PRIEST_Z","dbfId":2003,"type":"MINION","cardClass":"PRIEST"},
          {"id":"PRIEST_W","dbfId":2004,"type":"MINION","cardClass":"PRIEST"},
          {"id":"PRIEST_V","dbfId":2005,"type":"MINION","cardClass":"PRIEST"},
          {"id":"PRIEST_U","dbfId":2006,"type":"MINION","cardClass":"PRIEST"}
        ]
        """u8.ToArray()));

    /// <summary>
    /// Quest Priest is the three cards the opponent plays from its deck; Control Priest holds one of them and the three
    /// it plays after the game made them. Key and name alike: the history row names either.
    /// </summary>
    private static readonly ConstructedMeta PriestMeta = new("standard", "all", "past_week", DateTime.MinValue, 0,
    [
        new MetaArchetype(1, "Quest Priest", "Quest Priest", "PRIEST", 1000, 520, 0.52, 0.05, 0, 0, 0, 0, ["PRIEST_X", "PRIEST_Y", "PRIEST_Z"], []),
        new MetaArchetype(2, "Control Priest", "Control Priest", "PRIEST", 900, 450, 0.5, 0.05, 0, 0, 0, 0, ["PRIEST_W", "PRIEST_V", "PRIEST_U", "PRIEST_Y"], []),
    ], []);

    private static string GameEntity(string tag, string value) => $"DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag={tag} value={value} ";

    private static string[] CurrentPlayer(int local, int opponent) =>
    [
        $"DebugPrintPower() - TAG_CHANGE Entity=2 tag=CURRENT_PLAYER value={local} ",
        $"DebugPrintPower() - TAG_CHANGE Entity=3 tag=CURRENT_PLAYER value={opponent} ",
    ];

    /// <summary>Our deck card <paramref name="id"/> shown in hand as <paramref name="cardId"/>.</summary>
    private static string[] OurCard(int id, string cardId, string type) =>
    [
        $"DebugPrintPower() - SHOW_ENTITY - Updating Entity={id} CardID={cardId}",
        "DebugPrintPower() -     tag=CONTROLLER value=1",
        $"DebugPrintPower() -     tag=CARDTYPE value={type}",
        "DebugPrintPower() -     tag=ZONE value=HAND",
    ];

    /// <summary>A card back made in the opponent's hand during the game (a Discover, a copy): no card id until played.</summary>
    private static string[] MadeForThem(int id) => Card(id, "", "HAND", 2, "", "tag=CREATOR value=41");

    /// <summary>Their card back <paramref name="id"/> played, the log naming it on its way to the table, as a real log does.</summary>
    private static string[] TheyPlay(int id, string cardId, string type = "MINION") =>
    [
        string.Format(CultureInfo.InvariantCulture, TheirPlay, id),
        $"DebugPrintPower() -     SHOW_ENTITY - Updating Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=HAND zonePos=1 cardId= player=2] CardID={cardId}",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        $"DebugPrintPower() -         tag=CARDTYPE value={type}",
        "DebugPrintPower() -         tag=ZONE value=PLAY",
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// Our turn 4: we cast Polymorph on their minion <paramref name="id"/> and it turns into a Sheep, as the log of 25.11
    /// 18:09 turns a minion on the table (Hearthstone_2026_11_25_17_33_10/Power.log line 49113: CHANGE_ENTITY, CREATOR
    /// among its tags).
    /// </summary>
    private static string[] WePolymorph(int id, string cardId) =>
    [
        GameEntity("TURN", "7"),
        .. CurrentPlayer(1, 0),
        .. OurCard(8, "CS2_022", "SPELL"),
        $"DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName=Polymorph id=8 zone=HAND zonePos=1 cardId=CS2_022 player=1] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=[entityName={cardId} id={id} zone=PLAY zonePos=1 cardId={cardId} player=2] SubOption=-1 ",
        "DebugPrintPower() -     TAG_CHANGE Entity=[entityName=Polymorph id=8 zone=HAND zonePos=1 cardId=CS2_022 player=1] tag=ZONE value=PLAY ",
        $"DebugPrintPower() -     BLOCK_START BlockType=POWER Entity=[entityName=Polymorph id=8 zone=PLAY zonePos=0 cardId=CS2_022 player=1] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=[entityName={cardId} id={id} zone=PLAY zonePos=1 cardId={cardId} player=2] SubOption=-1 ",
        $"DebugPrintPower() -         CHANGE_ENTITY - Updating Entity=[entityName={cardId} id={id} zone=PLAY zonePos=1 cardId={cardId} player=2] CardID=CS2_tk1",
        "DebugPrintPower() -             tag=CARDTYPE value=MINION",
        "DebugPrintPower() -             tag=CREATOR value=8",
        "DebugPrintPower() -             tag=TIMES_BEEN_TRANSFORMED value=1",
        "DebugPrintPower() -     BLOCK_END",
        "DebugPrintPower() -     TAG_CHANGE Entity=[entityName=Polymorph id=8 zone=PLAY zonePos=0 cardId=CS2_022 player=1] tag=ZONE value=GRAVEYARD ",
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// A Ranked Standard game, Death Knight (us, first) against Priest. The opponent plays three cards of its starting
    /// deck (PRIEST_X, Y, Z on its turns 1, 2, 3), its Coin, three cards the game made in its hand (PRIEST_W, V, U), a
    /// made copy of PRIEST_X, and our CARD_D it took from our hand. <paramref name="theirTurn1"/> follows their PRIEST_X;
    /// <paramref name="ourTurn4"/> comes before the game ends.
    /// </summary>
    private static string[] PriestGame(bool mulligan = true, string[]? theirTurn1 = null, string[]? ourTurn4 = null) =>
    [
        "DebugPrintPower() - CREATE_GAME",
        "DebugPrintPower() -     GameEntity EntityID=1",
        "DebugPrintPower() -         tag=CARDTYPE value=GAME",
        "DebugPrintPower() -     Player EntityID=2 PlayerID=1 GameAccountId=[hi=144115198130930503 lo=11]",
        "DebugPrintPower() -         tag=CONTROLLER value=1",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() -         tag=HERO_ENTITY value=40",
        "DebugPrintPower() -     Player EntityID=3 PlayerID=2 GameAccountId=[hi=144115198130930503 lo=22]",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() -         tag=HERO_ENTITY value=41",
        .. Enumerable.Range(4, 6).SelectMany(id => Card(id, "", "DECK", 1, "")),
        .. Enumerable.Range(20, 6).SelectMany(id => Card(id, "", "DECK", 2, "")),
        .. Card(40, "HERO_11", "PLAY", 1, "HERO"),
        .. Card(41, "HERO_09", "PLAY", 2, "HERO"),
        "DebugPrintPower() - TAG_CHANGE Entity=2 tag=FIRST_PLAYER value=1 ",
        GameEntity("TURN", "1"),
        .. OurCard(4, "CARD_A", "SPELL"),
        .. OurCard(5, "CARD_B", "MINION"),
        .. OurCard(6, "CARD_C", "MINION"),
        Zone(20, "HAND"),
        Zone(21, "HAND"),
        Zone(22, "HAND"),
        Zone(23, "HAND"),
        // The second player's Coin: a card back in its hand until it is played.
        .. Card(68, "", "HAND", 2, ""),
        "DebugPrintGame() - GameType=GT_RANKED",
        "DebugPrintGame() - FormatType=FT_STANDARD",
        "DebugPrintGame() - PlayerID=1, PlayerName=Me#1",
        "DebugPrintGame() - PlayerID=2, PlayerName=You#2",
        GameEntity("STEP", "BEGIN_MULLIGAN"),
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1 tag=MULLIGAN_STATE value=INPUT ",
        "DebugPrintPower() - TAG_CHANGE Entity=You#2 tag=MULLIGAN_STATE value=INPUT ",
        .. mulligan
            ? (string[])
            [
                "DebugPrintEntityChoices() - id=1 Player=Me#1 TaskList= ChoiceType=MULLIGAN CountMin=0 CountMax=3",
                "DebugPrintEntityChoices() -   Source=GameEntity",
                "DebugPrintEntityChoices() -   Entities[0]=[entityName=UNKNOWN ENTITY [cardType=INVALID] id=4 zone=DECK zonePos=0 cardId= player=1]",
                "DebugPrintEntityChoices() -   Entities[1]=[entityName=UNKNOWN ENTITY [cardType=INVALID] id=5 zone=DECK zonePos=0 cardId= player=1]",
                "DebugPrintEntityChoices() -   Entities[2]=[entityName=UNKNOWN ENTITY [cardType=INVALID] id=6 zone=DECK zonePos=0 cardId= player=1]",
                "DebugPrintEntitiesChosen() - id=1 Player=Me#1 EntitiesCount=0",
            ]
            : [],
        "DebugPrintPower() - TAG_CHANGE Entity=You#2 tag=MULLIGAN_STATE value=DONE ",
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1 tag=MULLIGAN_STATE value=DONE ",
        GameEntity("STEP", "MAIN_READY"),
        .. CurrentPlayer(1, 0),
        // Their turn 1: a deck card and the Coin.
        GameEntity("TURN", "2"),
        .. CurrentPlayer(0, 1),
        Zone(24, "HAND"),
        .. TheyPlay(20, "PRIEST_X"),
        .. theirTurn1 ?? [],
        .. TheyPlay(68, "GAME_005", "SPELL"),
        GameEntity("TURN", "3"),
        .. CurrentPlayer(1, 0),
        .. OurCard(7, "CARD_D", "MINION"),
        // Their turn 2: a deck card, then two cards the game made in their hand, one of them a copy of PRIEST_X.
        GameEntity("TURN", "4"),
        .. CurrentPlayer(0, 1),
        .. MadeForThem(50),
        .. MadeForThem(51),
        .. TheyPlay(21, "PRIEST_Y"),
        .. TheyPlay(50, "PRIEST_W"),
        .. TheyPlay(51, "PRIEST_X"),
        GameEntity("TURN", "5"),
        .. CurrentPlayer(1, 0),
        // Their turn 3: a deck card, two made ones, and our CARD_D taken from our hand.
        GameEntity("TURN", "6"),
        .. CurrentPlayer(0, 1),
        .. MadeForThem(52),
        .. MadeForThem(53),
        .. TheyPlay(22, "PRIEST_Z"),
        .. TheyPlay(52, "PRIEST_V"),
        .. TheyPlay(53, "PRIEST_U"),
        "DebugPrintPower() - TAG_CHANGE Entity=[entityName=E7 id=7 zone=HAND zonePos=1 cardId=CARD_D player=1] tag=CONTROLLER value=2 ",
        "DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName=E7 id=7 zone=HAND zonePos=1 cardId=CARD_D player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        "DebugPrintPower() -     TAG_CHANGE Entity=[entityName=E7 id=7 zone=HAND zonePos=1 cardId=CARD_D player=2] tag=ZONE value=PLAY ",
        "DebugPrintPower() - BLOCK_END",
        .. ourTurn4 ?? [],
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1 tag=PLAYSTATE value=WON ",
        "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE ",
    ];

    private static (GameRecord Row, string Replay) PlayPriestGame(bool mulligan = true) => PlayPriestGame(PriestGame(mulligan));

    /// <summary>The game's history row (as <see cref="GameRecords.Build"/> saves it, archetype guess included) and its replay file.</summary>
    private static (GameRecord Row, string Replay) PlayPriestGame(string[] lines)
    {
        var parser = new PowerParser(new DateOnly(2026, 11, 30));
        var battlegrounds = new BattlegroundsTracker { Cards = PriestCards };
        var facts = new GameFactsTracker();
        var recorder = new ReplayRecorder();
        GameRecord? row = null;
        string? replay = null;
        parser.AddListener(battlegrounds);
        parser.AddListener(facts);
        parser.AddListener(recorder);
        parser.AddListener(new GameEnd(game =>
        {
            row = GameRecords.Build(game, battlegrounds, PriestCards, null, "test", facts: facts, meta: PriestMeta);
            replay = recorder.Text(new ReplayHeader());
        }));
        Feed(parser, lines);
        parser.Flush();
        Assert.NotNull(row);
        Assert.NotNull(replay);
        return (row, replay);
    }

    private sealed class GameEnd(Action<GameState> ended) : IPowerListener
    {
        public void OnGameEnded(GameState game) => ended(game);
    }

    private static List<JsonArray> Rows(JsonObject record) => record["oplays"]!.AsArray().Select(r => r!.AsArray()).ToList();

    /// <summary>The cards the pool counts for the opponent's archetype: every row but one flagged created (server seenOf).</summary>
    private static List<string> PoolSeen(IEnumerable<JsonArray> rows) =>
        rows.Where(r => r.Count < 3 || (int)r[2]! != 1).Select(r => (string)r[1]!).ToList();

    [Fact]
    public void The_opponents_plays_flag_every_card_its_starting_deck_did_not_hold()
    {
        var (row, replay) = PlayPriestGame();
        Assert.NotNull(row.Mulligan);
        Assert.Equal([new CardTurn("PRIEST_X", 1), new CardTurn("PRIEST_Y", 2), new CardTurn("PRIEST_Z", 3)], GameCards.Turns(row.OpponentCards));

        var record = GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        // Made during the game (the copy of PRIEST_X too), the Coin and the card taken from us: 1. Turns are the
        // opponent's own.
        Assert.Equal(
            """[[1,"PRIEST_X",0],[1,"GAME_005",1],[2,"PRIEST_Y",0],[2,"PRIEST_W",1],[2,"PRIEST_X",1],[3,"PRIEST_Z",0],[3,"PRIEST_V",1],[3,"PRIEST_U",1],[3,"CARD_D",1]]""",
            record["oplays"]!.ToJsonString());
    }

    [Fact]
    public void A_deck_play_flags_one_row_of_its_turn_so_a_made_copy_on_that_turn_or_before_it_is_1()
    {
        // Their turn 1 also has a made copy of PRIEST_X, played after the deck one, and a made copy of PRIEST_Y, whose
        // deck copy comes on turn 2.
        var (row, replay) = PlayPriestGame(PriestGame(theirTurn1:
        [
            .. MadeForThem(60), .. TheyPlay(60, "PRIEST_X"),
            .. MadeForThem(61), .. TheyPlay(61, "PRIEST_Y"),
        ]));
        Assert.Equal([new CardTurn("PRIEST_X", 1), new CardTurn("PRIEST_Y", 2), new CardTurn("PRIEST_Z", 3)], GameCards.Turns(row.OpponentCards));

        var record = GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        Assert.Equal(
            """[[1,"PRIEST_X",0],[1,"PRIEST_X",1],[1,"PRIEST_Y",1],[1,"GAME_005",1],[2,"PRIEST_Y",0],[2,"PRIEST_W",1],[2,"PRIEST_X",1],[3,"PRIEST_Z",0],[3,"PRIEST_V",1],[3,"PRIEST_U",1],[3,"CARD_D",1]]""",
            record["oplays"]!.ToJsonString());
    }

    [Fact]
    public void The_pool_reads_the_opponents_archetype_from_the_cards_the_app_reads()
    {
        var (row, replay) = PlayPriestGame();
        var rows = Rows(GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!);

        // The app's call from the deck cards PRIEST_X, Y and Z; the pool, leaving the flagged rows out, reads the same.
        Assert.Equal("Quest Priest", row.OpponentArchetype);
        Assert.Equal(row.OpponentArchetype, ArchetypeGuess.FromSeenCards(PriestMeta, row.OpponentClass, PoolSeen(rows))?.Name);
        Assert.Equal(GameCards.Turns(row.OpponentCards).Select(c => c.CardId).Order(StringComparer.Ordinal),
            PoolSeen(rows).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

        // Every shown card counted, as before the flag: the made Control Priest cards make the call unclear.
        Assert.Null(ArchetypeGuess.FromSeenCards(PriestMeta, row.OpponentClass, rows.Select(r => (string)r[1]!)));
    }

    [Fact]
    public void A_deck_card_transformed_after_its_play_is_the_card_it_was_played_as()
    {
        // We turn their PRIEST_Z into a Sheep on our turn 4: the row keeps PRIEST_Z, so the record flags it as a deck
        // card and the app and the pool both read Quest Priest.
        var (row, replay) = PlayPriestGame(PriestGame(ourTurn4: WePolymorph(22, "PRIEST_Z")));
        Assert.Equal([new CardTurn("PRIEST_X", 1), new CardTurn("PRIEST_Y", 2), new CardTurn("PRIEST_Z", 3)], GameCards.Turns(row.OpponentCards));
        Assert.Equal("Quest Priest", row.OpponentArchetype);

        var rows = Rows(GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!);
        Assert.Equal("""[3,"PRIEST_Z",0]""", rows.Single(r => (string)r[1]! == "PRIEST_Z").ToJsonString());
        Assert.Equal(row.OpponentArchetype, ArchetypeGuess.FromSeenCards(PriestMeta, row.OpponentClass, PoolSeen(rows))?.Name);
    }

    [Fact]
    public void A_game_picked_up_after_its_mulligan_flags_the_opponents_plays_from_its_row()
    {
        // A reconnect: the log missed the mulligan, but the row has the opponent's deck plays the app's archetype guess
        // read, so the record flags the plays as the whole game's and the pool reads the same archetype.
        var (picked, replay) = PlayPriestGame(mulligan: false);
        Assert.Null(picked.Mulligan);
        Assert.Equal("Quest Priest", picked.OpponentArchetype);
        var (whole, wholeReplay) = PlayPriestGame();

        var record = GameStatsRecord.Build(picked, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        Assert.Equal(GameStatsRecord.Build(whole, new string('a', 32), wholeReplay, null, PriestCards, "0.30.0")!["oplays"]!.ToJsonString(),
            record["oplays"]!.ToJsonString());
        Assert.Equal(picked.OpponentArchetype, ArchetypeGuess.FromSeenCards(PriestMeta, picked.OpponentClass, PoolSeen(Rows(record)))?.Name);
    }

    [Fact]
    public void Without_the_games_card_facts_the_opponents_plays_go_without_the_flag()
    {
        // Neither a mulligan nor the opponent's deck plays in the row (Arena, Brawl; a game picked up whose row has none):
        // nothing tells a deck card from a made one, so the rows stay [turn, card] and the pool counts them all.
        var (picked, replay) = PlayPriestGame(mulligan: false);
        var (row, _) = PlayPriestGame();
        foreach (var game in new[] { picked with { OpponentCards = null }, row with { Mode = "Arena", GameType = "GT_ARENA", Mulligan = null, OpponentCards = null } })
        {
            var rows = Rows(GameStatsRecord.Build(game, new string('a', 32), replay, null, PriestCards, "0.30.0")!);
            Assert.Equal(9, rows.Count);
            Assert.All(rows, r => Assert.Equal(2, r.Count));
        }
    }

    [Fact]
    public void A_game_whose_opponent_played_no_deck_card_flags_every_play()
    {
        // The row's opponent cards are null when there were none: with the mulligan recorded, that is known.
        var (row, replay) = PlayPriestGame();
        var rows = Rows(GameStatsRecord.Build(row with { OpponentCards = null }, new string('a', 32), replay, null, PriestCards, "0.30.0")!);
        Assert.All(rows, r => Assert.Equal(1, (int)r[2]!));
        Assert.Empty(PoolSeen(rows));
    }
}

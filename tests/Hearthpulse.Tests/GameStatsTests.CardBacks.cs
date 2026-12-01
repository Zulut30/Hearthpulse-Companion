using System.Globalization;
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
/// The opponent's quest, objective and Secret in its plays (TASK-2026-11-26-pro-collection A10): the quest is face up
/// from its play; a card back it played into the secret zone takes the card the history row counts for it, so the pool
/// reads the opponent's archetype from the cards <see cref="ArchetypeGuess"/> reads in the app.
/// </summary>
public sealed partial class GameStatsTests
{
    /// <summary>Quest Priest: the quest, the Secret and the objective the opponent plays, and one card it plays face up.</summary>
    private static readonly ConstructedMeta QuestMeta = new("standard", "all", "past_week", DateTime.MinValue, 0,
    [
        new MetaArchetype(1, "Quest Priest", "Quest Priest", "PRIEST", 1000, 520, 0.52, 0.05, 0, 0, 0, 0, ["PRIEST_Q", "PRIEST_S", "PRIEST_O", "PRIEST_Y"], []),
    ], []);

    /// <summary>Their card back <paramref name="id"/> played face down as a Secret, in the order of the log of 24.11 16:11.</summary>
    private static string[] TheyPlaySecret(int id) =>
    [
        string.Format(CultureInfo.InvariantCulture, TheirPlay, id),
        Tag(id, "ZONE_POSITION", "0"),
        Tag(id, "SECRET", "1"),
        Tag(id, "COST", "2"),
        Tag(id, "ZONE", "SECRET"),
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// Their card <paramref name="id"/> played as an objective, as the log of 24.11 18:28 plays LEG_TTN_908
    /// (Hearthstone_2026_11_24_18_22_48/Power.log line 12595): named on its way into the secret zone, OBJECTIVE=1 after
    /// ZONE=SECRET.
    /// </summary>
    private static string[] TheyPlayObjective(int id, string cardId) =>
    [
        string.Format(CultureInfo.InvariantCulture, TheirPlay, id),
        Tag(id, "ZONE_POSITION", "0"),
        Tag(id, "SECRET", "0"),
        .. Show(id, cardId, "tag=CONTROLLER value=2", "tag=CARDTYPE value=SPELL", "tag=COST value=4", "tag=ZONE value=SECRET",
            "tag=ZONE_POSITION value=0", "tag=QUEST_PROGRESS_TOTAL value=3", "tag=OBJECTIVE value=1"),
        Tag(id, "3736", "1"),
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// Our minion <paramref name="id"/> played, and their Secret <paramref name="secret"/> going off: shown where it is,
    /// SECRET=1 among its tags, then put in the graveyard (the log of 24.11 16:12, MAW_006).
    /// </summary>
    private static string[] WePlayIntoTheirSecret(int id, string cardId, int secret, string secretCardId) =>
    [
        $"DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName={cardId} id={id} zone=HAND zonePos=1 cardId={cardId} player=1] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        $"DebugPrintPower() -     TAG_CHANGE Entity=[entityName={cardId} id={id} zone=HAND zonePos=1 cardId={cardId} player=1] tag=ZONE value=PLAY ",
        $"DebugPrintPower() -     SHOW_ENTITY - Updating Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={secret} zone=SECRET zonePos=0 cardId= player=2] CardID={secretCardId}",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        "DebugPrintPower() -         tag=CARDTYPE value=SPELL",
        "DebugPrintPower() -         tag=COST value=2",
        "DebugPrintPower() -         tag=SECRET value=1",
        "DebugPrintPower() -         tag=ZONE_POSITION value=0",
        $"DebugPrintPower() -     TAG_CHANGE Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={secret} zone=SECRET zonePos=0 cardId= player=2] tag=NUM_TURNS_IN_PLAY value=0 ",
        $"DebugPrintPower() -     BLOCK_START BlockType=TRIGGER Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={secret} zone=SECRET zonePos=0 cardId= player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=-1 Target=0 SubOption=-1 TriggerKeyword=SECRET",
        "DebugPrintPower() -     BLOCK_END",
        $"DebugPrintPower() -     TAG_CHANGE Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={secret} zone=SECRET zonePos=0 cardId= player=2] tag=ZONE value=GRAVEYARD ",
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// Death Knight (us, first) against Priest, Ranked. Their turn 1: the quest PRIEST_Q; 2: a Secret (PRIEST_S, going off
    /// on our turn 3) and a location PRIEST_L; 3: an objective PRIEST_O (ending on turn 4), the location used, a minion
    /// PRIEST_Y, a Secret that never goes off; 4: an objective PRIEST_P still in play at the end.
    /// </summary>
    private static string[] QuestGame() =>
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
        .. Enumerable.Range(20, 7).SelectMany(id => Card(id, "", "DECK", 2, "")),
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
        "DebugPrintGame() - GameType=GT_RANKED",
        "DebugPrintGame() - FormatType=FT_STANDARD",
        "DebugPrintGame() - PlayerID=1, PlayerName=Me#1",
        "DebugPrintGame() - PlayerID=2, PlayerName=You#2",
        GameEntity("STEP", "BEGIN_MULLIGAN"),
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1 tag=MULLIGAN_STATE value=INPUT ",
        "DebugPrintPower() - TAG_CHANGE Entity=You#2 tag=MULLIGAN_STATE value=INPUT ",
        "DebugPrintEntityChoices() - id=1 Player=Me#1 TaskList= ChoiceType=MULLIGAN CountMin=0 CountMax=3",
        "DebugPrintEntityChoices() -   Source=GameEntity",
        "DebugPrintEntityChoices() -   Entities[0]=[entityName=UNKNOWN ENTITY [cardType=INVALID] id=4 zone=DECK zonePos=0 cardId= player=1]",
        "DebugPrintEntityChoices() -   Entities[1]=[entityName=UNKNOWN ENTITY [cardType=INVALID] id=5 zone=DECK zonePos=0 cardId= player=1]",
        "DebugPrintEntityChoices() -   Entities[2]=[entityName=UNKNOWN ENTITY [cardType=INVALID] id=6 zone=DECK zonePos=0 cardId= player=1]",
        "DebugPrintEntitiesChosen() - id=1 Player=Me#1 EntitiesCount=0",
        "DebugPrintPower() - TAG_CHANGE Entity=You#2 tag=MULLIGAN_STATE value=DONE ",
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1 tag=MULLIGAN_STATE value=DONE ",
        GameEntity("STEP", "MAIN_READY"),
        .. CurrentPlayer(1, 0),
        // Their turn 1: the quest.
        GameEntity("TURN", "2"),
        .. CurrentPlayer(0, 1),
        Zone(24, "HAND"),
        .. TheyPlayQuest(20, "PRIEST_Q"),
        GameEntity("TURN", "3"),
        .. CurrentPlayer(1, 0),
        // Their turn 2: a Secret, face down, and a location.
        GameEntity("TURN", "4"),
        .. CurrentPlayer(0, 1),
        Zone(25, "HAND"),
        .. TheyPlaySecret(21),
        .. TheyPlay(25, "PRIEST_L", "LOCATION"),
        // Our turn 3: our minion sets it off.
        GameEntity("TURN", "5"),
        .. CurrentPlayer(1, 0),
        .. WePlayIntoTheirSecret(5, "CARD_B", 21, "PRIEST_S"),
        // Their turn 3: an objective, the location used (a PLAY block of a card on the table), a minion, and a Secret that
        // never goes off.
        GameEntity("TURN", "6"),
        .. CurrentPlayer(0, 1),
        .. TheyPlayObjective(22, "PRIEST_O"),
        "DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName=PRIEST_L id=25 zone=PLAY zonePos=1 cardId=PRIEST_L player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        "DebugPrintPower() - BLOCK_END",
        .. TheyPlay(23, "PRIEST_Y"),
        .. TheyPlaySecret(24),
        GameEntity("TURN", "7"),
        .. CurrentPlayer(1, 0),
        // Their turn 4: the objective ends, face up into the graveyard (as END_011 of 25.11 17:58), and another one stays.
        GameEntity("TURN", "8"),
        .. CurrentPlayer(0, 1),
        Zone(26, "HAND"),
        "DebugPrintPower() - TAG_CHANGE Entity=[entityName=PRIEST_O id=22 zone=SECRET zonePos=0 cardId=PRIEST_O player=2] tag=ZONE value=GRAVEYARD ",
        .. TheyPlayObjective(26, "PRIEST_P"),
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1 tag=PLAYSTATE value=WON ",
        "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE ",
    ];

    /// <summary>The quest game's history row (archetype guess included) and its replay file.</summary>
    private static (GameRecord Row, string Replay) PlayQuestGame()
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
            row = GameRecords.Build(game, battlegrounds, PriestCards, null, "test", facts: facts, meta: QuestMeta);
            replay = recorder.Text(new ReplayHeader());
        }));
        Feed(parser, QuestGame());
        parser.Flush();
        Assert.NotNull(row);
        Assert.NotNull(replay);
        return (row, replay);
    }

    [Fact]
    public void The_opponents_quest_and_the_card_backs_the_game_named_are_in_its_plays_at_their_turns()
    {
        var (row, replay) = PlayQuestGame();
        // The row counts the location's use on turn 3 as a play of it too.
        Assert.Equal(
            [
                new CardTurn("PRIEST_Q", 1), new CardTurn("PRIEST_S", 2), new CardTurn("PRIEST_L", 2), new CardTurn("PRIEST_O", 3),
                new CardTurn("PRIEST_L", 3), new CardTurn("PRIEST_Y", 3), new CardTurn("PRIEST_P", 4),
            ],
            GameCards.Turns(row.OpponentCards));

        var record = GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        // The quest face up; the Secret and the objective at the turns they were played, though the replay showed them face
        // up only when they went off and ended. Not there: the objective still in play at the end, and the Secret that
        // never went off, named by nothing, not even the location's use that turn.
        Assert.Equal("""[[1,"PRIEST_Q",0],[2,"PRIEST_S",0],[2,"PRIEST_L",0],[3,"PRIEST_O",0],[3,"PRIEST_Y",0]]""", record["oplays"]!.ToJsonString());
    }

    [Fact]
    public void The_pool_reads_the_archetype_the_app_reads_from_the_quest_and_the_card_backs()
    {
        var (row, replay) = PlayQuestGame();
        var rows = Rows(GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!);

        Assert.Equal("Quest Priest", row.OpponentArchetype);
        Assert.Equal(row.OpponentArchetype, ArchetypeGuess.FromSeenCards(QuestMeta, row.OpponentClass, PoolSeen(rows))?.Name);
        // The app's cards, but the objective the replay never showed face up.
        Assert.Equal(GameCards.Turns(row.OpponentCards).Select(c => c.CardId).Distinct(StringComparer.Ordinal).Where(c => c != "PRIEST_P").Order(StringComparer.Ordinal),
            PoolSeen(rows).Order(StringComparer.Ordinal));

        // Before A10 the record held the minion alone: the quest's play went to a card back, the others stayed unnamed.
        Assert.Null(ArchetypeGuess.FromSeenCards(QuestMeta, row.OpponentClass, ["PRIEST_Y"]));
    }

    [Fact]
    public void During_the_game_nothing_names_a_card_back_before_the_game_shows_it()
    {
        // Nothing new while the game runs: the events, the same during and after it, name the quest and the location when
        // played; the Secret and the first objective only in the graveyard, once they went off and ended; the rest never.
        var (_, replay) = PlayQuestGame();
        var seen = MatchReplay.ParseSeen(replay)!;
        var plays = seen.Frames.Where(f => f.Action is { Kind: ReplayActionKind.Play, Player: ReplayPlayer.Opponent }).Select(f => f.Action.CardId).ToList();
        Assert.Equal(["PRIEST_Q", null, "PRIEST_L", null, "PRIEST_Y", null, null], plays);

        var (header, body) = ReplayFile.Read(replay)!.Value;
        var events = body.Take(header.Events).ToList();
        ReplayChecks.AssertNothingHidden(events);
        foreach (var (card, after) in new[] { ("PRIEST_S", "T 5 "), ("PRIEST_O", "T 8 ") })
        {
            var shown = events.FindIndex(e => e.Contains(card, StringComparison.Ordinal));
            Assert.Contains(" O GRAVEYARD ", events[shown], StringComparison.Ordinal);
            Assert.True(events.FindIndex(e => e.StartsWith(after, StringComparison.Ordinal)) < shown, card);
        }

        Assert.DoesNotContain(events, e => e.Contains("PRIEST_P", StringComparison.Ordinal));
        Assert.DoesNotContain("PRIEST_P", seen.OpponentShown);
    }

    [Fact]
    public void Without_the_games_card_facts_a_card_back_stays_unnamed()
    {
        // Neither a mulligan nor the opponent's deck plays in the row (Arena, Brawl): nothing tells what a card back was, so
        // only what the replay shows face up is there, without the flag.
        var (row, replay) = PlayQuestGame();
        var record = GameStatsRecord.Build(row with { Mulligan = null, OpponentCards = null }, new string('a', 32), replay, null, PriestCards, "0.30.0")!;
        Assert.Equal("""[[1,"PRIEST_Q"],[2,"PRIEST_L"],[3,"PRIEST_Y"]]""", record["oplays"]!.ToJsonString());
    }
}

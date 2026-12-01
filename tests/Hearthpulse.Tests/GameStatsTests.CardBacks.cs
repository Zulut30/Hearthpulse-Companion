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
    /// SECRET=1 among its tags, then put in the graveyard (the log of 24.11 16:12, MAW_006); with <paramref name="leaves"/>
    /// false it stays in the secret zone to the end of the game.
    /// </summary>
    private static string[] WePlayIntoTheirSecret(int id, string cardId, int secret, string secretCardId, bool leaves = true) =>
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
        .. leaves
            ? [$"DebugPrintPower() -     TAG_CHANGE Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={secret} zone=SECRET zonePos=0 cardId= player=2] tag=ZONE value=GRAVEYARD "]
            : Array.Empty<string>(),
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// Their deck card <paramref name="id"/> put on the table by an effect, with no play of its own, as the log of 24.11
    /// 15:21 has Patches the Pirate come from the deck (Hearthstone_2026_11_24_15_14_08/Power.log lines 1736-1806): shown
    /// in the deck in one trigger, moved to the table in the next.
    /// </summary>
    private static string[] FromTheirDeck(int id, string cardId) =>
    [
        $"DebugPrintPower() - BLOCK_START BlockType=TRIGGER Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=DECK zonePos=0 cardId= player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=1 Target=0 SubOption=-1 TriggerKeyword=TAG_NOT_SET",
        $"DebugPrintPower() -     SHOW_ENTITY - Updating Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=DECK zonePos=0 cardId= player=2] CardID={cardId}",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        "DebugPrintPower() -         tag=CARDTYPE value=MINION",
        "DebugPrintPower() -         tag=ZONE value=DECK",
        "DebugPrintPower() -         tag=REVEALED value=1",
        "DebugPrintPower() - BLOCK_END",
        $"DebugPrintPower() - BLOCK_START BlockType=TRIGGER Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=DECK zonePos=0 cardId= player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 TriggerKeyword=TAG_NOT_SET",
        $"DebugPrintPower() -     TAG_CHANGE Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=DECK zonePos=0 cardId= player=2] tag=ZONE value=PLAY ",
        $"DebugPrintPower() -     TAG_CHANGE Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=DECK zonePos=0 cardId= player=2] tag=ZONE_POSITION value=2 ",
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// Their card <paramref name="id"/> played face up as <paramref name="cardId"/>, its play making a Secret
    /// <paramref name="secret"/> straight in their secret zone, as the log of 25.11 18:06 has JAIL_321 make two
    /// (Hearthstone_2026_11_25_17_33_10/Power.log lines 41390-41510: FULL_ENTITY in the secret zone inside the card's POWER
    /// block, no play of its own).
    /// </summary>
    private static string[] TheyPlayMakingASecret(int id, string cardId, int secret) =>
    [
        string.Format(CultureInfo.InvariantCulture, TheirPlay, id),
        $"DebugPrintPower() -     SHOW_ENTITY - Updating Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=HAND zonePos=1 cardId= player=2] CardID={cardId}",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        "DebugPrintPower() -         tag=CARDTYPE value=MINION",
        "DebugPrintPower() -         tag=ZONE value=PLAY",
        $"DebugPrintPower() -     BLOCK_START BlockType=POWER Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={id} zone=HAND zonePos=1 cardId= player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        $"DebugPrintPower() -         FULL_ENTITY - Creating ID={secret} CardID=",
        "DebugPrintPower() -             tag=ZONE value=SECRET",
        "DebugPrintPower() -             tag=CONTROLLER value=2",
        $"DebugPrintPower() -             tag=ENTITY_ID value={secret}",
        "DebugPrintPower() -             tag=SECRET value=1",
        "DebugPrintPower() -             tag=COST value=2",
        $"DebugPrintPower() -         TAG_CHANGE Entity={secret} tag=DISPLAYED_CREATOR value={id} ",
        "DebugPrintPower() -     BLOCK_END",
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>
    /// Death Knight (us, first) against Priest, Ranked, through our turn 1: their deck is the card backs 20-26, 20-23 dealt
    /// to their hand.
    /// </summary>
    private static string[] Opening() =>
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
    ];

    /// <summary>Game turn <paramref name="turn"/> begins: theirs when it is even.</summary>
    private static string[] StartTurn(int turn) =>
    [
        GameEntity("TURN", turn.ToString(CultureInfo.InvariantCulture)),
        .. turn % 2 == 0 ? CurrentPlayer(0, 1) : CurrentPlayer(1, 0),
    ];

    private static string[] WeWin() =>
    [
        "DebugPrintPower() - TAG_CHANGE Entity=Me#1 tag=PLAYSTATE value=WON ",
        "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE ",
    ];

    /// <summary>
    /// The <see cref="Opening"/>, then their turn 1: the quest PRIEST_Q; 2: a Secret (PRIEST_S, going off on our turn 3)
    /// and a location PRIEST_L; 3: an objective PRIEST_O (ending on turn 4), the location used, a minion PRIEST_Y, a Secret
    /// that never goes off; 4: an objective PRIEST_P still in play at the end.
    /// </summary>
    private static string[] QuestGame() =>
    [
        .. Opening(),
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
        .. WeWin(),
    ];

    /// <summary>The history row (archetype guess included) and the replay file of the quest game, or of <paramref name="lines"/>.</summary>
    private static (GameRecord Row, string Replay) PlayQuestGame(string[]? lines = null)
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
        Feed(parser, lines ?? QuestGame());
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

    [Fact]
    public void A_card_back_takes_a_deck_play_of_its_own_turn_only()
    {
        // Their Secret of turn 2 is one the game made for them (PRIEST_R), going off on our turn 3: out of the secret zone, as
        // a card back must be to take a card, and no deck play of theirs names it. PRIEST_S, played face down on their turn 4,
        // goes off on our turn 5. The card goes to the card back of turn 4, not to the first card back of the game.
        var (row, replay) = PlayQuestGame(
        [
            .. Opening(),
            .. StartTurn(2),
            .. StartTurn(3),
            .. StartTurn(4), .. MadeForThem(50), .. TheyPlaySecret(50),
            .. StartTurn(5), .. WePlayIntoTheirSecret(5, "CARD_B", 50, "PRIEST_R"),
            .. StartTurn(6),
            .. StartTurn(7),
            .. StartTurn(8), .. TheyPlaySecret(22),
            .. StartTurn(9), .. WePlayIntoTheirSecret(6, "CARD_C", 22, "PRIEST_S"),
            .. WeWin(),
        ]);
        Assert.Equal([new CardTurn("PRIEST_S", 4)], GameCards.Turns(row.OpponentCards));
        Assert.Empty(MatchReplay.ParseSeen(replay)!.Frames[^1].Opponent.Secrets);

        var record = GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        Assert.Equal("""[[4,"PRIEST_S",0]]""", record["oplays"]!.ToJsonString());
    }

    [Fact]
    public void A_card_names_no_more_card_backs_than_the_events_showed_copies_of_it()
    {
        // Two copies of their Secret PRIEST_S: the one played on their turn 2 goes off on our turn 3, into the graveyard; the
        // one played on their turn 3 is shown where it stands on our turn 4 and leaves the secret zone unseen on their turn 4
        // (set aside), so only the count keeps it unnamed: one still in the zone at the end takes no name anyway. The history
        // row names both plays, the events show one copy: one card back takes the card, the first.
        var (row, replay) = PlayQuestGame(
        [
            .. Opening(),
            .. StartTurn(2),
            .. StartTurn(3),
            .. StartTurn(4), .. TheyPlaySecret(21),
            .. StartTurn(5), .. WePlayIntoTheirSecret(5, "CARD_B", 21, "PRIEST_S"),
            .. StartTurn(6), .. TheyPlaySecret(22),
            .. StartTurn(7), .. WePlayIntoTheirSecret(6, "CARD_C", 22, "PRIEST_S", leaves: false),
            .. StartTurn(8), Zone(22, "SETASIDE"),
            .. WeWin(),
        ]);
        Assert.Equal([new CardTurn("PRIEST_S", 2), new CardTurn("PRIEST_S", 3)], GameCards.Turns(row.OpponentCards));
        var (header, body) = ReplayFile.Read(replay)!.Value;
        var events = body.Take(header.Events).ToList();
        ReplayChecks.AssertNothingHidden(events);
        Assert.Single(events, e => e.Contains("PRIEST_S", StringComparison.Ordinal));
        var seen = MatchReplay.ParseSeen(replay)!;
        Assert.Equal(1, seen.OpponentShown["PRIEST_S"]);
        Assert.Empty(seen.Frames[^1].Opponent.Secrets);

        var record = GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        Assert.Equal("""[[2,"PRIEST_S",0]]""", record["oplays"]!.ToJsonString());
    }

    [Fact]
    public void A_card_back_still_in_the_secret_zone_at_the_end_takes_no_name_though_another_copy_was_shown()
    {
        // Their turn 1: the minion PRIEST_Y, whose play makes a copy of their Secret PRIEST_S straight in their secret zone;
        // it goes off on our turn 2, into the graveyard. Their turn 2: the copy from their deck, face down, shown where
        // it stands on our turn 3 and still in the secret zone at the end. The history row counts the deck copy, the events
        // show the made one: the player never saw the deck copy, so its card back takes no name.
        var (row, replay) = PlayQuestGame(
        [
            .. Opening(),
            .. StartTurn(2), .. TheyPlayMakingASecret(22, "PRIEST_Y", 50),
            .. StartTurn(3), .. WePlayIntoTheirSecret(5, "CARD_B", 50, "PRIEST_S"),
            .. StartTurn(4), .. TheyPlaySecret(21),
            .. StartTurn(5), .. WePlayIntoTheirSecret(6, "CARD_C", 21, "PRIEST_S", leaves: false),
            .. WeWin(),
        ]);
        Assert.Equal([new CardTurn("PRIEST_Y", 1), new CardTurn("PRIEST_S", 2)], GameCards.Turns(row.OpponentCards));
        var (header, body) = ReplayFile.Read(replay)!.Value;
        ReplayChecks.AssertNothingHidden(body.Take(header.Events));
        var seen = MatchReplay.ParseSeen(replay)!;
        Assert.Equal(1, seen.OpponentShown["PRIEST_S"]);
        // The made copy has no play of its own: the one card back played is the deck copy, still in the zone at the end.
        var back = Assert.Single(seen.Frames, f => f.Action is { Kind: ReplayActionKind.Play, Player: ReplayPlayer.Opponent, CardId: null }).Action;
        Assert.Equal(back.ActorRef, Assert.Single(seen.Frames[^1].Opponent.Secrets).Id);

        var record = GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        Assert.Equal("""[[1,"PRIEST_Y",0]]""", record["oplays"]!.ToJsonString());
    }

    [Fact]
    public void A_card_back_never_takes_a_deck_card_used_where_it_stands()
    {
        // Their turn 2: a minion played, and PRIEST_T put on the table from their deck by an effect. Their turn 3: they use
        // PRIEST_T where it stands (a PLAY block of a card on the table) and play a Secret the game made for them (PRIEST_R),
        // going off on our turn 4: out of the secret zone, as a card back must be to take a card. The history row counts the
        // use as a play of PRIEST_T; the replay has it as a use, never a play from hand, so no card back's.
        var (row, replay) = PlayQuestGame(
        [
            .. Opening(),
            .. StartTurn(2),
            .. StartTurn(3),
            .. StartTurn(4), .. TheyPlay(22, "PRIEST_Y"), .. FromTheirDeck(24, "PRIEST_T"),
            .. StartTurn(5),
            .. StartTurn(6),
            "DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName=PRIEST_T id=24 zone=PLAY zonePos=2 cardId=PRIEST_T player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
            "DebugPrintPower() - BLOCK_END",
            .. MadeForThem(50), .. TheyPlaySecret(50),
            .. StartTurn(7), .. WePlayIntoTheirSecret(5, "CARD_B", 50, "PRIEST_R"),
            .. WeWin(),
        ]);
        Assert.Equal([new CardTurn("PRIEST_Y", 2), new CardTurn("PRIEST_T", 3)], GameCards.Turns(row.OpponentCards));
        var seen = MatchReplay.ParseSeen(replay)!;
        Assert.Contains(seen.Frames, f => f.Action is { Kind: ReplayActionKind.Use, Player: ReplayPlayer.Opponent, CardId: "PRIEST_T" });
        Assert.Empty(seen.Frames[^1].Opponent.Secrets);

        var record = GameStatsRecord.Build(row, new string('a', 32), replay, null, PriestCards, "0.30.0")!;

        Assert.Equal("""[[2,"PRIEST_Y",0]]""", record["oplays"]!.ToJsonString());
    }
}

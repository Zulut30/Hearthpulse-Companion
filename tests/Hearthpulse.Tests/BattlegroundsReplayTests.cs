using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;
using Xunit.Abstractions;

namespace Hearthpulse.Tests;

/// <summary>
/// The Battlegrounds step-by-step recording (format 4): one step per tavern action and per combat block, only what the
/// player saw, the place at the end. Synthetic lines follow the shapes of the 28.10 log; the fixture and the kept log
/// check the real order.
/// </summary>
public sealed class BattlegroundsReplayTests(ITestOutputHelper output)
{
    internal const int Me = 1;
    internal const int Bob = 9;
    internal const string RealLogFolder = "Hearthstone_2026_10_28_00_19_35";
    internal const string RealLog = RealLogTests.LogRoot + @"\" + RealLogFolder + @"\Power.log";

    /// <summary>A Battlegrounds game on turn 1: our hero and hero power, a lobby hero, Bob's buttons and offer, 3 gold.</summary>
    internal static readonly string[] Setup =
    [
        "DebugPrintPower() - CREATE_GAME",
        "DebugPrintPower() -     GameEntity EntityID=1",
        "DebugPrintPower() -         tag=CARDTYPE value=GAME",
        $"DebugPrintPower() -     Player EntityID=2 PlayerID={Me} GameAccountId=[hi=144115198130930503 lo=11]",
        $"DebugPrintPower() -         tag=CONTROLLER value={Me}",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() -         tag=HERO_ENTITY value=10",
        $"DebugPrintPower() -     Player EntityID=3 PlayerID={Bob} GameAccountId=[hi=0 lo=0]",
        $"DebugPrintPower() -         tag=CONTROLLER value={Bob}",
        "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
        "DebugPrintPower() -         tag=BACON_DUMMY_PLAYER value=1",
        "DebugPrintGame() - GameType=GT_BATTLEGROUNDS",
        $"DebugPrintGame() - PlayerID={Me}, PlayerName=Me#1234",
        $"DebugPrintGame() - PlayerID={Bob}, PlayerName=Rival#4321",
        .. Entity(10, "TB_BaconShop_HERO_50", Me, "PLAY", "HERO", "PLAYER_ID=1", "HEALTH=30", "PLAYER_LEADERBOARD_PLACE=1"),
        .. Entity(11, "TB_BaconShop_HP_050", Me, "PLAY", "HERO_POWER"),
        .. Entity(20, "BG20_HERO_102", Bob, "SETASIDE", "HERO", "PLAYER_ID=4", "HEALTH=30", "PLAYER_LEADERBOARD_PLACE=2", "PLAYER_TECH_LEVEL=2"),
        .. Entity(30, "TB_BaconShopBob", Bob, "PLAY", "HERO"),
        .. Entity(40, "TB_BaconShop_DragBuy", Me, "PLAY", "MOVE_MINION_HOVER_TARGET"),
        .. Entity(41, "TB_BaconShop_DragSell", Me, "PLAY", "MOVE_MINION_HOVER_TARGET"),
        .. Entity(42, "TB_BaconShop_8p_Reroll_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
        .. Entity(43, "TB_BaconShopLockAll_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
        .. Entity(44, "TB_BaconShopTechUp02_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
        .. Entity(46, "TB_BaconShop_8P_PlayerE", Me, "PLAY", "ENCHANTMENT"),
        Game("TURN", 1),
        Game("STEP", "MAIN_READY"),
        .. Entity(50, "BGS_004", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=1", "ZONE_POSITION=1", "TECH_LEVEL=1"),
        .. Entity(51, "BGS_039", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=1", "ZONE_POSITION=2", "TECH_LEVEL=1"),
        .. Entity(52, "BG28_810", Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=3", "TECH_LEVEL=1"),
        Player("RESOURCES", 3),
        Player("PLAYER_TECH_LEVEL", 1),
        Game("STEP", "MAIN_ACTION"),
    ];

    [Fact]
    public void Buying_moves_the_offer_into_our_hand_in_one_step()
    {
        var events = Events(Buy(51));
        var step = Assert.Single(events, e => e.StartsWith("M ", StringComparison.Ordinal));
        var id = IdOf(events, "BGS_039");
        Assert.Equal($"M BUY {id}", step);
        // One card on screen: the offer becomes ours under the same id, written once with where the block left it.
        Assert.Equal([$"E {id} L HAND 0 BGS_039 MINION ATK=2 HEALTH=1 TECH_LEVEL=1", $"Z {id} 1"],
            After(events, step).Where(l => l.StartsWith($"E {id} ", StringComparison.Ordinal) || l.StartsWith($"Z {id} ", StringComparison.Ordinal)));
        Assert.Contains("V L RESOURCES_USED 3", After(events, step));

        var frame = Frames(events).Single(f => f.Kind == MatchStepKind.Buy);
        Assert.Equal("BGS_039", frame.Actor?.CardId);
        Assert.Contains(frame.Cards, c => c is { Side: 'L', Zone: "HAND", CardId: "BGS_039" });
        Assert.DoesNotContain(frame.Cards, c => c is { Side: 'B', CardId: "BGS_039" });
        Assert.Equal((0, 3), (frame.Gold, frame.MaxGold));
    }

    [Fact]
    public void Playing_a_card_from_hand_is_a_play_step()
    {
        var events = Events([.. Buy(51), Start("PLAY", 51), Tag(51, "ZONE", "PLAY"), Tag(51, "ZONE_POSITION", 1), End]);
        Assert.Contains($"M PLAY {IdOf(events, "BGS_039")} -", events);
        var frame = Frames(events).Single(f => f.Kind == MatchStepKind.Play);
        Assert.Contains(frame.Cards, c => c is { Side: 'L', Zone: "PLAY", Position: 1, CardId: "BGS_039" });
    }

    [Fact]
    public void Selling_names_the_minion_sold()
    {
        var events = Events(
        [
            .. Buy(51), Start("PLAY", 51), Tag(51, "ZONE", "PLAY"), Tag(51, "ZONE_POSITION", 1), End,
            Start("PLAY", 41), Tag(41, "CARD_TARGET", 51), Tag(51, "ZONE", "SETASIDE"), End,
        ]);
        var id = IdOf(events, "BGS_039");
        Assert.Contains($"M SELL {id}", events);
        Assert.Contains($"X {id}", After(events, $"M SELL {id}"));
        var frame = Frames(events).Single(f => f.Kind == MatchStepKind.Sell);
        Assert.Equal("BGS_039", frame.Actor?.CardId);
        Assert.DoesNotContain(frame.Cards, c => c.CardId == "BGS_039");
    }

    [Fact]
    public void Refreshing_replaces_the_offer_in_one_step()
    {
        var events = Events(
        [
            Start("PLAY", 42),
            Tag(50, "ZONE", "REMOVEDFROMGAME"), Tag(51, "ZONE", "REMOVEDFROMGAME"),
            .. Entity(53, "BG21_001", Bob, "PLAY", "MINION", "ATK=3", "HEALTH=3", "ZONE_POSITION=1"),
            End,
        ]);
        Assert.Contains("M REFRESH -", events);
        var shop = Frames(events).Single(f => f.Kind == MatchStepKind.Refresh).Cards.Where(c => c.Side == 'B').Select(c => c.CardId);
        Assert.Equal(["BG21_001", "BG28_810"], shop.Order());
    }

    [Fact]
    public void Upgrading_the_tavern_shows_the_new_tier()
    {
        var events = Events(Start("PLAY", 44), Player("RESOURCES_USED", 3), Player("PLAYER_TECH_LEVEL", 2), End);
        Assert.Contains("M UPGRADE -", events);
        Assert.Equal(2, Frames(events).Single(f => f.Kind == MatchStepKind.Upgrade).Tier);
    }

    [Fact]
    public void Freezing_by_the_button_or_its_trigger_is_a_freeze_step()
    {
        var events = Events(
        [
            Start("PLAY", 43), Tag(50, "FROZEN", 1), Tag(51, "FROZEN", 1), End,
            // The 28.10 log also shows the button's own trigger; one that changes nothing is no step.
            Start("TRIGGER", 43), End,
            Start("TRIGGER", 43), Tag(50, "FROZEN", 0), Tag(51, "FROZEN", 0), End,
        ]);
        Assert.Equal(2, events.Count(e => e == "M FREEZE -"));
        var frames = Frames(events).Where(f => f.Kind == MatchStepKind.Freeze).ToList();
        Assert.True(frames[0].Cards.Where(c => c.Side == 'B' && c.Type == "MINION").All(c => c.Frozen));
        Assert.True(frames[1].Cards.Where(c => c.Side == 'B').All(c => !c.Frozen));
    }

    [Fact]
    public void The_hero_power_is_its_own_step()
    {
        var events = Events(Start("PLAY", 11), Player("RESOURCES_USED", 1), End);
        Assert.Contains($"M POWER {IdOf(events, "TB_BaconShop_HP_050")} -", events);
        Assert.Equal(MatchStepKind.HeroPower, Frames(events)[^1].Kind);
    }

    [Fact]
    public void Using_a_minion_on_the_table_is_its_own_step_with_what_it_did()
    {
        var events = Events(
        [
            .. Entity(60, "BG36_311", Me, "PLAY", "MINION", "ATK=2", "HEALTH=2", "ZONE_POSITION=1"),
            .. Entity(61, "BG34_604", Me, "HAND", "MINION", "ATK=3", "HEALTH=3", "ZONE_POSITION=1"),
            Game("STEP", "MAIN_END"),
            // BG36_311 eats a card in hand (28.10: 17 such plays of BG36_311 and BG36_099, none closed by a BLOCK_END).
            Start("PLAY", 60), Tag(60, "CARD_TARGET", 61),
            Start("POWER", 60), Tag(61, "ZONE", "REMOVEDFROMGAME"), Tag(60, "ATK", 5), Tag(60, "HEALTH", 5), End,
            Start("PLAY", 40), Tag(40, "CARD_TARGET", 51), Tag(51, "CONTROLLER", Me), Tag(51, "ZONE", "HAND"), End,
        ]);
        var used = IdOf(events, "BG36_311");
        Assert.Contains($"M USE {used} {IdOf(events, "BG34_604")}", events);
        var frames = Frames(events);
        var use = frames.Single(f => f.Kind == MatchStepKind.Use);
        Assert.Equal(("BG36_311", "BG34_604"), (use.Actor?.CardId, use.Target?.CardId));
        Assert.Equal((5, 5), (use.Actor!.Attack, use.Actor.Health));
        Assert.DoesNotContain(use.Cards, c => c.CardId == "BG34_604");
        // The card in hand is still there before the use: its change is not the step before.
        Assert.Contains(frames[use.Index - 1].Cards, c => c.CardId == "BG34_604");
        Assert.Equal(MatchStepKind.Buy, frames[use.Index + 1].Kind);
    }

    [Fact]
    public void Moving_a_minion_is_a_move_step_in_its_block_or_without_one()
    {
        var events = Events(
        [
            .. Entity(60, "BGS_061", Me, "PLAY", "MINION", "ATK=2", "HEALTH=3", "ZONE_POSITION=1"),
            .. Entity(61, "BGS_119", Me, "PLAY", "MINION", "ATK=1", "HEALTH=2", "ZONE_POSITION=2"),
            Start("MOVE_MINION", 60), Tag(61, "ZONE_POSITION", 1), Tag(60, "ZONE_POSITION", 2), End,
            // Outside a block (not in the 28.10 log): one step for the run of slot changes.
            Tag(60, "ZONE_POSITION", 1), Tag(61, "ZONE_POSITION", 2),
            Game("STEP", "MAIN_END"),
        ]);
        var first = IdOf(events, "BGS_061");
        Assert.Equal(2, events.Count(e => e == $"M MOVE {first}"));
        var moves = Frames(events).Where(f => f.Kind == MatchStepKind.Move).ToList();
        Assert.Equal((1, 2), (moves[0].MovedFrom, moves[0].Actor?.Position));
        Assert.Equal((2, 1), (moves[1].MovedFrom, moves[1].Actor?.Position));
    }

    [Fact]
    public void Our_choices_are_steps_with_their_options_and_pick()
    {
        var events = Events(
        [
            .. Entity(70, "BG26_HERO_104", Me, "HAND", "HERO"),
            .. Entity(71, "TB_BaconShop_HERO_94", Me, "HAND", "HERO"),
            .. Entity(80, "TB_BaconShop_Triples_01", Me, "HAND", "SPELL"),
            .. Entity(81, "BG30_121", Me, "SETASIDE", "MINION"),
            .. Entity(82, "BG32_340", Me, "SETASIDE", "MINION"),
            Start("PLAY", 80),
            Tag(80, "ZONE", "PLAY"),
            .. Offer("GENERAL", 80, 81, 82),
            .. Chosen(82),
            Tag(82, "ZONE", "HAND"),
            Tag(80, "ZONE", "GRAVEYARD"),
            // The 28.10 log never closes a play with a choice: the next player action starts at the top level anyway.
            Start("PLAY", 82), Tag(82, "ZONE", "PLAY"), Tag(82, "ZONE_POSITION", 1), End,
        ]);
        Assert.Contains("C DISCOVER TB_BaconShop_Triples_01 BG30_121,BG32_340", events);
        Assert.Contains("c BG32_340", events);
        // Hero options in hand and set-aside options are never cards on screen.
        Assert.DoesNotContain(events, e => e.StartsWith("E ", StringComparison.Ordinal) && (e.Contains("HERO ", StringComparison.Ordinal) && e.Contains(" HAND ", StringComparison.Ordinal) || e.Contains("SETASIDE", StringComparison.Ordinal)));

        // The table before the first tavern (no hero choice in this game) is the start step.
        var frames = Frames(events).Where(f => f.Kind != MatchStepKind.Start).ToList();
        Assert.Equal([MatchStepKind.TurnStart, MatchStepKind.Play, MatchStepKind.Choice, MatchStepKind.Play], frames.Select(f => f.Kind));
        var choice = frames[2].Choice!;
        Assert.Equal(("DISCOVER", "TB_BaconShop_Triples_01"), (choice.Kind, choice.SourceCardId));
        Assert.Equal(["BG32_340"], choice.Picked);
        Assert.Equal("BG32_340", frames[3].Actor?.CardId);
    }

    [Fact]
    public void A_choice_left_to_the_timer_is_still_a_step_with_its_options()
    {
        // No DebugPrintEntitiesChosen line for this offer (the server picked when the turn ran out): the choice is
        // written when the combat starts, its pick (if the line comes late) joins it.
        var events = Events(
        [
            .. Entity(80, "TB_BaconShop_Triples_01", Me, "HAND", "SPELL"),
            .. Entity(81, "BG30_121", Me, "SETASIDE", "MINION"),
            .. Entity(82, "BG32_340", Me, "SETASIDE", "MINION"),
            Start("PLAY", 80),
            Tag(80, "ZONE", "PLAY"),
            .. Offer("GENERAL", 80, 81, 82),
            End,
            .. Combat(),
        ]);

        Assert.Contains("C DISCOVER TB_BaconShop_Triples_01 BG30_121,BG32_340", events);
        Assert.True(events.IndexOf("C DISCOVER TB_BaconShop_Triples_01 BG30_121,BG32_340") < events.FindIndex(e => e.StartsWith("F ", StringComparison.Ordinal)));
        var choice = Assert.Single(Frames(events), f => f.Kind == MatchStepKind.Choice).Choice!;
        Assert.Empty(choice.Picked);
    }

    [Fact]
    public void An_offer_replaced_by_the_next_one_keeps_its_step()
    {
        var events = Events(
        [
            .. Entity(81, "BG30_121", Me, "SETASIDE", "MINION"),
            .. Entity(82, "BG32_340", Me, "SETASIDE", "MINION"),
            .. Entity(83, "BG21_001", Me, "SETASIDE", "MINION"),
            .. Entity(84, "BGS_004", Me, "SETASIDE", "MINION"),
            .. Offer("GENERAL", null, 81, 82),
            .. Offer("GENERAL", null, 83, 84),
            .. Chosen(84),
        ]);

        Assert.Contains("C DISCOVER - BG30_121,BG32_340", events);
        Assert.Contains("C DISCOVER - BG21_001,BGS_004", events);
        Assert.Equal(["BGS_004"], Frames(events).Last(f => f.Kind == MatchStepKind.Choice).Choice!.Picked);
    }

    [Fact]
    public void The_hero_choice_opens_the_replay()
    {
        var recorder = Run(
        [
            .. Setup.Take(14),
            .. Entity(70, "BG26_HERO_104", Me, "HAND", "HERO"),
            .. Entity(71, "TB_BaconShop_HERO_94", Me, "HAND", "HERO"),
            .. Offer("MULLIGAN", null, 70, 71),
            .. Chosen(71),
            Tag(71, "ZONE", "PLAY"),
            Game("TURN", 1),
        ]);
        var events = recorder.Events;
        Assert.Equal("C HERO - BG26_HERO_104,TB_BaconShop_HERO_94", events[0]);
        var frames = Frames(events);
        Assert.Equal(MatchStepKind.Choice, frames[0].Kind);
        Assert.Equal(MatchPhase.Start, frames[0].Phase);
        Assert.Equal(["TB_BaconShop_HERO_94"], frames[0].Choice!.Picked);
        Assert.Contains(frames[0].Cards, c => c is { Side: 'L', Type: "HERO", CardId: "TB_BaconShop_HERO_94" });
    }

    [Fact]
    public void A_rerolled_hero_option_is_offered_as_the_hero_it_became()
    {
        var recorder = Run(
        [
            .. Setup.Take(14),
            .. Entity(70, "BG26_HERO_104", Me, "HAND", "HERO"),
            .. Entity(71, "TB_BaconShop_HERO_94", Me, "HAND", "HERO"),
            .. Offer("MULLIGAN", null, 70, 71),
            // The reroll (BACON_MULLIGAN_HERO_REROLL_ACTIVE in the 28.10 log) turns the option into another hero.
            "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=71 CardID=BG36_HERO_000",
            "DebugPrintPower() -     tag=CARDTYPE value=HERO",
            "DebugPrintPower() -     tag=ZONE value=HAND",
            .. Chosen(71),
            Tag(71, "ZONE", "PLAY"),
            Game("TURN", 1),
        ]);
        var events = recorder.Events;
        Assert.Equal(["C HERO - BG26_HERO_104,BG36_HERO_000", "c BG36_HERO_000"], events.Take(2));
        AssertPicksOffered(events);
        var choice = Frames(events)[0].Choice!;
        Assert.Equal(["BG36_HERO_000"], choice.Picked);
        Assert.Contains("BG36_HERO_000", choice.Options);
        Assert.DoesNotContain("TB_BaconShop_HERO_94", events.Single(e => e.StartsWith("C ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Each_hero_slot_s_reroll_token_is_written_when_offered_and_again_when_a_reroll_changes_it()
    {
        string[] offered =
        [
            "H 1 BG36_HERO_105 1 0 1", "H 2 TB_BaconShop_HERO_39_SKIN_F 1 0 0", "H 3 BG20_HERO_201_SKIN_B 1 0 0", "H 4 BG31_HERO_802 1 0 1",
        ];
        string[] rerolled =
        [
            "H 1 BG36_HERO_105 1 1 1", "H 2 TB_BaconShop_HERO_55_SKIN_E 0 1 0", "H 3 BG20_HERO_201_SKIN_B 1 1 0", "H 4 BG31_HERO_802 1 1 1",
        ];
        Assert.Equal(offered, Run(HeroOffer()).Events);

        // The reroll shows before the pick, which changes no slot.
        Assert.Equal([.. offered, .. rerolled], Run(RerolledHeroChoice()).Events);
        var events = Run([.. RerolledHeroChoice(), .. Chosen(96), Tag(96, "ZONE", "PLAY"), Game("TURN", 1)]).Events;
        Assert.Equal(
        [
            .. offered, .. rerolled,
            "C HERO - BG36_HERO_105,TB_BaconShop_HERO_55_SKIN_E,BG20_HERO_201_SKIN_B,BG31_HERO_802", "c BG20_HERO_201_SKIN_B",
        ], events.Take(10));
        AssertSeenOnly(events);
        AssertPicksOffered(events);

        // The match page's steps are those of a hero choice without tokens.
        var frames = Frames(events);
        Assert.Equal(MatchStepKind.Choice, frames[0].Kind);
        Assert.Equal(["BG20_HERO_201_SKIN_B"], frames[0].Choice!.Picked);
        Assert.Equal(Frames(events.Where(e => e[0] != 'H').ToList()).Select(f => f.Kind), frames.Select(f => f.Kind));
    }

    /// <summary>
    /// Our hero choice in a lobby with hero rerolls and a Deity, in the order of the 2026-12-08 log (game 1, L36-L568): the
    /// lobby's rerolls per hero, four heroes, two of them locked.
    /// </summary>
    internal static string[] HeroOffer() =>
    [
        .. Setup.Take(3),
        "DebugPrintPower() -         tag=BACON_MULLIGAN_HERO_REROLL_ACTIVE value=1",
        "DebugPrintPower() -         tag=BACON_GLOBAL_OLD_GOD_DBID value=130610",
        .. Setup.Skip(3).Take(11),
        Game("BACON_NUM_MAX_REROLL_PER_HERO", 1),
        .. Entity(94, "BG31_HERO_802", Me, "HAND", "HERO", "ZONE_POSITION=1"),
        .. Entity(95, "BG36_HERO_105", Me, "HAND", "HERO", "ZONE_POSITION=2"),
        .. Entity(96, "BG20_HERO_201_SKIN_B", Me, "HAND", "HERO", "ZONE_POSITION=3"),
        .. Entity(97, "TB_BaconShop_HERO_39_SKIN_F", Me, "HAND", "HERO", "ZONE_POSITION=4"),
        Tag(95, "BACON_LOCKED_MULLIGAN_HERO", 1),
        Tag(94, "BACON_LOCKED_MULLIGAN_HERO", 1),
        .. Offer("MULLIGAN", null, 95, 97, 96, 94),
    ];

    /// <summary>
    /// <see cref="HeroOffer"/> and a reroll of its second slot as the log has it (L1578-L1640): our count goes up, the
    /// option's CHANGE_ENTITY carries its slot's count, a tag change follows. Not picked yet.
    /// </summary>
    internal static string[] RerolledHeroChoice() =>
    [
        .. HeroOffer(),
        Player("BACON_NUM_PAID_REROLLS_USED", 1),
        "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=97 CardID=TB_BaconShop_HERO_55_SKIN_E",
        "DebugPrintPower() -     tag=CARDTYPE value=HERO",
        "DebugPrintPower() -     tag=ARMOR value=12",
        "DebugPrintPower() -     tag=BACON_NUM_MULLIGAN_REFRESH_USED value=1",
        Tag(97, "HAS_ACTIVATE_POWER", 1),
    ];

    [Fact]
    public void A_frozen_offer_leaves_view_for_the_combat_and_is_back_in_the_next_tavern()
    {
        var events = Events(
        [
            Start("PLAY", 43), Tag(50, "FROZEN", 1), End,
            Game("TURN", 2),
            Game("BOARD_VISUAL_STATE", 2),
            // The rest of the offer goes; the frozen card stays in Bob's play through the fight (28.10: BG20_104).
            Tag(51, "ZONE", "REMOVEDFROMGAME"), Tag(52, "ZONE", "REMOVEDFROMGAME"),
            Game("BACON_IN_COMBAT_PHASE", 1),
            .. Entity(110, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=4"),
            .. Entity(111, "BGS_119", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=2", "ZONE_POSITION=1"),
            Tag(50, "ZONE_POSITION", 2),
            Game("BOARD_VISUAL_STATE", 1),
            Game("TURN", 3),
        ]);
        AssertSeenOnly(events);
        var frames = Frames(events);
        Assert.DoesNotContain(frames.Single(f => f.Kind == MatchStepKind.CombatStart).Cards, c => c.CardId == "BGS_004");
        var tavern = frames.Last(f => f.Kind == MatchStepKind.TurnStart);
        Assert.Equal(2, tavern.Turn);
        Assert.Contains(tavern.Cards, c => c is { Side: 'B', CardId: "BGS_004", Frozen: true });
    }

    [Fact]
    public void A_recording_that_starts_in_a_combat_keeps_bob_s_frozen_offer_off_the_opponent_s_board()
    {
        var recorder = Run(
        [
            "DebugPrintPower() - CREATE_GAME",
            "DebugPrintPower() -     GameEntity EntityID=1",
            "DebugPrintPower() -         tag=CARDTYPE value=GAME",
            "DebugPrintPower() -         tag=TURN value=2",
            "DebugPrintPower() -         tag=BOARD_VISUAL_STATE value=2",
            "DebugPrintPower() -         tag=BACON_IN_COMBAT_PHASE value=1",
            .. Setup.Skip(3).Take(11),
            // A reconnect: the whole table at once, Bob's frozen offer in his play next to the opponent's board.
            .. Entity(10, "TB_BaconShop_HERO_50", Me, "PLAY", "HERO", "PLAYER_ID=1", "HEALTH=30", "PLAYER_LEADERBOARD_PLACE=1"),
            .. Entity(50, "BGS_004", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=1", "ZONE_POSITION=1", "FROZEN=1"),
            .. Entity(101, "BG26_801", Me, "PLAY", "MINION", "ATK=4", "HEALTH=6", "ZONE_POSITION=1"),
            .. Entity(110, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=4"),
            .. Entity(111, "BGS_119", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=2", "ZONE_POSITION=1"),
            Game("STEP", "MAIN_START"),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), Tag(111, "DAMAGE", 4), End,
            Start("DEATHS", 1), Tag(111, "ZONE", "GRAVEYARD"), End,
            Game("BOARD_VISUAL_STATE", 1),
            Game("TURN", 3),
        ]);
        var events = recorder.Events;
        Assert.StartsWith("F 1 ", events[0], StringComparison.Ordinal);
        AssertSeenOnly(events);
        Assert.DoesNotContain(events, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains(" O PLAY ", StringComparison.Ordinal) && e.Contains("FROZEN", StringComparison.Ordinal));
        var frames = Frames(events);
        Assert.Equal(["BGS_119"], frames.First(f => f.Kind == MatchStepKind.Attack).Cards.Where(c => c.Side == 'O' && c.Type == "MINION").Select(c => c.CardId));
        Assert.Contains(frames.Last(f => f.Kind == MatchStepKind.TurnStart).Cards, c => c is { Side: 'B', CardId: "BGS_004" });
    }

    [Fact]
    public void Our_deity_sigil_shows_its_deity_its_progress_and_its_dark_state_and_is_no_trinket()
    {
        var recorder = Run(SigilGame());
        var events = recorder.Events;
        AssertSeenOnly(events);
        var ours = Assert.Single(events, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains(" L SECRET ", StringComparison.Ordinal));
        var id = ours.Split(' ')[1];
        Assert.Equal($"E {id} L SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1 BACON_EVOLUTION_CARD_ID=132532 TAG_SCRIPT_DATA_NUM_2=1 TAG_SCRIPT_DATA_NUM_3=1", ours);
        Assert.Contains($"V {id} QUEST_PROGRESS_TOTAL 4", events.TakeWhile(e => !e.StartsWith("F ", StringComparison.Ordinal)));

        // In the fight our fourth Aberration dies: the Deity awakens and the sigil goes dark, one line per tag.
        var fight = Between(events, "F ", "f ").ToList();
        Assert.Single(fight, e => e.StartsWith($"V {id} QUEST_PROGRESS ", StringComparison.Ordinal));
        Assert.Contains($"V {id} QUEST_PROGRESS 4", fight);
        Assert.Contains($"V {id} EXHAUSTED 1", fight);
        // The next tavern starts the count again with the sigil lit.
        var tavern = events.SkipWhile(e => e != "T 2 0").ToList();
        Assert.Contains($"V {id} QUEST_PROGRESS 0", tavern);
        Assert.Contains($"V {id} EXHAUSTED 0", tavern);

        // Its "N more" (the count minus the deaths) and the client's display flags are not written.
        Assert.DoesNotContain(events, e => e.Contains("TAG_SCRIPT_DATA_NUM_1", StringComparison.Ordinal) || e.Contains("QUEST_HIDE_PROGRESS", StringComparison.Ordinal));
        Assert.DoesNotContain($"X {id}", events);
        Assert.Empty(recorder.Battlegrounds.Trinkets);
        Assert.Contains(Frames(events)[^1].Cards, c => c is { Side: 'L', Zone: "SECRET", CardId: "BG_OldGod" });
    }

    [Fact]
    public void The_opponent_s_deity_sigil_shows_only_in_their_fight_and_their_secrets_stay_hidden()
    {
        var events = Run(SigilGame()).Events;
        AssertSeenOnly(events);
        var theirs = Assert.Single(events, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains(" O SECRET ", StringComparison.Ordinal));
        var id = theirs.Split(' ')[1];
        // Shown when the game reveals it in their SECRET zone, not while it was a copy set aside under our controller.
        Assert.Equal($"E {id} O SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1 BACON_EVOLUTION_CARD_ID=132532 QUEST_PROGRESS_TOTAL=4 TAG_SCRIPT_DATA_NUM_2=24 TAG_SCRIPT_DATA_NUM_3=16", theirs);
        Assert.Contains(theirs, Between(events, "F ", "f "));
        Assert.Contains($"V {id} QUEST_PROGRESS 1", Between(events, "F ", "f "));

        // Out of view with the fight; the tags the game resets on the removed copy (another Deity) are not written.
        Assert.Contains($"X {id}", Between(events, "f ", "T "));
        Assert.DoesNotContain(events.SkipWhile(e => e != $"X {id}"), e => e.StartsWith($"V {id} ", StringComparison.Ordinal));
        Assert.DoesNotContain(events, e => e.Contains("130610", StringComparison.Ordinal));
        Assert.DoesNotContain(events, e => e.Contains("TB_Bacon_Secrets_01", StringComparison.Ordinal));
    }

    /// <summary>
    /// Turn 1 with our Deity's sigil, a combat whose opponent's sigil the game reveals (a secret of theirs beside it), where
    /// our Deity awakens, and the next tavern. Line shapes and order from the log of 2026-12-06 (our sigil L2381-2411 and
    /// L7068-7501, the opponent's L5537-6654).
    /// </summary>
    internal static string[] SigilGame() =>
    [
        .. Setup,
        .. Entity(140, "BG_OldGod", Me, "SECRET", "SPELL", "TAG_SCRIPT_DATA_NUM_2=1", "BACON_EVOLUTION_CARD_ID=132532", "TAG_SCRIPT_DATA_NUM_3=1",
                  "QUEST_HIDE_PROGRESS=1", "BACON_DEITY_SIGIL=1"),
        Start("TRIGGER", 140), Tag(140, "TAG_SCRIPT_DATA_NUM_1", 4), Tag(140, "QUEST_PROGRESS_TOTAL", 4), End,
        .. CombatSetup(),
        // The opponent's: a copy made under our controller and set aside, then revealed in their SECRET zone.
        .. Entity(141, "BG_OldGod", Me, "SETASIDE", "SPELL", "TAG_SCRIPT_DATA_NUM_1=4", "TAG_SCRIPT_DATA_NUM_2=24", "TAG_SCRIPT_DATA_NUM_3=16",
                  "QUEST_PROGRESS_TOTAL=4", "BACON_EVOLUTION_CARD_ID=132532", "BACON_DEITY_SIGIL=1"),
        "DebugPrintPower() - HIDE_ENTITY - Entity=141 tag=ZONE value=SETASIDE",
        Tag(141, "CONTROLLER", Bob),
        "DebugPrintPower() - SHOW_ENTITY - Updating Entity=141 CardID=BG_OldGod",
        $"DebugPrintPower() -     tag=CONTROLLER value={Bob}",
        "DebugPrintPower() -     tag=CARDTYPE value=SPELL",
        "DebugPrintPower() -     tag=TAG_SCRIPT_DATA_NUM_1 value=4",
        "DebugPrintPower() -     tag=TAG_SCRIPT_DATA_NUM_2 value=24",
        "DebugPrintPower() -     tag=ZONE value=SECRET",
        "DebugPrintPower() -     tag=QUEST_PROGRESS value=0",
        "DebugPrintPower() -     tag=QUEST_PROGRESS_TOTAL value=4",
        "DebugPrintPower() -     tag=BACON_EVOLUTION_CARD_ID value=132532",
        "DebugPrintPower() -     tag=TAG_SCRIPT_DATA_NUM_3 value=16",
        "DebugPrintPower() -     tag=QUEST_HIDE_PROGRESS value=1",
        "DebugPrintPower() -     tag=BACON_DEITY_SIGIL value=1",
        .. Entity(142, "TB_Bacon_Secrets_01", Bob, "SECRET", "SPELL", "SECRET=1"),
        Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), Tag(111, "DAMAGE", 4), Tag(101, "DAMAGE", 1), End,
        Start("DEATHS", 1), Tag(111, "ZONE", "GRAVEYARD"), Tag(141, "QUEST_PROGRESS", 1), Tag(141, "TAG_SCRIPT_DATA_NUM_1", 3), End,
        Start("ATTACK", 112), Game("PROPOSED_DEFENDER", 101), Tag(101, "DAMAGE", 6), Tag(112, "DAMAGE", 4), End,
        Start("DEATHS", 1), Tag(101, "ZONE", "GRAVEYARD"), Tag(112, "ZONE", "GRAVEYARD"),
        Tag(140, "QUEST_PROGRESS", 3), Tag(140, "TAG_SCRIPT_DATA_NUM_1", 1), Tag(140, "QUEST_PROGRESS", 4), Tag(140, "TAG_SCRIPT_DATA_NUM_1", 0),
        Tag(140, "EXHAUSTED", 1),
        End,
        Tag(110, "ZONE", "REMOVEDFROMGAME"),
        Tag(141, "ZONE", "REMOVEDFROMGAME"), Tag(141, "BACON_DEITY_SIGIL", 0), Tag(141, "BACON_EVOLUTION_CARD_ID", 130610), Tag(141, "BACON_DEITY_SIGIL", 1),
        Game("BOARD_VISUAL_STATE", 1),
        Tag(30, "ZONE", "PLAY"),
        Game("TURN", 3),
        Game("STEP", "MAIN_READY"),
        Game("STEP", "MAIN_START_TRIGGERS"),
        Start("TRIGGER", 140), Tag(140, "QUEST_PROGRESS", 0), Tag(140, "TAG_SCRIPT_DATA_NUM_1", 4), Tag(140, "EXHAUSTED", 0), End,
        Game("BACON_IN_COMBAT_PHASE", 0),
        Game("STEP", "MAIN_START"),
        Start("PLAY", 42), End,
    ];

    [Fact]
    public void Every_line_written_follows_the_format_4_grammar_and_foreign_lines_do_not()
    {
        var events = Run(Game5th()).Events;
        AssertSeenOnly(events);
        Assert.Contains(events, e => e.StartsWith("L ", StringComparison.Ordinal));

        string[] valid =
        [
            "T 1 47", "F 12 1296", "f LOSS 19 0", "M BUY -", "M PLAY 66 -", "M USE 66 64", "M REFRESH -", "C HERO - BG36_HERO_000,BG30_HERO_304",
            "C DISCOVER TB_BaconShop_Triples_01 BG30_121,BG32_340,BG34_604", "c BG34_604", "R 4", "E 1 L PLAY 0 BG36_HERO_000 HERO ARMOR=12 HEALTH=30",
            "E 4 L HAND 0 BG36_110 MINION ATK=2 HEALTH=3 TECH_LEVEL=1", "E 6 B PLAY 4 BG28_810 BATTLEGROUND_SPELL TECH_LEVEL=1",
            "E 9 O PLAY 0 BG26_HERO_104 HERO ARMOR=15 HEALTH=30", "E 12 L SECRET 0 BG24_Quest_112 SPELL", "X 3", "Y 11", "Z 4 7",
            "V 11 DAMAGE 2", "V L RESOURCES_USED 3", "L 1 L BG36_HERO_000 4 0 0 5", "H 2 TB_BaconShop_HERO_55_SKIN_E 0 1 0",
            "H 16 BG31_HERO_802 1 0 1", "E 3 L SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1",
            "E 7 O SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1 BACON_EVOLUTION_CARD_ID=132532 QUEST_PROGRESS_TOTAL=4 TAG_SCRIPT_DATA_NUM_2=24",
            "V 7 QUEST_PROGRESS 2", "V 7 EXHAUSTED 1", "V 7 TAG_SCRIPT_DATA_NUM_3 105",
        ];
        Assert.All(valid, line => Assert.True(BattlegroundsReplayGrammar.IsLine(line), line));

        // What a foreign file could carry that the recorder never writes.
        string[] invalid =
        [
            "E 5 O HAND 1 BG26_800 MINION", "E 5 B PLAY 1 TB_BaconShopBob HERO", "E 5 L PLAY 1 TB_BaconShop_8P_PlayerE ENCHANTMENT",
            "E 5 L SECRET 0 BG_OldGod MINION", "E 0 L PLAY 1 BGS_004 MINION", "E 5 L PLAY -1 BGS_004 MINION", "E 5 L PLAY 1 BGS_004 MINION ATK=-3",
            "E 5 L PLAY 1 BGS_004 MINION CREATOR_DBID=1234", "L 1 - BG36_HERO_000 4 -4 0 5", "M BUY 5 6", "M REFRESH 4", "M DANCE -",
            "C DISCOVER - https://example.test/x", "c ../../x", "V O PLAYER_TECH_LEVEL 3", "V 4 PLAYER_ID 2", "R -1", "T 0 5",
            "E 5 L PLAY 1 Me#1234 MINION", "N 2 64", "", "H 0 BG31_HERO_802 1 0 1", "H 17 BG31_HERO_802 1 0 1", "H 2 BG31_HERO_802 -1 0 0",
            "H 2 BG31_HERO_802 1 0 2", "H 2 - 1 0 0", "H 2 BG31_HERO_802 1 0",
            // An opponent's secret, or anything else in a SECRET zone but a Deity's sigil with its own tags.
            "E 5 O SECRET 0 TB_Bacon_Secrets_01 SPELL", "E 5 O SECRET 0 BG_OldGod SPELL", "E 5 O SECRET 0 - SPELL BACON_DEITY_SIGIL=1",
            "E 5 B SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1", "E 5 L HAND 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1",
            "E 5 O SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1 TAG_SCRIPT_DATA_NUM_1=3", "E 5 O SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1 ATK=3",
            "V 5 TAG_SCRIPT_DATA_NUM_1 3", "V 5 BACON_DEITY_SIGIL 0",
        ];
        Assert.All(invalid, line => Assert.False(BattlegroundsReplayGrammar.IsLine(line), line));
    }

    /// <summary>Every pick is one of the options of the choice before it.</summary>
    internal static void AssertPicksOffered(IEnumerable<string> events)
    {
        string[] options = [];
        foreach (var line in events)
        {
            if (line.StartsWith("C ", StringComparison.Ordinal))
            {
                options = line.Split(' ')[3].Split(',');
            }
            else if (line.StartsWith("c ", StringComparison.Ordinal))
            {
                Assert.Contains(line[2..], options);
            }
        }
    }

    [Fact]
    public void A_trigger_of_our_card_in_the_tavern_is_a_step_and_shows_its_buff()
    {
        var events = Events(
        [
            .. Entity(60, "BGS_061", Me, "PLAY", "MINION", "ATK=2", "HEALTH=3", "ZONE_POSITION=1"),
            Game("STEP", "MAIN_END"),
            // Enchantments and the game's own blocks are no steps: their changes belong to the step before.
            Start("TRIGGER", 46), Tag(60, "ATK", 3), End,
            Start("TRIGGER", 1), Tag(60, "HEALTH", 4), End,
            Start("TRIGGER", 60), Tag(60, "ATK", 4), Tag(60, "HEALTH", 5), End,
        ]);
        Assert.Single(events, e => e.StartsWith("M TRIGGER", StringComparison.Ordinal));
        var frames = Frames(events);
        var trigger = frames.Single(f => f.Kind == MatchStepKind.Trigger);
        Assert.Equal((4, 5), (trigger.Actor!.Attack, trigger.Actor.Health));
        Assert.Contains(frames[trigger.Index - 1].Cards, c => c is { CardId: "BGS_061", Attack: 3, Health: 4 });
    }

    [Fact]
    public void A_combat_is_one_step_per_visible_block_with_the_block_s_final_values()
    {
        var events = Events(Combat());
        var steps = Between(events, "F ", "f ").Where(e => e.StartsWith("M ", StringComparison.Ordinal)).ToList();
        output.WriteLine(string.Join(Environment.NewLine, events));
        Assert.Equal(["ATTACK", "DEATHS", "ATTACK", "TRIGGER", "ATTACK", "DEATHS"], steps.Select(s => s.Split(' ')[1]));

        // Five ATK changes of one minion inside its block are one line with the last value.
        var buffed = IdOf(events, "BG26_801");
        Assert.Single(events, e => e.StartsWith($"V {buffed} ATK ", StringComparison.Ordinal));
        Assert.Contains($"V {buffed} ATK 9", events);

        var frames = Frames(events);
        var fight = frames.SkipWhile(f => f.Kind != MatchStepKind.CombatStart).TakeWhile(f => f.Kind != MatchStepKind.CombatEnd).Skip(1).ToList();
        Assert.Equal(6, fight.Count);
        var attack = fight[0];
        Assert.Equal(("BG26_801", "BGS_119"), (attack.Actor?.CardId, attack.Target?.CardId));
        Assert.Equal(["BGS_119"], fight[1].Cards.Where(c => c.Dying).Select(c => c.CardId));
        Assert.DoesNotContain(fight[2].Cards, c => c.CardId == "BGS_119");

        var start = frames.Single(f => f.Kind == MatchStepKind.CombatStart);
        Assert.Contains(start.Cards, c => c is { Side: 'O', Type: "HERO", CardId: "BG20_HERO_102" });
        Assert.DoesNotContain(start.Cards, c => c.Side == 'B');
        var end = frames.Single(f => f.Kind == MatchStepKind.CombatEnd);
        Assert.Equal(("WIN", 0, 5), (end.Result, end.Taken, end.Dealt));
        // The end shows the boards as the fight left them; the clean-up shows with the next tavern.
        Assert.Contains(end.Cards, c => c is { Side: 'L', CardId: "BG26_801" });
        Assert.Contains(end.Cards, c => c.Side == 'O');
        var tavern = frames.Last(f => f.Kind == MatchStepKind.TurnStart);
        Assert.Equal(2, tavern.Turn);
        Assert.DoesNotContain(tavern.Cards, c => c.Side == 'O');
    }

    [Fact]
    public void Battlegrounds_replay_records_only_what_the_player_saw()
    {
        var recorder = Run([.. Setup,
            // A card in the opponent's hand, a minion of another player (a Duos partner), an enchantment.
            .. Entity(90, "BG26_800", Bob, "HAND", "MINION", "ATK=5", "HEALTH=5"),
            .. Entity(91, "BG25_011", 5, "PLAY", "MINION", "ATK=4", "HEALTH=4"),
            .. Entity(92, "BG_ShopBuff_Elemental", Me, "PLAY", "ENCHANTMENT"),
            // Bob's offer left in play when the combat starts never joins the opponent's board.
            .. Entity(93, "BG21_001", Bob, "PLAY", "MINION", "ATK=3", "HEALTH=3", "ZONE_POSITION=4"),
            .. CombatSetup(),
            Tag(93, "ZONE_POSITION", 3), Tag(93, "ATK", 9),
            .. Fight(win: true),
            ]);
        var events = recorder.Events;
        Assert.DoesNotContain(events, e => e.Contains("BG26_800", StringComparison.Ordinal) || e.Contains("BG25_011", StringComparison.Ordinal)
                                           || e.Contains("BG_ShopBuff_Elemental", StringComparison.Ordinal));
        var offer = IdOf(events, "BG21_001");
        Assert.DoesNotContain(Between(events, "F ", "f "), e => e.StartsWith($"V {offer} ", StringComparison.Ordinal) || e.Contains(" BG21_001 ", StringComparison.Ordinal));
        AssertSeenOnly(events);

        var text = recorder.Battlegrounds.Text(new ReplayHeader(), new BattlegroundsReplayData());
        Assert.DoesNotContain("Me#1234", text);
        Assert.DoesNotContain("Rival", text);
        Assert.DoesNotContain("#", text);
        Assert.DoesNotContain("hi=", text);
    }

    [Fact]
    public void The_fixture_records_the_hero_choice_the_tavern_and_the_first_combat()
    {
        var parser = new PowerParser(new DateOnly(2026, 10, 23));
        var tracker = new BattlegroundsTracker();
        var recorder = new ReplayRecorder();
        parser.AddListener(tracker);
        parser.AddListener(recorder);
        foreach (var line in BattlegroundsFixtureTests.Lines())
        {
            parser.Feed(line);
        }

        parser.Flush();
        var events = recorder.Events;
        output.WriteLine(string.Join(Environment.NewLine, events.Take(80)));
        AssertSeenOnly(events);
        Assert.StartsWith("C HERO - ", events.First(e => e.StartsWith("C ", StringComparison.Ordinal)), StringComparison.Ordinal);
        // BG turn = (TURN + 1) / 2: the tavern of turn 1 (TURN 1), its combat (TURN 2), the tavern of turn 2 (TURN 3).
        Assert.Equal(["T 1", "F 1", "T 2"], events.Where(e => e[0] is 'T' or 'F' && e[1] == ' ').Select(e => string.Join(' ', e.Split(' ').Take(2))));
        Assert.Contains(events, e => e.StartsWith("M BUY ", StringComparison.Ordinal));
        Assert.Contains(events, e => e.StartsWith("M PLAY ", StringComparison.Ordinal));
        Assert.Contains(events, e => e.StartsWith("M ATTACK ", StringComparison.Ordinal));

        var text = recorder.Battlegrounds.Text(new ReplayHeader(), tracker.ReplayData(parser.Game!));
        foreach (var name in new[] { "Player#1000", "Opponent", "Innkeeper", "GameAccountId" })
        {
            Assert.DoesNotContain(name, text);
        }

        var frames = Frames(events);
        var buy = frames.First(f => f.Kind == MatchStepKind.Buy);
        Assert.Single(buy.Cards, c => c.Side == 'L' && c.Zone == "HAND");
        Assert.Equal(1, buy.Turn);
        Assert.Contains(frames, f => f.Phase == MatchPhase.Combat && f.Cards.Any(c => c.Side == 'O' && c.Type == "HERO"));
    }

    [Fact]
    public void The_place_is_our_hero_s_when_the_game_is_over_for_us()
    {
        var recorder = Run([.. Setup, .. Combat(win: false),
            Player("PLAYSTATE", "LOST"),
            // The 28.10 log sets the final place after PLAYSTATE.
            Tag(10, "PLAYER_LEADERBOARD_PLACE", 5),
            Game("STATE", "COMPLETE"),
        ]);
        var events = recorder.Events;
        Assert.Equal("R 5", events[^1]);
        Assert.Contains("f LOSS 5 0", events);
        var end = Frames(events)[^1];
        Assert.Equal((MatchStepKind.End, MatchPhase.End, 5), (end.Kind, end.Phase, end.Place));
    }

    [Fact]
    public void A_minion_reborn_after_the_last_deaths_stays_inside_the_combat()
    {
        // The 02.12 log: the reborn copy comes at the top level after the deaths block, then the hero attack in the
        // game's own block, then the clean-up; the copy is on screen before the fight ends.
        var events = Events([.. CombatSetup(),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), Tag(111, "DAMAGE", 4), Tag(101, "DAMAGE", 6), End,
            Start("DEATHS", 1), Tag(111, "ZONE", "GRAVEYARD"), Tag(101, "ZONE", "GRAVEYARD"), End,
            .. Entity(113, "BG25_001", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=1", "REBORN=1", "ZONE_POSITION=1"),
            Tag(113, "REBORN", 0),
            Start("TRIGGER", 46),
            Start("ATTACK", 110), Tag(10, "DAMAGE", 3), End,
            End,
            Tag(113, "ZONE", "REMOVEDFROMGAME"), Tag(112, "ZONE", "REMOVEDFROMGAME"), Tag(110, "ZONE", "REMOVEDFROMGAME"),
            Game("BOARD_VISUAL_STATE", 1),
        ]);
        AssertSeenOnly(events);
        var end = events.IndexOf("f LOSS 3 0");
        Assert.InRange(events.FindIndex(e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains(" O PLAY 1 BG25_001 ", StringComparison.Ordinal)), 0, end - 1);
        Assert.Contains(Frames(events).Last(f => f.Phase == MatchPhase.Combat).Cards, c => c is { Side: 'O', CardId: "BG25_001" });
    }

    [Fact]
    public void An_endless_combat_stops_adding_steps_at_the_cap()
    {
        string[] attack = [Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), End];
        var recorder = Run([.. Setup, .. CombatSetup(),
            .. Enumerable.Range(0, BattlegroundsReplayRecorder.MaxCombatSteps + 100).SelectMany(_ => attack),
            Game("BOARD_VISUAL_STATE", 1)]);
        var events = recorder.Events;
        Assert.True(recorder.Truncated);
        Assert.Equal(BattlegroundsReplayRecorder.MaxCombatSteps, events.Count(e => e.StartsWith("M ATTACK", StringComparison.Ordinal)));
        Assert.Contains(events, e => e.StartsWith("f ", StringComparison.Ordinal));
        Assert.Contains("\"truncated\":true", recorder.Battlegrounds.Text(new ReplayHeader(), new BattlegroundsReplayData()));
    }

    [Fact]
    public void A_step_takes_the_time_of_its_tavern_or_combat_so_time_never_goes_back()
    {
        var frames = Frames(
        [
            "C HERO - BG22_HERO_305,TB_BaconShop_HERO_01", "c TB_BaconShop_HERO_01",
            "T 1 10", "M BUY -", "M BUY -", "M PLAY - -",
            "F 1 40", "M ATTACK - -", "M DEATHS -", "f WIN 0 3",
            "T 2 70", "M REFRESH -", "C DISCOVER - BG25_001,BG29_611", "c BG29_611", "M PLAY - -", "R 2",
        ]);

        Assert.Equal([0, 10, 10, 10, 10, 40, 40, 40, 40, 70, 70, 70, 70, 70], frames.Select(f => f.Seconds));
    }

    /// <summary>
    /// Every card line follows the rule: Bob's offer only outside combat, the combat opponent's cards only in combat,
    /// nothing set aside, no hand but ours, no enchantment; tag lines only for cards shown.
    /// </summary>
    internal static void AssertSeenOnly(IReadOnlyList<string> events)
    {
        var combat = false;
        var shown = new Dictionary<string, char>(StringComparer.Ordinal);
        foreach (var line in events)
        {
            Assert.True(BattlegroundsReplayGrammar.IsLine(line), $"not in the format 4 grammar: {line}");
            var t = line.Split(' ');
            switch (t[0])
            {
                case "F":
                    combat = true;
                    break;
                case "f":
                    combat = false;
                    break;
                case "T":
                    Assert.DoesNotContain(shown.Values, side => side == 'O');
                    break;
                case "E":
                    var (side, zone, type) = (t[2][0], t[3], t[6]);
                    Assert.True(side is 'L' or 'B' or 'O', line);
                    Assert.True(zone is "PLAY" or "HAND" or "SECRET", line);
                    Assert.True(side == 'L' || zone == "PLAY" || (side == 'O' && zone == "SECRET" && line.Contains(" BACON_DEITY_SIGIL=1", StringComparison.Ordinal)),
                        $"another player's hand or secret: {line}");
                    Assert.NotEqual("ENCHANTMENT", type);
                    Assert.False(side == 'B' && combat, $"Bob's offer in combat: {line}");
                    Assert.False(side == 'O' && !combat, $"the opponent's board outside combat: {line}");
                    shown[t[1]] = side;
                    break;
                case "X" or "Y":
                    Assert.True(shown.Remove(t[1]), line);
                    break;
                case "V" when t[1] != "L":
                case "Z":
                    Assert.True(shown.ContainsKey(t[1]), $"a tag of a card not shown: {line}");
                    break;
            }

            Assert.DoesNotContain("CREATOR", line);
        }
    }

    /// <summary>
    /// A combat of turn 1 against BG20_HERO_102: three attacks, two deaths blocks, a trigger of our minion, a block of
    /// the game and one of an enchantment; our hero then hits theirs for 5 (or theirs ours).
    /// </summary>
    private static string[] Combat(bool win = true) => [.. CombatSetup(), .. Fight(win)];

    internal static string[] Fight(bool win) =>
    [
        Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), Tag(111, "DEFENDING", 1),
        Tag(111, "DAMAGE", 2), Tag(101, "DAMAGE", 1), Tag(111, "DEFENDING", 0), End,
        Start("DEATHS", 1), Tag(111, "ZONE", "GRAVEYARD"), End,
        Start("ATTACK", 112), Game("PROPOSED_DEFENDER", 101), Tag(101, "DAMAGE", 2), End,
        Start("TRIGGER", 101),
        Tag(101, "ATK", 5), Tag(101, "ATK", 6), Tag(101, "ATK", 7), Tag(101, "ATK", 8), Tag(101, "ATK", 9),
        End,
        Start("TRIGGER", 1), Tag(101, "HEALTH", 6), End,
        Start("TRIGGER", 46), Tag(101, "HEALTH", 7), End,
        Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 112), Tag(112, "DAMAGE", 9), Tag(101, "DAMAGE", 3), End,
        Start("DEATHS", 1), Tag(112, "ZONE", "GRAVEYARD"), End,
        // The hero attack after the fight sits in the game's own block in real logs.
        Start("TRIGGER", 46),
        Start("ATTACK", win ? 10 : 110), Tag(win ? 110 : 10, "DAMAGE", 5), End,
        End,
        // The game clears the boards before it says the combat is over.
        Tag(111, "ZONE", "REMOVEDFROMGAME"), Tag(112, "ZONE", "REMOVEDFROMGAME"), Tag(110, "ZONE", "REMOVEDFROMGAME"),
        Game("BOARD_VISUAL_STATE", 1),
        Tag(30, "ZONE", "PLAY"),
        Game("TURN", 3),
        Game("STEP", "MAIN_READY"),
        Game("BACON_IN_COMBAT_PHASE", 0),
    ];

    /// <summary>Turn 1 ends, the combat turn starts: Bob's offer goes, the opponent's hero and board are set up.</summary>
    internal static string[] CombatSetup() =>
    [
        .. Entity(101, "BG26_801", Me, "PLAY", "MINION", "ATK=4", "HEALTH=6", "ZONE_POSITION=1"),
        Game("TURN", 2),
        Game("BOARD_VISUAL_STATE", 2),
        // Bob's offer goes (51 may be in our hand by now; left in Bob's play it must not join the opponent's board).
        Tag(50, "ZONE", "REMOVEDFROMGAME"), Tag(52, "ZONE", "REMOVEDFROMGAME"),
        Game("BACON_IN_COMBAT_PHASE", 1),
        Game("STEP", "MAIN_READY"),
        Start("TRIGGER", 46),
        Tag(30, "ZONE", "SETASIDE"),
        .. Entity(110, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30"),
        Tag(110, "PLAYER_ID", 4),
        .. Entity(111, "BGS_119", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=2", "ZONE_POSITION=1"),
        .. Entity(112, "BGS_061", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=3", "ZONE_POSITION=2"),
        End,
        Game("STEP", "MAIN_START"),
    ];

    private static string[] Buy(int offer) =>
    [
        Start("PLAY", 40), Player("RESOURCES_USED", 3), Tag(40, "CARD_TARGET", offer),
        Tag(offer, "CONTROLLER", Me), Tag(offer, "ZONE_POSITION", 0), Tag(offer, "ZONE", "HAND"), Tag(offer, "ZONE_POSITION", 1),
        End,
    ];

    private static List<string> Events(params string[] bodies) => Run([.. Setup, .. bodies]).Events.ToList();

    internal static ReplayRecorder Run(params string[] bodies) => Play(bodies).Recorder;

    /// <summary>Feeds the lines to a parser with the recorder and the Battlegrounds tracker (rounds and lobby).</summary>
    internal static (GameState Game, ReplayRecorder Recorder, BattlegroundsTracker Tracker) Play(params string[] bodies)
    {
        var parser = new PowerParser(new DateOnly(2026, 10, 23));
        var tracker = new BattlegroundsTracker();
        var recorder = new ReplayRecorder();
        parser.AddListener(tracker);
        parser.AddListener(recorder);
        foreach (var body in bodies)
        {
            parser.Feed("D 12:30:00.0000000 GameState." + body);
        }

        parser.Flush();
        return (parser.Game!, recorder, tracker);
    }

    /// <summary>
    /// Characterization (Etalon Q4, review m10): a whole game with a buy, a sale, a golden minion and three combats, pinned by
    /// fingerprints of what the recorder writes, the tracker's view and rounds, and the boards it hands the simulator.
    /// </summary>
    [Fact]
    public void A_game_with_combats_and_a_sale_is_recorded_and_tracked_as_before()
    {
        string[] game =
        [
            .. Setup,
            .. Buy(51), Start("PLAY", 51), Tag(51, "ZONE", "PLAY"), Tag(51, "ZONE_POSITION", 1), End,
            // The lobby names the opponent of each combat: without it the tracker records no fight.
            Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            .. Combat(),
            Player("RESOURCES", 4), Player("RESOURCES_USED", 0),
            Start("PLAY", 41), Tag(41, "CARD_TARGET", 51), Tag(51, "ZONE", "SETASIDE"), End,
            .. Entity(54, "BG21_001", Bob, "PLAY", "MINION", "ATK=3", "HEALTH=3", "ZONE_POSITION=1", "TECH_LEVEL=2"),
            Start("PLAY", 44), Player("RESOURCES_USED", 4), Player("PLAYER_TECH_LEVEL", 2), End,
            Game("TURN", 4),
            Game("BOARD_VISUAL_STATE", 2),
            Tag(54, "ZONE", "REMOVEDFROMGAME"),
            Game("STEP", "MAIN_READY"),
            .. Entity(120, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30", "DAMAGE=5", "PLAYER_ID=4"),
            .. Entity(121, "BGS_119", Bob, "PLAY", "MINION", "ATK=6", "HEALTH=6", "ZONE_POSITION=1", "PREMIUM=1"),
            Game("STEP", "MAIN_START"),
            Start("ATTACK", 121), Game("PROPOSED_DEFENDER", 101), Tag(101, "DAMAGE", 9), End,
            Start("DEATHS", 1), Tag(101, "ZONE", "GRAVEYARD"), End,
            // A loss whose hero attack the log missed: its damage comes from the lobby's health, and a heal keeps it.
            Tag(121, "ZONE", "REMOVEDFROMGAME"),
            Game("BOARD_VISUAL_STATE", 1),
            Game("TURN", 5),
            Game("STEP", "MAIN_READY"),
            Tag(10, "DAMAGE", 6), Tag(10, "DAMAGE", 4),
            Game("TURN", 6),
            Game("BOARD_VISUAL_STATE", 2),
            Game("STEP", "MAIN_READY"),
            .. Entity(122, "BGS_119", Bob, "PLAY", "MINION", "ATK=6", "HEALTH=6", "ZONE_POSITION=1"),
            Game("STEP", "MAIN_START"),
            Start("ATTACK", 120), Game("PROPOSED_DEFENDER", 10), Tag(10, "DAMAGE", 30), End,
            Player("PLAYSTATE", "LOST"),
            Tag(10, "PLAYER_LEADERBOARD_PLACE", 5),
            Game("STATE", "COMPLETE"),
        ];
        var parser = new PowerParser(new DateOnly(2026, 10, 23));
        var tracker = new BattlegroundsTracker();
        var recorder = new ReplayRecorder();
        parser.AddListener(tracker);
        parser.AddListener(recorder);
        var captures = new System.Text.StringBuilder();
        BattlegroundsTracker.CombatCapture? last = null;
        foreach (var body in game)
        {
            parser.Feed("D 12:30:00.0000000 GameState." + body);
            if (tracker.LastCapture is { } capture && !ReferenceEquals(capture, last))
            {
                last = capture;
                captures.Append(System.Text.Json.JsonSerializer.Serialize(capture)).Append('\n');
            }
        }

        parser.Flush();
        var events = string.Join('\n', recorder.Events);
        Assert.Contains(recorder.Events, e => e.StartsWith("M SELL ", StringComparison.Ordinal));
        Assert.Contains(recorder.Events, e => e.StartsWith("M ATTACK ", StringComparison.Ordinal));
        Assert.Contains(tracker.Combats, c => c is { Result: "Loss", DamageTaken: 6 });
        var text = recorder.Battlegrounds.Text(new ReplayHeader(), tracker.ReplayData(parser.Game!));
        var view = tracker.BuildView(parser.Game!);
        view = view with { CombatOdds = null, Combats = [.. view.Combats.Select(c => c with { Odds = null })] };
        static string Print(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s)))[..16];
        var actual = $"events {Print(events)} text {Print(text)} view {Print(System.Text.Json.JsonSerializer.Serialize(view))} captures {Print(captures.ToString())}";
        output.WriteLine(actual);
        // 2026-11-09 (S1): captures carry SimSide.ExtraTags (our cards, whitelisted tags); without that property the capture hash is still A999F5C9B68FBBC3.
        // 2026-11-19 (sim-inputs): the live capture keeps none of the opponent's player tags (hidden from the player) and
        // carries SimSide.HiddenTags, empty during the game; before that the capture hash was C0B789C0BE0531F8.
        // 2026-11-19 (E3): captures carry SimMinion.BloodGemAttack/Health and SimSide.RemovedByExtras; without them (checked)
        // the capture hash is still that of sim-inputs, 11D9EA271D4A9EF7.
        // 2026-11-19 (odds estimate mark): the view carries BattlegroundsView.CombatEstimates, empty after the game; without
        // that property the view hash is still 30DDE1DCF7070D18.
        // 2026-11-19 (E5): captures carry SimMinion.ScriptData3/4; without them (checked) the capture hash is still 06C36C54450A6E18.
        // 2026-11-26 (release cleanup, O-11): the view's counters carry CounterView.NothingCounted (false for the Battlegrounds
        // counters, which keep their own Relevant rule); the events, text and captures did not change, the view hash was
        // 4100374AC8858D96.
        // 2026-12-02 (bg-overlay-redesign C1): the view carries DiscoverSourceCardId and Timewarp (null here) and each choice
        // its Table; without them (checked) the view hash is still F3F4890694159D31.
        // Then (C1 and C2 together): each choice fills its Table, the open choice its DiscoverSourceCardId, and the view
        // carries HeroPowers (bg-overlay-redesign C2, [] here); the events, text and captures did not change, the view
        // hash was 2FD79942C6212194. With C2 rounds 2-3, main of 2026-12-02 and C1 round 2 (BgTimewarpCard.HalfWidth,
        // OwnStatsState.Loading; Timewarp is null in this game) every hash is the same.
        // 2026-12-02 (37.2 C1): captures carry SimMinion.Resilient (false on every minion of this game); without that property
        // the capture hash is still 29E5D8A06B2D6713. The view change above and this one are independent.
        // 2026-12-03 (TASK-2026-12-03 P2b, P1): the view carries BattlegroundsView.Strategies (empty: the advisor fills it) and
        // the counter bg-random-tavern shows Bob (IconCardId TB_BaconShopBob instead of null); the events, text and captures did
        // not change, and without those two (checked) the view hash is still BF7BE18B92A12A41.
        Assert.Equal("events 8F4FDA4F4E5DC78D text EC0DC7DE20857ABF view 4F05742EFF7B617D captures AC099869A6469CA9", actual);
    }

    [Fact]
    public void A_trinkets_enchantment_is_neither_a_trinket_nor_an_extra_of_the_fight()
    {
        var (game, _, tracker) = Play([
            .. Setup,
            .. Entity(60, "BG32_MagicItem_362", Me, "PLAY", "BATTLEGROUND_TRINKET"),
            .. Entity(61, "BG32_MagicItem_362e", Me, "PLAY", "ENCHANTMENT"),
            Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            .. Combat(),
        ]);

        Assert.Equal(["BG32_MagicItem_362"], tracker.BuildView(game).Trinkets);
        Assert.Contains("BG32_MagicItem_362", tracker.LastCapture!.Ours.Extras);
        Assert.DoesNotContain("BG32_MagicItem_362e", tracker.LastCapture.Ours.Extras);
    }

    /// <summary>A whole short game: turn 1, a won combat, a lost one on turn 2, out in 5th place.</summary>
    internal static string[] Game5th() =>
    [
        .. Setup,
        .. Buy(51),
        .. Combat(),
        Player("RESOURCES", 4), Player("RESOURCES_USED", 0),
        .. Entity(54, "BG21_001", Bob, "PLAY", "MINION", "ATK=3", "HEALTH=3", "ZONE_POSITION=1", "TECH_LEVEL=2"),
        Start("PLAY", 44), Player("RESOURCES_USED", 4), Player("PLAYER_TECH_LEVEL", 2), End,
        Game("TURN", 4),
        Game("BOARD_VISUAL_STATE", 2),
        Tag(54, "ZONE", "REMOVEDFROMGAME"),
        Game("STEP", "MAIN_READY"),
        .. Entity(120, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30", "DAMAGE=5", "PLAYER_ID=4"),
        .. Entity(121, "BGS_119", Bob, "PLAY", "MINION", "ATK=6", "HEALTH=6", "ZONE_POSITION=1"),
        Game("STEP", "MAIN_START"),
        Start("ATTACK", 121), Game("PROPOSED_DEFENDER", 101), Tag(101, "DAMAGE", 9), End,
        Start("DEATHS", 1), Tag(101, "ZONE", "GRAVEYARD"), End,
        Start("ATTACK", 120), Game("PROPOSED_DEFENDER", 10), Tag(10, "DAMAGE", 30), End,
        Player("PLAYSTATE", "LOST"),
        Tag(10, "PLAYER_LEADERBOARD_PLACE", 5),
        Game("STATE", "COMPLETE"),
    ];

    internal static IReadOnlyList<BgReplayFrame> Frames(IReadOnlyList<string> events) =>
        BattlegroundsMatchReplay.Parse(ReplayFile.WriteBattlegrounds(new ReplayHeader(), new BattlegroundsReplayData(), events))!.Frames;

    internal static string IdOf(IReadOnlyList<string> events, string cardId) =>
        events.First(e => e.StartsWith("E ", StringComparison.Ordinal) && e.Split(' ')[5] == cardId).Split(' ')[1];

    private static List<string> After(IReadOnlyList<string> events, string line) => events.SkipWhile(e => e != line).Skip(1).ToList();

    private static IEnumerable<string> Between(IReadOnlyList<string> events, string from, string to) =>
        events.SkipWhile(e => !e.StartsWith(from, StringComparison.Ordinal)).Skip(1).TakeWhile(e => !e.StartsWith(to, StringComparison.Ordinal));

    internal static string[] Entity(int id, string cardId, int controller, string zone, string type, params string[] tags) =>
    [
        $"DebugPrintPower() - FULL_ENTITY - Creating ID={id} CardID={cardId}",
        $"DebugPrintPower() -     tag=CONTROLLER value={controller}",
        $"DebugPrintPower() -     tag=CARDTYPE value={type}",
        .. tags.Select(t => $"DebugPrintPower() -     tag={t.Replace("=", " value=", StringComparison.Ordinal)}"),
        $"DebugPrintPower() -     tag=ZONE value={zone}",
    ];

    internal static string Tag(int id, string tag, object value) => $"DebugPrintPower() - TAG_CHANGE Entity={id} tag={tag} value={value} ";

    internal static string Game(string tag, object value) => $"DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag={tag} value={value} ";

    internal static string Player(string tag, object value) => $"DebugPrintPower() - TAG_CHANGE Entity=Me#1234 tag={tag} value={value} ";

    internal static string Start(string type, int source) =>
        $"DebugPrintPower() - BLOCK_START BlockType={type} Entity={(source == 1 ? "GameEntity" : source.ToString(System.Globalization.CultureInfo.InvariantCulture))} EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ";

    internal const string End = "DebugPrintPower() - BLOCK_END";

    internal static string[] Offer(string type, int? source, params int[] options) =>
    [
        $"DebugPrintEntityChoices() - id=1 Player=Me#1234 TaskList=1 ChoiceType={type} CountMin=1 CountMax=1",
        .. source is { } s ? [$"DebugPrintEntityChoices() -   Source={s}"] : Array.Empty<string>(),
        .. options.Select((o, i) => $"DebugPrintEntityChoices() -   Entities[{i}]={o}"),
    ];

    internal static string[] Chosen(params int[] picked) =>
    [
        $"DebugPrintEntitiesChosen() - id=1 Player=Me#1234 EntitiesCount={picked.Length}",
        .. picked.Select((p, i) => $"DebugPrintEntitiesChosen() -   Entities[{i}]={p}"),
    ];
}

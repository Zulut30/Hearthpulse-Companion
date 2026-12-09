using System.Reflection;
using System.Text;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

/// <summary>
/// The match page of a Battlegrounds game recorded step by step (format 4), as the player bar, the timeline and the BG
/// table read it: <see cref="MatchPage.BattlegroundsStep"/>, the marks and spans P2's timeline calls, the frame count.
/// </summary>
public sealed class MatchPageBattlegroundsTests : IDisposable
{
    private readonly ReplayStore _store = new(Path.Combine(Path.GetTempPath(), $"hp-match-bg-{Guid.NewGuid():N}"));

    public void Dispose()
    {
        if (Directory.Exists(_store.Directory))
        {
            Directory.Delete(_store.Directory, recursive: true);
        }
    }

    private static readonly GameRecord Record = new()
    {
        Key = "20261023123000|me#1234|GT_BATTLEGROUNDS",
        StartedAt = new DateTime(2026, 10, 23, 12, 30, 0),
        EndedAt = new DateTime(2026, 10, 23, 12, 45, 0),
        Mode = "Battlegrounds",
        GameType = "GT_BATTLEGROUNDS",
        PlayerName = "Me#1234",
        HeroCardId = "TB_BaconShop_HERO_50",
        PlayerClass = "NEUTRAL",
        Result = "Loss",
        Placement = 5,
        Turns = 2,
    };

    private MatchPage Page() => Page(Game5th(), CardDb.Empty);

    private MatchPage Page(string[] lines, CardDb cards)
    {
        var (game, recorder, tracker) = Play(lines);
        var saved = ReplayCapture.Attach(Record, game, recorder, tracker, _store);
        return MatchPage.Load(saved, _store, cards, null);
    }

    [Fact]
    public void Every_step_of_the_game_is_a_frame_in_order()
    {
        var page = Page();

        Assert.True(page.HasBattlegroundsSteps);
        Assert.NotEmpty(page.Rounds);
        Assert.Equal(19, page.FrameCount);
        var steps = Enumerable.Range(0, page.FrameCount).Select(i => page.BattlegroundsStep(i)!).ToList();
        Assert.Equal(
        [
            MatchStepKind.Start, MatchStepKind.TurnStart, MatchStepKind.Buy,
            MatchStepKind.CombatStart, MatchStepKind.Attack, MatchStepKind.Deaths, MatchStepKind.Attack, MatchStepKind.Trigger,
            MatchStepKind.Attack, MatchStepKind.Deaths, MatchStepKind.CombatEnd,
            MatchStepKind.TurnStart, MatchStepKind.Upgrade,
            MatchStepKind.CombatStart, MatchStepKind.Attack, MatchStepKind.Deaths, MatchStepKind.Attack, MatchStepKind.CombatEnd,
            MatchStepKind.End,
        ], steps.Select(s => s.Kind));
        Assert.All(steps, s => Assert.Equal(19, s.Count));
        Assert.Equal(steps.Select((_, i) => i), steps.Select(s => s.Index));
        // Out of range clamps, as the Constructed steps do.
        Assert.Equal(MatchStepKind.End, page.BattlegroundsStep(99)!.Kind);
    }

    [Fact]
    public void A_tavern_step_shows_bob_s_offer_our_side_gold_and_the_leaderboard()
    {
        var page = Page();
        var tavern = page.BattlegroundsStep(1)!;

        Assert.Equal(("Turn 1 · tavern", "The tavern opens", MatchPhase.Shop), (tavern.Title, tavern.Action, tavern.Phase));
        Assert.False(tavern.InCombat);
        Assert.Equal("3 / 3", tavern.Gold);
        Assert.Equal(["BGS_004", "BGS_039", "BG28_810"], tavern.Shop.Select(c => c.CardId));
        Assert.Equal(1, tavern.Shop[0].Tier);
        Assert.True(tavern.Shop[0].ShowStats);
        Assert.False(tavern.Shop[2].ShowStats);
        Assert.Equal("BGS_004 · 1/1 · tier 1", tavern.Shop[0].Tooltip);
        Assert.Equal("TB_BaconShop_HERO_50", tavern.Hero!.HeroCardId);
        Assert.Equal((30, 1), (tavern.Hero.Health, tavern.Hero.Tier));
        Assert.Equal(["TB_BaconShop_HP_050"], tavern.Hero.HeroPowers.Select(p => p.CardId));
        Assert.Null(tavern.Opponent);
        Assert.Empty(tavern.OpponentBoard);
        Assert.Null(tavern.ResultKey);
        // Heroes by card, never players; ours marked.
        Assert.Equal([("TB_BaconShop_HERO_50", 1, true), ("BG20_HERO_102", 2, false)], tavern.Leaderboard.Select(l => (l.HeroCardId, l.Place, l.Local)));
        Assert.Equal(2, tavern.Leaderboard[1].Tier);
        Assert.DoesNotContain(tavern.Leaderboard, l => l.Fighting);

        var buy = page.BattlegroundsStep(2)!;
        Assert.Equal("You bought BGS_039", buy.Action);
        Assert.True(Assert.Single(buy.Hand).Acting);
        Assert.Equal("0 / 3", buy.Gold);
        Assert.Equal(["BGS_004", "BG28_810"], buy.Shop.Select(c => c.CardId));
    }

    [Fact]
    public void Neither_deity_sigil_is_a_trinket_of_its_hero()
    {
        var page = Page(SigilGame(), CardDb.Empty);
        var steps = Enumerable.Range(0, page.FrameCount).Select(i => page.BattlegroundsStep(i)!).ToList();

        Assert.Contains(steps, s => s.Opponent is not null);
        Assert.All(steps, s => Assert.Empty((s.Hero?.Trinkets ?? []).Concat(s.Opponent?.Trinkets ?? [])));
    }

    [Fact]
    public void A_combat_step_shows_the_opponent_and_marks_attacker_defender_and_the_dead()
    {
        var page = Page();
        var start = page.BattlegroundsStep(3)!;
        Assert.Equal(("Turn 1 · combat", "Combat against BG20_HERO_102"), (start.Title, start.Action));
        Assert.True(start.InCombat);
        Assert.Equal(string.Empty, start.Gold);
        Assert.Empty(start.Shop);
        Assert.Equal("BG20_HERO_102", start.Opponent!.HeroCardId);
        Assert.Equal(2, start.Opponent.Tier);
        Assert.Equal(["BGS_119", "BGS_061"], start.OpponentBoard.Select(c => c.CardId));
        Assert.Single(start.Leaderboard, l => l.Fighting && l.HeroCardId == "BG20_HERO_102");

        var attack = page.BattlegroundsStep(4)!;
        Assert.Equal("BG26_801 attacked BGS_119", attack.Action);
        Assert.True(Assert.Single(attack.Board).Attacking);
        Assert.True(attack.OpponentBoard[0].Defending);
        Assert.Contains("defending", attack.OpponentBoard[0].Tooltip);
        Assert.True(attack.OpponentBoard[0].Damaged);

        var deaths = page.BattlegroundsStep(5)!;
        Assert.Equal("Died: BGS_119", deaths.Action);
        Assert.True(Assert.Single(deaths.OpponentBoard, c => c.CardId == "BGS_119").Dying);
        Assert.DoesNotContain(page.BattlegroundsStep(6)!.OpponentBoard, c => c.CardId == "BGS_119");

        Assert.Equal("BG26_801 triggered", page.BattlegroundsStep(7)!.Action);
        Assert.Equal(9, page.BattlegroundsStep(7)!.Board[0].Attack);
    }

    [Fact]
    public void The_last_step_of_each_combat_has_its_result_and_the_game_ends_with_the_place()
    {
        var page = Page();
        var won = page.BattlegroundsStep(10)!;
        Assert.Equal(("Win", "You won", "5 damage"), (won.ResultKey, won.Action, won.Detail));
        // The boards as the fight left them: the cleared board shows with the next tavern.
        Assert.NotNull(won.Opponent);
        Assert.Equal("You upgraded the tavern to tier 2", page.BattlegroundsStep(12)!.Action);
        var lost = page.BattlegroundsStep(17)!;
        Assert.Equal(("Loss", "30 damage to you"), (lost.ResultKey, lost.Detail));
        Assert.Equal("BG20_HERO_102 attacked TB_BaconShop_HERO_50", page.BattlegroundsStep(16)!.Action);

        var end = page.BattlegroundsStep(18)!;
        Assert.Equal(("Game over", "Game over: 5th", MatchPhase.End), (end.Title, end.Action, end.Phase));
        // The leaderboard of the last step is the final one: our place set after PLAYSTATE, our hero dead.
        var ours = Assert.Single(end.Leaderboard, l => l.Local);
        Assert.Equal((5, 0, true), (ours.Place, ours.Health, ours.Dead));
        Assert.True(Assert.Single(lost.Leaderboard, l => l.Local).Dead);
    }

    [Fact]
    public void Marks_stop_left_and_right_at_events_and_carry_the_step_s_line()
    {
        var page = Page();
        var marks = Private<IReadOnlyList<MatchStepMark>>(page, "BattlegroundsMarks");

        Assert.Equal(page.FrameCount, marks.Count);
        Assert.All(marks, m => Assert.Equal(page.BattlegroundsStep(m.Frame)!.Action, m.Caption));
        Assert.Equal(
            [MatchStepKind.Buy, MatchStepKind.CombatStart, MatchStepKind.Attack, MatchStepKind.Attack, MatchStepKind.Attack, MatchStepKind.CombatEnd,
                MatchStepKind.Upgrade, MatchStepKind.CombatStart, MatchStepKind.Attack, MatchStepKind.Attack, MatchStepKind.CombatEnd, MatchStepKind.End],
            marks.Where(m => m.IsEvent).Select(m => m.Kind));
        Assert.Equal([1, 1, 2, 2, 0], new[] { 2, 4, 12, 14, 0 }.Select(i => marks[i].Turn));
        // Their minion's attack and their hero's are not ours.
        Assert.Equal([false, false], new[] { 14, 16 }.Select(i => marks[i].Local));
        Assert.True(marks[4].Local);
    }

    [Fact]
    public void The_timeline_has_the_start_each_tavern_and_combat_and_the_end()
    {
        var page = Page();
        var spans = Private<IReadOnlyList<MatchTimelineSpan>>(page, "BattlegroundsSpans");

        Assert.Equal(
        [
            (0, 0, MatchPhase.Start, "", "Hero choice"),
            (1, 2, MatchPhase.Shop, "1", "Turn 1 · tavern, tier 1"),
            (3, 10, MatchPhase.Combat, "", "Turn 1 · combat against BG20_HERO_102 · won, 5 damage"),
            (11, 12, MatchPhase.Shop, "2", "Turn 2 · tavern, tier 2"),
            (13, 17, MatchPhase.Combat, "", "Turn 2 · combat against BG20_HERO_102 · lost, 30 damage to you"),
            (18, 18, MatchPhase.End, "", "Game over: 5th"),
        ], spans.Select(s => (s.FirstFrame, s.LastFrame, s.Phase, s.Label, s.Tooltip)));
        // The timeline colours a combat by the result on its last step.
        Assert.All(spans.Where(s => s.Phase == MatchPhase.Combat), s => Assert.NotNull(page.BattlegroundsStep(s.LastFrame)!.ResultKey));
    }

    [Fact]
    public void Minions_on_each_board_carry_a_token_face_and_other_cards_do_not()
    {
        var cards = CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes("""
            [
              {"id":"BGS_004","dbfId":2001,"name":"Wrath Weaver","attack":1,"health":1,"type":"MINION","techLevel":1},
              {"id":"BGS_039","dbfId":2002,"name":"Dragonspawn Lieutenant","attack":2,"health":1,"type":"MINION","techLevel":1},
              {"id":"BG28_810","dbfId":2003,"name":"Tavern Spell","type":"BATTLEGROUND_SPELL","techLevel":1},
              {"id":"BG26_801","dbfId":2004,"name":"Our Minion","attack":4,"health":6,"type":"MINION","techLevel":2},
              {"id":"BGS_119","dbfId":2005,"name":"Marked","attack":1,"health":2,"type":"MINION","techLevel":2,"mechanics":["DEATHRATTLE"]},
              {"id":"BGS_061","dbfId":2006,"name":"Venomous","attack":1,"health":3,"type":"MINION","techLevel":2},
              {"id":"BGS_071","dbfId":2007,"name":"Deflect-o-Bot","attack":3,"health":2,"type":"MINION","techLevel":3,"battlegroundsPremiumDbfId":2008},
              {"id":"TB_BaconUps_123","dbfId":2008,"name":"Deflect-o-Bot","attack":6,"health":4,"type":"MINION","techLevel":3,"battlegroundsNormalDbfId":2007}
            ]
            """)));
        string[] game =
        [
            .. Setup,
            Start("PLAY", 40), Player("RESOURCES_USED", 3), Tag(40, "CARD_TARGET", 51),
            Tag(51, "CONTROLLER", Me), Tag(51, "ZONE_POSITION", 0), Tag(51, "ZONE", "HAND"), Tag(51, "ZONE_POSITION", 1), End,
            .. Entity(101, "BG26_801", Me, "PLAY", "MINION", "ATK=4", "HEALTH=6", "ZONE_POSITION=1"),
            Game("TURN", 2),
            Game("BOARD_VISUAL_STATE", 2),
            Tag(50, "ZONE", "REMOVEDFROMGAME"), Tag(52, "ZONE", "REMOVEDFROMGAME"),
            Game("BACON_IN_COMBAT_PHASE", 1),
            Game("STEP", "MAIN_READY"),
            Start("TRIGGER", 46),
            Tag(30, "ZONE", "SETASIDE"),
            .. Entity(110, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30"),
            Tag(110, "PLAYER_ID", 4),
            .. Entity(111, "BGS_119", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=2", "ZONE_POSITION=1", "TAUNT=1", "DIVINE_SHIELD=1",
                "WINDFURY=1", "MEGA_WINDFURY=1", "REBORN=1", "POISONOUS=1", "VENOMOUS=1", "STEALTH=1"),
            .. Entity(112, "BGS_061", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=3", "ZONE_POSITION=2", "WINDFURY=1", "VENOMOUS=1"),
            .. Entity(113, "BGS_071", Bob, "PLAY", "MINION", "ATK=6", "HEALTH=4", "ZONE_POSITION=3", "PREMIUM=1"),
            End,
            Game("STEP", "MAIN_START"),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 112), Tag(112, "DEFENDING", 1),
            Tag(112, "DAMAGE", 2), Tag(101, "DAMAGE", 1), Tag(112, "DEFENDING", 0), End,
        ];
        var page = Page(game, cards);
        var steps = Enumerable.Range(0, page.FrameCount).Select(i => page.BattlegroundsStep(i)!).ToList();

        // Bob's offer: the tier on the token's shield; a spell and the hero power have no face.
        var tavern = steps.First(s => s.Kind == MatchStepKind.TurnStart);
        Assert.Equal(["BGS_004", "BGS_039", "BG28_810"], tavern.Shop.Select(c => c.CardId));
        Assert.Equal(("BGS_004", 1, 1, 1), (tavern.Shop[0].Face!.CardId, tavern.Shop[0].Face!.Attack, tavern.Shop[0].Face!.Health, tavern.Shop[0].Face!.Tier));
        Assert.Null(tavern.Shop[2].Face);
        Assert.All(tavern.Hero!.HeroPowers, p => Assert.Null(p.Face));
        // In our hand the tier is not shown, as on the game's own table.
        Assert.Equal(0, Assert.Single(steps.First(s => s.Kind == MatchStepKind.Buy).Hand).Face!.Tier);

        var start = steps.First(s => s.Kind == MatchStepKind.CombatStart);
        var marked = start.OpponentBoard[0];
        Assert.Equal(
            FaceMarks.Taunt | FaceMarks.DivineShield | FaceMarks.MegaWindfury | FaceMarks.Reborn | FaceMarks.Poisonous | FaceMarks.Stealth | FaceMarks.Deathrattle,
            marked.Face!.Marks);
        Assert.Equal(0, marked.Face.Tier);
        Assert.EndsWith("Stealth · Deathrattle", marked.Tooltip, StringComparison.Ordinal);
        // The booleans the table already binds stay as they were.
        Assert.True(marked.Windfury && marked.Venomous);
        var venomous = start.OpponentBoard[1];
        Assert.Equal(FaceMarks.Windfury | FaceMarks.Venomous, venomous.Face!.Marks);
        Assert.Equal((StatTone.Buffed, StatTone.Plain), (venomous.Face.AttackTone, venomous.Face.HealthTone));
        Assert.DoesNotContain("Deathrattle", venomous.Tooltip, StringComparison.Ordinal);
        // A golden minion under its normal id: golden frame, measured against the golden card, so 6/4 is plain.
        var golden = start.OpponentBoard[2].Face!;
        Assert.Equal((true, StatTone.Plain, StatTone.Plain), (golden.Golden, golden.AttackTone, golden.HealthTone));

        var attack = steps.First(s => s.Kind == MatchStepKind.Attack);
        Assert.Equal((1, StatTone.Damaged), (attack.OpponentBoard[1].Face!.Health, attack.OpponentBoard[1].Face!.HealthTone));
        Assert.Equal((5, StatTone.Damaged), (attack.Board[0].Face!.Health, attack.Board[0].Face!.HealthTone));
        Assert.False(attack.Board[0].Face!.Has(FaceMarks.Deathrattle));
    }

    [Fact]
    public void A_game_without_steps_has_no_battlegrounds_step_marks_or_spans()
    {
        var game = Record with { Replay = _store.Save(Record.Key, ReplayFile.WriteBattlegrounds(new ReplayHeader(), new BattlegroundsReplayData())) };
        var page = MatchPage.Load(game, _store, CardDb.Empty, null);

        Assert.False(page.HasBattlegroundsSteps);
        Assert.Equal(0, page.FrameCount);
        Assert.Null(page.BattlegroundsStep(0));
        Assert.Empty(Private<IReadOnlyList<MatchStepMark>>(page, "BattlegroundsMarks"));
        Assert.Empty(Private<IReadOnlyList<MatchTimelineSpan>>(page, "BattlegroundsSpans"));
    }

    /// <summary>The private members the timeline partial (P2) calls; their names are part of the P1/P2 contract.</summary>
    private static T Private<T>(MatchPage page, string name) =>
        (T)typeof(MatchPage).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, null)!;
}

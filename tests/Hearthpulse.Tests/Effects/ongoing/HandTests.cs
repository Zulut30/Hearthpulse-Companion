using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Ongoing;

/// <summary>
/// Effects that use the local player's hand: Diremuck Forager (waits for space, then summons Murlocs from the hand) and
/// Deathly Striker (gets random Undead from the public pool, then summons them with its deathrattle).
/// </summary>
public sealed class HandTests
{
    private const string Forager = "BG27_556";
    private const string Striker = "BG31_835";

    private static List<(int, int)> Stats(IEnumerable<SimMinion> minions) => minions.Select(m => (m.Attack, m.Health)).ToList();

    // ------------------------------------------------------------------------------------------- Diremuck Forager

    private static SimMinion Murloc(string id, int attack, int health) => Minion(attack, health, cardId: id, tribes: Tribe.Murloc);

    private static SimSide FullBoardWithForager(bool golden = false, int foragerAttack = 4, int foragerHealth = 5, params SimMinion[] hand)
    {
        // The Forager and six 0/1 bystanders: seven minions, no space.
        var forager = Minion(foragerAttack, foragerHealth, cardId: Forager, tribes: Tribe.Murloc, golden: golden);
        return Side(forager, Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 1)) with { Hand = hand };
    }

    [Fact]
    public void Diremuck_forager_summons_the_highest_attack_murloc_from_the_hand_once_there_is_space()
    {
        // Full board, hand: a 3/3 Murloc, a 5/2 Murloc and a 9/9 Beast. Their 1/3 kills a bystander (pick 1): space. The
        // 5/2 (highest-Attack Murloc) is summoned right of the living Forager (Power.log 2026-12-02, build 258741: the
        // Forager at 3 and the Murloc at 4, L55043; build 255790 of 15.11 put it at the right end). Then our Forager
        // (4 Attack) kills the 1/3 and takes 1.
        var ours = FullBoardWithForager(hand: [Murloc("MUR_LOW", 3, 3), Murloc("MUR_HIGH", 5, 2), Minion(9, 9, cardId: "BEAST", tribes: Tribe.Beast)]);
        var result = Fight(ours, Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1);

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(4, 4), (5, 2), (0, 1), (0, 1), (0, 1), (0, 1), (0, 1)], Stats(result.Ours));
        Assert.Equal(["summoned our MUR_HIGH 5/2 at 1"], result.Lines("summoned"));
    }

    [Fact]
    public void Golden_diremuck_forager_summons_the_two_highest_attack_murlocs_as_space_opens()
    {
        // Golden Forager 8/10, hand: Murlocs 6/2, 4/4 and 2/2. Their 1/20 kills a bystander (pick 1): the 6/2 is summoned and
        // the board is full again. Our Forager attacks (the target pick takes the second value). Their next attack (pick 2)
        // kills another bystander: the 4/4 is summoned right of the 6/2, which stands right of the Forager (assumption: the
        // log of 2026-12-02 has one Murloc per delayed summon). The 2/2 stays in the hand.
        var ours = FullBoardWithForager(golden: true, foragerAttack: 8, foragerHealth: 10,
                                        hand: [Murloc("MUR_A", 6, 2), Murloc("MUR_B", 4, 4), Murloc("MUR_C", 2, 2)]);
        var result = Fight(ours, Side(Minion(1, 20)), oursFirst: false, Effects(typeof(DiremuckForager)), 1, 0, 2);

        Assert.Equal(["summoned our MUR_A 6/2 at 1", "summoned our MUR_B 4/4 at 2"], result.Lines("summoned"));
    }

    [Fact]
    public void Diremuck_forager_with_space_at_the_start_has_nothing_pending()
    {
        // Six minions only: the Start of Combat summon already happened before the fight (it is not in the hand any more).
        // The 5/2 left in the hand is not summoned when a bystander dies.
        var forager = Minion(4, 5, cardId: Forager, tribes: Tribe.Murloc);
        var ours = Side(forager, Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 1)) with { Hand = [Murloc("MUR_HIGH", 5, 2)] };
        var result = Fight(ours, Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1);

        Assert.Empty(result.Lines("summoned"));
    }

    [Fact]
    public void Diremuck_forager_still_summons_after_it_has_died()
    {
        // Their 1/20 kills the Forager itself first (pick 0): the pending summon goes on, to the right end of the board
        // (assumption: no Forager of 2026-12-02 died before its Murloc came).
        var ours = FullBoardWithForager(foragerAttack: 0, foragerHealth: 1, hand: [Murloc("MUR_HIGH", 5, 2)]);
        var result = Fight(ours, Side(Minion(1, 20)), oursFirst: false, Effects(typeof(DiremuckForager)), 0);

        Assert.Equal(["summoned our MUR_HIGH 5/2 at 6"], result.Lines("summoned"));
    }

    [Fact]
    public void Diremuck_forager_owes_what_its_own_script_number_says()
    {
        // Build 258741: no player enchantment; the captured Forager's TAG_SCRIPT_DATA_NUM_1 is 1 while its Murloc is owed
        // and 0 once it came this combat (Power.log 2026-12-02: 0 and no Murloc at L83130, 1 and a Murloc at L54717).
        SimSide Board(int owed) => FullBoardWithForager(hand: [Murloc("MUR_HIGH", 5, 2)]) is var side
            ? side with { Minions = [side.Minions[0] with { EntityId = 40, ScriptData1 = owed }, .. side.Minions.Skip(1)] }
            : side;

        var done = Fight(Board(0), Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1);
        var owed = Fight(Board(1), Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1);

        Assert.Empty(done.Lines("summoned"));
        Assert.Equal(["summoned our MUR_HIGH 5/2 at 1"], owed.Lines("summoned"));
    }

    [Fact]
    public void A_golden_foragers_second_murloc_goes_right_of_the_forager_once_the_first_died()
    {
        // Review m4. Golden Forager 0/50 owes two. Their 1/50 kills the bystander at 1 (pick 1): the 5/1 comes right of the
        // Forager, attacks and dies; the next room brings the 4/4, right of the Forager again, not at the right end.
        var ours = FullBoardWithForager(golden: true, foragerAttack: 0, foragerHealth: 50, hand: [Murloc("MUR_A", 5, 1), Murloc("MUR_B", 4, 4)]);
        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false, Effects(typeof(DiremuckForager)), 1, 1, 1);

        Assert.Equal(["summoned our MUR_A 5/1 at 1", "summoned our MUR_B 4/4 at 1"], result.Lines("summoned"));
    }

    [Fact]
    public void A_captured_golden_forager_owes_as_many_murlocs_as_its_script_number_says()
    {
        // QA Q2, assumption: NUM_1 is the number of Murlocs still owed (no golden Forager in the log of 2026-12-02). Their 1/50
        // always hits slot 1: the bystander there, then each Murloc in turn.
        SimSide Board(int owed) => FullBoardWithForager(golden: true, foragerAttack: 0, foragerHealth: 50, hand: [Murloc("MUR_A", 5, 1), Murloc("MUR_B", 4, 1)])
            is var side ? side with { Minions = [side.Minions[0] with { EntityId = 40, ScriptData1 = owed }, .. side.Minions.Skip(1)] } : side;

        Assert.Single(Fight(Board(1), Side(Minion(1, 50)), oursFirst: false, Effects(typeof(DiremuckForager)), 1, 1, 1, 1).Lines("summoned"));
        Assert.Equal(2, Fight(Board(2), Side(Minion(1, 50)), oursFirst: false, Effects(typeof(DiremuckForager)), 1, 1, 1, 1).Lines("summoned").Count);
    }

    [Fact]
    public void A_murloc_beast_from_the_hand_does_not_get_the_beast_bonus_again()
    {
        // Review m1: the hand card shows the player's +21/+17 for Beasts already ("wherever they are"; assumption).
        var ours = FullBoardWithForager(hand: [Minion(26, 19, cardId: "MUR_BEAST", tribes: Tribe.Murloc | Tribe.Beast)]) with
        {
            PlayerEnchantments = [new SimEnchantment(SimInputs.BeastArmyPlayerEnchantment) { ScriptData1 = 21, ScriptData2 = 17 }],
        };

        var result = Fight(ours, Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1);

        Assert.Equal(["summoned our MUR_BEAST 26/19 at 1"], result.Lines("summoned"));
    }

    [Fact]
    public void A_copy_of_a_minion_from_the_hand_keeps_the_beast_bonus_it_shows()
    {
        // Review m6 / QA Q6: the Murloc-Beast 26/19 from the hand shows the +21/+17; Twin Sky Lanterns copies the first minion
        // summoned (owed: the board is full again), and the copy is 26/19 too, not 5/2. Their 1/100 hits slot 1, then 2.
        var ours = FullBoardWithForager(foragerAttack: 0, foragerHealth: 50, hand: [Minion(26, 19, cardId: "MUR_BEAST", tribes: Tribe.Murloc | Tribe.Beast)]) with
        {
            Extras = ["BG30_MagicItem_822"],
            PlayerEnchantments = [new SimEnchantment(SimInputs.BeastArmyPlayerEnchantment) { ScriptData1 = 21, ScriptData2 = 17 }],
        };

        var result = Fight(ours, Side(Minion(1, 100)), oursFirst: false, Effects(typeof(DiremuckForager), typeof(TwinSkyLanterns)), 1, 2, 2, 2);

        var summons = result.Lines("summoned our MUR_BEAST");
        Assert.Equal(2, summons.Count);
        Assert.All(summons, line => Assert.StartsWith("summoned our MUR_BEAST 26/19 at ", line, StringComparison.Ordinal));
    }

    [Fact]
    public void An_undead_murloc_from_the_hand_does_not_get_the_undead_bonus_again()
    {
        // Review m1, Undead branch: "Your Undead have +4 Attack this game" (BG25_011pe), already in the hand card's 9/5.
        var ours = FullBoardWithForager(hand: [Minion(9, 5, cardId: "MUR_UNDEAD", tribes: Tribe.Murloc | Tribe.Undead)]) with
        {
            PlayerEnchantments = [new SimEnchantment(SimInputs.UndeadArmyPlayerEnchantment) { ScriptData1 = 4 }],
        };

        var result = Fight(ours, Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1);

        Assert.Equal(["summoned our MUR_UNDEAD 9/5 at 1"], result.Lines("summoned"));
    }

    [Fact]
    public void Diremuck_forager_needs_a_murloc_in_the_hand()
    {
        var ours = FullBoardWithForager(hand: [Minion(9, 9, cardId: "BEAST", tribes: Tribe.Beast)]);
        var result = Fight(ours, Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1);

        Assert.Empty(result.Lines("summoned"));
    }

    [Fact]
    public void Diremuck_forager_breaks_ties_between_murlocs_at_random()
    {
        // Two 5-Attack Murlocs: the tie-break pick chooses (1 keeps the first, 0 takes the second). The Murloc comes right of
        // the Forager (Power.log 2026-12-02, see the first Diremuck test).
        var hand = new[] { Murloc("MUR_FIRST", 5, 2), Murloc("MUR_SECOND", 5, 3) };
        var first = Fight(FullBoardWithForager(hand: hand), Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1, 1);
        var second = Fight(FullBoardWithForager(hand: hand), Side(Minion(1, 3)), oursFirst: false, Effects(typeof(DiremuckForager)), 1, 0);

        Assert.Equal(["summoned our MUR_FIRST 5/2 at 1"], first.Lines("summoned"));
        Assert.Equal(["summoned our MUR_SECOND 5/3 at 1"], second.Lines("summoned"));
    }

    [Fact]
    public void Diremuck_forager_of_the_opponent_never_sees_a_hand()
    {
        // The opponent's hand is hidden: even a hand put into their SimSide is ignored, so nothing is summoned.
        var theirs = FullBoardWithForager(hand: [Murloc("MUR_HIGH", 5, 2)]);
        var result = Fight(Side(Minion(1, 3)), theirs, oursFirst: true, Effects(typeof(DiremuckForager)), 1);

        Assert.Empty(result.Lines("summoned"));
    }

    // ------------------------------------------------------------------------------------------- Deathly Striker

    private static SimMinion StrikerMinion(bool golden = false) =>
        Minion(0, 3, cardId: Striker, tribes: Tribe.Undead, golden: golden, mechanics: CardMechanic.Avenge | CardMechanic.Deathrattle);

    /// <summary>The Striker, four 0/1 minions that die first, and a 0/50 bystander.</summary>
    private static SimSide StrikerBoard(bool golden = false, int tavernTier = 6, params SimMinion[] hand) =>
        Side(StrikerMinion(golden), Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 50)) with
        {
            TavernTier = tavernTier,
            Hand = hand,
        };

    // Their 3/200 kills a 0/1 per attack (pick 1 = the minion right of the Striker, four times); the fourth death is the
    // Avenge. Pick(s) for the random Undead follow; the last pick (0) sends the next attack at the Striker (3 health).
    private static int[] Picks(params int[] undead) => [1, 1, 1, 1, .. undead, 0];

    [Fact]
    public void Deathly_striker_gets_an_undead_after_four_deaths_and_summons_it_when_it_dies()
    {
        // Tier 6, pick = the Forsaken Weaver (3/8). Only the Undead it got is summoned, not the old card in the hand.
        var oldCard = Minion(1, 1, cardId: "OLD_UNDEAD", tribes: Tribe.Undead);
        var ours = StrikerBoard(hand: oldCard);
        var weaver = UndeadPool.IndexOf("BG34_692", 6);
        var result = Fight(ours, Side(Minion(3, 200)), oursFirst: false, Effects(typeof(DeathlyStriker)), Picks(weaver));

        Assert.Contains("avenge: BG31_835 0/3 gets BG34_692 3/8", result.Log);
        Assert.Equal(["summoned our BG34_692 3/8 at 0"], result.Lines("summoned"));
    }

    [Fact]
    public void Golden_deathly_striker_gets_two_undead_and_summons_them_left_to_right()
    {
        // Golden: Avenge (4) gets 2 Undead (Forsaken Weaver 3/8, then Nerubian Deathswarmer 1/4); the deathrattle summons
        // them in that order where the Striker stood (the 0/50 on its right is the anchor).
        var ours = StrikerBoard(golden: true);
        var picks = Picks(UndeadPool.IndexOf("BG34_692", 6), UndeadPool.IndexOf("BG25_011", 6));
        var result = Fight(ours, Side(Minion(3, 200)), oursFirst: false, Effects(typeof(DeathlyStriker)), picks);

        Assert.Equal(["summoned our BG34_692 3/8 at 0", "summoned our BG25_011 1/4 at 1"], result.Lines("summoned"));
    }

    [Fact]
    public void Deathly_striker_only_gets_undead_from_the_pool_up_to_the_tavern_tier()
    {
        // Tier 2 pool (37.2): Risen Rider, Rot Hide Gnoll, Harmless Bonehead, Nerubian Deathswarmer, Scarlet Skull, Patrolling
        // Gargoyle. A pick past the end takes the last one, the 3/3 Patrolling Gargoyle (a tier 7 minion cannot come out).
        var ours = StrikerBoard(tavernTier: 2);
        var result = Fight(ours, Side(Minion(3, 200)), oursFirst: false, Effects(typeof(DeathlyStriker)), Picks(99));

        Assert.Equal(["summoned our BG37_041 3/3 at 0"], result.Lines("summoned"));
        Assert.Equal(-1, UndeadPool.IndexOf("BG31_999", 5));
        Assert.True(UndeadPool.IndexOf("BG31_999", 7) > 0);
    }

    [Fact]
    public void Deathly_striker_gets_nothing_before_the_fourth_death()
    {
        // Three 0/1 minions die, then the Striker: no Avenge, nothing in the hand to summon.
        var ours = Side(StrikerMinion(), Minion(0, 1), Minion(0, 1), Minion(0, 1), Minion(0, 50)) with { TavernTier = 6 };
        var result = Fight(ours, Side(Minion(3, 200)), oursFirst: false, Effects(typeof(DeathlyStriker)), 1, 1, 1, 0);

        Assert.Empty(result.Lines("summoned"));
        Assert.DoesNotContain(result.Log, l => l.StartsWith("avenge:", StringComparison.Ordinal));
    }

    [Fact]
    public void Deathly_striker_gets_nothing_when_the_hand_is_full()
    {
        // Ten cards in the hand: nothing can be added (and no random pick is spent on it).
        var hand = Enumerable.Range(0, 10).Select(i => Minion(1, 1, cardId: $"OLD_{i}", tribes: Tribe.Beast)).ToArray();
        var result = Fight(StrikerBoard(hand: hand), Side(Minion(3, 200)), oursFirst: false, Effects(typeof(DeathlyStriker)), 1, 1, 1, 1, 0);

        Assert.Empty(result.Lines("summoned"));
        Assert.DoesNotContain(result.Log, l => l.StartsWith("avenge:", StringComparison.Ordinal));
    }

    [Fact]
    public void Deathly_striker_of_the_opponent_uses_its_own_pool_pick_without_a_hand_from_the_log()
    {
        // The same fight on the opponent's side: the Undead it gets come from the pool (no hidden card is read), and are
        // summoned the same way.
        var theirs = StrikerBoard();
        var weaver = UndeadPool.IndexOf("BG34_692", 6);
        var result = Fight(Side(Minion(3, 200)), theirs, oursFirst: true, Effects(typeof(DeathlyStriker)), Picks(weaver));

        Assert.Equal(["summoned their BG34_692 3/8 at 0"], result.Lines("summoned"));
    }
}

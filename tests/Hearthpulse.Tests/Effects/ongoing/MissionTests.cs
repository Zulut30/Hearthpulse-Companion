using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Ongoing;

/// <summary>
/// Season 15 Missions whose progress moves in combat (patch 37.2): the count left is the captured TAG_SCRIPT_DATA_NUM_1, 0 =
/// done before this combat. Every random pick is the first candidate; results are worked out by hand in each comment.
/// </summary>
public sealed class MissionTests
{
    private static SimMinion Wall => Minion(0, 1000, cardId: "W");

    private static SimMinion Left(SimMinion minion, int left) => minion with { ScriptData1 = left };

    private static string Describe(SimMinion m) => $"{m.CardId}{(m.Golden ? "(G)" : string.Empty)} {m.Attack}/{m.Health}";

    // ------------------------------------------------------------------------------------------- Crypt Crawler

    private static SimSide CrawlerBoard(SimMinion crawler) => Side(
        Minion(1, 1, cardId: "F1"),
        Minion(1, 1, cardId: "F2"),
        Minion(1, 1, cardId: "BG28_300", tribes: Tribe.Undead, mechanics: CardMechanic.Deathrattle),
        crawler);

    private static FightResult CrawlerFight(SimMinion crawler) =>
        Fight(CrawlerBoard(crawler), Side(Minion(1, 1, cardId: "K1"), Minion(1, 1, cardId: "K2"), Minion(1, 1, cardId: "K3"), Wall),
              oursFirst: false, Effects(typeof(CryptCrawler), typeof(HarmlessBonehead)));

    [Fact]
    public void Crypt_crawler_completes_after_the_captured_count_and_buffs_undead_summoned_later()
    {
        // NUM_1 = 2 left, NUM_2 = 10. K1 trades with F1 (1 left), F2 trades with K2: done, Undead +10 Attack: Bonehead 11/1,
        // Crawler 15/6. K3 trades with the Bonehead: its two Skeletons arrive as 1/1 + 10 = 11/1. Then only their 0/1000.
        var crawler = Left(Minion(5, 6, cardId: "BG37_042", tribes: Tribe.Undead), 2) with { ScriptData2 = 10 };
        var result = CrawlerFight(crawler);

        Assert.Equal(["BG_ICC_026t 11/1", "BG_ICC_026t 11/1", "BG37_042 15/6"], result.Ours.Select(Describe));
        Assert.Single(result.Lines("our BG37_042"), l => l.EndsWith("completes its Mission", StringComparison.Ordinal));
    }

    [Fact]
    public void Crypt_crawler_whose_mission_was_done_before_the_combat_does_nothing()
    {
        // NUM_1 = 0: completed in an earlier turn. The same fight gives no Attack: Skeletons 1/1, Crawler 5/6.
        var crawler = Left(Minion(5, 6, cardId: "BG37_042", tribes: Tribe.Undead), 0) with { ScriptData2 = 10 };
        var result = CrawlerFight(crawler);

        Assert.Equal(["BG_ICC_026t 1/1", "BG_ICC_026t 1/1", "BG37_042 5/6"], result.Ours.Select(Describe));
        Assert.DoesNotContain(result.Log, l => l.Contains("completes its Mission", StringComparison.Ordinal));
    }

    [Fact]
    public void Golden_crypt_crawler_gives_twenty_attack()
    {
        // Golden text "+20 Attack" (no NUM_2 captured): Skeletons 21/1, golden Crawler 10/12 → 30/12.
        var result = CrawlerFight(Left(Minion(10, 12, cardId: "BG37_042", tribes: Tribe.Undead, golden: true), 2));

        Assert.Equal(["BG_ICC_026t 21/1", "BG_ICC_026t 21/1", "BG37_042(G) 30/12"], result.Ours.Select(Describe));
    }

    [Fact]
    public void The_opponents_crypt_crawler_counts_from_its_own_visible_number()
    {
        // Their Crawler shows 1 left on their board. Our K trades with their F: done, their Undead +10 Attack.
        var theirs = Side(Minion(1, 1, cardId: "F"), Minion(1, 1, cardId: "U", tribes: Tribe.Undead),
                          Left(Minion(5, 6, cardId: "BG37_042", tribes: Tribe.Undead), 1) with { ScriptData2 = 10 });
        var result = Fight(Side(Minion(1, 1, cardId: "K"), Wall), theirs, oursFirst: true, Effects(typeof(CryptCrawler)));

        Assert.Equal(["U 11/1", "BG37_042 15/6"], result.Theirs.Select(Describe));
    }

    [Theory]
    [InlineData(7, "BG_ICC_026t 8/1", "BG37_042 12/6")]
    [InlineData(0, "BG_ICC_026t 11/1", "BG37_042 15/6")]
    public void Crypt_crawler_reads_its_reward_from_num_2_else_the_text(int reward, string skeleton, string crawler)
    {
        // NUM_2 is the reward on Crypt Crawler (log 2026-12-02: 10). A captured 7 gives +7; none falls back to the text's +10.
        var result = CrawlerFight(Left(Minion(5, 6, cardId: "BG37_042", tribes: Tribe.Undead), 2) with { ScriptData2 = reward });

        Assert.Equal([skeleton, skeleton, crawler], result.Ours.Select(Describe));
    }

    // ------------------------------------------------------------------------------------------- Tenacious Thorn-witch

    [Theory]
    [InlineData(false, "our Blood Gems now +2/+3 extra")]
    [InlineData(true, "our Blood Gems now +4/+6 extra")]
    public void Thorn_witch_improves_blood_gems_once_enough_spells_were_cast_on_it(bool golden, string line)
    {
        // The test Rally casts a spell on the Thorn-witch on every attack; 2 left: the second cast completes it, once.
        var witch = Left(Minion(golden ? 6 : 3, golden ? 6 : 3, cardId: "BG37_037", tribes: Tribe.Quilboar, golden: golden), 2);
        var result = Fight(Side(Minion(1, 100, cardId: Pool37Test.CastOnTarget), witch), Side(Wall), oursFirst: true,
                           Effects(typeof(TenaciousThornWitch), typeof(RallyCastOnTarget)));

        Assert.Equal([line], result.Lines("our Blood Gems"));
    }

    [Fact]
    public void Thorn_witch_does_not_count_spells_cast_on_another_minion()
    {
        // Every Rally casts on the bystander next to it: 1 left stays 1.
        var ours = Side(Minion(1, 100, cardId: Pool37Test.CastOnBystander), Left(Minion(3, 3, cardId: "BG37_037"), 1), Minion(1, 1, cardId: Pool37Test.Bystander));
        var result = Fight(ours, Side(Wall), oursFirst: true, Effects(typeof(TenaciousThornWitch), typeof(RallyCastOnBystander)));

        Assert.Empty(result.Lines("our Blood Gems"));
    }

    [Fact]
    public void Thorn_witch_with_nothing_left_gives_nothing()
    {
        var result = Fight(Side(Minion(1, 100, cardId: Pool37Test.CastOnTarget), Left(Minion(3, 3, cardId: "BG37_037"), 0)), Side(Wall),
                           oursFirst: true, Effects(typeof(TenaciousThornWitch), typeof(RallyCastOnTarget)));

        Assert.Empty(result.Lines("our Blood Gems"));
    }

    // ------------------------------------------------------------------------------------------- Imp-erial

    [Theory]
    [InlineData(false, 2, 1)]
    [InlineData(true, 2, 2)]
    [InlineData(false, 0, 0)]
    public void Imperial_gets_golden_demons_once_attacked_enough(bool golden, int left, int cards)
    {
        // Their two 1/10s attack the Taunt Imp-erial in turn: with 2 left the second attack on it completes the Mission.
        var imperial = Left(Minion(golden ? 8 : 4, golden ? 12 : 6, Keyword.Taunt, "BG37_008", Tribe.Demon, golden), left) with { Resilient = true };
        var result = Fight(Side(imperial), Side(Minion(1, 10, cardId: "A1"), Minion(1, 10, cardId: "A2")), oursFirst: false,
                           Effects(typeof(Imperial)));

        Assert.Equal(cards, result.Lines("we get a random card").Count);
    }

    [Fact]
    public void Imperial_does_not_count_attacks_on_another_minion()
    {
        // Their 1/1000 can only attack the Taunt neighbour; the Imp-erial (no Taunt here) with 1 left gets nothing.
        var ours = Side(Minion(0, 1000, Keyword.Taunt, "N"), Left(Minion(4, 6, cardId: "BG37_008", tribes: Tribe.Demon), 1));
        var result = Fight(ours, Side(Minion(1, 1000, cardId: "A")), oursFirst: false, Effects(typeof(Imperial)));

        Assert.Empty(result.Lines("we get"));
    }

    // ------------------------------------------------------------------------------------------- Bot Launcher

    [Theory]
    [InlineData(false, 2, 2)]
    [InlineData(true, 2, 4)]
    [InlineData(false, 3, 0)]
    public void Bot_launcher_counts_every_friendly_shield_lost(bool golden, int left, int cards)
    {
        // X attacks their 1/50 and loses its shield (1), the 1/50 hits X, the Launcher attacks and loses its own (2). Only two
        // shields exist: with 3 left it never completes.
        var launcher = Left(Minion(golden ? 6 : 3, golden ? 2 : 1, Keyword.DivineShield, "BG37_180", Tribe.Mech, golden), left)
            with { Health = 5, MaxHealth = 5 };
        var result = Fight(Side(Minion(1, 5, Keyword.DivineShield, "X"), launcher), Side(Minion(1, 50, cardId: "A")), oursFirst: true,
                           Effects(typeof(BotLauncher)));

        Assert.Equal(cards, result.Lines("we get a random card").Count);
    }

    // ------------------------------------------------------------------------------------------- Crafty Cookfire

    [Theory]
    [InlineData(false, 2, 1)]
    [InlineData(true, 2, 2)]
    [InlineData(false, 3, 0)]
    public void Crafty_cookfire_counts_each_bonus_keyword_gained(bool golden, int left, int cards)
    {
        // The test Rally gives the Cookfire Taunt and Divine Shield at once: two gains. Later Rallies give nothing new.
        var cookfire = Left(Minion(golden ? 14 : 7, golden ? 14 : 7, cardId: "BG37_886", tribes: Tribe.Elemental, golden: golden), left);
        var result = Fight(Side(Minion(1, 100, cardId: Pool37Test.GiveTauntAndShield), cookfire), Side(Wall), oursFirst: true,
                           Effects(typeof(CraftyCookfire), typeof(RallyGiveTauntAndShield)));

        Assert.Equal(cards, result.Lines("we get BG26_175").Count);
    }

    // ------------------------------------------------------------------------------------------- Greymist Infiltrator

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Greymist_infiltrator_counts_the_damage_it_takes(bool golden, int cards)
    {
        // 5 left. Their 3/100 hits it (2 left), it attacks and takes 3 back: done. It keeps fighting; the count stays done.
        var infiltrator = Left(Minion(golden ? 8 : 4, golden ? 12 : 6, cardId: "BG37_863", tribes: Tribe.Murloc, golden: golden), 5)
            with { Health = 20, MaxHealth = 20 };
        var result = Fight(Side(infiltrator), Side(Minion(3, 100, cardId: "A")), oursFirst: false, Effects(typeof(GreymistInfiltrator)));

        Assert.Equal(cards, result.Lines("we get BGS_Treasures_030").Count);
    }

    // ------------------------------------------------------------------------------------------- Loti, Treasure Parrot

    [Theory]
    [InlineData(false, 15, 1)]
    [InlineData(true, 15, 2)]
    [InlineData(false, 0, 0)]
    public void Loti_counts_the_damage_it_deals(bool golden, int left, int cards)
    {
        // Loti 10/10 deals 10 a hit to their wall: 15 left takes two hits (the golden 20/20 one).
        var loti = Left(Minion(golden ? 20 : 10, golden ? 20 : 10, cardId: "BG37_324", tribes: Tribe.Beast, golden: golden), left);
        var result = Fight(Side(loti), Side(Wall), oursFirst: true, Effects(typeof(LotiDevilsaurForm)));

        Assert.Equal(cards, result.Lines("we get a random card").Count);
    }

    [Theory]
    [InlineData("BG37_324")]
    [InlineData("BG36_763")]
    public void Loti_and_treasure_parrot_do_not_count_damage_a_neighbour_deals(string cardId)
    {
        // The 10/100 neighbour hits their wall again and again; the 0-Attack mission minion with 15 left deals nothing.
        var ours = Side(Minion(10, 100, cardId: "N"), Left(Minion(0, 10, cardId: cardId, tribes: Tribe.Beast), 15));
        var result = Fight(ours, Side(Wall), oursFirst: true, Effects(typeof(LotiDevilsaurForm), typeof(TreasureParrot)));

        Assert.Empty(result.Lines("we get"));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Treasure_parrot_gets_golden_touches_once_it_dealt_enough(bool golden, int cards)
    {
        // 6 left: the 5/5 needs two hits, the golden 10/10 one.
        var parrot = Left(Minion(golden ? 10 : 5, golden ? 10 : 5, cardId: "BG36_763", tribes: Tribe.Beast | Tribe.Pirate, golden: golden), 6);
        var result = Fight(Side(parrot), Side(Wall), oursFirst: true, Effects(typeof(TreasureParrot)));

        Assert.Equal(cards, result.Lines("we get BG28_830").Count);
    }

    [Fact]
    public void The_opponents_treasure_parrot_gets_its_card_too()
    {
        var parrot = Left(Minion(5, 5, cardId: "BG36_763", tribes: Tribe.Beast | Tribe.Pirate), 6);
        var result = Fight(Side(Wall), Side(parrot), oursFirst: false, Effects(typeof(TreasureParrot)));

        Assert.Single(result.Lines("they get BG28_830"));
    }

    [Fact]
    public void A_mission_minion_summoned_in_combat_starts_at_its_printed_count()
    {
        // A Loti summoned mid-fight carries no script data: its Mission starts at the printed 60. It kills their 0/60 in six
        // hits of 10, which completes it (a count of 0 would have meant "done" and given nothing).
        var result = Fight(Side(Minion(1, 1, cardId: DrSummonLoti.Id)), Side(Minion(1, 1, cardId: "K"), Minion(0, 60, cardId: "W")),
                           oursFirst: false, Effects(typeof(LotiDevilsaurForm), typeof(DrSummonLoti)));

        Assert.Equal(1, result.Outcome);
        Assert.Single(result.Lines("we get a random card"));
    }
}

/// <summary>Deathrattle: summon a plain 10/10 Loti, Devilsaur Form (no script data, as a minion summoned in combat).</summary>
[CardEffect(Id)]
internal sealed class DrSummonLoti : CombatEffect
{
    public const string Id = "TEST_DR_LOTI";

    public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Tokens.Make("BG37_324", 10, 10, Tribe.Beast));
}

using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using static Hearthpulse.Tests.Sim.Player.PlayerTestKit;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Player;

/// <summary>
/// Stormpike Strength (BG22_HERO_003p): "Once you have space each combat, summon a copy of your highest-Health minion.
/// (Unlocks on Turn 7.)" The hero power's TAG_SCRIPT_DATA_NUM_1 is 1 from the start of the game while the power is still
/// locked (real log 2026-11-15, game 2), so it says "owed" only from turn 7 on. simreplay of that log: on turns 3-5
/// (fights #2/3-#2/5) the simulator copied one of two 3/3 Gem Rats after the first death, the log never did.
/// </summary>
public sealed class SpaceCopyHeroPowerTests
{
    private const string Stormpike = "BG22_HERO_003p";

    /// <summary>A full board as on turn 3 of that game: two 3/3 Gem Rats with the most Health, five 1/1s.</summary>
    private static SimSide FullBoard(int turn) => WithCard(
        Side([Minion(3, 3, cardId: "BG32_330", tribes: Tribe.Quilboar), Minion(3, 3, cardId: "BG32_330", tribes: Tribe.Quilboar),
              .. Enumerable.Range(0, 5).Select(i => Minion(1, 1, cardId: $"M{i}"))]),
        Stormpike, Numbers(1)) with { Turn = turn };

    [Fact]
    public void A_locked_power_copies_nothing_though_its_flag_says_owed()
    {
        // Turn 3, flag 1 (as the log has it since the game started): the first death leaves room, no copy comes.
        var result = Fight(FullBoard(turn: 3), Side(Minion(1, 100, cardId: "WALL")), oursFirst: false, Effects(typeof(SpaceCopyHeroPower)));

        Assert.Empty(result.Lines("summoned our "));
    }

    [Fact]
    public void An_unlocked_power_owes_its_copy_while_the_flag_is_set()
    {
        // Turn 7, a full board and the flag still 1 (no room at Start of Combat): one copy of a 3/3 Gem Rat after the first
        // death, right of the copied one.
        var result = Fight(FullBoard(turn: 7), Side(Minion(1, 100, cardId: "WALL")), oursFirst: false, Effects(typeof(SpaceCopyHeroPower)));

        Assert.StartsWith("summoned our BG32_330 3/3", Assert.Single(result.Lines("summoned our ")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_reborn_copy_takes_the_room_first_and_the_copy_comes_after_the_next_death_phase()
    {
        // Patch 37.2, decision R7: the owed summon comes at the end of a death phase that leaves room, after its Reborn
        // copies. The Taunt 1/1 with Reborn dies first and its copy fills the board again: no copy yet. The copy dies too and
        // the next death phase leaves room: one copy of a Gem Rat.
        var side = FullBoard(turn: 7);
        side = side with { Minions = [Minion(1, 1, Keyword.Taunt | Keyword.Reborn, "R"), .. side.Minions.Take(6)] };

        var result = Fight(side, Side(Minion(1, 100, cardId: "WALL")), oursFirst: false, Effects(typeof(SpaceCopyHeroPower)));

        var reborn = result.IndexOf("reborn our R");
        var copy = result.IndexOf("summoned our BG32_330 3/3");
        Assert.True(reborn >= 0 && copy > result.IndexOf("our R 1/0 Taunt dies"), string.Join(Environment.NewLine, result.Log));
        Assert.Single(result.Lines("summoned our "));
    }

    [Fact]
    public void Tentaculars_tentacle_also_waits_for_the_reborn_copy()
    {
        // QA Q5, Tentacular (BG23_HERO_201p, captured 3/3): the Taunt 1/1 with Reborn dies first and its copy fills the
        // board; the Tentacle comes only once that copy died.
        var side = WithCard(Side([Minion(1, 1, Keyword.Taunt | Keyword.Reborn, "R"), .. Enumerable.Range(0, 6).Select(i => Minion(1, 1, cardId: $"M{i}"))]),
            "BG23_HERO_201p", Numbers(3, 3));

        var result = Fight(side, Side(Minion(1, 100, cardId: "WALL")), oursFirst: false, Effects(typeof(Tentacular)));

        Assert.True(result.IndexOf("reborn our R") >= 0, string.Join(Environment.NewLine, result.Log));
        Assert.True(result.IndexOf("summoned our BG23_HERO_201pt 3/3") > result.IndexOf("our R 1/0 Taunt dies"), string.Join(Environment.NewLine, result.Log));
        Assert.Single(result.Lines("summoned our "));
    }

    [Fact]
    public void A_cleared_flag_means_the_copy_already_came()
    {
        // Turn 7, flag 0: the copy came at Start of Combat (it then stood on the board), nothing more this fight.
        var side = FullBoard(turn: 7);
        side = side with { ExtraTags = new Dictionary<string, IReadOnlyDictionary<string, int>> { [Stormpike] = Numbers(0) } };
        var result = Fight(side, Side(Minion(1, 100, cardId: "WALL")), oursFirst: false, Effects(typeof(SpaceCopyHeroPower)));

        Assert.Empty(result.Lines("summoned our "));
    }
}

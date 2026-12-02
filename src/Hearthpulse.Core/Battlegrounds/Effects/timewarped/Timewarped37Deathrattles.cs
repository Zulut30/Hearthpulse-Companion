using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

namespace Hearthpulse.Core.Battlegrounds.Effects.Timewarped;

// Timewarped minions of patch 37.2 (season 15, TASK-2026-12-02 P4) with a Deathrattle that changes the fight. From the
// English text and golden text of HearthstoneJSON enUS build 258741. Of these only Timewarped Spawn of N'Zoth fought in the
// owner's log of 2026-12-02; the others follow the text and the engine's general rules.

/// <summary>
/// Timewarped Rylak (BG37_Giant_300): "Taunt. Deathrattle: Trigger the Battlecries of adjacent minions." Golden: "…
/// twice". The minions that stood left and right of it when it died, each still alive, left one first; "Battlecries
/// trigger twice" effects apply (<see cref="Fight.TriggerBattlecry"/>). Taunt is a keyword the engine handles.
/// </summary>
[CardEffect("BG37_Giant_300")]
internal sealed class TimewarpedRylak : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var (left, right) = Timewarped37.Adjacent(fight, self);
        var times = self.Pick(1, 2);
        if (left is { IsAlive: true }) fight.TriggerBattlecry(left, times);
        if (right is { IsAlive: true }) fight.TriggerBattlecry(right, times);
    }
}

/// <summary>
/// Timewarped Converter (BG37_Giant_528): "Deathrattle: Give your Deity +4/+4. (Improved by each card you've discarded this
/// game!)" Golden: "+8/+8".
/// </summary>
/// <remarks>
/// The improved value is the captured TAG_SCRIPT_DATA_NUM_1/2 (as cards that "improve" keep theirs there), else the
/// printed +4/+4 (golden +8/+8): no log shows the card yet. Cards discarded in the fight do not improve it (discards are
/// out of the simulation's scope).
/// </remarks>
[CardEffect("BG37_Giant_528")]
internal sealed class TimewarpedConverter : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var (attack, health) = DeathKit.Shown(self, (4, 4), (8, 8));
        Deity.Give(fight, self.Side, attack, health);
    }
}

/// <summary>
/// Timewarped Spawn of N'Zoth (BG37_Giant_531): "Deathrattle: Give this minion's maximum stats to your Deity." Golden:
/// "double this minion's maximum stats". Its Attack and maximum Health when it died. Log of 2026-12-02, L755836: the dead
/// Spawn's deathrattle raised the player's BACON_OLD_GOD_ATTACK/HEALTH from 242/131 to 317/173.
/// </summary>
[CardEffect("BG37_Giant_531")]
internal sealed class TimewarpedSpawnOfNZoth : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var factor = self.Pick(1, 2);
        Deity.Give(fight, self.Side, Times(self.Attack, factor), Times(Math.Max(1, self.MaxHealth), factor));
    }

    private static int Times(int value, int factor) => (int)Math.Min(int.MaxValue, (long)value * factor);
}

/// <summary>
/// Timewarped Sergeant (BG37_Giant_820): "Deathrattle: Give your other minions +3 Health. (Improves permanently after this
/// gains Attack!)" Golden: "+6 Health".
/// </summary>
/// <remarks>
/// The improved value is the captured TAG_SCRIPT_DATA_NUM_1, else the printed +3 (golden +6). The step of one improvement
/// is in neither the text nor a log, so Attack it gains in the fight leaves the value unchanged (a lower bound). "Other": a
/// Deathrattle triggered while the Sergeant lives (Monstrous Macaw, Timewarped Warghoul) does not buff it.
/// </remarks>
[CardEffect("BG37_Giant_820")]
internal sealed class TimewarpedSergeant : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var health = DeathKit.Shown1(self, 3, 6);
        foreach (var unit in fight.Alive(self.Side, except: self))
        {
            fight.Buff(unit, 0, health);
        }
    }
}

/// <summary>
/// Timewarped Nightmare (BG37_Giant_822): "Deathrattle: Give a different friendly Undead 'Deathrattle: Summon a Timewarped
/// Nightmare.'" Golden: "… Summon a Golden Timewarped Nightmare."
/// </summary>
/// <remarks>
/// A random living friendly Undead other than this one gets the Deathrattle (<see cref="NightmareGift"/>); none, nothing.
/// The Nightmare it summons is the printed 8/5 (golden 16/10) Timewarped Nightmare with this same Deathrattle. A gift
/// given in the Tavern is not on the board in a form the capture names (no enchantment in HearthstoneJSON 258741).
/// </remarks>
[CardEffect("BG37_Giant_822")]
internal sealed class TimewarpedNightmare : CombatEffect
{
    public const string Id = "BG37_Giant_822";

    /// <summary>The printed Timewarped Nightmare 8/5 (golden 16/10) the given Deathrattle summons.</summary>
    internal static SimMinion Make(bool golden) => Tokens.Make(Id, 8, 5, Tribe.Undead, golden, mechanics: CardMechanic.Deathrattle);

    public override void Deathrattle(Fight fight, Unit self)
    {
        if (fight.RandomFriendly(self, Tribe.Undead) is { } undead)
        {
            undead.AddEffect(self.Golden ? NightmareGift.Golden : NightmareGift.Normal);
            if (fight.Tracing) fight.Trace($"{undead} gains \"Deathrattle: Summon a{(self.Golden ? " Golden" : string.Empty)} Timewarped Nightmare\"");
        }
    }
}

/// <summary>"Deathrattle: Summon a (Golden) Timewarped Nightmare.", given by Timewarped Nightmare. Not registered for a card.</summary>
internal sealed class NightmareGift : CombatEffect
{
    public static readonly NightmareGift Normal = new(golden: false);

    public static readonly NightmareGift Golden = new(golden: true);

    private readonly SimMinion _nightmare;

    private NightmareGift(bool golden) => _nightmare = TimewarpedNightmare.Make(golden);

    public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, _nightmare);
}

/// <summary>
/// Timewarped Phalanx (BG37_Giant_894): "Deathrattle: Give a friendly minion of each type +2/+2 permanently. Improves after
/// you play a minion with no type." Golden: "+4/+4".
/// </summary>
/// <remarks>
/// The improved value is the captured TAG_SCRIPT_DATA_NUM_1/2, else the printed one; no minion is played in combat. The
/// minions are picked as for Timewarped Chimera (<see cref="TimewarpedChimera.BuffOneOfEachType"/>: one per type, each at
/// most once, minions with fewer types first).
/// </remarks>
[CardEffect("BG37_Giant_894")]
internal sealed class TimewarpedPhalanx : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var (attack, health) = DeathKit.Shown(self, (2, 2), (4, 4));
        TimewarpedChimera.BuffOneOfEachType(fight, self, self.Side, attack, health);
    }
}

/// <summary>
/// Timewarped Amalgadon (BG37_Giant_900): "Divine Shield, Taunt, Windfury, Venomous. Deathrattle: Summon two 1/1 Plants."
/// Golden: "four 1/1 Plants" (plain Plants). The keywords are the engine's.
/// </summary>
[CardEffect("BG37_Giant_900")]
internal sealed class TimewarpedAmalgadon : CombatEffect
{
    private const string PlantId = "BG_UNG_999t2t1";

    private static readonly SimMinion Plant = Tokens.Make(PlantId, 1, 1, Tribe.None);

    public override void Deathrattle(Fight fight, Unit self) => TimewarpedKit.Summon(fight, self, Plant, self.Pick(2, 4));
}

/// <summary>
/// Timewarped Replicator (BG37_515): "Deathrattle: Discard your 2 right-most cards to summon a Timewarped Replicator."
/// Golden: "… a Golden Timewarped Replicator."
/// </summary>
/// <remarks>
/// Needs the hand, so it is simulated for the local player only (<see cref="NeedsHand"/>): the opponent's stays "not
/// simulated" and their hand is never read. The capture holds the minions in the local player's hand, not its spells, so
/// the two right-most cards are the last two of that list (assumption). With fewer than two, nothing is discarded or
/// summoned. The summoned Replicator is the printed 12/4 (golden 24/8) with this Deathrattle. "If you discard this"
/// effects of the discarded cards are not simulated.
/// </remarks>
[CardEffect("BG37_515")]
internal sealed class TimewarpedReplicator : CombatEffect
{
    private const string Id = "BG37_515";

    /// <summary>The printed Timewarped Replicator 12/4 (golden 24/8) its Deathrattle summons.</summary>
    internal static SimMinion Make(bool golden) => Tokens.Make(Id, 12, 4, Tribe.Aberration, golden, mechanics: CardMechanic.Deathrattle);

    public override bool NeedsHand => true;

    public override void Deathrattle(Fight fight, Unit self)
    {
        var hand = self.Side.Hand;
        if (hand.Count < 2)
        {
            return;
        }

        hand.RemoveRange(hand.Count - 2, 2);
        if (fight.Tracing) fight.Trace($"{(self.Side.IsOpponent ? "they" : "we")} discard 2 cards");
        fight.SummonAt(self, Make(self.Golden));
    }
}

/// <summary>Helpers of the patch 37.2 Timewarped effects.</summary>
internal static class Timewarped37
{
    /// <summary>The minions left and right of <paramref name="self"/>: its neighbours now, or where it stood when it died.</summary>
    public static (Unit? Left, Unit? Right) Adjacent(Fight fight, Unit self)
    {
        if (self.IsOnBoard)
        {
            return fight.Neighbours(self);
        }

        var side = self.Side;
        var right = self.DeathAnchor is { IsOnBoard: true } anchor && anchor.Side == side ? anchor : null;
        var leftIndex = right is not null ? right.Position - 1 : side.Count - 1;
        return (leftIndex >= 0 ? side.Minions[leftIndex] : null, right);
    }
}

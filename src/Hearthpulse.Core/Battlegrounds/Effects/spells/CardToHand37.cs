using Hearthpulse.Core.Battlegrounds.Effects.Deaths;

namespace Hearthpulse.Core.Battlegrounds.Effects.Spells;

// "Get a card" minions of the BG37 pool (patch 37.2, card text of build 258741): in combat they only add cards to the hand
// (Fight.AddToHand), which "whenever a card is added to your hand" effects see. A random card counts as a card
// (CardToHand.AnyCard); which one it is does not change this combat. Growing Ooze and Elemental of Surprise are minions,
// but no combat effect of this pool summons them from the hand, so they are not put in the hand list.

/// <summary>Adds <paramref name="count"/> copies of a card to the hand of the unit's side.</summary>
internal static class Get37
{
    public const string EchoingRoar = "BG28_814";
    public const string TavernDishBanana = "BG28_897";
    public const string GoldrinnsBlessing = "BG37_320";
    public const string GrowingOoze = "BG36_305";

    public static void Cards(Fight fight, Unit self, string cardId, int count)
    {
        for (var i = 0; i < count; i++)
        {
            fight.AddToHand(self.Side, cardId);
        }
    }
}

/// <summary>
/// Nonchalant Napper (BG37_006): "Resilient. Whenever this is attacked, get a random Tavern spell." Golden: "get 2 random
/// Tavern spells". Resilient is its printed keyword (the engine's); the spell comes when the attack is declared on it.
/// </summary>
[CardEffect("BG37_006")]
internal sealed class NonchalantNapper : CombatEffect
{
    public override void OnFriendlyAttacked(Fight fight, Unit self, Unit defender, Unit attacker)
    {
        if (defender == self)
        {
            Get37.Cards(fight, self, CardToHand.AnyCard, self.Pick(1, 2));
        }
    }
}

/// <summary>
/// Effusive Dancer (BG37_016): "Battlecry and Deathrattle: Get a random Elemental Invocation." Golden: "Get 2 random
/// Elemental Invocations". The Battlecry acts in combat only when an effect triggers it.
/// </summary>
[CardEffect("BG37_016")]
internal sealed class EffusiveDancer : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => Get37.Cards(fight, self, CardToHand.AnyCard, self.Pick(1, 2));

    public override void Battlecry(Fight fight, Unit self) => Get37.Cards(fight, self, CardToHand.AnyCard, self.Pick(1, 2));
}

/// <summary>Timeless Mount (BG37_304): "Deathrattle and Rally: Get an Echoing Roar." Golden: "Get 2 Echoing Roars".</summary>
[CardEffect("BG37_304")]
internal sealed class TimelessMount : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => Get37.Cards(fight, self, Get37.EchoingRoar, self.Pick(1, 2));

    public override void OnAttack(Fight fight, Unit self, Unit target) => Get37.Cards(fight, self, Get37.EchoingRoar, self.Pick(1, 2));
}

/// <summary>
/// Flying Monkey (BG37_326): "Deathrattle: Get 2 Tavern Dish Bananas." Golden: "Get 4". The count is the captured
/// TAG_SCRIPT_DATA_NUM_1 (2 on every Flying Monkey of the log of 2026-12-02), else the text.
/// </summary>
[CardEffect("BG37_326")]
internal sealed class FlyingMonkey : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) =>
        Get37.Cards(fight, self, Get37.TavernDishBanana, DeathKit.Shown1(self, 2, 4));
}

/// <summary>Great Direwolf (BG37_327): "Rally: Get a Goldrinn's Blessing." Golden: "Get 2 Goldrinn's Blessings".</summary>
[CardEffect("BG37_327")]
internal sealed class GreatDirewolf : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target) => Get37.Cards(fight, self, Get37.GoldrinnsBlessing, self.Pick(1, 2));
}

/// <summary>
/// Ominous Ooze (BG37_514): "Battlecry and Deathrattle: Get a Growing Ooze." Golden: "Get 2 Growing Oozes". The Battlecry
/// acts in combat only when an effect triggers it.
/// </summary>
[CardEffect("BG37_514")]
internal sealed class OminousOoze : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => Get37.Cards(fight, self, Get37.GrowingOoze, self.Pick(1, 2));

    public override void Battlecry(Fight fight, Unit self) => Get37.Cards(fight, self, Get37.GrowingOoze, self.Pick(1, 2));
}

/// <summary>Sickly Ooze (BG37_521): "Rally: Get a Growing Ooze." Golden: "Get 2 Growing Oozes".</summary>
[CardEffect("BG37_521")]
internal sealed class SicklyOoze : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target) => Get37.Cards(fight, self, Get37.GrowingOoze, self.Pick(1, 2));
}

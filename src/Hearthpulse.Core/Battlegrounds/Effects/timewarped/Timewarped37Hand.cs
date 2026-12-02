using Hearthpulse.Core.Battlegrounds.Effects.Spells;

namespace Hearthpulse.Core.Battlegrounds.Effects.Timewarped;

// Timewarped minions of patch 37.2 (TASK-2026-12-02 P4) whose combat part only puts cards in the hand. In a fight that
// matters through "whenever a card is added to your hand" effects (Fight.AddToHand). From the English text and golden
// text of HearthstoneJSON enUS build 258741. As for the other "Battlecry and Deathrattle: Get" cards, only the Deathrattle
// and Rally parts are simulated: a Battlecry another effect triggers in combat gets nothing.

/// <summary>"Deathrattle: Get a …" (golden: 2): one class for the Timewarped cards that get one known card.</summary>
[CardEffect("BG37_Giant_302")]
[CardEffect("BG37_Giant_535")]
[CardEffect("BG37_Giant_816")]
[CardEffect("BG37_Giant_830")]
internal sealed class Timewarped37GetOnDeathrattle : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => Timewarped37Gets.Get(fight, self);
}

/// <summary>Timewarped Mount (BG37_Giant_400): "Battlecry, Deathrattle, and Rally: Get a Dragonstorm." Golden: "2 Dragonstorms".</summary>
[CardEffect("BG37_Giant_400")]
internal sealed class TimewarpedMount : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => Timewarped37Gets.Get(fight, self);

    public override void OnAttack(Fight fight, Unit self, Unit target) => Timewarped37Gets.Get(fight, self);
}

/// <summary>
/// Timewarped Breakout (BG37_Giant_230): "Battlecry, Deathrattle, and Rally: Get a Lockbox. If you already have one, it
/// opens 1 turn sooner instead." Golden: "2 turns sooner".
/// </summary>
/// <remarks>
/// A Lockbox is a spell, which the capture does not hold, so whether the hand has one is unknown. Assumption: the first
/// trigger of the side's Breakouts in a fight gets a Lockbox (a card added to the hand); later ones find it there and only
/// shorten its wait, which adds no card.
/// </remarks>
[CardEffect("BG37_Giant_230")]
internal sealed class TimewarpedBreakout : CombatEffect
{
    private const string LockboxKey = "sim:BG37_Giant_230:Lockbox";

    public override void Deathrattle(Fight fight, Unit self) => GetLockbox(fight, self);

    public override void OnAttack(Fight fight, Unit self, Unit target) => GetLockbox(fight, self);

    private static void GetLockbox(Fight fight, Unit self)
    {
        if (self.Side.Counter(LockboxKey) == 0)
        {
            self.Side.SetCounter(LockboxKey, 1);
            fight.AddToHand(self.Side, "BG36_520t");
        }
    }
}

/// <summary>
/// Timewarped Rot (BG37_Giant_524): "After you cast a spell on this, get a Growing Ooze. (2 times per turn.)" Golden: "get
/// 2 Growing Oozes". Any spell the player casts on it in the fight, while it lives. Assumption: the combat has both uses
/// (the uses the Tavern turn spent are not in the capture). The Ooze is a card in the hand; its own text (it acts when
/// discarded) is not simulated.
/// </summary>
[CardEffect("BG37_Giant_524")]
internal sealed class TimewarpedRot : CombatEffect
{
    private const string GrowingOozeId = "BG36_305";

    public override void OnFightStart(Fight fight, Unit self) => self.Counter = 0;

    public override void AfterFriendlySpellCast(Fight fight, Unit self, string spellCardId, Unit? target)
    {
        if (target != self || !self.IsAlive || self.Counter >= 2)
        {
            return;
        }

        self.Counter++;
        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            fight.AddToHand(self.Side, GrowingOozeId);
        }
    }
}

/// <summary>Cards the patch 37.2 Timewarped minions get, by the minion's card id.</summary>
internal static class Timewarped37Gets
{
    /// <summary>Adds the minion's card to its player's hand once (golden: twice).</summary>
    public static void Get(Fight fight, Unit self)
    {
        var card = CardOf(self.CardId);
        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            fight.AddToHand(self.Side, card);
        }
    }

    private static string CardOf(string cardId) => cardId switch
    {
        "BG37_Giant_302" => GoldrinnsBlessing.Id,   // Cub: Goldrinn's Blessing
        "BG37_Giant_400" => "BG37_311",              // Mount: Dragonstorm
        "BG37_Giant_535" => "BG36_303",              // Sweet Tooth: Corrupted Coin
        "BG37_Giant_830" => "BG37_894",              // Thunder Knight: Command the Elements
        _ => CardToHand.AnyCard,                     // Scrapsmith: one of three Blood Gems, at random
    };
}

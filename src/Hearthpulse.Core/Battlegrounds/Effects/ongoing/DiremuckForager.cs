namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Diremuck Forager (BG27_556): "Once you have space each combat, summon the highest-Attack Murloc from your hand for this
/// combat only." Golden: "the 2 highest-Attack Murlocs". Patch 37.2 dropped "Start of Combat:" from the text.
/// <para>
/// With space before the first attack the Murloc is already on the captured board (and no longer in the hand). What is
/// left is the wait: if the board was full at the start of the fight (7 minions), the summon is still pending, and it
/// happens at the end of the first death phase that leaves room, after that phase's Reborn copies took theirs
/// (<see cref="PendingMurlocs"/>; simreplay #4/11 of 15.11: Bubble Gunner's copy at line 1086990, the Murloc only after the
/// copy died, 1087143; 02.12: a TRIGGER block of the Forager right after the DEATHS block, L55043), even after the Forager
/// itself died. Where: right of the Forager while it stands (Power.log 2026-12-02, build 258741, nine delayed summons: the
/// Forager at 3 and the Murloc at 4 at L55043, L288217, L326060, L360294, L406451; 4 and 5 at L103587, L242328; 5 and 6 at
/// L507084); the build 255790 of 15.11 put it at the right end instead (lines 349140, 387154, 426591). Assumption: with the
/// Forager gone it goes to the right end, as before; a golden Forager's second Murloc goes right of the first while that one
/// stands, else right of the Forager. Needs the
/// hand, which only the local player's is known: the opponent's Forager stays "not simulated". The Murlocs still to summon:
/// the player enchantment's count (<see cref="SimInputs.PendingForagerSummons"/>, build 255790 of 15.11); build 258741 has
/// no such enchantment and keeps it in the Forager's own TAG_SCRIPT_DATA_NUM_1 (1 while owed, 0 once summoned this combat:
/// 0 with a full board and no Murloc later at L83130, L173390, L205854; 1 and a Murloc later at L54717, L102980, L241355).
/// It is read as the number of Murlocs still owed, so a golden Forager's NUM_1 of 1 owes one (assumption: no golden Forager
/// in that log; its fresh value may be 2). A Forager the sim made itself (no entity) owes all of them.
/// </para>
/// </summary>
[CardEffect("BG27_556")]
internal sealed class DiremuckForager : CombatEffect
{
    public override bool NeedsHand => true;

    public override void OnFightStart(Fight fight, Unit self)
    {
        if (!self.Side.IsFull)
        {
            return;
        }

        var holder = PlayerEffects.Attach(self.Side, self.CardId, PendingMurlocs.Instance);
        var state = UnitState<PendingMurlocs.State>.Of(holder);
        state.Remaining = SimInputs.PendingForagerSummons(self.Side.Info, self.Spec.EntityId)
                          ?? (self.Spec.EntityId > 0 ? Math.Max(0, self.Spec.ScriptData1) : self.Pick(1, 2));
        state.Source = self;
    }
}

/// <summary>The pending "when you have space" summon of a Diremuck Forager, kept as a player-level effect.</summary>
internal sealed class PendingMurlocs : CombatEffect
{
    public static readonly PendingMurlocs Instance = new();

    public sealed class State
    {
        public int Remaining;

        /// <summary>The Forager whose summon this is: the owner of the tie-break decision (it may have died since).</summary>
        public Unit? Source;

        /// <summary>The Murloc summoned last: a golden Forager's second one goes right of it.</summary>
        public Unit? Last;
    }

    public override void AfterDeathPhase(Fight fight, Unit self)
    {
        var state = UnitState<State>.Of(self);
        var side = self.Side;
        while (state.Remaining > 0 && !side.IsFull)
        {
            var hand = side.Hand;
            var best = fight.BestCard(hand, IsMurloc, m => m.Attack, state.Source ?? self);
            if (best < 0)
            {
                return;
            }

            var murloc = hand[best];
            if (fight.Summon(side, murloc, SpaceSummon.RightOf(state.Last is { IsOnBoard: true } last ? last : state.Source, side)) is not { } summoned)
            {
                return;
            }

            hand.RemoveAt(best);
            state.Remaining--;
            state.Last = summoned;
        }
    }

    private static bool IsMurloc(SimMinion minion) => (minion.Tribes & Tribe.Murloc) != 0;
}

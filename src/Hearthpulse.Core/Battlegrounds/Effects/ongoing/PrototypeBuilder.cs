using Hearthpulse.Core.Battlegrounds.Effects.Player;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Prototype Builder (BG37_018, 1/1 Mech): "Once you have space each combat, summon an Ancestral Automaton. Give it this
/// minion's Bonus Keywords." Golden: "a Golden Ancestral Automaton".
/// </summary>
/// <remarks>
/// As Diremuck Forager: with space before the first attack the Automaton is on the captured board (a minion the Builder
/// created) and nothing is owed. With a full board and none on it, the end of the first death phase that leaves room
/// (after its Reborn copies) summons it once, even if the Builder died, right of the Builder while it stands (Power.log
/// 2026-12-02, build 258741: the Builder at 5, the Automaton at 6 after the second attack, L1226743), else at the right end
/// (assumption). It gets the Builder's Bonus Keywords as they are then, or as they were when the Builder died; giving them
/// is a gain of Bonus Keywords. The capture keeps a creator's card id, not its entity: a second Builder whose Automaton is
/// on the board owes none either (assumption).
/// </remarks>
[CardEffect(Id)]
internal sealed class PrototypeBuilder : CombatEffect
{
    public const string Id = "BG37_018";

    public override string? CapturedInput => AncestralAutomaton.CapturedCount;

    public override bool LacksOpponentInput(SimSide side) => AncestralAutomaton.CountHidden(side);

    public override void OnFightStart(Fight fight, Unit self)
    {
        var info = self.Side.Info;
        if (!self.Side.IsFull || PlayerCards.AnyCreatedBy(info, Id) || PlayerCards.AnyCreatedBy(info, Id + "_G"))
        {
            return;
        }

        UnitState<PendingAutomaton.State>.Of(PlayerEffects.Attach(self.Side, Id, PendingAutomaton.Instance)).Builder = self;
    }
}

/// <summary>A Prototype Builder's Automaton still owed this combat, kept as a player-level effect (it outlives the Builder).</summary>
internal sealed class PendingAutomaton : CombatEffect
{
    public static readonly PendingAutomaton Instance = new();

    public sealed class State
    {
        public Unit? Builder;

        public bool Done;
    }

    public override void AfterDeathPhase(Fight fight, Unit self)
    {
        var state = UnitState<State>.Of(self);
        if (state.Done || state.Builder is not { } builder || self.Side.IsFull)
        {
            return;
        }

        state.Done = true;
        var keywords = BonusKeywords.Of(builder);
        var automaton = fight.Summon(self.Side, AncestralAutomaton.Make(self.Side, builder.Golden, PrototypeBuilder.Id), SpaceSummon.RightOf(builder, self.Side));
        if (automaton is not null && keywords != Keyword.None)
        {
            fight.GiveKeywords(automaton, keywords);
        }
    }
}

/// <summary>Where a "Once you have space" summon of a minion goes (Power.log 2026-12-02).</summary>
internal static class SpaceSummon
{
    /// <summary>Right of <paramref name="source"/> while it stands on the board; else the right end of <paramref name="side"/>.</summary>
    public static int RightOf(Unit? source, Side side) => source is { IsOnBoard: true } ? source.Position + 1 : side.Count;
}

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// A Deity card (<see cref="Tokens.CThunId"/>, <see cref="Tokens.YShaarjId"/>, <see cref="Deity.NZothId"/>) in its two forms.
/// As a player-level extra it is the sleeping Deity: it counts friendly Aberration deaths (<see cref="Unit.Counter"/>,
/// Deities excluded) and, at the X of "Deity (X)", summons the awakened Deity in the slot of the Aberration that died last
/// (<see cref="Unit.Counter2"/> = <see cref="Deity.Awake"/>; if the board is full it tries again after the next Aberration
/// death). The summoned minion carries the same effect class, which then does the card's own text. See <see cref="Deity"/>.
/// </summary>
/// <remarks>
/// Season 15 (patch 37.2): "the Deity now summons where the most recent Aberration died" (Power.log 2026-12-02: Y'Shaarj
/// took slot 1 of the Aberration that had just died there, L573003 and L597507, in a TRIGGER block of the objective
/// BG_OldGod whose QUEST_PROGRESS reached QUEST_PROGRESS_TOTAL 4). X is the captured objective's total when the capture has
/// it (<see cref="SimSide.DeityAwakening"/>), else the card's: C'Thun 4, Y'Shaarj 4, N'Zoth 3.
/// </remarks>
internal abstract class DeityEffect : CombatEffect
{
    protected abstract CardMechanic Mechanics { get; }

    /// <summary>The X of "Deity (X)" printed on the card.</summary>
    protected virtual int DeathsToAwaken => Deity.AberrationDeathsToAwaken;

    /// <summary>Keywords the awakened Deity has.</summary>
    protected virtual Keyword Keywords => Keyword.None;

    /// <summary>It goes back to sleep and awakens again in the same combat (N'Zoth).</summary>
    protected virtual bool Reawakens => false;

    /// <summary>
    /// The holder starts awake when the Deity stands on the captured board ("Give your Deity" then buffs that minion), and
    /// a Deity that <see cref="Reawakens"/> starts asleep again when it died during Start of Combat (it counts the next X).
    /// </summary>
    public override void OnFightStart(Fight fight, Unit self)
    {
        if (!self.IsExtra)
        {
            return;
        }

        if (Deity.Awakened(self.Side, self) is not null)
        {
            self.Counter2 = Deity.Awake;
        }
        else if (Reawakens && self.Side.Info.DeathsBeforeCapture.Any(dead => dead.CardId == self.CardId))
        {
            self.Counter2 = Deity.AsleepAgain;
        }
    }

    public override void AfterFriendlyDeath(Fight fight, Unit self, Unit dead)
    {
        // Only the sleeping holder counts deaths; Deities themselves do not count towards awakening.
        if (!self.IsExtra || self.Counter2 == Deity.Awake || !dead.Is(Tribe.Aberration) || Deity.IsDeity(dead.CardId))
        {
            return;
        }

        var side = self.Side;
        // The first awakening goes on from the captured progress; after N'Zoth went back to sleep it needs all X again.
        var needed = self.Counter2 == Deity.Asleep
            ? SimInputs.DeityDeathsStillNeeded(side.Info, self.CardId, DeathsToAwaken)
            : side.Info.DeityAwakening is { Total: > 0 } awakening ? awakening.Total : DeathsToAwaken;
        if (++self.Counter < needed)
        {
            return;
        }

        var deity = Tokens.Make(self.CardId, Deity.Attack(side), Deity.Health(side), Tribe.Aberration, keywords: Keywords, mechanics: Mechanics);
        if (fight.Tracing) fight.Trace($"{(side.IsOpponent ? "their" : "our")} Deity {self.CardId} awakens");
        if (fight.SummonAt(dead, deity) is not null)
        {
            self.Counter2 = Deity.Awake;
        }
    }
}

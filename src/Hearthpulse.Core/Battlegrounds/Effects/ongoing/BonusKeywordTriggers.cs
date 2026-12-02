using Hearthpulse.Core.Battlegrounds.Effects.Attack;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

// "Whenever a friendly minion gains a Bonus Keyword" (patch 37.2, card text of build 258741): the engine raises the hook
// once per keyword a friendly minion (this one included) is given and did not have (CombatEffect.OnFriendlyGainedBonusKeyword).
// Numbers: the captured TAG_SCRIPT_DATA_NUM_1/2 where the log of 2026-12-02 shows them, else the text.

/// <summary>
/// Driftaway Djinni (BG37_887): "Whenever a friendly minion gains a Bonus Keyword, gain +3/+4." Golden: "gain +3/+4
/// twice". Script data 3/4 on every Djinni of the log of 2026-12-02.
/// </summary>
[CardEffect("BG37_887")]
internal sealed class DriftawayDjinni : CombatEffect
{
    public override void OnFriendlyGainedBonusKeyword(Fight fight, Unit self, Unit unit, Keyword keyword)
    {
        var (attack, health) = DeathKit.Shown(self, (3, 4), (3, 4));
        for (var i = 0; i < self.Pick(1, 2); i++)
        {
            fight.Buff(self, attack, health);
        }
    }
}

/// <summary>
/// Desert Duelist (BG37_888): "Whenever a friendly minion gains a Bonus Keyword, give your minions +6/+6." Golden: "give
/// your minions +6/+6 twice". Script data 6/6 in the log of 2026-12-02. "Your minions" includes the Duelist.
/// </summary>
[CardEffect("BG37_888")]
internal sealed class DesertDuelist : CombatEffect
{
    public override void OnFriendlyGainedBonusKeyword(Fight fight, Unit self, Unit unit, Keyword keyword)
    {
        var (attack, health) = DeathKit.Shown(self, (6, 6), (6, 6));
        for (var i = 0; i < self.Pick(1, 2); i++)
        {
            DeathKit.BuffAll(fight, self.Side, Tribe.All, attack, health);
        }
    }
}

/// <summary>
/// Voidtouched Geopriestess (BG37_034): "Whenever a friendly minion gains a Bonus Keyword, this plays 2 Blood Gems on all
/// your minions." Golden: "4 Blood Gems". Each gem uses the owner's Blood Gem value (<see cref="BloodGems.Play"/>), all of
/// them on one minion before the next, left to right. The count is the captured TAG_SCRIPT_DATA_NUM_1 (2 in the log of
/// 2026-12-02), else the text.
/// </summary>
[CardEffect("BG37_034")]
internal sealed class VoidtouchedGeopriestess : CombatEffect
{
    public override void OnFriendlyGainedBonusKeyword(Fight fight, Unit self, Unit unit, Keyword keyword)
    {
        var count = DeathKit.Shown1(self, 2, 4);
        foreach (var minion in fight.Alive(self.Side))
        {
            BloodGems.Play(fight, self, minion, count);
        }
    }
}

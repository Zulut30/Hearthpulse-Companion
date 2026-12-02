namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Scarlet Survivor (BG35_814): "Mission: Once this reaches 6 Attack, gain Divine Shield permanently." Golden: same text
/// (patch 37.2 made it a Mission). A Mission completes once: it fires when the Attack goes from below 6 to 6 or more (any
/// source: buffs, auras, summon buffs). A Survivor that already has 6 Attack when it enters the fight (captured, or a
/// golden 6/6 or a reborn golden copy) counts as done: its Mission completed before this combat, and the Divine Shield it
/// gained "permanently" is in the captured keywords. The flag is
/// <see cref="Unit.Counter2"/> (1 = done). The Attack to reach is the captured TAG_SCRIPT_DATA_NUM_1 (real log 15.11.2026:
/// 6), else the printed 6.
/// </summary>
[CardEffect("BG35_814")]
internal sealed class ScarletSurvivor : CombatEffect
{
    private const int Printed = 6;

    public override void OnFightStart(Fight fight, Unit self) => self.Counter2 = self.Spec.ScriptData2 != 0 || self.Attack >= Threshold(self) ? 1 : 0;

    public override void OnSummoned(Fight fight, Unit self) => self.Counter2 = self.Attack >= Threshold(self) ? 1 : 0;

    public override void Refresh(Fight fight, Unit self)
    {
        if (self.Counter2 != 0 || !self.IsOnBoard || self.Attack < Threshold(self))
        {
            return;
        }

        self.Counter2 = 1;
        if (fight.Tracing) fight.Trace($"{self} reaches {Threshold(self)} Attack and gains Divine Shield");
        fight.GiveKeywords(self, Keyword.DivineShield);
    }

    private static int Threshold(Unit self) => Deaths.DeathKit.Shown1(self, Printed, Printed);
}

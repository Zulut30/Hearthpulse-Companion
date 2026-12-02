using Hearthpulse.Core.Battlegrounds.Effects.Deaths;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

// "Whenever you summon an Aberration" (patch 37.2, card text of build 258741): CombatEffect.WheneverFriendlySummoned for
// another friendly minion of the type (an all-type minion counts) that arrived on the board.

/// <summary>
/// Tainted Tormentor (BG37_049): "Whenever you summon an Aberration, give it +3 Attack. (Improved by each card you've
/// discarded this game!)" Golden: "+6 Attack". The improved value is the captured TAG_SCRIPT_DATA_NUM_1 (kept in
/// <see cref="Unit.Counter"/>; a copy takes it over from a Tormentor of its own version, <see cref="PlayerCount"/>:
/// assumption by Land Upheaver's reborn copy), else the text; discards happen only in the Tavern, so it does not grow in
/// combat.
/// </summary>
[CardEffect("BG37_049")]
internal sealed class TaintedTormentor : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => PlayerCount.Inherit(self, sameGolden: true);

    public override void WheneverFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (summoned.Is(Tribe.Aberration) && summoned.IsOnBoard)
        {
            fight.Buff(summoned, self.Counter > 0 ? self.Counter : self.Pick(3, 6), 0);
        }
    }
}

/// <summary>
/// Erupting Eyestalk (BG37_050): "Whenever you summon an Aberration, give this and your Deity +2/+1." Golden: "+4/+2".
/// The Deity gets it through <see cref="Deity.Give"/> (the sleeping Deity's stats, or the awakened minion). Script data 2/1
/// in the log of 2026-12-02, else the text.
/// </summary>
[CardEffect("BG37_050")]
internal sealed class EruptingEyestalk : CombatEffect
{
    public override void WheneverFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (!summoned.Is(Tribe.Aberration) || !summoned.IsOnBoard)
        {
            return;
        }

        var (attack, health) = DeathKit.Shown(self, (2, 1), (4, 2));
        fight.Buff(self, attack, health);
        Deity.Give(fight, self.Side, attack, health);
    }
}

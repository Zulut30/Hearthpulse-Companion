namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

// Deathrattles of the BG37 pool (patch 37.2, card text of build 258741).

/// <summary>
/// "(Improved by each ... this game!)" counts for the player, so a copy summoned in combat shows the number of the minion
/// it copies: in the log of 2026-12-02 Land Upheaver's reborn copy (entity 15844, HAS_BEEN_REBORN, L1611222) came with
/// TAG_SCRIPT_DATA_NUM_1/2 18/18, as its source.
/// </summary>
internal static class PlayerCount
{
    /// <summary>
    /// A copy without script data takes <see cref="Unit.Counter"/> / <see cref="Unit.Counter2"/> of the minion it came back
    /// from, else of a friendly minion of its card (alive or dead this fight) that shows them.
    /// </summary>
    public static void Inherit(Unit self)
    {
        if (self.Counter > 0 || self.Counter2 > 0)
        {
            return;
        }

        var source = self.RebornFrom is { } old && old.CardId == self.CardId ? old : Showing(self.Side.Minions, self) ?? Showing(self.Side.DeadThisFight, self);
        if (source is not null)
        {
            self.Counter = source.Counter;
            self.Counter2 = source.Counter2;
        }
    }

    private static Unit? Showing(UnitList units, Unit self)
    {
        foreach (var unit in units)
        {
            if (unit != self && unit.CardId == self.CardId && (unit.Counter > 0 || unit.Counter2 > 0))
            {
                return unit;
            }
        }

        return null;
    }
}

/// <summary>
/// Land Upheaver (BG37_014): "Deathrattle: Give your Elementals +2/+2. (Improved by each Elemental you played this game!)"
/// Golden: "+2/+2 twice". The improved value is the captured TAG_SCRIPT_DATA_NUM_1/2 (2/2, 16/16 and 18/18 in the log of
/// 2026-12-02), kept in <see cref="Unit.Counter"/> / <see cref="Unit.Counter2"/>, else the text; Elementals are played
/// only in the Tavern, so it does not grow in combat. A copy takes it over (<see cref="PlayerCount"/>).
/// </summary>
[CardEffect("BG37_014")]
internal sealed class LandUpheaver : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => PlayerCount.Inherit(self);

    public override void Deathrattle(Fight fight, Unit self)
    {
        var (attack, health) = self.Counter > 0 || self.Counter2 > 0 ? (self.Counter, self.Counter2) : (2, 2);
        for (var i = 0; i < self.Pick(1, 2); i++)
        {
            DeathKit.BuffAll(fight, self.Side, Tribe.Elemental, attack, health);
        }
    }
}

/// <summary>
/// Underrot Infestor (BG37_051): "Deathrattle: Summon two 1/1 Tentacles. Give them this minion's Attack." Golden: "Summon
/// four 1/1 Tentacles". The Tentacles (<see cref="Tokens.AberrantTentacle"/>, plain 1/1s also from the golden one) are
/// summoned in its slot, then each gets +Attack equal to the Infestor's Attack when it died.
/// </summary>
[CardEffect("BG37_051")]
internal sealed class UnderrotInfestor : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var attack = self.Attack;
        foreach (var tentacle in fight.SummonAt(self, Tokens.AberrantTentacle(), self.Pick(2, 4)))
        {
            fight.Buff(tentacle, attack, 0);
        }
    }
}

/// <summary>
/// U'cha the Mighty (BG37_330): "Deathrattle: Summon a 2/2 Monkey. (Improved by each Tavern spell you've cast this game!)"
/// Golden: "a 4/4 Monkey" (the golden Monkey).
/// </summary>
/// <remarks>
/// The Monkey's stats are the captured TAG_SCRIPT_DATA_NUM_1/2, kept in <see cref="Unit.Counter"/> /
/// <see cref="Unit.Counter2"/>, else the text. The log of 2026-12-02 shows them growing by +2/+2 with each Tavern spell
/// the player casts (entity 11733: 62, 64, 66, 68 after three spells, L1097065 to L1097614), so each Tavern spell its side
/// casts in combat adds +2/+2 (golden +4/+4: assumption, doubled). A copy takes the number over (<see cref="PlayerCount"/>).
/// </remarks>
[CardEffect("BG37_330")]
internal sealed class UchaTheMighty : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => PlayerCount.Inherit(self);

    public override void AfterFriendlySpellCast(Fight fight, Unit self, string spellCardId, Unit? target)
    {
        if (!fight.CurrentSpell.IsTavernSpell)
        {
            return;
        }

        var (attack, health) = Monkey(self);
        var step = self.Pick(2, 4);
        self.Counter = attack + step;
        self.Counter2 = health + step;
    }

    public override void Deathrattle(Fight fight, Unit self)
    {
        var (attack, health) = Monkey(self);
        fight.SummonAt(self, Tokens.Monkey(self.Golden) with { Attack = attack, Health = health, MaxHealth = health });
    }

    private static (int Attack, int Health) Monkey(Unit self) =>
        self.Counter > 0 && self.Counter2 > 0 ? (self.Counter, self.Counter2) : (self.Pick(2, 4), self.Pick(2, 4));
}

/// <summary>
/// Unholy Ritual (BG37_900e), the enchantment of the Tavern spell Unholy Ritual (BG37_900: "Give an Undead 'Deathrattle:
/// Summon two 1/1 Skeletons.'"): "Deathrattle: Summon two 1/1 Skeletons." Plain Skeletons from any minion; each copy of
/// the enchantment is a deathrattle of its own.
/// </summary>
[CardEffect("BG37_900e")]
internal sealed class UnholyRitual : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Tokens.Skeleton(), 2);
}

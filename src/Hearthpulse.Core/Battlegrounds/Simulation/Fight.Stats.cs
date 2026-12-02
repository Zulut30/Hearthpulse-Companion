using Hearthpulse.Core.Battlegrounds.Effects;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>Changing units: buffs, set stats, keywords and auras (spells cast in combat: Fight.Spells.cs).</summary>
public sealed partial class Fight
{
    /// <summary>Gives +Attack/+Health (negative values reduce; Attack never goes below 0).</summary>
    public void Buff(Unit target, int attack, int health)
    {
        target.Attack = (int)Math.Clamp((long)target.Attack + attack, 0, int.MaxValue);
        target.Health = (int)Math.Clamp((long)target.Health + health, -1_000_000_000, int.MaxValue);
        target.MaxHealth = (int)Math.Clamp((long)target.MaxHealth + health, 0, int.MaxValue);
        RefreshUnit(target);
        if ((attack > 0 || health > 0) && (target.Side.Hooks & Hook.FriendlyGainedStats) != 0) StatsGained(target, Math.Max(0, attack), Math.Max(0, health));
    }

    /// <summary>Sets Attack and Health (and maximum Health).</summary>
    public void SetStats(Unit target, int attack, int health)
    {
        target.Attack = Math.Max(0, attack);
        target.Health = health;
        target.MaxHealth = Math.Max(0, health);
        RefreshUnit(target);
    }

    /// <summary>
    /// Gives keywords. Each Bonus Keyword the minion did not have (<see cref="BonusKeywords"/>) then raises "whenever a
    /// friendly minion gains a Bonus Keyword" (<see cref="CombatEffect.OnFriendlyGainedBonusKeyword"/>) once, in the order
    /// Taunt, Divine Shield, Windfury, Venomous, Reborn, Resilient. Keywords a minion is summoned with do not (they are not
    /// given), nor a Divine Shield that holds for another hit (<see cref="KeepDivineShield"/>).
    /// </summary>
    public void GiveKeywords(Unit target, Keyword keywords)
    {
        var had = BonusKeywords.Of(target);
        if ((keywords & Keyword.Taunt) != 0) target.Taunt = true;
        if ((keywords & Keyword.DivineShield) != 0) target.DivineShield = true;
        if ((keywords & Keyword.Poisonous) != 0) target.Poisonous = true;
        if ((keywords & Keyword.Venomous) != 0) target.Venomous = true;
        if ((keywords & Keyword.Reborn) != 0) target.Reborn = true;
        if ((keywords & Keyword.Stealth) != 0) target.Stealth = true;
        if ((keywords & Keyword.Resilient) != 0) target.Resilient = true;
        if ((keywords & Keyword.Windfury) != 0) target.AttacksPerTurn = Math.Max(target.AttacksPerTurn, 2);
        if ((keywords & Keyword.MegaWindfury) != 0) target.AttacksPerTurn = Math.Max(target.AttacksPerTurn, 4);
        // What this call gave, before Refresh hooks adjust state-dependent keywords ("Taunt while it has Divine Shield").
        var gained = BonusKeywords.Of(target) & ~had;
        RefreshUnit(target);
        if (gained != Keyword.None && target.IsOnBoard && (target.Side.Hooks & Hook.FriendlyGainedBonusKeyword) != 0)
        {
            foreach (var keyword in BonusKeywords.HookOrder)
            {
                if ((gained & keyword) != 0)
                {
                    Raise(target.Side, Hook.FriendlyGainedBonusKeyword, target, amount: (int)keyword);
                }
            }
        }
    }

    /// <summary>
    /// A Divine Shield that takes several hits stays up after a hit (the engine broke it; this hands it back): it holds
    /// rather than being gained again, so no "gains a Bonus Keyword" hook sees it.
    /// </summary>
    public void KeepDivineShield(Unit target)
    {
        target.DivineShield = true;
        RefreshUnit(target);
    }

    public void RemoveKeywords(Unit target, Keyword keywords)
    {
        if ((keywords & Keyword.Taunt) != 0) target.Taunt = false;
        if ((keywords & Keyword.DivineShield) != 0) target.DivineShield = false;
        if ((keywords & Keyword.Poisonous) != 0) target.Poisonous = false;
        if ((keywords & Keyword.Venomous) != 0) target.Venomous = false;
        if ((keywords & Keyword.Reborn) != 0) target.Reborn = false;
        if ((keywords & Keyword.Stealth) != 0) target.Stealth = false;
        if ((keywords & Keyword.Resilient) != 0) target.Resilient = false;
        if ((keywords & (Keyword.Windfury | Keyword.MegaWindfury)) != 0) target.AttacksPerTurn = 1;
        RefreshUnit(target);
    }

    private void RefreshUnit(Unit unit)
    {
        if ((unit.Hooks & Hook.Refresh) == 0)
        {
            return;
        }

        foreach (var effect in unit.Effects)
        {
            if ((effect.Hooks & Hook.Refresh) != 0)
            {
                effect.Refresh(this, unit);
            }
        }
    }

    /// <summary>Re-applies auras (<see cref="CombatEffect.AuraFor"/>) and <see cref="CombatEffect.Refresh"/> hooks on both sides.</summary>
    public void RefreshAuras()
    {
        RefreshSide(Ours);
        RefreshSide(Theirs);
    }

    private void RefreshSide(Side side)
    {
        var hooks = side.Hooks;
        if (side.AuraDirty && ((hooks & Hook.Aura) != 0 || side.HasAppliedAuras))
        {
            side.AuraDirty = false;
            var any = false;
            foreach (var unit in side.Minions)
            {
                var total = AuraTotal(side, unit);
                // The change in 64 bits: two totals near the int limits must not wrap around when subtracted.
                var deltaAttack = (long)total.Attack - unit.AppliedAura.Attack;
                var deltaHealth = (long)total.Health - unit.AppliedAura.Health;
                if (deltaAttack != 0 || deltaHealth != 0)
                {
                    // Summed in 64 bits and clamped, like Buff: a huge aura on a huge minion must not wrap around.
                    unit.Attack = (int)Math.Clamp(unit.Attack + deltaAttack, 0, int.MaxValue);
                    unit.MaxHealth = (int)Math.Clamp(unit.MaxHealth + deltaHealth, 0, int.MaxValue);
                    // A removed Health aura lowers current Health only down to the new maximum.
                    unit.Health = deltaHealth > 0
                        ? (int)Math.Clamp(unit.Health + deltaHealth, -1_000_000_000, int.MaxValue)
                        : Math.Min(unit.Health, unit.MaxHealth);
                }

                unit.AppliedAura = total;
                any |= !total.IsZero;
            }

            side.HasAppliedAuras = any;
        }

        if ((hooks & Hook.Refresh) != 0)
        {
            _depth++;
            try
            {
                var observers = Snapshot(side, out var count);
                for (var i = 0; i < count; i++)
                {
                    RefreshUnit(observers[i]);
                }
            }
            finally
            {
                _depth--;
            }
        }
    }

    /// <summary>Every aura on <paramref name="target"/>, summed in 64 bits and clamped to int: many huge auras must not wrap around.</summary>
    private StatDelta AuraTotal(Side side, Unit target)
    {
        long attack = 0, health = 0;
        foreach (var source in side.Minions)
        {
            AddAuraFrom(source, target, ref attack, ref health);
        }

        foreach (var source in side.Extras)
        {
            AddAuraFrom(source, target, ref attack, ref health);
        }

        return new StatDelta((int)Math.Clamp(attack, int.MinValue, int.MaxValue), (int)Math.Clamp(health, int.MinValue, int.MaxValue));
    }

    private void AddAuraFrom(Unit source, Unit target, ref long attack, ref long health)
    {
        if ((source.Hooks & Hook.Aura) == 0)
        {
            return;
        }

        foreach (var effect in source.Effects)
        {
            if ((effect.Hooks & Hook.Aura) != 0)
            {
                var aura = effect.AuraFor(this, source, target);
                attack += aura.Attack;
                health += aura.Health;
            }
        }
    }
}

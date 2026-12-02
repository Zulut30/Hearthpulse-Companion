using System.Numerics;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>
/// The Bonus Keywords of season 15 (patch 37.2): Taunt, Divine Shield, Windfury, Venomous, Reborn and Resilient, which
/// replaced Stealth. Poisonous and Mega-Windfury are not among them; a minion with Mega-Windfury counts as having Windfury.
/// </summary>
public static class BonusKeywords
{
    public const Keyword All = Keyword.Taunt | Keyword.DivineShield | Keyword.Windfury | Keyword.Venomous | Keyword.Reborn | Keyword.Resilient;

    /// <summary>The order "gains a Bonus Keyword" hooks see several keywords given at once.</summary>
    internal static readonly Keyword[] HookOrder =
        [Keyword.Taunt, Keyword.DivineShield, Keyword.Windfury, Keyword.Venomous, Keyword.Reborn, Keyword.Resilient];

    /// <summary>The Bonus Keywords <paramref name="unit"/> has now; Windfury when it attacks at least twice a turn.</summary>
    public static Keyword Of(Unit unit) =>
        (unit.Keywords & All & ~Keyword.Windfury) | (unit.AttacksPerTurn >= 2 ? Keyword.Windfury : Keyword.None);

    /// <summary>How many different Bonus Keywords the living minions of <paramref name="side"/> have between them, 0 to 6.</summary>
    public static int Distinct(Side side)
    {
        var keywords = Keyword.None;
        foreach (var unit in side.Minions)
        {
            if (unit.IsAlive)
            {
                keywords |= Of(unit);
            }
        }

        return BitOperations.PopCount((uint)keywords);
    }
}

using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

namespace Hearthpulse.Core.Battlegrounds.Effects.Spells;

/// <summary>
/// Goldrinn's Blessing (BG37_320, Tavern spell): "Your Beasts have +1/+1 this game (wherever they are)." Cast in combat by
/// Timewarped Goldrinn (its Deathrattle) and Timewarped Cage Gnawer; HearthstoneJSON enUS build 258741.
/// </summary>
/// <remarks>
/// A Tavern spell's "+X/+Y" adds the caster's Tavern spell bonus (<see cref="TavernSpells.Stats"/>), read when each cast
/// resolves. "This game": living friendly Beasts get it now and Beasts summoned later in the fight when they arrive
/// (<see cref="TribeArmy.Give"/>); Beasts in the hand are not changed, as no effect of the fight reads their stats after this.
/// </remarks>
internal static class GoldrinnsBlessing
{
    public const string Id = "BG37_320";

    /// <summary>The spell's effect.</summary>
    public static readonly SpellResolver Spell = Resolve;

    /// <summary>Casts Goldrinn's Blessing for <paramref name="source"/>'s player <paramref name="times"/> times, one cast after another.</summary>
    public static void Cast(Fight fight, Unit source, int times)
    {
        for (var i = 0; i < times; i++)
        {
            TavernSpells.Cast(fight, source, Id, null, Spell);
        }
    }

    private static void Resolve(Fight fight, in SpellCast spell)
    {
        var (attack, health) = TavernSpells.Stats(spell.Caster, 1, 1);
        TribeArmy.Give(fight, spell.Caster, Tribe.Beast, attack, health);
    }
}

using Hearthpulse.Core.Battlegrounds.Effects.Attack;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;

namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

// Pool minions with a Deathrattle that came back to the pool in patch 37.2 (TASK-2026-12-02 P4). From the English text and
// golden text of HearthstoneJSON enUS build 258741; no log of the owner has one of them dying in a fight.

/// <summary>
/// Prickly Piper (BG26_160): "Deathrattle: Your Blood Gems give an extra +1 Attack this game." Golden: "+2 Attack". The
/// better gems count for the Blood Gems played later in the fight.
/// </summary>
[CardEffect("BG26_160")]
internal sealed class PricklyPiper : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => TimewarpedKit.ImproveBloodGems(self.Side, self.Pick(1, 2), 0);
}

/// <summary>Manasaber (BG26_800): "Deathrattle: Summon two 0/1 Cublings with Taunt." Golden: "four 0/1 Cublings" (plain ones).</summary>
[CardEffect("BG26_800")]
internal sealed class Manasaber : CombatEffect
{
    private const string CublingId = "BG26_800t";

    private static readonly SimMinion Cubling = Tokens.Make(CublingId, 0, 1, Tribe.Beast, keywords: Keyword.Taunt);

    public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Cubling, self.Pick(2, 4));
}

/// <summary>
/// Three Lil' Quilboar (BG26_867): "Deathrattle: This plays 3 Blood Gems on all your Quilboar." Golden: "6 Blood Gems".
/// The living friendly Quilboar left to right, each getting all its gems before the next.
/// </summary>
[CardEffect("BG26_867")]
internal sealed class ThreeLilQuilboar : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        foreach (var unit in fight.Alive(self.Side, Tribe.Quilboar))
        {
            BloodGems.Play(fight, self, unit, self.Pick(3, 6));
        }
    }
}

/// <summary>
/// Kangor's Apprentice (BGS_012): "Deathrattle: Summon plain copies of your first 2 Mechs that died this combat." Golden
/// (TB_BaconUps_087): "first 4 Mechs".
/// </summary>
/// <remarks>
/// The friendly Mechs in the order they died in the simulated fight (deaths during Start of Combat, before the capture, are
/// not counted). A plain copy is the card as printed: printed Attack, Health and keywords, golden if that one was, without
/// buffs or enchantments. Summoned in the Apprentice's slot, left to right; a copy that does not fit is an excess summon
/// (<see cref="Fight.SummonsOnFullBoard"/>).
/// </remarks>
[CardEffect("BGS_012")]
internal sealed class KangorsApprentice : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var copies = new List<SimMinion>(4);
        foreach (var dead in self.Side.DeadThisFight)
        {
            if (copies.Count == self.Pick(2, 4))
            {
                break;
            }

            if (dead.Is(Tribe.Mech))
            {
                copies.Add(PlainCopy(dead.Spec));
            }
        }

        DeathKit.SummonInOrder(fight, self, copies);
    }

    private static SimMinion PlainCopy(SimMinion spec) =>
        spec.RebornCopy() with
        {
            Health = Math.Max(1, spec.BaseHealth),
            Reborn = (spec.BaseKeywords & Keyword.Reborn) != 0,
            BaseKeywords = spec.BaseKeywords,
        };
}

/// <summary>
/// "Deathrattle: Get …" (golden: 2) of the minions back in the pool: Scrap Scraper (BG26_148, a random Magnetic Mech),
/// Shadowdancer (BG32_891, a Staff of Enrichment), Divine Sparkbot (BG33_809, a Sanctify), Wintergrasp Ghoul (BG34_694, a
/// Tomb Turning), Deepwater Chieftain (BG35_143, a Deepwater Clan; its Battlecry part is not simulated), Bristleback Bully
/// (BG35_432, a Blood Gem that also gives Taunt), Gentle Djinni (BGS_121, a random Elemental). A random card goes to the hand
/// as one the simulator does not pick.
/// </summary>
[CardEffect("BG26_148")]
[CardEffect("BG32_891")]
[CardEffect("BG33_809")]
[CardEffect("BG34_694")]
[CardEffect("BG35_143")]
[CardEffect("BG35_432")]
[CardEffect("BGS_121")]
internal sealed class ReturnedGetOnDeathrattle : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var card = self.CardId switch
        {
            "BG32_891" => "BG28_886",
            "BG33_809" => "BG33_817",
            "BG34_694" => "BG34_888",
            "BG35_143" => "BG35_149",
            "BG35_432" => "BG20_GEM_Taunt",
            _ => CardToHand.AnyCard,
        };

        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            fight.AddToHand(self.Side, card);
        }
    }
}

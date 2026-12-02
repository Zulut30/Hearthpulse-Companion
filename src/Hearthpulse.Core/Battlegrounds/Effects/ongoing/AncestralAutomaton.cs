namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Ancestral Automaton (BG_TTN_401, 3/4 Mech): "Has +3/+2 for each other Ancestral Automaton you've summoned this game
/// (wherever this is)." Golden (6/8): "+6/+4".
/// </summary>
/// <remarks>
/// Power.log 2026-12-02: an Automaton is created with its printed stats and gets +3/+2 for each Automaton summoned before it
/// (its enchantment BG_TTN_401e), and every Automaton already on the board gets +3/+2 more; the count is the player
/// enchantment BG_TTN_401pe's TAG_SCRIPT_DATA_NUM_1 (L1226743: the count 1, the new one 3/4 then 6/6, the count 2, another
/// Automaton 5/5 to 8/7). The captured ones already show their bonus. In the fight: the count at capture plus the Automatons
/// summoned since. The count at capture is the local player's player enchantment; the opponent's is hidden, so it comes from
/// what the board shows: a captured Automaton's BG_TTN_401e holds +3 Attack (golden +6) for each other one, so the count is
/// that many plus itself (L1226743: NUM_1 3 at a count of 1); no Automaton on the board, 0.
/// </remarks>
[CardEffect(Id)]
internal sealed class AncestralAutomaton : CombatEffect
{
    public const string Id = "BG_TTN_401";
    public const string CountEnchantment = "BG_TTN_401pe";

    /// <summary>Automatons summoned in this fight (a side counter: no player tag has this name).</summary>
    private const string SummonedKey = "BG_TTN_401:summoned";

    /// <summary>What the Automaton summoners read from the capture besides the boards (coverage matrix).</summary>
    public const string CapturedCount = "число Ancestral Automaton этой игры (зачарование игрока BG_TTN_401pe, NUM_1)";

    /// <summary>The enchantment on each Automaton with its bonus: TAG_SCRIPT_DATA_NUM_1 = +3 Attack (golden +6) per other one.</summary>
    public const string BonusEnchantment = "BG_TTN_401e";

    /// <summary>Automatons the player of <paramref name="side"/> has summoned this game so far.</summary>
    public static int Summoned(Side side) => (KnownCount(side.Info) ?? 0) + side.Counter(SummonedKey);

    /// <summary>
    /// The opponent's count is hidden unless one of their Automatons shows it: their Automaton summoners are then "not
    /// simulated" (missing_input) instead of using a silent 0. Our own side has the player enchantment once there is a count.
    /// </summary>
    public static bool CountHidden(SimSide side) => KnownCount(side) is null;

    /// <summary>The count at capture: the player enchantment, else what an Automaton on the board shows; null when neither.</summary>
    private static int? KnownCount(SimSide info)
    {
        if (info.PlayerEnchantment(CountEnchantment) is { } count)
        {
            return Math.Max(0, count.ScriptData1);
        }

        int? seen = null;
        foreach (var minion in info.Minions)
        {
            if (minion.CardId != Id)
            {
                continue;
            }

            var others = 0;
            foreach (var enchantment in minion.EnchantmentValues)
            {
                if (enchantment.CardId == BonusEnchantment)
                {
                    others = Math.Max(others, enchantment.ScriptData1 / (minion.Golden ? 6 : 3));
                }
            }

            seen = Math.Max(seen ?? 0, others + 1);
        }

        return seen;
    }

    /// <summary>A new Automaton for <paramref name="side"/>, with +3/+2 (golden +6/+4) for each one summoned before it.</summary>
    public static SimMinion Make(Side side, bool golden, string creatorCardId)
    {
        var others = Summoned(side);
        return Tokens.Make(Id, 3 + 3 * others, 4 + 2 * others, Tribe.Mech, golden) with { CreatorCardId = creatorCardId };
    }

    public override void OnSummoned(Fight fight, Unit self) => self.Side.AddCounter(SummonedKey, 1);

    public override void AfterFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (summoned.CardId == Id)
        {
            fight.Buff(self, self.Pick(3, 6), self.Pick(2, 4));
        }
    }
}

/// <summary>
/// Auto Assembler (BG32_172, 2/2 Mech): "Magnetic. Deathrattle: Summon an Ancestral Automaton." Golden: "a Golden Ancestral
/// Automaton". Magnetized, its Deathrattle goes with the enchantment BG32_172e (golden: BG32_172_Ge) onto the Mech.
/// </summary>
[CardEffect("BG32_172")]
[CardEffect("BG32_172e")]
internal sealed class AutoAssembler : CombatEffect
{
    public const string Id = "BG32_172";

    public override string? CapturedInput => AncestralAutomaton.CapturedCount;

    public override bool LacksOpponentInput(SimSide side) => AncestralAutomaton.CountHidden(side);

    public override void Deathrattle(Fight fight, Unit self) =>
        fight.SummonAt(self, AncestralAutomaton.Make(self.Side, self.CardId == Id && self.Golden, Id));
}

/// <summary>Auto Assembler's golden Magnetic Deathrattle on another Mech (BG32_172_Ge): "Summon a Golden Ancestral Automaton."</summary>
[CardEffect("BG32_172_Ge")]
internal sealed class AutoAssemblerGolden : CombatEffect
{
    public override string? CapturedInput => AncestralAutomaton.CapturedCount;

    public override bool LacksOpponentInput(SimSide side) => AncestralAutomaton.CountHidden(side);

    public override void Deathrattle(Fight fight, Unit self) =>
        fight.SummonAt(self, AncestralAutomaton.Make(self.Side, golden: true, AutoAssembler.Id));
}

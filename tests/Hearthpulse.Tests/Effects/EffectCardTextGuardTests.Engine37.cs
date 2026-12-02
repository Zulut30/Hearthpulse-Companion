namespace Hearthpulse.Tests.Sim;

// Patch 37.2 (TASK-2026-12-02), package P1: the engine, "Once you have space" and the Deities.
// New rows of the package's effects go to Engine37Rows(); the ids whose row is stale on the fixture of build 258741
// stay in Engine37Pending() until the package fixes the effect and the row.
public sealed partial class EffectCardTextGuardTests
{
    private static (string Id, string Normal, string? Golden)[] Engine37Rows() =>
    [
        ("BG37_018", "Once you have space each combat, summon an Ancestral Automaton. Give it this minion's Bonus Keywords.", "Once you have space each combat, summon a Golden Ancestral Automaton. Give it this minion's Bonus Keywords."),
        ("BG_TTN_401", "Has +3/+2 for each other Ancestral Automaton you've summoned this game", "Has +6/+4 for each other Ancestral Automaton you've summoned this game"),
        ("BG32_172", "Deathrattle: Summon an Ancestral Automaton.", "Deathrattle: Summon a Golden Ancestral Automaton."),
        ("BG32_172e", "Deathrattle: Summon an Ancestral Automaton.", null),
        ("BG32_172_Ge", "Deathrattle: Summon a Golden Ancestral Automaton.", null),
        ("BGFYM_009", "Deity (3), Taunt. Deathrattle: Return to sleep. Reawakens after 3 friendly Aberrations die (except Deities).", "Deity (3), Taunt. Deathrattle: Return to sleep. Reawakens after 3 friendly Aberrations die (except Deities)."),
    ];

    private static string[] Engine37Pending() => [];
}

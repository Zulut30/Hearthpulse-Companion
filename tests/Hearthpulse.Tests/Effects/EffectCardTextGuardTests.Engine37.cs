namespace Hearthpulse.Tests.Sim;

// Patch 37.2 (TASK-2026-12-02), package P1: the engine, "Once you have space" and the Deities.
// New rows of the package's effects go to Engine37Rows(); the ids whose row is stale on the fixture of build 258741
// stay in Engine37Pending() until the package fixes the effect and the row.
public sealed partial class EffectCardTextGuardTests
{
    private static (string Id, string Normal, string? Golden)[] Engine37Rows() => [];

    private static string[] Engine37Pending() =>
    [
        "BG27_556", "BGFYM_011", "BG28_603", "BG23_HERO_201p", "BG25_HERO_103p",
        "BG30_MagicItem_440", "BG32_MagicItem_960", "BG30_MagicItem_822", "BG30_MagicItem_822t2",
        "BG30_MagicItem_303", "BG22_HERO_000p_Alt",
    ];
}

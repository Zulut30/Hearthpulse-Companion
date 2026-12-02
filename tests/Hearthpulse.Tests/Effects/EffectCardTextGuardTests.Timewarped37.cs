namespace Hearthpulse.Tests.Sim;

// Patch 37.2 (TASK-2026-12-02), package P4: Timewarped minions and minions back in the pool.
// New rows of the package's effects go to Timewarped37Rows(); the ids whose row is stale on the fixture of build 258741
// stay in Timewarped37Pending() until the package fixes the effect and the row.
public sealed partial class EffectCardTextGuardTests
{
    private static (string Id, string Normal, string? Golden)[] Timewarped37Rows() => [];

    private static string[] Timewarped37Pending() =>
    [
        "BG34_Giant_581", "BG34_Giant_680", "BG34_Giant_362", "BG34_Giant_202", "BG34_Giant_305",
        "BG34_PreMadeChamp_022",
    ];
}

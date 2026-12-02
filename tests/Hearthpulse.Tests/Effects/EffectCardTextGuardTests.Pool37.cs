namespace Hearthpulse.Tests.Sim;

// Patch 37.2 (TASK-2026-12-02), package P3: new pool minions of BG37 and changed pool effects.
// New rows of the package's effects go to Pool37Rows(); the ids whose row is stale on the fixture of build 258741
// stay in Pool37Pending() until the package fixes the effect and the row.
public sealed partial class EffectCardTextGuardTests
{
    private static (string Id, string Normal, string? Golden)[] Pool37Rows() => [];

    private static string[] Pool37Pending() =>
    [
        "BG25_016", "BG36_116", "BGS_018", "BG23_017", "BG35_602", "BG35_814", "BGFYM_002t",
    ];
}

using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>The overlay mulligan's rank filter in the settings (plan 2.4): its chips and the saved setting.</summary>
public sealed class MulliganRankViewModelTests : IDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"hp-mulligan-rank-{Guid.NewGuid():N}.db");
    private readonly HistoryStore _history;

    public MulliganRankViewModelTests() => _history = new HistoryStore(_db);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(_db);
    }

    [Fact]
    public void Legend_is_the_default_and_a_picked_rank_is_saved_and_announced()
    {
        var settings = new AppSettings();
        var vm = new MainViewModel(_history, settings, TestDataFolder.App);
        var announced = 0;
        vm.MulliganRankChanged += () => announced++;

        Assert.Equal(["all", "diamond", "legend", "top_legend"], vm.MulliganRanks.Select(c => c.Key));
        Assert.Equal("legend", Assert.Single(vm.MulliganRanks, c => c.Selected).Key);

        vm.SetMulliganRank.Execute("top_legend");
        vm.SetMulliganRank.Execute("top_legend");
        vm.SetMulliganRank.Execute("bronze");

        Assert.Equal("top_legend", settings.MulliganRank);
        Assert.Equal(1, announced);
        Assert.Equal("top_legend", Assert.Single(vm.MulliganRanks, c => c.Selected).Key);
    }
}

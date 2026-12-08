using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// Home's headline tiles are the same in both apps (the shared view model): "All time" counts every recorded game,
/// not only the 400 the lists read, and the solo rating shows the last one the history kept before the game reports one.
/// The Avalonia app had neither until December 2026.
/// </summary>
public sealed class HomeTilesTests
{
    [Fact]
    public async Task All_time_counts_every_game_and_the_rating_comes_from_the_history_before_the_game_reports_one()
    {
        var history = HistoryStore.InMemory();
        var start = new DateTime(2026, 11, 1, 12, 0, 0);
        for (var i = 0; i < 450; i++)
        {
            history.Add(new GameRecord
            {
                Key = "home-tiles-" + i.ToString(CultureInfo.InvariantCulture),
                StartedAt = start.AddMinutes(i * 30),
                EndedAt = start.AddMinutes((i * 30) + 20),
                Mode = "Battlegrounds",
                GameType = "GT_BATTLEGROUNDS",
                Result = i == 449 ? GameRecord.AbandonedResult : "Win",
                Placement = i == 449 ? 0 : 3,
                RatingBefore = 6000 + i,
                RatingAfter = i == 449 ? null : 6001 + i,
            });
        }

        var vm = new MainViewModel(history, new AppSettings(), TestDataFolder.App) { Background = BackgroundWork.Inline };
        await vm.RefreshAsync();

        Assert.Equal(449, vm.HistoryCount);
        Assert.Equal(6449.ToString("N0", CultureInfo.CurrentCulture), vm.SoloRating);
        Assert.Equal(Loc.T("Main.Tile.SoloRating"), vm.OverviewTiles[0].Label);
        Assert.Equal(vm.SoloRating, vm.OverviewTiles[0].Value);
        Assert.Contains(vm.OverviewTiles, t => t.Label == Loc.T("Main.Tile.AllTime") && t.Value == 449.ToString("N0", CultureInfo.CurrentCulture));
    }

    /// <summary>
    /// Your decks keep each banner at least 260 wide in both apps (the WPF list had three in a row at any width, which
    /// left the deck name a few letters at the minimum window).
    /// </summary>
    [Theory]
    [InlineData(200, 1)]
    [InlineData(543, 1)]
    [InlineData(544, 2)]
    [InlineData(722, 2)]
    [InlineData(816, 3)]
    [InlineData(2000, 3)]
    public void Deck_banners_in_a_row_keep_their_width(double width, int columns) => Assert.Equal(columns, HomeDeck.ColumnsFor(width));
}

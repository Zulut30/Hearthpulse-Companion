using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Progression;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The collection, the card backs and coins and the achievements read from the client outlive the app: what one run of
/// the session read and saved into its data folder, the next run over the same folder shows at once, unconfirmed,
/// without Hearthstone running. The owner's "коллекция и достижения не сохраняются" (2026-12-07) was not this path
/// failing: each restart of the dev build ran on another scratch data folder seeded without these files
/// (hearthpulse-ship, step 5). All made-up data.
/// </summary>
public sealed class ClientReadsRestartTests : IDisposable
{
    private static readonly DateTime Noon = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = TestDataFolder.Scratch("hp-restart");

    public void Dispose() => TestDataFolder.TryDelete(_dir);

    private GameSession Run(HearthstoneMemory memory, Func<bool> running) => new(HistoryStore.InMemory(), memory)
    {
        Clock = () => Noon,
        IsHearthstoneRunning = running,
        ReadsMemory = false,
        CollectionWatch = new CollectionWatch(new CollectionStore(Path.Combine(_dir, "collection.json"))),
        CosmeticsWatch = new CosmeticsWatch(new CosmeticsStore(Path.Combine(_dir, "cosmetics.json"))),
        AchievementsWatch = new AchievementsWatch(new AchievementsStore(Path.Combine(_dir, "achievements.json"))),
    };

    [Fact]
    public async Task What_a_run_read_from_the_client_the_next_run_shows_without_it()
    {
        var collection = new CardCollection(
            new Dictionary<string, OwnedCopies>(StringComparer.Ordinal) { ["CORE_EX1_001"] = new(2, 0, 0), ["TOY_100"] = new(1, 1, 0) }, 1200, Noon);
        var cosmetics = new CosmeticsCollection(
            [new CosmeticCardBack(0, "Classic", string.Empty, CardBackCategory.Base, 0)], new HashSet<int> { 0 }, new HashSet<int>(),
            [new CosmeticCoin(1, 1746, "The Coin", string.Empty)], new HashSet<int> { 1 }, new HashSet<int>(), Noon);
        var book = AchievementsScene.Build(Noon, confirmed: true);

        // First run: the client is found running and each of the three is read once and saved.
        using var firstMemory = new HearthstoneMemory();
        var first = Run(firstMemory, () => true);
        first.OnTick();
        first.CollectionWatch.Apply(collection, first.CollectionWatch.Ticket(Noon, inGame: false), Noon);
        first.CosmeticsWatch.Apply(cosmetics, first.CosmeticsWatch.Ticket(Noon, inGame: false), Noon);
        first.AchievementsWatch.Apply(book, first.AchievementsWatch.Ticket(Noon, inGame: false), Noon);
        await Task.WhenAll(first.CollectionWatch.Saved, first.CosmeticsWatch.Saved, first.AchievementsWatch.Saved).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(first.Collection!.Confirmed && first.Cosmetics!.Confirmed && first.Achievements!.Confirmed);
        Assert.Equal(["achievements.json", "collection.json", "cosmetics.json"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        // The app restarts over the same folder, the game closed: the pages have all three back from the files.
        using var secondMemory = new HearthstoneMemory();
        var second = Run(secondMemory, () => false);
        second.OnTick();
        await Task.WhenAll(second.CollectionWatch.Loaded, second.CosmeticsWatch.Loaded, second.AchievementsWatch.Loaded).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(collection.Cards, second.Collection!.Cards);
        Assert.Equal(1200, second.Collection.Dust);
        Assert.Equal([0], second.Cosmetics!.OwnedCardBacks);
        Assert.Equal(book.Achievements.Count, second.Achievements!.Achievements.Count);
        Assert.Equal(book.States.Count, second.Achievements.States.Count);
        Assert.False(second.Collection.Confirmed || second.Cosmetics.Confirmed || second.Achievements.Confirmed);
    }
}

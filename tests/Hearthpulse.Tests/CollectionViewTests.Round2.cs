using System.Collections.Concurrent;
using System.ComponentModel;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;
using static Hearthpulse.Tests.CollectionFixture;

namespace Hearthpulse.Tests;

/// <summary>
/// The collection views, second round (reviews of 3bac37b4): a reason per gap; no label from a missing number; one
/// read of the deck page's block per change; the render check's made-up deck stays open through a rebuild of the deck
/// list.
/// </summary>
public sealed partial class CollectionViewTests
{
    // ------------------------------------------------------------------------------------------ the dust numbers

    [Fact]
    public void The_reason_tells_the_three_dust_numbers_apart()
    {
        var vm = Shown(Collection());

        // Needed for the missing cards, at hand, and the difference the label names: 2400, 1000, 1400.
        var needs = Build(vm, NeedsDust)!;
        Assert.Equal($"{N(1400)} dust short", needs.Label);
        Assert.Equal($"The missing cards cost {N(2400)} dust and you have {N(1000)}: {N(1400)} short.", needs.Tip);
        Assert.Equal($"Missing cards: {N(2400)} dust", needs.Total);

        var craftable = Build(vm, Craftable)!;
        Assert.Equal($"The missing cards cost {N(800)} dust and you have {N(1000)}: enough.", craftable.Tip);
    }

    // ------------------------------------------------------------------------------------------ why a deck has no label

    [Fact]
    public void Each_gap_of_the_deck_cost_has_a_reason_of_its_own()
    {
        var cards = CardDb.Parse("enUS", new MemoryStream("""
            [
              {"id":"G_COMMON","dbfId":1,"name":"Common","rarity":"COMMON","set":"TITANS","type":"MINION","cost":1,"collectible":true},
              {"id":"G_NO_RARITY","dbfId":2,"name":"No rarity","set":"TITANS","type":"MINION","cost":1,"collectible":true}
            ]
            """u8.ToArray()));
        var collection = Collection();
        Dictionary<string, int> Deck(string id) => new(StringComparer.Ordinal) { [id] = 1 };
        var sideboard = new DeckDefinition("Deck", 0, "code", "Standard", [637], new Dictionary<int, int> { [1] = 1 }) { SideboardUnread = true };

        var gaps = new (DeckCost Cost, DeckCostGap Gap, string Key)[]
        {
            (DeckCost.For((IReadOnlyDictionary<string, int>?)null, collection, cards), DeckCostGap.EmptyDeck, "Collection.Deck.NoCode"),
            (DeckCost.For(Deck("G_COMMON"), collection, null), DeckCostGap.NoCardData, "Collection.Deck.NoCardData"),
            (DeckCost.For(Deck("G_NOT_IN_DATA"), collection, cards), DeckCostGap.UnknownCard, "Collection.Deck.UnknownCards"),
            (DeckCost.For(Deck("G_NO_RARITY"), collection, cards), DeckCostGap.UnknownRarity, "Collection.Deck.UnknownRarity"),
            (DeckCost.For(sideboard, collection, cards), DeckCostGap.UnreadableSideboard, "Collection.Deck.UnreadableSideboard"),
        };

        Assert.All(gaps, g => Assert.Equal((DeckBuild.Unknown, g.Gap), (g.Cost.State, g.Cost.Gap)));
        Assert.All(gaps, g => Assert.Equal(g.Key, MainViewModel.DeckGapText(g.Cost)));
        Assert.Equal(gaps.Length, gaps.Select(g => g.Key).Distinct(StringComparer.Ordinal).Count());
        foreach (var language in new[] { Loc.English, Loc.Russian })
        {
            Loc.Instance.SetLanguage(language);
            Assert.Equal(gaps.Length, gaps.Select(g => Loc.T(g.Key)).Distinct(StringComparer.Ordinal).Count());
            Assert.Contains("sideboard", Loc.T("Collection.Deck.UnreadableSideboard").Replace("дополнительный набор", "sideboard", StringComparison.Ordinal), StringComparison.Ordinal);
        }

        Loc.Instance.SetLanguage(Loc.English);
        Assert.Contains("rarity", Loc.T("Collection.Deck.UnknownRarity"), StringComparison.Ordinal);

        // A priced deck names no gap; a gap nobody named gets the neutral text, not a wrong reason.
        Assert.Equal("Collection.Deck.Unpriced", MainViewModel.DeckGapText(DeckCost.For(Deck("G_COMMON"), collection, cards)));
    }

    // ------------------------------------------------------------------------------------------ never a made-up zero

    [Fact]
    public void A_state_without_the_dust_numbers_its_label_states_gets_no_label()
    {
        MissingCard[] missing = [new("C_EPIC", 2, 400)];
        DeckBuildView? Of(DeckBuild state, long? needed, long? lacking, long? available) =>
            DeckBuildViews.Of(state, needed, lacking, available, needed, estimated: false, confirmed: true, missing, Cards);

        // With the numbers: the labels as ever.
        Assert.Equal($"Craftable: {N(800)} dust", Of(DeckBuild.CraftableNow, 800, 0, 1000)!.Label);
        Assert.Equal($"{N(300)} dust short", Of(DeckBuild.NeedsDust, 800, 300, 500)!.Label);

        // Without one of them: no label, rather than "Craftable: 0 dust" or "0 dust short".
        Assert.Null(Of(DeckBuild.CraftableNow, null, 0, 1000));
        Assert.Null(Of(DeckBuild.CraftableNow, 800, 0, null));
        Assert.Null(Of(DeckBuild.NeedsDust, null, 300, 500));
        Assert.Null(Of(DeckBuild.NeedsDust, 800, null, 500));
        Assert.Null(Of(DeckBuild.NeedsDust, 800, 300, null));
        Assert.Null(Of(DeckBuild.Unknown, 800, 300, 500));

        // "Can't be crafted" states no number of the deck; without a craftable part it says only that.
        var none = DeckBuildViews.Of(DeckBuild.NotCraftable, null, null, null, null, estimated: false, confirmed: true, [new("C_EVENT", 1, null)], Cards)!;
        Assert.Equal(("Can't be crafted", "Dust can't complete this deck."), (none.Label, none.Total));
        Assert.DoesNotContain("0", none.Label + none.Total + none.Tip, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------ one build per change

    [Fact]
    public void A_change_reads_the_deck_page_s_block_once()
    {
        // What the view model starts in the background (history reads, the deck page's build) waits at this context and
        // is never run: only what a change does at once is counted.
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new QueueContext());
        try
        {
            CountReads();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    private void CountReads()
    {
        var vm = Shown(Collection());
        vm.OpenSampleDeck(SampleDeck());
        Assert.True(vm.DeckOpen);

        var reads = vm.DeckPage.CollectionRefreshes;
        vm.SetCollection(Collection(dust: 5000));
        Assert.Equal(reads + 1, vm.DeckPage.CollectionRefreshes);

        // The same collection again is no change at all.
        var same = Collection();
        vm.SetCollection(same);
        reads = vm.DeckPage.CollectionRefreshes;
        vm.SetCollection(same);
        Assert.Equal(reads, vm.DeckPage.CollectionRefreshes);

        // New card data: one read of the block.
        vm.SetCards(CardDb.Parse("enUS", new MemoryStream("[]"u8.ToArray())));
        Assert.Equal(reads + 1, vm.DeckPage.CollectionRefreshes);
    }

    // ------------------------------------------------------------------------------------------ the render's deck

    [Fact]
    public void A_sample_deck_stays_open_when_new_stats_rebuild_the_deck_list()
    {
        // The render check's scene: a deck no history has, opened, and then the stats are set (which reads the history
        // and builds the deck list again). The scene's deck frames showed the tier list because that closed the page.
        var context = new QueueContext();
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var vm = Shown(Collection());
            var deck = SampleDeck();
            vm.OpenSampleDeck(deck);
            Assert.True(vm.DeckOpen);
            Assert.Equal(deck.Key, vm.DeckPage.Key);

            // Only the newest build of the deck list is applied: the one the new stats start.
            var built = vm.DeckListBuilds;
            vm.SetConstructedMeta(Meta());
            context.RunUntil(() => vm.DeckListBuilds > built);

            // The deck list was built from a history without this deck, and the page is still on it, with its block.
            Assert.DoesNotContain(vm.DeckFamiliesShown, f => f.Key == deck.Key);
            Assert.True(vm.DeckOpen);
            Assert.Equal(deck.Key, vm.DeckPage.Key);
            Assert.Equal($"{N(1400)} dust short", vm.DeckPage.Collection.Build!.Label);

            // Closed by the player, it is gone: the next rebuild does not bring it back, and its key opens nothing.
            vm.DeckPage.Back.Execute(null);
            Assert.False(vm.DeckOpen);
            Assert.False(vm.OpenDeckPage(deck.Key));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    private static DeckFamily SampleDeck()
    {
        var game = new GameRecord
        {
            Key = "collection-view-sample",
            StartedAt = new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Local),
            EndedAt = new DateTime(2026, 11, 14, 10, 8, 0, DateTimeKind.Local),
            Mode = "Ranked",
            GameType = "GT_RANKED",
            Format = "FT_STANDARD",
            Result = "Win",
            PlayerClass = "MAGE",
            OpponentClass = "WARRIOR",
            DeckName = "Sample Mage",
            DeckCode = NeedsDust,
        };
        return DeckFamilies.Build(DeckFamilies.Versions([game]), []).Single();
    }

    /// <summary>
    /// A synchronization context the test runs by hand, as a UI thread runs its queue: what is posted waits until the
    /// test takes it, on the test's own thread. A wait is bounded only so that a hang ends.
    /// </summary>
    private sealed class QueueContext : SynchronizationContext
    {
        private static readonly TimeSpan Hang = TimeSpan.FromSeconds(30);
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _posted = [];
        private (SendOrPostCallback Callback, object? State)? _next;

        public override void Post(SendOrPostCallback d, object? state) => _posted.Add((d, state));

        /// <summary>Blocks until something was posted, without running it.</summary>
        public void WaitForPost()
        {
            if (_next is null)
            {
                Assert.True(_posted.TryTake(out var work, Hang), "nothing was posted to the context");
                _next = work;
            }
        }

        /// <summary>Runs the next posted piece of work on this thread.</summary>
        public void RunOne()
        {
            WaitForPost();
            var (callback, state) = _next!.Value;
            _next = null;
            callback(state);
        }

        public void RunUntil(Func<bool> done)
        {
            while (!done())
            {
                RunOne();
            }
        }
    }
}

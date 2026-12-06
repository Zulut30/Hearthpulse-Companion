using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core.Constructed;
using Hearthpulse.UI;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Decks;

namespace Hearthpulse.Desktop;

/// <summary>Render-check scenes of the collection on the deck page (docs/collection.md).</summary>
internal static partial class OffscreenRenderer
{
    /// <summary>
    /// <c>HEARTHPULSE_RENDER_ONLY=collection</c>: on a made-up collection and a made-up deck (<see cref="CollectionScene"/>,
    /// never the player's own collection) the deck page with its missing cards (<c>main-collection-deck-full</c>) and in
    /// the compact layout at 420 (<c>-deck-compact</c>). A frame is taken only with the deck page open and its collection
    /// block on screen: otherwise the render fails. The page's own stats and the window's size are put back afterwards.
    /// </summary>
    private static async Task RenderCollectionAsync(Window main, MainView view, AppHost host, string folder)
    {
        if (CollectionScene.Build(host.Cards, confirmed: true) is not { } scene)
        {
            Console.WriteLine("collection: the card data lacks the cards for the scene, skipped");
            return;
        }

        var (width, height) = (main.Width, main.Height);
        view.ShowPage("Standard");
        var own = host.Main.ShownConstructedMeta;

        async Task Hold()
        {
            // The page's own stats may still come in: a late one must not stand in the frame. So the made-up stats are
            // set again until they are the ones shown after the wait.
            for (var attempt = 0; attempt < 8; attempt++)
            {
                host.Main.SetConstructedMeta(scene.Meta);
                await Task.Delay(600);
                if (ReferenceEquals(host.Main.ShownConstructedMeta, scene.Meta))
                {
                    break;
                }
            }
        }

        // The deck page: the made-up deck stays open through the stats set again by Hold (they rebuild the deck list).
        host.Main.SetCollection(scene.Collection);
        host.Main.OpenSampleDeck(scene.Deck);
        main.Height = 2200;
        await Hold();
        await Task.Delay(600);
        Dispatcher.UIThread.RunJobs();
        void DeckPageShown()
        {
            var page = view.GetVisualDescendants().OfType<DeckDetailsView>().FirstOrDefault();
            var block = page?.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(p => p.Name == "DeckCollection");
            if (!host.Main.DeckOpen || page is not { IsEffectivelyVisible: true } || block is not { IsEffectivelyVisible: true } || host.Main.DeckPage.Collection.Build is null)
            {
                throw new InvalidOperationException("collection: the deck page with its collection block is not on screen");
            }
        }

        DeckPageShown();
        await Save(main, Path.Combine(folder, "main-collection-deck-full.png"));
        main.Width = 420;
        main.Height = 4200;
        await Task.Delay(300);
        Dispatcher.UIThread.RunJobs();
        DeckPageShown();
        await Save(main, Path.Combine(folder, "main-collection-deck-compact.png"));
        main.Width = width;
        main.Height = height;

        // The session's own collection and the page's own stats again.
        host.Main.CloseDeck();
        host.Main.SetCollection(host.Session.Collection);
        if (own is not null)
        {
            host.Main.SetConstructedMeta(own);
        }
    }
}

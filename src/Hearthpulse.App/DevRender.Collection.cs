using System.IO;
using System.Windows;
using System.Windows.Controls;
using Hearthpulse.Core.Constructed;

namespace Hearthpulse.App;

/// <summary>Render-check scenes of the collection on the deck page (docs/collection.md).</summary>
public partial class App
{
    /// <summary>
    /// <c>HEARTHPULSE_RENDER_ONLY=collection</c>: on a made-up collection and a made-up deck (<see cref="CollectionScene"/>,
    /// never the player's own collection) the deck page with its missing cards (<c>main-collection-deck</c>: the window
    /// on the deck page, <c>-deck-full</c>: the whole page). A frame is taken only with the deck page open and its
    /// collection block on screen: otherwise the render fails. The page's own stats are put back afterwards.
    /// </summary>
    private async Task RenderCollectionAsync(string folder)
    {
        if (CollectionScene.Build(_cards, confirmed: true) is not { } scene)
        {
            Console.WriteLine("collection: the card data lacks the cards for the scene, skipped");
            return;
        }

        _main.ShowPage("Standard");
        var own = _mainViewModel.ShownConstructedMeta;

        async Task Hold()
        {
            // The page's own stats may still come in: a late one must not stand in the frame. So the made-up stats are
            // set again until they are the ones shown after the wait.
            for (var attempt = 0; attempt < 8; attempt++)
            {
                _mainViewModel.SetConstructedMeta(scene.Meta);
                await Task.Delay(1200);
                if (ReferenceEquals(_mainViewModel.ShownConstructedMeta, scene.Meta))
                {
                    break;
                }
            }

            _main.UpdateLayout();
        }

        // The deck page: the made-up deck stays open through the stats set again by Hold (they rebuild the deck list).
        _mainViewModel.SetCollection(scene.Collection);
        _mainViewModel.OpenSampleDeck(scene.Deck);
        await Hold();
        await Task.Delay(1500);
        _main.UpdateLayout();
        var page = _main.DeckDetailsPage;
        if (!_mainViewModel.DeckOpen || !page.IsVisible || page.FindName("DeckCollection") is not FrameworkElement { IsVisible: true } block
            || _mainViewModel.DeckPage.Collection.Build is null)
        {
            throw new InvalidOperationException("collection: the deck page with its collection block is not on screen");
        }

        block.BringIntoView();
        await Task.Delay(400);
        _main.UpdateLayout();
        Save(_main, Path.Combine(folder, "main-collection-deck.png"));
        if (_main.FindName("PageDeck") is ScrollViewer { Content: FrameworkElement content })
        {
            SaveFull(content, Path.Combine(folder, "main-collection-deck-full.png"));
        }

        // The session's own collection and the page's own stats again.
        _mainViewModel.CloseDeck();
        _mainViewModel.SetCollection(_session.Collection);
        if (own is not null)
        {
            _mainViewModel.SetConstructedMeta(own);
        }
    }
}

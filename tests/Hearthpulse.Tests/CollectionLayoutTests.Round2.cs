using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Decks;

namespace Hearthpulse.Tests;

/// <summary>
/// The collection in the Avalonia page, second round: the real deck page (<see cref="DeckDetailsView"/> in the main
/// view, opened as the render scene opens it) shows its collection block whole at both widths.
/// </summary>
public sealed partial class CollectionLayoutTests
{
    private static MainViewModel Model() =>
        new(new HistoryStore(TestDataFolder.Scratch("hp-collection-layout") + ".db"), new AppSettings(), TestDataFolder.App) { CollectionReadable = true };

    private static DeckFamily SampleDeck()
    {
        var game = new GameRecord
        {
            Key = "collection-layout-sample",
            StartedAt = new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Local),
            EndedAt = new DateTime(2026, 11, 14, 10, 8, 0, DateTimeKind.Local),
            Mode = "Ranked",
            GameType = "GT_RANKED",
            Format = "FT_STANDARD",
            Result = "Win",
            PlayerClass = "MAGE",
            OpponentClass = "WARRIOR",
            DeckName = "Sample Mage",
            DeckCode = CollectionFixture.NeedsDust,
        };
        return DeckFamilies.Build(DeckFamilies.Versions([game]), []).Single();
    }

    /// <summary>Runs the dispatcher until <paramref name="done"/>: background work of the view model comes back through it.</summary>
    private static void SettleUntil(Window window, Func<bool> done, string what)
    {
        Assert.True(SpinWait.SpinUntil(() =>
        {
            Dispatcher.UIThread.RunJobs();
            return done();
        }, TimeSpan.FromSeconds(30)), what);
        PageRowsPanelAvaloniaTests.Settle(window);
    }

    private static (Window Window, MainView View) Open(MainViewModel model, double width, double height = 1600)
    {
        var view = new MainView { DataContext = model };
        var window = new Window { Width = width, Height = height };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Content = view;
        window.Show();
        return (window, view);
    }

    // ------------------------------------------------------------------------------------------ the real deck page

    [Theory]
    [InlineData(420, "ru", "confirmed")]
    [InlineData(420, "en", "saved")]
    [InlineData(1280, "ru", "saved")]
    [InlineData(1280, "en", "confirmed")]
    [InlineData(420, "ru", "none")]
    [InlineData(1280, "en", "none")]
    public void The_deck_page_shows_its_collection_block_whole(double width, string language, string state) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        Loc.Instance.SetLanguage(language == "ru" ? Loc.Russian : Loc.English);
        var model = Model();
        model.SetCards(CollectionFixture.Cards);
        var (window, view) = Open(model, width, 3200);
        try
        {
            view.ShowPage("Standard");
            model.SetCollection(state == "none" ? null : CollectionFixture.Collection(confirmed: state == "confirmed"));

            // As the render scene does: the made-up deck is opened, then the stats are set, which rebuilds the deck list
            // from a history without that deck. The page stays on the deck.
            model.OpenSampleDeck(SampleDeck());
            var built = model.DeckListBuilds;
            model.SetConstructedMeta(CollectionFixture.Meta());
            SettleUntil(window, () => model.DeckListBuilds > built && model.DeckPage.DeckList.Count > 0, "the deck list and the deck page were built");
            Assert.True(model.DeckOpen);

            // The real DeckDetailsView of the main view is what is on screen.
            var page = view.GetVisualDescendants().OfType<DeckDetailsView>().Single();
            Assert.True(page.IsEffectivelyVisible);
            Assert.Same(model.DeckPage, page.DataContext);
            T Named<T>(string name) where T : Control => page.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

            var block = Named<StackPanel>("DeckCollection");
            Assert.True(block.IsEffectivelyVisible);
            var card = block.FindAncestorOfType<Border>()!;
            while (!card.Classes.Contains("card"))
            {
                card = card.FindAncestorOfType<Border>()!;
            }

            var room = card.Bounds.Width - card.Padding.Left - card.Padding.Right - card.BorderThickness.Left - card.BorderThickness.Right;
            Assert.True(room > 180, $"room {room}");

            // The status line, always; with a collection the label and the missing cards of this deck.
            var status = Named<TextBlock>("DeckCollectionStatus");
            Assert.Equal(model.CollectionStatus, status.Text);
            Assert.True(status.IsEffectivelyVisible);
            var label = Named<ContentControl>("DeckBuild");
            var missing = Named<ContentControl>("DeckMissing");
            Assert.Equal((state != "none", state != "none"), (label.IsEffectivelyVisible, missing.IsEffectivelyVisible));
            var texts = block.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
            foreach (var text in texts)
            {
                Whole(text, card, room, text.Text!);
            }

            var shown = texts.Select(t => t.Text!).ToList();
            if (state == "none")
            {
                Assert.Equal(new[] { model.CollectionStatus }, shown);
            }
            else
            {
                var build = model.DeckPage.Collection.Build!;
                Assert.Equal("NeedsDust", build.Kind);
                Assert.Equal(build.Name, AutomationProperties.GetName(label));
                Assert.Contains(build.Name, shown);
                Assert.Contains(build.Tip, shown);
                Assert.Contains(CollectionFixture.LongName, shown);
                Assert.All(build.Missing, m => Assert.Contains(m.Price, shown));
                Assert.Contains(build.Total, shown);
                Assert.Equal(state == "saved", build.Name.Contains(Loc.T("Collection.Mark.Saved"), StringComparison.Ordinal));
                Assert.Equal(state == "saved" ? DeckBuildView.SavedOpacity : 1, label.GetVisualDescendants().OfType<DockPanel>().First().Opacity);
            }

            // A deck that cannot be checked says why in the same block (here: the card data went away).
            if (state == "confirmed")
            {
                model.SetCards(Hearthpulse.Core.Cards.CardDb.Empty);
                PageRowsPanelAvaloniaTests.Settle(window);
                var note = block.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == Loc.T("Collection.Deck.NoCardData"));
                Whole(note, card, room, note.Text!);
                Assert.False(label.IsEffectivelyVisible);
            }
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    // ------------------------------------------------------------------------------------------ the open list and focus
}

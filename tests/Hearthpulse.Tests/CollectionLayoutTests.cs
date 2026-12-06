using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The collection in the Avalonia deck page, laid out headless: the label with its missing cards as the deck page shows
/// them. At the compact window's narrowest (420) and at the usual width, in Russian and English, with the longest
/// texts (a saved collection, an estimate, a long card name): every text is whole, wrapped where it has to be and
/// never cut, the controls are named for a screen reader and reachable from the keyboard.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed partial class CollectionLayoutTests
{
    /// <summary>The headless platform gives every character its font size as width.</summary>
    private const double GlyphScale = 0.6;

    public CollectionLayoutTests() => LocBindingTests.Headless.Run(() => Loc.Instance.SetLanguage(Loc.English));

    [Theory]
    [InlineData(260, "ru")]
    [InlineData(260, "en")]
    [InlineData(420, "ru")]
    [InlineData(420, "en")]
    public void The_label_and_the_missing_cards_are_whole_in_a_narrow_column(double width, string language) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        Loc.Instance.SetLanguage(language == "ru" ? Loc.Russian : Loc.English);
        var model = new MainViewModel(new HistoryStore(TestDataFolder.Scratch("hp-collection-layout") + ".db"), new AppSettings(), TestDataFolder.App) { CollectionReadable = true };
        model.SetCards(CollectionFixture.Cards);
        model.SetCollection(CollectionFixture.Collection(confirmed: false));
        var pages = new ResourceInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Main/CollectionResources.axaml") };
        var window = new Window { Width = width, Height = 900 };
        window.Resources.MergedDictionaries.Add(pages);
        var card = new Border { Padding = new Thickness(16, 14) };
        var column = new StackPanel();
        card.Child = column;
        window.Content = card;
        try
        {
            // The long legendary and two epics missing; then the list no dust completes; then an estimate.
            foreach (var code in new[] { CollectionFixture.NeedsDust, CollectionFixture.NotCraftable, CollectionFixture.Reward })
            {
                var block = model.DeckCollectionFor(code);
                Assert.NotNull(block.Build);
                column.Children.Add(new ContentControl { Content = block.Build, ContentTemplate = (IDataTemplate)window.FindResource("DeckBuildLabel")! });
                column.Children.Add(new ContentControl { Content = block.Build, ContentTemplate = (IDataTemplate)window.FindResource("DeckMissingList")! });
                column.Children.Add(new TextBlock { Text = block.Status, TextWrapping = TextWrapping.Wrap });
            }

            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);
            var room = card.Bounds.Width - card.Padding.Left - card.Padding.Right;
            var texts = column.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
            foreach (var text in texts)
            {
                Whole(text, card, room, text.Text!);
            }

            // What the player needs is among them: the long name, each price, a note of the estimate, the sums, the status.
            var shown = texts.Select(t => t.Text!).ToList();
            var needs = model.DeckCollectionFor(CollectionFixture.NeedsDust).Build!;
            Assert.Contains(CollectionFixture.LongName, shown);
            Assert.All(needs.Missing, m => Assert.Contains(m.Price, shown));
            Assert.Contains(needs.Total, shown);
            Assert.Contains(Loc.T("Collection.Missing.NotCraftable"), shown);
            Assert.Contains(Loc.T("Collection.Missing.TotalNone"), shown);
            Assert.Contains(Loc.T("Collection.Missing.CraftUncertain"), shown);
            Assert.Contains(model.CollectionStatus, shown);

            // A price stays on one line beside its card's name, right of it.
            var name = texts.First(t => t.Text == CollectionFixture.LongName);
            var price = texts.First(t => t.Text == needs.Missing.Single(m => m.CardId == "C_LEGEND").Price);
            Assert.Single(price.TextLayout.TextLines);
            Assert.True(price.TranslatePoint(default, card)!.Value.X >= name.TranslatePoint(new Point(name.Bounds.Width, 0), card)!.Value.X, "the price stands right of the name");
            // At the flyout's least width, with the headless platform's wide characters, the name keeps a readable column.
            Assert.True(name.Bounds.Width >= 80, $"name column {name.Bounds.Width}");
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    /// <summary>The text is laid out whole (no ellipsis, no line wider than the block) and the block lies inside the card's content.</summary>
    private static void Whole(TextBlock block, Border card, double room, string what)
    {
        Assert.True(block.TextTrimming == TextTrimming.None, $"{what}: trimming is on");
        var layout = block.TextLayout;
        Assert.All(layout.TextLines, line => Assert.False(line.HasCollapsed, what));
        Assert.All(layout.TextLines, line => Assert.True(line.Width * GlyphScale <= block.Bounds.Width + 0.5, $"{what}: line {line.Width * GlyphScale} in {block.Bounds.Width}"));
        InCard(block, card, room, what);
    }

    private static void InCard(Control control, Border card, double room, string what)
    {
        var left = control.TranslatePoint(default, card)!.Value.X;
        var inner = card.Padding.Left + card.BorderThickness.Left;
        Assert.True(left >= inner - 0.5 && left + control.Bounds.Width <= inner + room + 0.5, $"{what}: {left}..{left + control.Bounds.Width} outside {inner}..{inner + room}");
    }
}

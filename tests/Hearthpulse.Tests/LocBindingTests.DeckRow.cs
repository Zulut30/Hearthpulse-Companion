using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>The rows of the card lists as the Avalonia overlay lays them out.</summary>
public sealed partial class LocBindingTests
{
    private const string LongName = "Исследовательница Света и Тьмы";

    private static DeckTile Tile(string name, int copies = 1, string rarity = "COMMON", string chance = "") =>
        new("CS2_029", name, 4, copies == 0, rarity, chance, false) { Copies = copies };

    /// <summary>
    /// The rows have no draw-chance column by default (the names keep the width): the hover card's caption carries the chance,
    /// and a drawn-out card (no chance) shows the card alone.
    /// </summary>
    [Fact]
    public void Deck_row_puts_the_draw_chance_in_the_hover_caption() => Headless.Run(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var row = new CardRow { Row = Tile("Fireball", 2, chance: "6 %") };
        Assert.Equal(("CS2_029", Loc.F("Overlay.Deck.ChanceTip", "6 %")), (CardPreview.GetCardId(row), CardPreview.GetCaption(row)));
        row.Row = Tile("Fireball", 0);
        Assert.Null(CardPreview.GetCaption(row));
        Assert.True(OverlayHit.GetHover(row));
        Assert.False(OverlayHit.GetInteractive(row));
    });

    [Theory]
    [InlineData(DeckStyle.List)]
    [InlineData(DeckStyle.Tiles)]
    [InlineData(DeckStyle.Capsules)]
    public void Forty_cards_fit_a_1080_screen_with_whole_names_in_every_look(DeckStyle look) => Headless.Run(() =>
    {
        var theme = Theme();
        var rows = new ItemsControl { ItemsSource = Enumerable.Range(0, 40).Select(i => Tile(LongName + " " + i, i % 3)).ToList(), ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ICardRow>((r, _) => new CardRow { Row = r }) };
        rows.ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() => new RowStack());
        var window = new Window { Width = 260, Height = 900, Content = new RowScroll { Content = rows } };
        CardList.SetLook(window, look);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var stack = window.GetVisualDescendants().OfType<RowStack>().Single();
            Assert.Equal(40, stack.Children.Count);
            Assert.InRange(stack.Bounds.Height, 800, 901);
            Assert.True(stack.RowHeight >= CardRowLayout.MinHeight);
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });
}

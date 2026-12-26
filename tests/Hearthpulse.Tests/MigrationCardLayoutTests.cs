using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Migration;
using Hearthpulse.UI.Main.Migration;

namespace Hearthpulse.Tests;

/// <summary>The home page's offer to move over from another tracker (Avalonia) stays readable in the compact window.</summary>
[Collection(nameof(GlobalLanguage))]
public sealed class MigrationCardLayoutTests
{
    [Theory]
    [InlineData(312, true)] // the 420 px window without its icon bar and margins
    [InlineData(800, false)]
    public void The_offer_keeps_its_width_and_the_buttons_go_under_it_when_narrow(double width, bool under) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = new MigrationViewModel(() => HdtImportTests.Cards, HistoryStore.InMemory(), new AppSettings(), () => Task.CompletedTask,
            _ => [new MigrationFound(MigrationSource.Hdt, "HearthstoneDeckTracker", 114, 34)]);
        var card = new MigrationCard { DataContext = model };
        var window = new Window { Width = width, Height = 500 };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Content = card;
        window.Show();
        try
        {
            // The search comes back through the dispatcher.
            Assert.True(SpinWait.SpinUntil(() =>
            {
                PageRowsPanelAvaloniaTests.Settle(window);
                return model.WorkTask.IsCompleted;
            }, TimeSpan.FromSeconds(20)));
            PageRowsPanelAvaloniaTests.Settle(window);
            var offer = card.FindControl<WrapPanel>("HomeOffer")!;
            var buttons = card.FindControl<StackPanel>("HomeButtons")!;
            Assert.True(model.HomeShowMigrate);
            Assert.True(offer.Bounds.Width >= 200, $"the offer has {offer.Bounds.Width} px");
            Assert.Equal(under, buttons.Bounds.Top >= offer.Bounds.Bottom);
            Assert.True(buttons.Bounds.Right <= card.Bounds.Width, $"the buttons end at {buttons.Bounds.Right} of {card.Bounds.Width}");
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Loc.Instance.SetLanguage(Loc.English);
        }
    });
}

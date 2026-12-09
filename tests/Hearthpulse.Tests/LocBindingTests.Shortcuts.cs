using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>Esc, read by the host from the keyboard state on every desktop, closes the pool browser on a fresh press only.</summary>
public sealed partial class LocBindingTests
{
    [Fact]
    public void Esc_closes_the_pool_browser_on_a_fresh_press_only() => Headless.Run(PoolBrowserEscape);

    private static void PoolBrowserEscape()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var vm = new OverlayViewModel();
        vm.UpdateCardPoolKeys(true);
        vm.Update(PoolSnapshot(40), Core.Cards.CardDb.Empty, new AppSettings(), null);
        var theme = Theme();
        var browser = new CardPoolBrowser { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = browser };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            browser.UpdateEscape(false);
            vm.OpenCardPoolBrowser.Execute(null);
            Assert.True(vm.CardPoolBrowserOpen);

            // Held since before the browser opened: not a press meant for it.
            browser.UpdateEscape(true);
            Assert.True(vm.CardPoolBrowserOpen);
            browser.UpdateEscape(false);
            browser.UpdateEscape(true);
            Assert.False(vm.CardPoolBrowserOpen);
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }
}

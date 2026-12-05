using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia "bg-lobby" panel left of the leaderboard (task 2026-12-04): its title is the fold button named by what it
    /// does, the four title bands with the ratings only under the MMR setting, the lobby's and the missing tribes as
    /// medallions; folded, only the title shows.
    /// </summary>
    [Fact]
    public void Bg_lobby_panel_binds_its_bands_tribes_and_fold() => Headless.Run(BgLobbyPanelBindings);

    private static void BgLobbyPanelBindings()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 300, Height = 1000 };
        try
        {
            var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
                [
                  {"id":"BG_MURLOC","dbfId":21,"name":"Murloc","type":"MINION","races":["MURLOC"]},
                  {"id":"HERO_ME","dbfId":26,"name":"Me","type":"HERO"}
                ]
                """)));
            var alice = new BgOpponent(2, "HERO_A", "Alice", 20, 0, 4, 1, false, 0, [], 0, null, 0, false)
            {
                PlayerName = "Alice", Mmr = new BgOpponentMmr(BgMmrStatus.Found, 9100) { Floor = 8000 },
            };
            var view = new BattlegroundsView(7, 5, 6, "HERO_ME", 20, 0, 2, false, false, false, [], ["MURLOC", "BEAST"], false,
                [alice], [], [], [], null, 0, [], []);
            var settings = new AppSettings { ShowBgOpponentMmr = true, BgLobbyCollapsed = false };
            var model = new OverlayViewModel();
            model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true }, cards, settings, null);

            var panel = new BgLobbyPanel { DataContext = model };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();

            List<string> Bands() => panel.GetVisualDescendants().OfType<ContentControl>()
                .Where(c => c.Classes.Contains("sectionBand") && c.IsEffectivelyVisible).Select(c => (string)c.Content!).ToList();
            Assert.Equal(["Leaderboard ratings", "Minion types", "MMR", "Latest games"], Bands());
            var toggle = panel.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "LobbyToggle");
            Assert.Equal("Fold the lobby", Avalonia.Automation.AutomationProperties.GetName(toggle));
            // Two tribes seen in the tavern (dashed rims), none ruled out yet, and the note that says so.
            Assert.Equal(2, panel.GetVisualDescendants().OfType<TribeMedallion>().Count(m => m.IsEffectivelyVisible));
            var texts = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Assert.Contains(Loc.T("Overlay.BgHub.Guessed"), texts);
            Assert.Contains("Alice", texts);

            settings.ShowBgOpponentMmr = false;
            model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true }, cards, settings, null);
            Dispatcher.UIThread.RunJobs();
            // The ratings block says the setting is off, with the button that turns it on.
            Assert.Equal(["Leaderboard ratings", "Minion types", "MMR", "Latest games"], Bands());
            Assert.DoesNotContain("Alice", panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            Assert.Contains(Loc.T("Overlay.BgHub.RatingsOff"), panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            Assert.True(panel.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TurnOnRatings").IsEffectivelyVisible);

            model.ToggleLobby.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(Bands());
            Assert.Equal("Open the lobby", Avalonia.Automation.AutomationProperties.GetName(toggle));
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }
}

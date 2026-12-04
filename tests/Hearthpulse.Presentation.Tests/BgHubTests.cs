using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using Scenes = Hearthpulse.UI.Overlay.BgHubScenes;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds tab strip at the screen's top edge ("bg-hub", task 2026-12-04) in both hosts: every tab folded by
/// default, a tab opening its panel and folding it again, one open at a time, the open tab kept in the settings, and the
/// Timewarped cards' tab only while the mode has them.
/// </summary>
public sealed class BgHubTests : IDisposable
{
    public BgHubTests() => Loc.Instance.SetLanguage(Loc.English);

    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static dynamic Model(bool wpf, Action onSave)
    {
        if (wpf)
        {
            var model = new WpfOverlay();
            model.BgHubChanged += onSave;
            return model;
        }

        var ava = new AvaOverlay();
        ava.BgHubChanged += onSave;
        return ava;
    }

    private static void Show(dynamic model, LiveSnapshot snapshot, AppSettings settings) =>
        model.Update(snapshot, BgLobbyPanelTests.SeasonCards(), settings, null);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tabs_start_folded_open_one_at_a_time_and_fold_again_on_a_second_click(bool wpf)
    {
        var saves = 0;
        var model = Model(wpf, () => saves++);
        var settings = new AppSettings();
        var lobby = Scenes.Lobby(BgLobbyPanelTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        Assert.True((bool)model.ShowBgHub);
        Assert.False((bool)model.HubOpen);
        Assert.Equal((false, false, false), ((bool)model.HubOnLibrary, (bool)model.HubOnStrategies, (bool)model.HubOnTimewarp));

        model.HubOnLibrary = true;
        Assert.True((bool)model.HubOpen);
        Assert.Equal(OverlayTabs.Library, settings.BgHubTab);
        // The Library opens on the player's tavern tier.
        Assert.Equal(4, (int)model.SelectedTier);

        // Another tab takes its place.
        model.HubOnStrategies = true;
        Assert.Equal((false, true), ((bool)model.HubOnLibrary, (bool)model.HubOnStrategies));
        Assert.Equal(OverlayTabs.Strategies, settings.BgHubTab);

        // The open tab again folds it; a folded tab turned off changes nothing.
        model.HubOnStrategies = false;
        Assert.False((bool)model.HubOpen);
        Assert.Equal(string.Empty, settings.BgHubTab);
        model.HubOnLibrary = false;
        Assert.Equal(3, saves);

        // The next snapshot keeps the choice.
        model.HubOnLibrary = true;
        Show(model, lobby, settings);
        Assert.True((bool)model.HubOnLibrary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_timewarped_cards_tab_shows_and_opens_only_while_the_mode_has_them(bool wpf)
    {
        var model = Model(wpf, () => { });
        var settings = new AppSettings { BgHubTab = OverlayTabs.Timewarp };
        var cards = BgLobbyPanelTests.SeasonCards();
        Show(model, Scenes.Lobby(cards, mmr: false), settings);
        Assert.False((bool)model.ShowTimewarpPool);
        Assert.False((bool)model.HubOnTimewarp);
        Assert.False((bool)model.HubOpen);

        var timewarp = Hearthpulse.UI.Overlay.BgPoolScenes.Timewarp(cards, OwnStatsState.Ok);
        Show(model, Scenes.Lobby(cards, mmr: false, timewarp: timewarp), settings);
        Assert.True((bool)model.ShowTimewarpPool);
        Assert.True((bool)model.HubOnTimewarp && (bool)model.HubOpen);

        // Without the setting the tab goes, and with it the open panel; the kept choice stays for the next game.
        settings.ShowTimewarpPool = false;
        Show(model, Scenes.Lobby(cards, mmr: false, timewarp: timewarp), settings);
        Assert.False((bool)model.HubOnTimewarp || (bool)model.HubOpen);
        Assert.Equal(OverlayTabs.Timewarp, settings.BgHubTab);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_open_tab_survives_a_restart_and_the_strip_hides_with_its_setting(bool wpf)
    {
        var model = Model(wpf, () => { });
        // Loaded as the app loads them: an up-to-date file is not migrated again on the next start.
        var settings = AppSettings.FromJson("{}");
        var lobby = Scenes.Lobby(BgLobbyPanelTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        model.HubOnStrategies = true;

        var restarted = AppSettings.FromJson(settings.ToJson());
        var fresh = Model(wpf, () => { });
        Show(fresh, lobby, restarted);
        Assert.True((bool)fresh.HubOnStrategies);

        restarted.ShowBgHub = false;
        Show(fresh, lobby, restarted);
        Assert.False((bool)fresh.ShowBgHub);

        // The hero pick shows no strip.
        restarted.ShowBgHub = true;
        Show(fresh, lobby with { Battlegrounds = lobby.Battlegrounds! with { IsHeroSelection = true } }, restarted);
        Assert.False((bool)fresh.ShowBgHub);
    }

    /// <summary>The tab names <see cref="AppSettings.BgHubTab"/> stores.</summary>
    private static class OverlayTabs
    {
        public const string Library = AvaOverlay.HubLibrary;
        public const string Strategies = AvaOverlay.HubStrategies;
        public const string Timewarp = AvaOverlay.HubTimewarp;
    }
}

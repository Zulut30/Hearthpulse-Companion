using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using Scenes = Hearthpulse.UI.Overlay.BgHubScenes;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds hub ("bg-hub", task P2a) in both hosts: the tab and fold kept in the settings, the bar's "Pool"
/// button opening it on "Tiers" even with its setting off, the leaderboard ratings only under the opponents' MMR setting
/// (docs/bg-opponent-mmr.md), the lobby's and the missing tribes, the session's MMR and the latest games of the mode in play.
/// </summary>
public sealed class BgHubTests : IDisposable
{
    public BgHubTests() => Loc.Instance.SetLanguage(Loc.English);

    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static dynamic Model(bool wpf) => wpf ? new WpfOverlay() : new AvaOverlay();

    private static void Show(dynamic model, LiveSnapshot snapshot, AppSettings settings) =>
        model.Update(snapshot, BgBarTests.SeasonCards(), settings, null);

    private static string N(int value) => value.ToString("N0", CultureInfo.CurrentCulture);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ratings_show_only_with_the_opponents_mmr_setting_on_and_word_every_status(bool wpf)
    {
        var model = Model(wpf);
        var settings = new AppSettings();
        // Off: the session gives no names or ratings, and the block hides even if a stale view carried some.
        Show(model, Scenes.Lobby(BgBarTests.SeasonCards(), mmr: true), settings);
        Assert.False((bool)model.ShowHubRatings);
        Assert.Empty((IEnumerable<dynamic>)model.HubRatings);

        settings.ShowBgOpponentMmr = true;
        Show(model, Scenes.Lobby(BgBarTests.SeasonCards(), mmr: true), settings);
        Assert.True((bool)model.ShowHubRatings);
        var rows = ((IEnumerable<dynamic>)model.HubRatings).ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], rows.Select(r => (int)r.Place));
        Assert.Equal(["Kelthorn", "Аметистовый_Странник", "You", "Bramble", "Zarya", "Mossweaver", "Ignis"], rows.Take(7).Select(r => (string)r.Name));
        // Two marks only: "<8,000" off the public table, "…" for a rating not known (a shared name, the table loading);
        // nothing at all without a name or a table.
        Assert.Equal([N(12480), N(9031), N(6779), "<" + N(8000), "…", "…", "", ""], rows.Select(r => (string)r.Value));
        Assert.True((bool)rows[2].You);
        Assert.Equal([false, true, false, true, false, true, false, true], rows.Select(r => (bool)r.Shaded));
        // No name read: the hero's name, drawn muted; the dead players dimmed.
        Assert.False((bool)rows[7].Named);
        Assert.True((bool)rows[7].Dead);
        Assert.Equal("Several players have this name: no rating is picked", (string)rows[4].Tip);
        Assert.Equal("The leaderboard is still loading", (string)rows[5].Tip);
        Assert.Equal(string.Empty, (string)rows[0].Tip);

        settings.ShowBgOpponentMmr = false;
        Show(model, Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false), settings);
        Assert.False((bool)model.ShowHubRatings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Latest_games_are_the_newest_five_of_the_mode_in_play_with_place_and_mmr_change(bool wpf)
    {
        var model = Model(wpf);
        var settings = new AppSettings();
        Show(model, Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false), settings);
        Assert.Empty((IEnumerable<dynamic>)model.HubGames);

        model.SetRecentBattlegrounds(Scenes.Games());
        var games = ((IEnumerable<dynamic>)model.HubGames).ToList();
        Assert.Equal(["6th", "1st", "4th", "8th", "2nd"], games.Select(g => (string)g.Place));
        Assert.Equal(["−28", "+77", "+12", "−64", "+52"], games.Select(g => (string)g.Delta));
        Assert.Equal([false, true, true, false, true], games.Select(g => (bool)g.Top));
        Assert.Equal([false, true, false, true, false], games.Select(g => (bool)g.Shaded));
        Assert.Equal("TB_BaconShop_HERO_72", (string)games[0].HeroCardId);

        // A Duos game lists the Duos games only, with a top-2 cut and no rating change of its own.
        var duos = Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false);
        Show(model, duos with { Battlegrounds = duos.Battlegrounds! with { IsDuos = true } }, settings);
        var duo = Assert.Single((IEnumerable<dynamic>)model.HubGames);
        Assert.Equal(("1st", true, "—"), ((string)duo.Place, (bool)duo.Top, (string)duo.Delta));
        Assert.False((bool)model.HubHasStart);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_lobby_tab_names_the_lobbys_tribes_the_missing_ones_and_the_sessions_mmr(bool wpf)
    {
        var model = Model(wpf);
        var settings = new AppSettings();
        Show(model, Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false), settings);
        Assert.Equal(["QUILBOAR", "MURLOC", "UNDEAD", "DEMON", "ELEMENTAL"], ((IEnumerable<dynamic>)model.HubTribes).Select(t => (string)t.Key));
        Assert.Equal("Murlocs", (string)((IEnumerable<dynamic>)model.HubTribes).ElementAt(1).Name);
        // The season's tribes (five minions or more in the pool) the lobby lacks; Naga has two, so it is no season tribe.
        Assert.Equal(["ABERRATION", "BEAST", "DRAGON", "MECHANICAL", "PIRATE"], ((IEnumerable<dynamic>)model.HubMissingTribes).Select(t => (string)t.Key));
        Assert.All((IEnumerable<dynamic>)model.HubMissingTribes, t => Assert.True((bool)t.Missing));
        Assert.False((bool)model.HubTribesGuessed);
        Assert.Equal((N(6751), N(6779), "+28", true), ((string)model.HubMmrStart, (string)model.HubMmrNow, (string)model.HubMmrDelta, (bool)model.HubHasStart));

        // Seen in the tavern only: nothing ruled out yet.
        Show(model, Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false, confirmed: false), settings);
        Assert.True((bool)model.HubTribesGuessed);
        Assert.Empty((IEnumerable<dynamic>)model.HubMissingTribes);
        Assert.All((IEnumerable<dynamic>)model.HubTribes, t => Assert.True((bool)t.Guessed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tab_and_the_fold_are_kept_and_the_pool_button_opens_the_hub_on_tiers(bool wpf)
    {
        var model = Model(wpf);
        var settings = new AppSettings { BgHubTab = "Lobby" };
        var saves = 0;
        if (wpf)
        {
            ((WpfOverlay)model).BgHubChanged += () => saves++;
        }
        else
        {
            ((AvaOverlay)model).BgHubChanged += () => saves++;
        }

        var lobby = Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        Assert.True((bool)model.ShowBgHub);
        Assert.True((bool)model.HubOnLobby);
        Assert.False((bool)model.HubOnTiers);

        model.ToggleHub.Execute(null);
        Assert.True((bool)model.HubCollapsed);
        Assert.True(settings.BgHubCollapsed);
        // A tab opens the folded hub and is kept.
        model.HubOnStrategies = true;
        Assert.Equal(("Strategies", false), (settings.BgHubTab, settings.BgHubCollapsed));
        Assert.Equal(2, saves);
        // The button group unchecking a tab changes nothing.
        model.HubOnLobby = false;
        Assert.True((bool)model.HubOnStrategies);

        // The bar's "Pool" button: the hub on Tiers at the player's tier, lit; again, the hub folds.
        Assert.False((bool)model.PoolOpen);
        model.TogglePool.Execute(null);
        Assert.Equal((true, 4, "Tiers"), ((bool)model.PoolOpen, (int)model.SelectedTier, settings.BgHubTab));
        Assert.Equal(string.Empty, (string)model.HubTierHint);
        model.TogglePool.Execute(null);
        Assert.False((bool)model.PoolOpen);
        Assert.True(settings.BgHubCollapsed);

        // A new settings object (a restart) brings the kept tab back.
        var restarted = AppSettings.FromJson(settings.ToJson());
        var fresh = Model(wpf);
        Show(fresh, lobby, restarted);
        Assert.Equal((true, true), ((bool)fresh.HubOnTiers, (bool)fresh.HubCollapsed));
        Assert.Equal("Choose a tavern tier to see this lobby's minions", (string)fresh.HubTierHint);
    }

    /// <summary>
    /// Until the player folds or opens it, the hub starts folded where the open hub at its default spot would lie on the
    /// tavern's last card (the tavern row's frame boxes round the screen's centre, the game's size at any overlay scale),
    /// and open elsewhere; it follows a resize. The player's choice then holds on every screen.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_hub_folds_by_default_where_it_would_lie_on_the_tavern(bool wpf)
    {
        var model = Model(wpf);
        var settings = new AppSettings();
        var lobby = Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false);
        foreach (var (width, scale, folds) in new[] { (1920.0, 1.0, false), (1920.0, 1.4, true), (1728.0, 1.0, false), (1728.0, 1.4, true), (1440.0, 0.7, true), (1440.0, 1.0, true), (2520.0, 1.6, false) })
        {
            // The surface in overlay units: 1080 / scale high, its width following the screen.
            var (surfaceWidth, surfaceHeight) = (width / scale, 1080 / scale);
            var hubLeft = surfaceWidth - AvaOverlay.HubSpotRight - AvaOverlay.HubWidth;
            var tavernRight = (width / 2 / scale) + (((3 * AvaOverlay.ShopMinionPitch) + (AvaOverlay.TripleGlowWidth / 2)) / scale);
            model.ArrangeLeaderboard(surfaceWidth, surfaceHeight, settings);
            Show(model, lobby, settings);
            Assert.Equal(hubLeft < tavernRight, (bool)model.HubCollapsed);
            Assert.Equal(hubLeft < tavernRight, AvaOverlay.HubFoldsByDefault(surfaceWidth, surfaceHeight));
        }

        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        Assert.False((bool)model.HubCollapsed);
        model.ArrangeLeaderboard(1440.0, 1080.0, settings);
        Assert.True((bool)model.HubCollapsed);
        Assert.Null(settings.BgHubCollapsed);

        model.ToggleHub.Execute(null);
        Assert.Equal(false, settings.BgHubCollapsed);
        model.ArrangeLeaderboard(1440.0 / 1.4, 1080.0 / 1.4, settings);
        Show(model, lobby, settings);
        Assert.False((bool)model.HubCollapsed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_its_setting_off_the_hub_shows_only_when_the_pool_button_opens_it_for_the_game(bool wpf)
    {
        var model = Model(wpf);
        var settings = new AppSettings { ShowBgHub = false };
        var lobby = Scenes.Lobby(BgBarTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        Assert.False((bool)model.ShowBgHub);

        model.TogglePool.Execute(null);
        Show(model, lobby, settings);
        Assert.True((bool)model.ShowBgHub && (bool)model.PoolOpen);

        // The next hero pick ends it.
        Show(model, lobby with { Battlegrounds = lobby.Battlegrounds! with { IsHeroSelection = true } }, settings);
        Show(model, lobby, settings);
        Assert.False((bool)model.ShowBgHub);
    }
}
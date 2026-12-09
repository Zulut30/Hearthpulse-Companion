using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// The kept Battlegrounds logs (16 games, 2026-12-05..08) open each game with up to a second in which the game has
/// neither a hero nor the hero offer: the strip, the lobby panel and the leaderboard hover wait for the hero.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class OverlayBgGameStartTests
{
    private static BattlegroundsView View(string? hero, bool picking) =>
        new(0, 1, 6, hero, 30, 0, 0, false, false, picking,
            picking ? [new BgHeroOption("TB_BaconShop_HERO_14", "Hero", 10, null, new HeroMeta(4.0, 4.0, 0.2, 0, "B"))] : [], [], false, [], [], [], [], null, 0, [], []);

    private static OverlayViewModel Shown(BattlegroundsView view)
    {
        var model = new OverlayViewModel();
        model.Update(LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = view },
            CardDb.Empty, new AppSettings(), null);
        return model;
    }

    [Fact]
    public void Before_the_hero_offer_no_battlegrounds_panel_shows()
    {
        var start = Shown(View(null, picking: false));
        Assert.Equal((false, false, false, false), (start.ShowBgHub, start.ShowBgLobby, start.ShowBattlegrounds, start.ShowHeroPick));

        var picking = Shown(View(null, picking: true));
        Assert.Equal((false, false, false, true), (picking.ShowBgHub, picking.ShowBgLobby, picking.ShowBattlegrounds, picking.ShowHeroPick));

        var playing = Shown(View("TB_BaconShop_HERO_14", picking: false));
        Assert.Equal((true, true, true, false), (playing.ShowBgHub, playing.ShowBgLobby, playing.ShowBattlegrounds, playing.ShowHeroPick));
    }
}

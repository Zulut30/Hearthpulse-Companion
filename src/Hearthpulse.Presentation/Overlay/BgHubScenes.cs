using System.Globalization;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// Made-up Battlegrounds moments for the render scenes of the tab strip and the lobby panel (render groups <c>bghub</c>
/// and <c>bglayout</c>), the same in both renderers: a turn 9 lobby with seven named opponents (every rating status of
/// docs/bg-opponent-mmr.md when <c>mmr</c> is on), a session from 6,751 and five games. Nothing is read from a game or
/// the history.
/// </summary>
public static class BgHubScenes
{
    private static readonly (string Hero, string Name, BgOpponentMmr Mmr)[] Players =
    [
        ("TB_BaconShop_HERO_08", "Kelthorn", new BgOpponentMmr(BgMmrStatus.Found, 12480) { Floor = 8000 }),
        ("TB_BaconShop_HERO_11", "Аметистовый_Странник", new BgOpponentMmr(BgMmrStatus.Found, 9031) { Floor = 8000 }),
        ("TB_BaconShop_HERO_14", "Bramble", new BgOpponentMmr(BgMmrStatus.BelowThreshold, null) { Floor = 8000 }),
        ("TB_BaconShop_HERO_17", "Zarya", new BgOpponentMmr(BgMmrStatus.Ambiguous, null) { Floor = 8000 }),
        ("TB_BaconShop_HERO_90", "Mossweaver", new BgOpponentMmr(BgMmrStatus.Loading, null)),
        ("TB_BaconShop_HERO_22", "Ignis", new BgOpponentMmr(BgMmrStatus.Unknown, null)),
        ("TB_BaconShop_HERO_23", string.Empty, new BgOpponentMmr(BgMmrStatus.Unknown, null)),
    ];

    /// <summary>
    /// The moment: tier 4 of 6, five confirmed tribes (or, with <paramref name="confirmed"/> false, two seen in the
    /// tavern), the player third. With <paramref name="mmr"/> the opponents carry names and ratings, as the session gives
    /// them while the opponents' MMR setting is on; with <paramref name="timewarp"/> the mode has Timewarped cards.
    /// </summary>
    public static LiveSnapshot Lobby(CardDb cards, bool mmr, bool confirmed = true, BgTimewarpView? timewarp = null)
    {
        var opponents = Players.Select((p, i) =>
        {
            var place = i < 2 ? i + 1 : i + 2;
            var opponent = new BgOpponent(i + 2, p.Hero, cards.NameOf(p.Hero), place > 6 ? 0 : 30 - (place * 3), 0, 2 + (i % 4), place, place > 6, 0, [], 0, null, 0, place == 1);
            return mmr ? opponent with { PlayerName = p.Name.Length > 0 ? p.Name : null, Mmr = p.Mmr } : opponent;
        }).ToList();
        IReadOnlyList<string> races = confirmed ? ["QUILBOAR", "MURLOC", "UNDEAD", "DEMON", "ELEMENTAL"] : ["MURLOC", "DEMON"];
        var view = new BattlegroundsView(9, 4, 6, "TB_BaconShop_HERO_72", 24, 3, 3, false, false, false, [], races, confirmed, opponents, [], [], [], null, 0, [], [])
        {
            Strategies = BgStrategiesScene.For(races, cards),
            Timewarp = timewarp,
        };
        return LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS",
            Rating = new BattlegroundsRating(6779, 5210),
            Session = new SessionSummary(6751, 6779, 3, [4, 1, 6], 1, 2),
            Battlegrounds = view,
        };
    }

    /// <summary>The lobby in combat with the odds and the counters of <see cref="CrowdedScene"/>.</summary>
    public static LiveSnapshot Crowded(CardDb cards) => Lobby(cards, mmr: false) is { Battlegrounds: { } view } moment
        ? moment with { Battlegrounds = CrowdedScene.With(view, cards) }
        : LiveSnapshot.Empty;

    /// <summary>Five made-up Solo games, newest first, and one Duos game the Solo list leaves out.</summary>
    public static IReadOnlyList<GameRecord> Games()
    {
        (string Hero, int Place, int Before, int After)[] games =
        [
            ("TB_BaconShop_HERO_72", 6, 6779, 6751), ("TB_BaconShop_HERO_08", 1, 6702, 6779), ("TB_BaconShop_HERO_17", 4, 6690, 6702),
            ("TB_BaconShop_HERO_22", 8, 6754, 6690), ("TB_BaconShop_HERO_11", 2, 6702, 6754),
        ];
        var start = new DateTime(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);
        return
        [
            new GameRecord { Key = "scene-duos", Mode = "Duos", HeroCardId = "TB_BaconShop_HERO_14", Placement = 1, StartedAt = start.AddHours(1) },
            .. games.Select((g, i) => new GameRecord
            {
                Key = "scene-" + i.ToString(CultureInfo.InvariantCulture), Mode = "Battlegrounds", HeroCardId = g.Hero, Placement = g.Place, RatingBefore = g.Before, RatingAfter = g.After,
                StartedAt = start.AddMinutes(-25 * i),
            }),
        ];
    }
}

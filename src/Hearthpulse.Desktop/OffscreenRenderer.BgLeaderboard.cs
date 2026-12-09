using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render-check scenes of the leaderboard badges and the opponent popup (render group <c>bgleaderboard</c>, task
/// TASK-2026-12-02 AC2 and AC8) on a made-up lobby: <c>overlay-bg-badges</c> and <c>-bg-badges-duos</c> (the tier shield of
/// every player still in, the player's own too, a tribe medallion where a fight showed one, faded for a board seen three
/// turns ago, nothing for a player out or without a tier), <c>overlay-lobby-popup</c> (a board of seven tokens, one per
/// keyword effect, Windfury beside Mega-Windfury on a golden minion) and <c>-lobby-popup-old</c> (a board seen four
/// turns ago with Poisonous and Stealth, low health) and <c>-lobby-popup-stats</c> (fifth place's board of every effect,
/// golden minions and stats from 1/1 to 2147483647: the badges' short numbers and the row's geometry), <c>-lobby-popup-effects</c>
/// and <c>-effects-2</c> (one minion eleven times: no effect, then each effect alone, golden, golden with Divine Shield).
/// The popup frames come with a crop of the popup at 1x. Same scenes as the WPF ones.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgLeaderboardAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        var badgesOn = settings.ShowBgLeaderboardBadges;
        settings.ShowBgLeaderboardBadges = true;
        try
        {
            foreach (var (name, duos) in new[] { ("overlay-bg-badges", false), ("overlay-bg-badges-duos", true) })
            {
                host.Overlay.Update(LeaderboardSnapshot(host.Cards, duos), host.Cards, settings, null);
                overlayView.Fit(1920, 1080);
                overlayView.ShowLeaderboardSlot(0);
                await Save(overlay, Path.Combine(folder, name + ".png"));
            }

            foreach (var (name, place, fifth) in new[]
                     {
                         ("overlay-lobby-popup", 1, PopupBoard.Mixed), ("overlay-lobby-popup-old", 2, PopupBoard.Mixed), ("overlay-lobby-popup-stats", 5, PopupBoard.Huge),
                         ("overlay-lobby-popup-effects", 5, PopupBoard.Effects), ("overlay-lobby-popup-effects-2", 5, PopupBoard.Effects2),
                     })
            {
                // The popup rebuilds only when what it shows changes: a board of the same size at the same place would stay.
                overlayView.ShowLeaderboardSlot(0);
                host.Overlay.Update(LeaderboardSnapshot(host.Cards, duos: false, fifth), host.Cards, settings, null);
                overlayView.Fit(1920, 1080);
                overlayView.ShowLeaderboardSlot(place);
                await Save(overlay, Path.Combine(folder, name + ".png"));
                if (overlayView.GetVisualDescendants().OfType<LobbyPopupPanel>().FirstOrDefault() is { } popup)
                {
                    SaveCrop(overlay, popup, Path.Combine(folder, name + "-panel.png"));
                }
            }

            overlayView.ShowLeaderboardSlot(0);
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the leaderboard badges failed", ex);
        }
        finally
        {
            settings.ShowBgLeaderboardBadges = badgesOn;
        }
    }

    /// <summary>
    /// The made-up lobby on turn 9: the player third with three quilboar; first place's board seen last turn with every
    /// keyword effect but Stealth, Windfury beside a golden Mega-Windfury (quilboar, three of seven); second place's murlocs
    /// seen on turn 5 (Taunt, Poisonous, Stealth); fourth place never fought, fifth a board of no shared tribe, sixth with
    /// no tier read yet, two players out. <paramref name="fifth"/>: fifth place's board, by default three minions of no shared
    /// tribe.
    /// </summary>
    private static LiveSnapshot LeaderboardSnapshot(CardDb cards, bool duos, PopupBoard fifth = PopupBoard.Mixed)
    {
        BgMinion M(string id, int attack, int health, int tier, params string[] keywords) => new(id, cards.NameOf(id), attack, health, false, tier, keywords);

        BgOpponent Opponent(int id, string hero, int health, int armor, int tier, int place, bool dead, IReadOnlyList<BgMinion> board, int seen, string? result, int damage) =>
            new(id, hero, cards.NameOf(hero), health, armor, tier, place, dead, 0, board, seen, result, damage, IsNextOpponent: place == 1);

        IReadOnlyList<BgMinion> keywords =
        [
            M("BG21_004", 4, 6, 5, "TAUNT"),
            M("BG28_583", 4, 6, 4, "DIVINE_SHIELD"),
            M("BG20_104", 2, 7, 4, "WINDFURY"),
            M("BG20_104", 4, 14, 4, "WINDFURY", "MEGA_WINDFURY") with { Golden = true },
            M("BG25_009", 8, 1, 5, "REBORN"),
            M("BG33_318", 1, 10, 5, "VENOMOUS"),
            M("BG26_175", 8, 8, 6, "TAUNT", "DIVINE_SHIELD", "REBORN"),
        ];
        IReadOnlyList<BgMinion> murlocs = [M("BG29_300", 2, 6, 2, "TAUNT"), M("BG33_318", 1, 10, 5, "POISONOUS"), M("BG29_300", 2, 6, 2, "STEALTH")];
        IReadOnlyList<BgMinion> mixed = [M("BG21_004", 4, 6, 5), M("BG28_583", 4, 6, 4), M("BG25_009", 8, 1, 5)];
        IReadOnlyList<BgMinion> huge =
        [
            M("BG21_004", 1, 1, 5, "TAUNT") with { Golden = true },
            M("BG28_583", 99, 99, 4, "DIVINE_SHIELD", "POISONOUS"),
            M("BG20_104", 9999, 9999, 4, "WINDFURY", "REBORN", "VENOMOUS"),
            M("BG20_104", 12345, 67890, 4, "MEGA_WINDFURY", "STEALTH") with { Golden = true },
            M("BG25_009", 1234567, int.MaxValue, 5, "TAUNT", "DIVINE_SHIELD", "REBORN", "POISONOUS", "WINDFURY"),
            M("BG33_318", 99999, 999999, 5, "TAUNT", "STEALTH", "VENOMOUS"),
            M("BG26_175", int.MaxValue, 1000000, 6, "TAUNT", "DIVINE_SHIELD", "REBORN", "MEGA_WINDFURY", "POISONOUS", "STEALTH") with { Golden = true },
        ];
        // One minion eleven times for the effects side by side: none, each keyword alone, golden, golden with Divine Shield.
        BgMinion[] effects =
        [
            M("BG20_104", 4, 6, 4), M("BG20_104", 4, 6, 4, "TAUNT"), M("BG20_104", 4, 6, 4, "DIVINE_SHIELD"), M("BG20_104", 4, 6, 4, "WINDFURY"),
            M("BG20_104", 4, 6, 4, "WINDFURY", "MEGA_WINDFURY"), M("BG20_104", 4, 6, 4, "REBORN"), M("BG20_104", 4, 6, 4, "POISONOUS"),
            M("BG20_104", 4, 6, 4, "VENOMOUS"), M("BG20_104", 4, 6, 4, "STEALTH"), M("BG20_104", 8, 12, 4) with { Golden = true },
            M("BG20_104", 8, 12, 4, "DIVINE_SHIELD") with { Golden = true },
        ];
        IReadOnlyList<BgMinion> mine = [M("BG28_583", 4, 6, 4), M("BG20_104", 2, 7, 4), M("BG20_104", 2, 7, 4), M("BG25_016", 3, 4, 4)];

        var view = new BattlegroundsView(9, 4, 6, "TB_BaconShop_HERO_72", 24, 3, 3, duos, false, false, [], ["QUILBOAR", "MURLOC", "UNDEAD", "DEMON", "ELEMENTAL"], true,
            [
                Opponent(2, "TB_BaconShop_HERO_08", 31, 6, 5, 1, false, keywords, 8, "Win", 6),
                Opponent(3, "TB_BaconShop_HERO_11", 8, 0, 4, 2, false, murlocs, 5, "Loss", 9),
                Opponent(4, "TB_BaconShop_HERO_14", 22, 0, 4, 4, false, [], 0, null, 0),
                Opponent(5, "TB_BaconShop_HERO_17", 18, 2, 3, 5, false, fifth switch { PopupBoard.Huge => huge, PopupBoard.Effects => effects[..7], PopupBoard.Effects2 => effects[7..], _ => mixed }, 7, "Tie", 0),
                Opponent(6, "TB_BaconShop_HERO_90", 15, 0, 0, 6, false, [], 0, null, 0),
                Opponent(7, "TB_BaconShop_HERO_22", 0, 0, 3, 7, true, [], 0, null, 0),
                Opponent(8, "TB_BaconShop_HERO_23", 0, 0, 2, 8, true, [], 0, null, 0),
            ],
            [new(4, 3, "TB_BaconShop_HERO_11", "Loss", 9, 0), new(5, 3, "TB_BaconShop_HERO_11", "Loss", 7, 0), new(6, 2, "TB_BaconShop_HERO_08", "Loss", 8, 0),
                new(7, 5, "TB_BaconShop_HERO_17", "Tie", 0, 0), new(8, 2, "TB_BaconShop_HERO_08", "Win", 0, 6)],
            [], mine, null, 0, [], []);
        return LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = view };
    }
}

/// <summary>Fifth place's board in the popup scenes.</summary>
internal enum PopupBoard
{
    Mixed,
    Huge,
    Effects,
    Effects2,
}

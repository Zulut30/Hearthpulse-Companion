using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render group <c>lobbypopup</c> (TASK-2026-12-03 P5): the opponent popup over the made-up lobby of
/// <see cref="LeaderboardSnapshot"/> at overlay scale 0.7, 1.0 and 1.6, each frame with a crop of the popup at the frame's
/// own pixels: <c>overlay-popup-full</c> (seven tokens with every effect), <c>-six</c>, <c>-two</c>, <c>-out</c> (a player
/// out, seventh, with the board seen before), <c>-huge</c> (stats to int.MaxValue) and <c>-tiers</c> (tiers 1 to 7, golden
/// ones), <c>-tokens</c> (the board of AC7 of TASK-2026-12-05-bg-board-tokens), suffixed <c>-70</c>, <c>-100</c>,
/// <c>-160</c>. Same scenes as DevRender.LobbyPopup.cs.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderLobbyPopupAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        var scale = settings.OverlayScale;
        try
        {
            foreach (var (name, place, snapshot) in LobbyPopupScenes(host.Cards))
            {
                foreach (var (s, suffix) in new[] { (0.7, "70"), (1.0, "100"), (1.6, "160") })
                {
                    settings.OverlayScale = s;
                    overlayView.ShowLeaderboardSlot(0);
                    host.Overlay.Update(snapshot, host.Cards, settings, null);
                    overlayView.Fit(1920, 1080);
                    overlayView.ShowLeaderboardSlot(place);
                    await Save(overlay, Path.Combine(folder, $"overlay-popup-{name}-{suffix}.png"));
                    if (overlayView.GetVisualDescendants().OfType<LobbyPopupPanel>().FirstOrDefault() is { } popup)
                    {
                        CropScaled(overlay, popup, OverlayViewModel.SurfaceScale(settings), Path.Combine(folder, $"overlay-popup-{name}-{suffix}-crop.png"));
                    }
                }
            }

            overlayView.ShowLeaderboardSlot(0);
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the lobby popup failed", ex);
        }
        finally
        {
            settings.OverlayScale = scale;
            overlayView.Fit(1920, 1080);
        }
    }

    /// <summary>
    /// The popup cut from the window's last frame at the overlay's scale, with a margin: the control's own size is in surface
    /// units, so it is scaled here (SaveCrop takes it as it is).
    /// </summary>
    private static void CropScaled(Window window, Control control, double surfaceScale, string path)
    {
        const int pad = 12;
        if (window.CaptureRenderedFrame() is not { } frame || control.TranslatePoint(default, window) is not { } topLeft)
        {
            return;
        }

        var scale = frame.PixelSize.Width / window.Bounds.Width;
        var box = new Rect(topLeft, control.Bounds.Size * surfaceScale);
        var source = new Rect((box.X * scale) - pad, (box.Y * scale) - pad, (box.Width * scale) + (2 * pad), (box.Height * scale) + (2 * pad))
            .Intersect(new Rect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height));
        using var crop = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)source.Width, (int)source.Height));
        using (var context = crop.CreateDrawingContext())
        {
            context.DrawImage(frame, source, new Rect(0, 0, source.Width, source.Height));
        }

        crop.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        Console.WriteLine("wrote " + path);
    }

    /// <summary>The scenes: name, the leaderboard place hovered, the lobby.</summary>
    private static IEnumerable<(string Name, int Place, LiveSnapshot Snapshot)> LobbyPopupScenes(CardDb cards)
    {
        var lobby = LeaderboardSnapshot(cards, duos: false);
        BgMinion M(string id, int attack, int health, int tier, params string[] keywords) => new(id, cards.NameOf(id), attack, health, false, tier, keywords);
        LiveSnapshot With(int place, Func<BgOpponent, BgOpponent> change)
        {
            var bg = lobby.Battlegrounds!;
            return lobby with { Battlegrounds = bg with { Opponents = bg.Opponents.Select(o => o.Place == place ? change(o) : o).ToList() } };
        }

        IReadOnlyList<BgMinion> six =
        [
            M("BG21_004", 4, 6, 5, "TAUNT"), M("BG28_583", 4, 6, 4, "DIVINE_SHIELD"), M("BG20_104", 2, 7, 4), M("BG20_104", 2, 7, 4),
            M("BG25_009", 8, 1, 5, "REBORN"), M("BG26_175", 8, 8, 6),
        ];
        yield return ("full", 1, lobby);
        yield return ("six", 5, With(5, o => o with { LastBoard = six }));
        yield return ("two", 5, With(5, o => o with { LastBoard = six.Take(2).ToList() }));
        yield return ("out", 7, With(7, o => o with { LastBoard = six.Skip(1).ToList(), LastBoardTurn = 6, LastResult = "Loss", LastDamage = 8 }));
        yield return ("huge", 5, LeaderboardSnapshot(cards, duos: false, PopupBoard.Huge));

        // Every tier shield, golden frames beside plain ones, Windfury, Mega-Windfury, Venomous and Stealth.
        IReadOnlyList<BgMinion> tiers =
        [
            M("BG20_104", 1, 1, 1, "WINDFURY"), M("BG28_583", 3, 4, 2, "VENOMOUS") with { Golden = true }, M("BG21_004", 6, 8, 3, "TAUNT"),
            M("BG25_009", 9, 3, 4, "MEGA_WINDFURY") with { Golden = true }, M("BG26_175", 12, 12, 5, "STEALTH"), M("BG22_403", 20, 31, 6, "DIVINE_SHIELD"),
            M("BG25_034", 44, 52, 7, "REBORN") with { Golden = true },
        ];
        // A board of another turn: the popup of the same player and turn with as many minions is kept from the scene before.
        yield return ("tiers", 5, With(5, o => o with { LastBoard = tiers, LastBoardTurn = o.LastBoardTurn - 1 }));

        // The tokens of TASK-2026-12-05-bg-board-tokens (AC7): buffed above the card, golden, Taunt with Divine Shield, Windfury,
        // the card's Deathrattle, attack 1383 ("1,4k"), and one as printed with no marks.
        BgMinion Printed(string id, int tier, bool golden = false) => cards.Get(id) is { } card
            ? M(id, Math.Max(card.Attack, 1), Math.Max(card.Health, 1), tier) with { Golden = golden }
            : M(id, 1, 1, tier) with { Golden = golden };
        IReadOnlyList<BgMinion> faces =
        [
            M("BGS_071", 574, 527, 3), Printed("BG25_034", 7, golden: true), Printed("BG28_583", 4) with { Keywords = ["TAUNT", "DIVINE_SHIELD"] },
            Printed("BG25_009", 5) with { Keywords = ["WINDFURY"] }, Printed("BG19_010", 4), M("BG20_104", 1_383, 7, 4), Printed("BG22_403", 6),
        ];
        yield return ("tokens", 5, With(5, o => o with { LastBoard = faces, LastBoardTurn = o.LastBoardTurn + 1 }));
    }
}

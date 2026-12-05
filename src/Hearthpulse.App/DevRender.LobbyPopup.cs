using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render group <c>lobbypopup</c> (TASK-2026-12-03 P5): the opponent popup over the made-up lobby of
/// <see cref="LeaderboardSnapshot"/> at overlay scale 0.7, 1.0 and 1.6, each frame with a crop of the popup at the frame's
/// own pixels: <c>overlay-popup-full</c> (seven tokens with every effect), <c>-six</c>, <c>-two</c>, <c>-out</c> (a player
/// out, seventh, with the board seen before), <c>-huge</c> (stats to int.MaxValue) and <c>-tiers</c> (tiers 1 to 7, golden
/// ones), <c>-tokens</c> (the board of AC7 of TASK-2026-12-05-bg-board-tokens), suffixed <c>-70</c>, <c>-100</c>,
/// <c>-160</c>. Same scenes as OffscreenRenderer.LobbyPopup.cs.
/// </summary>
public partial class App
{
    private async Task RenderLobbyPopupAsync(string folder)
    {
        var scale = _settings.OverlayScale;
        try
        {
            foreach (var (name, place, snapshot) in LobbyPopupScenes())
            {
                foreach (var (s, suffix) in new[] { (0.7, "70"), (1.0, "100"), (1.6, "160") })
                {
                    _settings.OverlayScale = s;
                    _overlayViewModel.HoverLeaderboard(0);
                    _overlayViewModel.Update(snapshot, _cards, _settings, null);
                    var path = Path.Combine(folder, $"overlay-popup-{name}-{suffix}.png");
                    await _overlay.RenderToFileAsync(path, 1920, 1080, place);
                    if (FindLogical<Overlay.LobbyPopupPanel>(_overlay) is { } popup)
                    {
                        CropPopup(path, popup, Path.Combine(folder, $"overlay-popup-{name}-{suffix}-crop.png"));
                    }
                }
            }

            _overlayViewModel.HoverLeaderboard(0);
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the lobby popup failed", ex);
        }
        finally
        {
            _settings.OverlayScale = scale;
        }
    }

    /// <summary>The scenes: name, the leaderboard place hovered, the lobby.</summary>
    private IEnumerable<(string Name, int Place, LiveSnapshot Snapshot)> LobbyPopupScenes()
    {
        var lobby = LeaderboardSnapshot(_cards, duos: false);
        BgMinion M(string id, int attack, int health, int tier, params string[] keywords) => new(id, _cards.NameOf(id), attack, health, false, tier, keywords);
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
        yield return ("huge", 5, LeaderboardSnapshot(_cards, duos: false, PopupBoard.Huge));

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
        BgMinion Printed(string id, int tier, bool golden = false) => _cards.Get(id) is { } card
            ? M(id, Math.Max(card.Attack, 1), Math.Max(card.Health, 1), tier) with { Golden = golden }
            : M(id, 1, 1, tier) with { Golden = golden };
        IReadOnlyList<BgMinion> faces =
        [
            M("BGS_071", 574, 527, 3), Printed("BG25_034", 7, golden: true), Printed("BG28_583", 4) with { Keywords = ["TAUNT", "DIVINE_SHIELD"] },
            Printed("BG25_009", 5) with { Keywords = ["WINDFURY"] }, Printed("BG19_010", 4), M("BG20_104", 1_383, 7, 4), Printed("BG22_403", 6),
        ];
        yield return ("tokens", 5, With(5, o => o with { LastBoard = faces, LastBoardTurn = o.LastBoardTurn + 1 }));
    }

    /// <summary>The popup cut from the saved frame at the frame's own pixels (what the player sees at that overlay scale), with a margin.</summary>
    private void CropPopup(string frame, FrameworkElement popup, string path)
    {
        const int pad = 12;
        var box = popup.TransformToVisual(_overlay).TransformBounds(new Rect(popup.RenderSize));
        BitmapSource image;
        using (var stream = File.OpenRead(frame))
        {
            image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }

        var x = Math.Max(0, (int)box.X - pad);
        var y = Math.Max(0, (int)box.Y - pad);
        var width = Math.Min(image.PixelWidth - x, (int)Math.Ceiling(box.Width) + (2 * pad));
        var height = Math.Min(image.PixelHeight - y, (int)Math.Ceiling(box.Height) + (2 * pad));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(image, new Int32Rect(x, y, width, height))));
        using var output = File.Create(path);
        encoder.Save(output);
    }
}

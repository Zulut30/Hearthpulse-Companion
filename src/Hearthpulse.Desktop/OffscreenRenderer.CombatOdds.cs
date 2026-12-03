using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render-check scenes of the combat odds panel (win/tie/loss, hero damage and lethal on a made-up fight; the compact
/// panel's strip with lethal both ways and with none), the counters card with its move grip on two made-up counters
/// (<c>overlay-bg-counters-grip</c>) and the Battlegrounds bar over it: five lobby tribes, four fights, then the tier 3 list
/// with its tribe filter (<c>overlay-bar-browser</c>). Then the Battlegrounds card preview (OffscreenRenderer.CardZoom.cs).
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderCombatOddsAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        try
        {
            var snapshot = LiveSnapshot.Empty with
            {
                Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = BarScene(),
            };
            host.Overlay.Update(snapshot, host.Cards, settings, null);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-odds.png"));
            // The card lives in the panel control (shared with the OBS window): its own name scope.
            if (overlayView.GetVisualDescendants().OfType<OddsPanel>().FirstOrDefault()?.FindControl<Control>("OddsCard") is { } card)
            {
                SaveCrop(overlay, card, Path.Combine(folder, "overlay-odds-panel.png"));
            }

            // The same fight resting on estimates of the opponent's hidden values: the "≈" mark at the bar's end, same card size.
            host.Overlay.Update(snapshot with { Battlegrounds = CombatOddsScene.Estimated(BarScene()) }, host.Cards, settings, null);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-odds-estimated.png"));
            if (overlayView.GetVisualDescendants().OfType<OddsPanel>().FirstOrDefault()?.FindControl<Control>("OddsCard") is { } estimated)
            {
                SaveCrop(overlay, estimated, Path.Combine(folder, "overlay-odds-estimated-panel.png"));
            }

            // The widest state: both skull chips, wide damage both ways with the cap's glyph by each, the estimate mark.
            host.Overlay.Update(snapshot with { Battlegrounds = CombatOddsScene.Estimated(BarScene()) with { CombatOdds = Widest(BarScene().CombatOdds!) with { Estimated = 3 } } },
                host.Cards, settings, null);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-odds-full.png"));
            if (overlayView.GetVisualDescendants().OfType<OddsPanel>().FirstOrDefault()?.FindControl<Control>("OddsCard") is { } full)
            {
                SaveCrop(overlay, full, Path.Combine(folder, "overlay-odds-full-panel.png"));
                // The compact panel (its tag's button): the top row, the red edge.
                if (overlayView.GetVisualDescendants().OfType<MovablePanel>().FirstOrDefault(p => p.Id == "odds") is { } odds)
                {
                    odds.ApplyLook(new PanelLook { Compact = true });
                    await Save(overlay, Path.Combine(folder, "overlay-odds-compact.png"));
                    SaveCrop(overlay, full, Path.Combine(folder, "overlay-odds-compact-panel.png"));
                    // Compact on the plain fight with no lethal either way: the damage alone on the strip.
                    host.Overlay.Update(snapshot with { Battlegrounds = BarScene() with { CombatOdds = Calm(BarScene().CombatOdds!) } }, host.Cards, settings, null);
                    overlayView.Fit(1920, 1080);
                    await Save(overlay, Path.Combine(folder, "overlay-odds-compact-calm.png"));
                    SaveCrop(overlay, full, Path.Combine(folder, "overlay-odds-compact-calm-panel.png"));
                    odds.ApplyLook(null);
                }
            }

            // The counters card between fights on made-up counters, for its move grip (AC14).
            host.Overlay.Update(snapshot with { Battlegrounds = BarScene() with { InCombat = false, CombatOdds = null, Counters = GripCounters(host.Cards) } }, host.Cards, settings, null);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bg-counters-grip.png"));
            if (overlayView.FindControl<Control>("BgCountersGrip") is { Parent: Control { Parent: Control counters } })
            {
                SaveCrop(overlay, counters, Path.Combine(folder, "overlay-bg-counters-grip-panel.png"));
            }

            // The bar between fights with the tier 3 list open and one tribe chosen in its head.
            host.Overlay.Update(snapshot with { Battlegrounds = BarScene() with { InCombat = false, CombatOdds = null } }, host.Cards, settings, null);
            host.Overlay.SelectTier.Execute(3);
            host.Overlay.SelectTribe.Execute("MECHANICAL");
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bar-browser.png"));
            host.Overlay.CloseBrowser.Execute(null);

            await RenderCardZoomAsync(folder, host, settings, overlay, overlayView, snapshot with { Battlegrounds = BarScene() });
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the combat odds failed", ex);
        }
    }

    /// <summary>
    /// The odds with everything shown: a kill chance, a lethal risk, two-digit damage ranges, one unsimulated effect. The
    /// ranges end on the scene's hero damage cap (15), as the game cuts them (O-24).
    /// </summary>
    private static Core.Battlegrounds.CombatOdds Widest(Core.Battlegrounds.CombatOdds odds) => odds with
    {
        Unsimulated = 1,
        LethalDealt = 0.197,
        LethalTaken = 0.311,
        DamageDealt = new Core.Battlegrounds.DamageSpread(13, 10, 15, 15, [1]),
        DamageTaken = new Core.Battlegrounds.DamageSpread(14, 12, 15, 15, [1]),
    };

    /// <summary>The odds with no lethal either way, the damage left as simulated.</summary>
    private static Core.Battlegrounds.CombatOdds Calm(Core.Battlegrounds.CombatOdds odds) => odds with { LethalDealt = null, LethalTaken = null };

    /// <summary>Two made-up Battlegrounds counters, named after their cards, both shown in the Auto mode.</summary>
    private static List<Core.Tracking.Counters.CounterView> GripCounters(Core.Cards.CardDb cards) =>
    [
        new("bg-blood-gem", cards.NameOf("BG23_017"), "+3/+2", null, false, "BG23_017", string.Empty, [], true),
        new("bg-tavern-spells", cards.NameOf("BG30_123"), "7", null, false, "BG30_123", string.Empty, [], true),
        // The owner's empty circle (TASK-2026-12-03 P1): the counter no card names shows Bob; art that never arrives, the counter mark.
        new("bg-random-tavern", Loc.T("Core.Counter.bg-random-tavern.Title"), "+4/+4", null, false, "TB_BaconShopBob", string.Empty, [], true),
        new("bg-undead", Loc.T("Core.Counter.bg-undead.Title"), "+5", null, false, "BG34_854pe", string.Empty, [], true),
    ];

    /// <summary>The made-up fight on turn 11 at tavern tier 5, with five lobby tribes and four fights behind it.</summary>
    private static BattlegroundsView BarScene() => CombatOddsScene.Synthetic() with
    {
        Turn = 11,
        TechLevel = 5,
        Races = ["ABERRATION", "MECHANICAL", "ELEMENTAL", "QUILBOAR", "UNDEAD"],
        RacesConfirmed = true,
        Combats = [new(7, 2, "TB_BaconShop_HERO_08", "Win", 0, 6), new(8, 3, "TB_BaconShop_HERO_11", "Loss", 9, 0), new(9, 4, "TB_BaconShop_HERO_14", "Tie", 0, 0), new(10, 5, "TB_BaconShop_HERO_17", "Win", 0, 4)],
    };
}

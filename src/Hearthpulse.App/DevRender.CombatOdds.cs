using System.IO;
using System.Windows;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render-check scenes of the combat odds panel (win/tie/loss, hero damage and lethal on a made-up fight; the compact
/// panel's strip with lethal both ways and with none), the counters card with its move grip on two made-up counters
/// (<c>overlay-bg-counters-grip</c>) and the Battlegrounds bar over it: five lobby tribes, four fights, then the tier 3 list
/// with its tribe filter (<c>overlay-bar-browser</c>). Then the Battlegrounds card preview (DevRender.CardZoom.cs).
/// </summary>
public partial class App
{
    private async Task RenderCombatOddsAsync(string folder)
    {
        try
        {
            var snapshot = LiveSnapshot.Empty with
            {
                Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = BarScene(),
            };
            _overlayViewModel.Update(snapshot, _cards, _settings, null);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-odds.png"), 1920, 1080, 0);
            // The card lives in the panel control (shared with the OBS window): its own name scope.
            if (FindLogical<Overlay.OddsPanel>(_overlay)?.FindName("OddsCard") is FrameworkElement card)
            {
                SaveScaled(card, Path.Combine(folder, "overlay-odds-panel.png"));
            }

            // The same fight resting on estimates of the opponent's hidden values: the "≈" mark at the bar's end, same card size.
            _overlayViewModel.Update(snapshot with { Battlegrounds = CombatOddsScene.Estimated(BarScene()) }, _cards, _settings, null);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-odds-estimated.png"), 1920, 1080, 0);
            if (FindLogical<Overlay.OddsPanel>(_overlay)?.FindName("OddsCard") is FrameworkElement estimated)
            {
                SaveScaled(estimated, Path.Combine(folder, "overlay-odds-estimated-panel.png"));
            }

            // The widest state: both skull chips, wide damage both ways with the cap's glyph by each, the estimate mark.
            _overlayViewModel.Update(snapshot with { Battlegrounds = CombatOddsScene.Estimated(BarScene()) with { CombatOdds = Widest(BarScene().CombatOdds!) with { Estimated = 3 } } },
                _cards, _settings, null);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-odds-full.png"), 1920, 1080, 0);
            if (FindLogical<Overlay.OddsPanel>(_overlay)?.FindName("OddsCard") is FrameworkElement full)
            {
                SaveScaled(full, Path.Combine(folder, "overlay-odds-full-panel.png"));
                // The compact panel (its tag's button): the top row, the red edge. Through the settings: the frame applies the
                // saved looks again when it lays the overlay out.
                var saved = _settings.PanelLooks.GetValueOrDefault("odds");
                _settings.PanelLooks["odds"] = new PanelLook { Compact = true };
                try
                {
                    await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-odds-compact.png"), 1920, 1080, 0);
                    SaveScaled(full, Path.Combine(folder, "overlay-odds-compact-panel.png"));
                    // Compact on the plain fight with no lethal either way: the damage alone on the strip.
                    _overlayViewModel.Update(snapshot with { Battlegrounds = BarScene() with { CombatOdds = Calm(BarScene().CombatOdds!) } }, _cards, _settings, null);
                    await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-odds-compact-calm.png"), 1920, 1080, 0);
                    SaveScaled(full, Path.Combine(folder, "overlay-odds-compact-calm-panel.png"));
                }
                finally
                {
                    if (saved is null)
                    {
                        _settings.PanelLooks.Remove("odds");
                    }
                    else
                    {
                        _settings.PanelLooks["odds"] = saved;
                    }
                }
            }

            // The counters card between fights on made-up counters, for its move grip (AC14).
            _overlayViewModel.Update(snapshot with { Battlegrounds = BarScene() with { InCombat = false, CombatOdds = null, Counters = GripCounters(_cards) } }, _cards, _settings, null);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bg-counters-grip.png"), 1920, 1080, 0);
            if (_overlay.FindName("BgCountersGrip") is FrameworkElement { Parent: FrameworkElement { Parent: FrameworkElement counters } })
            {
                SaveScaled(counters, Path.Combine(folder, "overlay-bg-counters-grip-panel.png"));
            }

            // The bar between fights with the tier 3 list open and one tribe chosen in its head.
            _overlayViewModel.Update(snapshot with { Battlegrounds = BarScene() with { InCombat = false, CombatOdds = null } }, _cards, _settings, null);
            _overlayViewModel.SelectTier.Execute(3);
            _overlayViewModel.SelectTribe.Execute("MECHANICAL");
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bar-browser.png"), 1920, 1080, 0);
            _overlayViewModel.CloseBrowser.Execute(null);

            await RenderCardZoomAsync(folder, snapshot with { Battlegrounds = BarScene() });
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the combat odds failed", ex);
        }
    }

    /// <summary>The made-up fight on turn 11 at tavern tier 5, with five lobby tribes and four fights behind it.</summary>
    private static Core.Tracking.BattlegroundsView BarScene() => CombatOddsScene.Synthetic() with
    {
        Turn = 11,
        TechLevel = 5,
        Races = ["ABERRATION", "MECHANICAL", "ELEMENTAL", "QUILBOAR", "UNDEAD"],
        RacesConfirmed = true,
        Combats = [new(7, 2, "TB_BaconShop_HERO_08", "Win", 0, 6), new(8, 3, "TB_BaconShop_HERO_11", "Loss", 9, 0), new(9, 4, "TB_BaconShop_HERO_14", "Tie", 0, 0), new(10, 5, "TB_BaconShop_HERO_17", "Win", 0, 4)],
    };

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

    /// <summary>The first <typeparamref name="T"/> in the logical tree under <paramref name="root"/>.</summary>
    private static T? FindLogical<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T found)
            {
                return found;
            }

            if (FindLogical<T>(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}

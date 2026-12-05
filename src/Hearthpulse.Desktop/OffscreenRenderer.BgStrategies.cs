using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render group <c>bgstrategies</c> on a made-up lobby (<see cref="BgStrategiesScene"/>), each at overlay scale 0.7, 1.0
/// and 1.6 (suffix <c>-07</c>, <c>-10</c>, <c>-16</c>): <c>overlay-strategies</c> (the strategy tier list alone, as the
/// hub's tab holds it, comps this lobby cannot build left out), <c>-strategies-pinned</c> (an elemental strategy and an
/// undead one this lobby cannot build pinned), <c>-strategies-open</c> (the elemental strategy's page in place of the
/// list: how to play, when to commit, its cards by tavern tier with core and support told apart),
/// <c>-strategies-open-blocked</c> (the pinned undead strategy's page: the reason, no description, core cards without
/// role labels), <c>-strategies-empty</c> / <c>-strategies-duos</c> (no list: not loaded, Duos) and
/// <c>overlay-shop-strategy</c> (the tavern row with the pinned strategy's
/// minions in corner brackets next to the triples' gold frames). Same frames as the WPF renderer.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgStrategiesAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        var pins = settings.PinnedBgStrategies;
        var scale = settings.OverlayScale;
        var hints = settings.PickHints;
        try
        {
            var snapshot = LiveSnapshot.Empty with
            {
                Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = BgStrategiesScene.Game(host.Cards),
            };
            settings.PickHints = PickHints.StatsOnly;
            foreach (var zoom in new[] { 0.7, 1.0, 1.6 })
            {
                var suffix = "-" + ((int)Math.Round(zoom * 10)).ToString("00", CultureInfo.InvariantCulture);
                settings.OverlayScale = zoom;
                foreach (var (name, pinned) in new (string, string[])[]
                         {
                             ("overlay-strategies", []),
                             ("overlay-strategies-pinned", [BgStrategiesScene.Elementals, BgStrategiesScene.Undead]),
                         })
                {
                    settings.PinnedBgStrategies = [.. pinned];
                    host.Overlay.Update(snapshot, host.Cards, settings, null);
                    await SaveStrategiesAsync(host, zoom, Path.Combine(folder, name + suffix + ".png"));
                }

                settings.PinnedBgStrategies = [];
                host.Overlay.Update(snapshot, host.Cards, settings, null);
                host.Overlay.OpenStrategy.Execute(BgStrategiesScene.Elementals);
                await SaveStrategiesAsync(host, zoom, Path.Combine(folder, "overlay-strategies-open" + suffix + ".png"));
                host.Overlay.CloseStrategy.Execute(null);

                settings.PinnedBgStrategies = [BgStrategiesScene.Undead];
                host.Overlay.Update(snapshot, host.Cards, settings, null);
                host.Overlay.OpenStrategy.Execute(BgStrategiesScene.Undead);
                await SaveStrategiesAsync(host, zoom, Path.Combine(folder, "overlay-strategies-open-blocked" + suffix + ".png"));
                host.Overlay.CloseStrategy.Execute(null);

                foreach (var (name, duos) in new[] { ("overlay-strategies-empty", false), ("overlay-strategies-duos", true) })
                {
                    host.Overlay.Update(snapshot with { Battlegrounds = BgStrategiesScene.Empty(host.Cards, duos) }, host.Cards, settings, null);
                    await SaveStrategiesAsync(host, zoom, Path.Combine(folder, name + suffix + ".png"));
                }

                settings.PinnedBgStrategies = [BgStrategiesScene.Elementals];
                host.Overlay.Update(snapshot, host.Cards, settings, null);
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, "overlay-shop-strategy" + suffix + ".png"));
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the strategy tier list failed", ex);
        }
        finally
        {
            settings.PinnedBgStrategies = pins;
            settings.OverlayScale = scale;
            settings.PickHints = hints;
        }
    }

    /// <summary>The panel alone on the overlay's solid fill, at the overlay scale, in a window of its own.</summary>
    private static async Task SaveStrategiesAsync(AppHost host, double zoom, string path)
    {
        var card = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(zoom, zoom),
            Child = new Border
            {
                Width = 274,
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = ThemeBrushes.Get("OverlayPanelSolid"),
                BorderBrush = ThemeBrushes.Get("OverlayBorder"),
                Child = new BgStrategiesPanel(),
            },
        };
        var window = new Window { SizeToContent = SizeToContent.WidthAndHeight, Content = card, DataContext = host.Overlay, Background = ThemeBrushes.Get("Bg") };
        window.Show();
        try
        {
            await Save(window, path);
        }
        finally
        {
            window.Close();
        }
    }
}

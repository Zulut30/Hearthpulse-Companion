using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render group <c>bgstrategies</c> on a made-up lobby (<see cref="BgStrategiesScene"/>), each at overlay scale 0.7, 1.0
/// and 1.6 (suffix <c>-07</c>, <c>-10</c>, <c>-16</c>): <c>overlay-strategies</c> (the strategy tier list alone, as the
/// hub's tab holds it, comps this lobby cannot build left out), <c>-strategies-pinned</c> (an elemental strategy and an
/// undead one this lobby cannot build pinned), <c>-strategies-open</c> (the elemental strategy's page in place of the
/// list: how to play, when to commit, its cards by tavern tier with core and support told apart),
/// <c>-strategies-open-blocked</c> (the pinned undead strategy's page: the reason, no description, core cards without
/// role labels), <c>-strategies-empty</c> / <c>-strategies-duos</c> (no list: not loaded, Duos) and
/// <c>overlay-shop-strategy</c> (the tavern row with the pinned strategy's
/// minions in corner brackets next to the triples' gold frames). Same frames as the Avalonia renderer.
/// </summary>
public partial class App
{
    private async Task RenderBgStrategiesAsync(string folder)
    {
        var pins = _settings.PinnedBgStrategies;
        var scale = _settings.OverlayScale;
        var hints = _settings.PickHints;
        try
        {
            var snapshot = LiveSnapshot.Empty with
            {
                Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = BgStrategiesScene.Game(_cards),
            };
            _settings.PickHints = PickHints.StatsOnly;
            foreach (var zoom in new[] { 0.7, 1.0, 1.6 })
            {
                var suffix = "-" + ((int)Math.Round(zoom * 10)).ToString("00", CultureInfo.InvariantCulture);
                _settings.OverlayScale = zoom;
                foreach (var (name, pinned) in new (string, string[])[]
                         {
                             ("overlay-strategies", []),
                             ("overlay-strategies-pinned", [BgStrategiesScene.Elementals, BgStrategiesScene.Undead]),
                         })
                {
                    _settings.PinnedBgStrategies = [.. pinned];
                    _overlayViewModel.Update(snapshot, _cards, _settings, null);
                    await SaveStrategiesAsync(zoom, Path.Combine(folder, name + suffix + ".png"));
                }

                _settings.PinnedBgStrategies = [];
                _overlayViewModel.Update(snapshot, _cards, _settings, null);
                _overlayViewModel.OpenStrategy.Execute(BgStrategiesScene.Elementals);
                await SaveStrategiesAsync(zoom, Path.Combine(folder, "overlay-strategies-open" + suffix + ".png"));
                _overlayViewModel.CloseStrategy.Execute(null);

                _settings.PinnedBgStrategies = [BgStrategiesScene.Undead];
                _overlayViewModel.Update(snapshot, _cards, _settings, null);
                _overlayViewModel.OpenStrategy.Execute(BgStrategiesScene.Undead);
                await SaveStrategiesAsync(zoom, Path.Combine(folder, "overlay-strategies-open-blocked" + suffix + ".png"));
                _overlayViewModel.CloseStrategy.Execute(null);

                foreach (var (name, duos) in new[] { ("overlay-strategies-empty", false), ("overlay-strategies-duos", true) })
                {
                    _overlayViewModel.Update(snapshot with { Battlegrounds = BgStrategiesScene.Empty(_cards, duos) }, _cards, _settings, null);
                    await SaveStrategiesAsync(zoom, Path.Combine(folder, name + suffix + ".png"));
                }

                _settings.PinnedBgStrategies = [BgStrategiesScene.Elementals];
                _overlayViewModel.Update(snapshot, _cards, _settings, null);
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-shop-strategy" + suffix + ".png"), 1920, 1080, 0);
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the strategy tier list failed", ex);
        }
        finally
        {
            _settings.PinnedBgStrategies = pins;
            _settings.OverlayScale = scale;
            _settings.PickHints = hints;
        }
    }

    /// <summary>The panel alone on the overlay's solid fill, at the overlay scale, in a window of its own off the screen.</summary>
    private async Task SaveStrategiesAsync(double zoom, string path)
    {
        var card = new Border
        {
            Width = 272,
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = (Brush)FindResource("OverlayPanelSolid"),
            BorderBrush = (Brush)FindResource("OverlayBorder"),
            Child = new BgStrategiesPanel(),
            LayoutTransform = new ScaleTransform(zoom, zoom),
        };
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Left = -20000,
            Top = -20000,
            SizeToContent = SizeToContent.WidthAndHeight,
            DataContext = _overlayViewModel,
            Content = new Grid { Children = { card } },
        };
        window.Show();
        await Task.Delay(2500);
        window.UpdateLayout();
        Save((FrameworkElement)window.Content, path);
        window.Close();
    }
}

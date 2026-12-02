using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// <c>--render-ui</c> (group <c>odds</c>): the Battlegrounds card preview from its 512 px render.
/// <c>overlay-card-preview-bg.png</c> is the overlay with the preview of a minion from the bar's tier 3 list;
/// <c>overlay-card-preview-bg-2x.png</c> a tier 3 minion at twice its size, as a 4K screen draws it: left the 236-wide
/// preview from the 256 px picture it had before, right the 280-wide one from the 512 px render. Art from the network or
/// the data copy's cache.
/// </summary>
public partial class App
{
    private async Task RenderCardZoomAsync(string folder, LiveSnapshot snapshot)
    {
        if ((_cards.BattlegroundsMinions.FirstOrDefault(c => c.TechLevel == 3) ?? _cards.BattlegroundsMinions.FirstOrDefault()) is not { } minion)
        {
            Diag.Info("Render: no Battlegrounds minions in the card data, the card preview scenes are skipped");
            return;
        }

        // Both pictures in memory first: the preview and the images below draw them at once.
        await CardArt.GetZoomAsync(minion.Id);
        await CardArt.GetAsync(ArtKind.BattlegroundsCard, minion.Id);
        SaveZoomPair(minion.Id, Path.Combine(folder, "overlay-card-preview-bg-2x.png"));

        _overlayViewModel.Update(snapshot with { Battlegrounds = snapshot.Battlegrounds! with { InCombat = false, CombatOdds = null } }, _cards, _settings, null);
        _overlayViewModel.SelectTier.Execute(3);
        try
        {
            _overlay.UpdateLayout();
            if (_overlay.PreviewHost.ShowFirst(_overlay, CardPreview.GetBattlegrounds))
            {
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-card-preview-bg.png"), 1920, 1080, 0);
            }
            else
            {
                Diag.Info("Render: no Battlegrounds card with a preview in the overlay, overlay-card-preview-bg skipped");
            }
        }
        finally
        {
            _overlay.PreviewHost.Hide();
            _overlayViewModel.CloseBrowser.Execute(null);
        }
    }

    /// <summary>The old preview (256 px picture at 236) beside the new one (512 px render at 280), drawn at twice the size.</summary>
    private static void SaveZoomPair(string cardId, string path)
    {
        const double scale = 2;
        var before = new Image { Width = CardPreviewLayout.CardWidth, Height = CardPreviewLayout.CardHeight, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
        var after = new Image
        {
            Width = CardPreviewLayout.BattlegroundsCardWidth, Height = CardPreviewLayout.BattlegroundsCardHeight, Stretch = Stretch.Uniform, Margin = new Thickness(24, 0, 0, 0),
        };
        CardArt.SetBattlegroundsCard(before, cardId);
        CardArt.SetBattlegroundsZoom(after, cardId);
        var pair = new Border { Padding = new Thickness(12), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { before, after } } };
        pair.SetResourceReference(Border.BackgroundProperty, "Bg");
        pair.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        pair.Arrange(new Rect(pair.DesiredSize));
        pair.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(pair.ActualWidth * scale), (int)Math.Ceiling(pair.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(pair);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}

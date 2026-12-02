using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// <c>--render-ui</c> (group <c>odds</c>): the Battlegrounds card preview from its 512 px render.
/// <c>overlay-card-preview-bg.png</c> is the overlay with the preview of a minion from the bar's tier 3 list;
/// <c>overlay-card-preview-bg-2x.png</c> a tier 3 minion at twice its size, as a 4K screen draws it: left the 236-wide
/// preview from the 256 px picture it had before, right the 280-wide one from the 512 px render. Art from the network or
/// the data copy's cache.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderCardZoomAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView, LiveSnapshot snapshot)
    {
        if ((host.Cards.BattlegroundsMinions.FirstOrDefault(c => c.TechLevel == 3) ?? host.Cards.BattlegroundsMinions.FirstOrDefault()) is not { } minion)
        {
            Console.WriteLine("overlay-card-preview-bg: no Battlegrounds minions in the card data, skipped");
            return;
        }

        // Both pictures in memory first: the preview and the images below draw them at once.
        await CardArt.GetZoomAsync(minion.Id);
        await CardArt.GetAsync(ArtKind.BattlegroundsCard, minion.Id);
        await SaveZoomPairAsync(minion.Id, Path.Combine(folder, "overlay-card-preview-bg-2x.png"));

        host.Overlay.Update(snapshot with { Battlegrounds = snapshot.Battlegrounds! with { InCombat = false, CombatOdds = null } }, host.Cards, settings, null);
        host.Overlay.SelectTier.Execute(3);
        try
        {
            overlayView.Fit(1920, 1080);
            // The tier list's rows exist only after a layout pass; the preview looks for them.
            Dispatcher.UIThread.RunJobs();
            overlay.UpdateLayout();
            if (overlayView.ShowPreviewFor(CardPreview.GetBattlegrounds))
            {
                await Save(overlay, Path.Combine(folder, "overlay-card-preview-bg.png"));
            }
            else
            {
                Console.WriteLine("overlay-card-preview-bg: no Battlegrounds card with a preview in the overlay, skipped");
            }
        }
        finally
        {
            overlayView.HidePreview();
            host.Overlay.CloseBrowser.Execute(null);
        }
    }

    /// <summary>The old preview (256 px picture at 236) beside the new one (512 px render at 280), drawn at twice the size.</summary>
    private static async Task SaveZoomPairAsync(string cardId, string path)
    {
        var before = new Image { Width = CardPreviewLayout.CardWidth, Height = CardPreviewLayout.CardHeight, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
        var after = new Image
        {
            Width = CardPreviewLayout.BattlegroundsCardWidth, Height = CardPreviewLayout.BattlegroundsCardHeight, Stretch = Stretch.Uniform, Margin = new Thickness(24, 0, 0, 0),
        };
        CardArt.SetBattlegroundsCard(before, cardId);
        CardArt.SetBattlegroundsZoom(after, cardId);
        var pair = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(2, 2),
            Child = new Border { Padding = new Thickness(12), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { before, after } } },
        };
        var window = new Window { SizeToContent = SizeToContent.WidthAndHeight, Content = pair, Background = ThemeBrushes.Get("Bg") };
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

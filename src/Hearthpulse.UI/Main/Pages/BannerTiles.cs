using Avalonia.Controls;
using Hearthpulse.UI.Controls;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// A page's banner over its KPI tiles (TASK-2026-12-05-main-window-banner, AC5): a grid of two Auto rows, the banner in
/// the first and the tiles (<c>Border.bannerOverlap</c>) rising onto its floor in the second. On a tab without the tiles
/// they fade out but keep their room, and the banner spans both rows, so the tab row under them does not move. The WPF
/// twin has the same name.
/// </summary>
internal static class BannerTiles
{
    /// <summary>
    /// Spans the banner over the tiles' row or gives that row back to the tiles. While it spans, the first row keeps the
    /// banner's own height: a spanning banner alone would share its height with the tiles' row and the tabs would rise.
    /// </summary>
    public static void Span(PageBanner banner, Control tiles, bool span)
    {
        tiles.IsHitTestVisible = !span;
        if (banner.Parent is not Grid head || (Grid.GetRowSpan(banner) == 2) == span)
        {
            return;
        }

        head.RowDefinitions[0].MinHeight = span ? Math.Max(banner.Bounds.Height, banner.MinHeight) : 0;
        Grid.SetRowSpan(banner, span ? 2 : 1);
    }
}

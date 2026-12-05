using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Controls;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// A page's banner over its KPI tiles (TASK-2026-12-05-main-window-banner, AC5): a grid of two Auto rows, the banner in
/// the first and the tiles (<c>BannerOverlap</c>) rising onto its floor in the second. On a tab without the tiles they
/// fade out but keep their room, and the banner spans both rows, so the tab row under them does not move. The Avalonia
/// twin has the same name.
/// </summary>
internal static class BannerTiles
{
    /// <summary>What keeps the first row at the banner's height while it spans, per banner (to unhook it).</summary>
    private static readonly ConditionalWeakTable<PageBanner, EventHandler> Holds = [];

    /// <summary>
    /// Spans the banner over the tiles' row or gives that row back to the tiles. While it spans, the first row keeps the
    /// banner's own height, followed on every layout (a narrower window wraps the title, the window comes back from the
    /// tray before its first layout): a spanning banner alone would share its height with the tiles' row, and the tabs
    /// would rise or drop when the tiles come back.
    /// </summary>
    public static void Span(PageBanner banner, UIElement tiles, bool span)
    {
        tiles.IsHitTestVisible = !span;
        if (banner.Parent is not Grid head || (Grid.GetRowSpan(banner) == 2) == span)
        {
            return;
        }

        var row = head.RowDefinitions[0];
        var hold = Holds.GetValue(banner, b => (_, _) => Hold(b, row));
        if (span)
        {
            Hold(banner, row);
            banner.LayoutUpdated += hold;
        }
        else
        {
            banner.LayoutUpdated -= hold;
            row.MinHeight = 0;
        }

        Grid.SetRowSpan(banner, span ? 2 : 1);
    }

    /// <summary>
    /// The banner's own height: an Auto row measures a spanning banner without a height limit, so its desired height is
    /// what it needs alone (its least before the first layout).
    /// </summary>
    private static void Hold(PageBanner banner, RowDefinition row)
    {
        var own = banner.DesiredSize.Height > 0 ? banner.DesiredSize.Height : Math.Max(banner.ActualHeight, banner.MinHeight);
        if (Math.Abs(row.MinHeight - own) > 0.5)
        {
            row.MinHeight = own;
        }
    }
}

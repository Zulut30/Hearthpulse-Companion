using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// <c>overlay-bg-icons</c> (render group <c>bgicons</c>): every Battlegrounds icon (<see cref="BgIconSet"/>) on the overlay's
/// solid card at 1x - tribes at 12 to 32 units, muted and as medallions in each state, keyword marks, tier shields 1 to 7
/// at 19 and 31 units, the tier medal in its three sizes and states. Same sheet as the WPF one.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static readonly double[] BgIconSizes = [12, 16, 24, 32];

    private static async Task RenderBgIconsAsync(string folder)
    {
        var sheet = new StackPanel();
        sheet.Children.Add(IconColumns(BgIconSet.Tribes, key => IconColumn(
            BgIconSet.Name("tribe", key),
            [
                .. BgIconSizes.Select(size => new BgIcon { Tribe = key, Size = size }),
                new BgIcon { Tribe = key, Size = 16, Muted = true },
                new BgIcon { Tribe = key, Size = 24, Muted = true },
                new TribeMedallion { Tribe = key },
                new TribeMedallion { Tribe = key, Missing = true },
                new TribeMedallion { Tribe = key, Guessed = true },
                new TribeMedallion { Tribe = key, Size = 28 },
            ])));
        sheet.Children.Add(IconColumns(BgIconSet.Keywords, key => IconColumn(
            BgIconSet.Name("keyword", key), [.. BgIconSizes.Select(size => new BgIcon { Keyword = key, Size = size })])));
        foreach (var height in new[] { 19.0, 31.0 })
        {
            sheet.Children.Add(IconColumns(
                Enumerable.Range(1, BgIconSet.MaxTier).Select(t => t.ToString(CultureInfo.InvariantCulture)),
                tier => IconColumn(string.Empty, [new BgIcon { Tier = int.Parse(tier, CultureInfo.InvariantCulture), Size = height }])));
        }

        foreach (var size in new[] { TierMarkSize.Large, TierMarkSize.Medium, TierMarkSize.Small })
        {
            var marks = new WrapPanel { MaxWidth = 880, Margin = new Thickness(0, 24, 0, 0) };
            foreach (var (letter, value, best) in BgMarkSamples())
            {
                marks.Children.Add(new TierMark { Size = size, Letter = letter, Value = value, Best = best, Margin = new Thickness(0, 16, 24, 0) });
            }

            sheet.Children.Add(marks);
        }

        var card = new Border
        {
            Child = sheet,
            Padding = new Thickness(16),
            Margin = new Thickness(16),
            Background = ThemeBrushes.Get("OverlayPanelSolid"),
            BorderBrush = ThemeBrushes.Get("OverlayEdge"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var window = new Window { Width = 1200, Height = 1400, Content = card, Background = ThemeBrushes.Get("Bg") };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        // The window takes the card's size, so the frame has no empty margin to the right or below.
        window.Width = Math.Ceiling(card.Bounds.Width + 32);
        window.Height = Math.Ceiling(card.Bounds.Height + 32);
        await Save(window, Path.Combine(folder, "overlay-bg-icons.png"));
        window.Close();
    }

    /// <summary>The medal's samples: each grade, two notes in place of a grade, and the best pick.</summary>
    private static (string? Letter, string Value, bool Best)[] BgMarkSamples()
    {
        string Place(double place) => place.ToString("0.00", CultureInfo.CurrentCulture);
        return
        [
            ("S", Place(3.62), false), ("A", Place(4.01), false), ("B", Place(4.28), false), ("C", Place(4.51), false), ("D", Place(4.8), false),
            (null, Loc.T("Overlay.Badge.NoData"), false), (null, Loc.T("Overlay.Badge.NoDataYet"), false), ("S", Place(3.48), true),
        ];
    }

    private static StackPanel IconColumns(IEnumerable<string> keys, Func<string, Control> column)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        foreach (var key in keys)
        {
            row.Children.Add(column(key));
        }

        return row;
    }

    /// <summary>One key's icons stacked in 40-unit cells, its name under them.</summary>
    private static StackPanel IconColumn(string name, Control[] icons)
    {
        var column = new StackPanel { Width = 72 };
        foreach (var icon in icons)
        {
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            column.Children.Add(new Grid { Height = 40, Children = { icon } });
        }

        if (name.Length > 0)
        {
            column.Children.Add(new TextBlock
            {
                Text = name,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(4, 4, 4, 0),
                FontSize = BgIcons.FontSize("FontSizeLabel"),
                Foreground = ThemeBrushes.Get("Muted"),
            });
        }

        return column;
    }
}

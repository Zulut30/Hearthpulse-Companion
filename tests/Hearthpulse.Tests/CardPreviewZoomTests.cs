using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Tests;

/// <summary>
/// The Avalonia twin of the WPF checks in Hearthpulse.Presentation.Tests (AC4 of TASK-2026-12-02): the preview takes the
/// 256 px picture when the 512 px render cannot be had, and it draws a Battlegrounds card 280 wide (a Constructed card
/// stays 236).
/// </summary>
public sealed class CardPreviewZoomTests
{
    /// <summary>A 4 x 4 PNG: decoded to a width, its pixel width says which picture was taken.</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAK0lEQVR4nBXIMQEAMAzDsAArMJ8FFX6be+hRkn0jVCVjCHUuMITKRQ2h6gM5yCMxNa2/WQAAAABJRU5ErkJggg==";

    /// <summary>
    /// No 512 px render on disk and no way to fetch one (offline): the preview takes the 256 px picture the lists keep, at
    /// their 200; a 512 px render on disk is taken at 512.
    /// </summary>
    [Fact]
    public async Task Avalonia_preview_takes_the_list_picture_when_its_512_render_cannot_be_had()
    {
        // The headless platform decodes the bitmaps: it is up once the headless thread has run something.
        LocBindingTests.Headless.Run(() => { });
        var previous = CardArt.Http;
        CardArt.Http = null;
        try
        {
            var fallback = await CardArt.GetZoomAsync(Card(ArtKind.BattlegroundsCard));
            Assert.NotNull(fallback);
            Assert.Equal(200, fallback.PixelSize.Width);
            var sharp = await CardArt.GetZoomAsync(Card(ArtKind.BattlegroundsZoom));
            Assert.NotNull(sharp);
            Assert.Equal(512, sharp.PixelSize.Width);
        }
        finally
        {
            CardArt.Http = previous;
        }
    }

    /// <summary>A new card id with a picture of <paramref name="kind"/> on disk (the test data folder).</summary>
    private static string Card(ArtKind kind)
    {
        var id = "ZOOM_" + Guid.NewGuid().ToString("N");
        var (_, file) = CardImageFiles.Art(kind, id, CardArt.Locale, AppPaths.Images);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Convert.FromBase64String(Png));
        return id;
    }

    [Fact]
    public void Avalonia_preview_draws_a_battlegrounds_card_280_wide_from_its_512_render() => LocBindingTests.Headless.Run(() =>
    {
        var bg = new Border { Width = 84, Height = 116, Background = Brushes.Transparent };
        CardPreview.SetCardId(bg, "BG_TEST_ZOOM");
        CardPreview.SetBattlegrounds(bg, true);
        var constructed = new Border { Width = 84, Height = 116, Background = Brushes.Transparent };
        CardPreview.SetCardId(constructed, "TEST_CARD_ZOOM");
        var host = new CardPreviewHost { ArtWait = TimeSpan.Zero };
        var root = new Grid { Children = { new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { bg, constructed } }, host } };
        var theme = new Styles
        {
            new FluentTheme(),
            new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") },
        };
        Application.Current!.Styles.Add(theme);
        var window = new Window { Width = 1200, Height = 800, Content = root };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var frame = (StackPanel)host.Children[0];
            var bgImage = frame.Children.OfType<Image>().Single(i => i.Width == 280);

            host.Show(bg);
            Assert.Equal(280, frame.Width);
            Assert.True(bgImage.IsVisible);
            Assert.Equal((280.0, 424.375), (bgImage.Width, bgImage.Height));
            Assert.Equal("BG_TEST_ZOOM", CardArt.GetBattlegroundsZoom(bgImage));
            Assert.Null(CardArt.GetBattlegroundsCard(bgImage));

            host.Show(constructed);
            Assert.Equal(236, frame.Width);
            Assert.False(bgImage.IsVisible);
            Assert.Null(CardArt.GetBattlegroundsZoom(bgImage));
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });
}

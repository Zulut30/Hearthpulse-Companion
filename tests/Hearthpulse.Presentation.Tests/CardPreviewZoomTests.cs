using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Controls;
using Hearthpulse.Core.Cards;
using WpfArt = Hearthpulse.App.Infrastructure.CardArt;
using AvaArt = Hearthpulse.UI.Infrastructure.CardArt;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The sharp Battlegrounds card preview (AC4 of TASK-2026-12-02): both UIs decode its 512 px render at 512 while list
/// pictures stay at 200, and the WPF preview draws a Battlegrounds card 280 wide from that render (a Constructed card
/// stays 236). The Avalonia preview is in Hearthpulse.Tests (CardPreviewZoomTests).
/// </summary>
public sealed class CardPreviewZoomTests
{
    [Fact]
    public void The_preview_render_is_decoded_at_512_and_list_pictures_stay_at_200()
    {
        foreach (var width in new Func<ArtKind, int>[] { WpfArt.DecodeWidth, AvaArt.DecodeWidth })
        {
            Assert.Equal(512, width(ArtKind.BattlegroundsZoom));
            Assert.Equal(200, width(ArtKind.BattlegroundsCard));
            Assert.Equal(200, width(ArtKind.Portrait));
            Assert.Equal(256, width(ArtKind.Card));
            Assert.Equal(256, width(ArtKind.Tile));
            Assert.Equal(512, width(ArtKind.Splash));
        }
    }

    [Fact]
    public void Wpf_preview_draws_a_battlegrounds_card_280_wide_from_its_512_render() => WpfThread.Run(() =>
    {
        var bg = new Border { Width = 84, Height = 116, Background = Brushes.Transparent };
        CardPreview.SetCardId(bg, "BG_TEST_ZOOM");
        CardPreview.SetBattlegrounds(bg, true);
        var constructed = new Border { Width = 84, Height = 116, Background = Brushes.Transparent };
        CardPreview.SetCardId(constructed, "TEST_CARD_ZOOM");
        var host = new CardPreviewHost { ArtWait = TimeSpan.Zero };
        var root = new Grid { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { bg, constructed } }, host } };
        var window = new Window
        {
            Width = 1200, Height = 800, Left = -20000, Top = -20000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Content = root,
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            var frame = (StackPanel)host.Children[0];
            var bgImage = frame.Children.OfType<Image>().Single(i => i.Width == 280);

            host.Show(bg);
            Assert.Equal(280, frame.Width);
            Assert.Equal(Visibility.Visible, bgImage.Visibility);
            Assert.Equal((280.0, 424.375), (bgImage.Width, bgImage.Height));
            Assert.Equal("BG_TEST_ZOOM", WpfArt.GetBattlegroundsZoom(bgImage));
            Assert.Null(WpfArt.GetBattlegroundsCard(bgImage));

            // A Constructed card: the 236-wide render as before, the Battlegrounds image let go.
            host.Show(constructed);
            Assert.Equal(236, frame.Width);
            Assert.Equal(Visibility.Collapsed, bgImage.Visibility);
            Assert.Null(WpfArt.GetBattlegroundsZoom(bgImage));
        }
        finally
        {
            window.Close();
        }
    });
}

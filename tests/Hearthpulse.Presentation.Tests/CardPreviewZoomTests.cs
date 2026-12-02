using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Hearthpulse.App.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using WpfArt = Hearthpulse.App.Infrastructure.CardArt;
using AvaArt = Hearthpulse.UI.Infrastructure.CardArt;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The sharp Battlegrounds card preview (AC4 of TASK-2026-12-02): both UIs decode its 512 px render at 512 while list
/// pictures stay at 200, the WPF preview takes the 256 px picture when the 512 px render cannot be had, and it draws a
/// Battlegrounds card 280 wide (a Constructed card stays 236). The 404, failure and hanging-network cases: the same as
/// the Avalonia preview's in Hearthpulse.Tests (CardPreviewZoomTests). The download client is process-wide: the classes
/// that set it share one collection and take turns.
/// </summary>
[Collection(MotionCollection.Name)]
public sealed class CardPreviewZoomTests
{
    /// <summary>A 4 x 4 PNG: decoded to a width, its pixel width says which picture was taken.</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAK0lEQVR4nBXIMQEAMAzDsAArMJ8FFX6be+hRkn0jVCVjCHUuMITKRQ2h6gM5yCMxNa2/WQAAAABJRU5ErkJggg==";

    /// <summary>
    /// No 512 px render on disk and no way to fetch one (offline): the preview takes the 256 px picture the lists keep, at
    /// their 200; a 512 px render on disk is taken at 512.
    /// </summary>
    [Fact]
    public async Task Wpf_preview_takes_the_list_picture_when_its_512_render_cannot_be_had()
    {
        var previous = WpfArt.Http;
        WpfArt.Http = null;
        try
        {
            var fallback = Card(ArtKind.BattlegroundsCard);
            Assert.Equal(200, Assert.IsAssignableFrom<BitmapSource>(await WpfArt.GetZoomAsync(fallback)).PixelWidth);
            var sharp = Card(ArtKind.BattlegroundsZoom);
            Assert.Equal(512, Assert.IsAssignableFrom<BitmapSource>(await WpfArt.GetZoomAsync(sharp)).PixelWidth);
        }
        finally
        {
            WpfArt.Http = previous;
        }
    }

    /// <summary>
    /// HearthstoneJSON has no 512 px render of the card (404): the preview takes the 256 px picture, the next hover asks no
    /// second time, and the 512 px render is never taken from the other source a list picture may come from.
    /// </summary>
    [Fact]
    public async Task Wpf_preview_takes_the_list_picture_on_a_404_and_does_not_ask_again()
    {
        var id = Card(ArtKind.BattlegroundsCard);
        var server = new ArtServer(id, _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        var otherSource = 0;
        await Online(server, cardId => cardId == id ? $"https://other.test/{++otherSource}.png" : null, async () =>
        {
            Assert.Equal(200, Assert.IsAssignableFrom<BitmapSource>(await WpfArt.GetZoomAsync(id)).PixelWidth);
            Assert.Equal(200, Assert.IsAssignableFrom<BitmapSource>(await WpfArt.GetZoomAsync(id)).PixelWidth);
        });

        Assert.Single(server.Asked, url => url.Contains("/512x/", StringComparison.Ordinal));
        Assert.Equal(0, otherSource);
    }

    /// <summary>The network fails: the preview takes the 256 px picture, and a hover inside the miss window does not ask again.</summary>
    [Fact]
    public async Task Wpf_preview_does_not_ask_a_failing_network_on_every_hover()
    {
        var id = Card(ArtKind.BattlegroundsCard);
        var server = new ArtServer(id, _ => Task.FromException<HttpResponseMessage>(new HttpRequestException("offline")));
        await Online(server, null, async () =>
        {
            Assert.Equal(200, Assert.IsAssignableFrom<BitmapSource>(await WpfArt.GetZoomAsync(id)).PixelWidth);
            Assert.Equal(200, Assert.IsAssignableFrom<BitmapSource>(await WpfArt.GetZoomAsync(id)).PixelWidth);
        });

        Assert.Single(server.Asked);
    }

    /// <summary>
    /// The 512 px render hangs on the network: the preview shows the 256 px picture memory holds at once and takes the
    /// render in its place when it comes.
    /// </summary>
    [Fact]
    public async Task Wpf_preview_shows_the_list_picture_at_once_and_takes_the_render_when_it_comes()
    {
        var id = Card(ArtKind.BattlegroundsCard);
        var list = await WpfArt.GetAsync(ArtKind.BattlegroundsCard, id);
        Assert.NotNull(list);
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new ArtServer(id, _ => held.Task);
        await Online(server, null, () =>
        {
            WpfThread.Run(() =>
            {
                var image = new Image();
                WpfArt.SetBattlegroundsZoom(image, id);
                Assert.Same(list, image.Source);

                held.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Convert.FromBase64String(Png)) });
                var frame = new DispatcherFrame();
                var source = DependencyPropertyDescriptor.FromProperty(Image.SourceProperty, typeof(Image));
                void Swapped(object? sender, EventArgs e) => frame.Continue = false;
                source.AddValueChanged(image, Swapped);
                // Only bounds a hang; the swap decides.
                var backstop = new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
                try
                {
                    Dispatcher.PushFrame(frame);
                }
                finally
                {
                    backstop.Stop();
                    source.RemoveValueChanged(image, Swapped);
                }

                Assert.Equal(512, Assert.IsAssignableFrom<BitmapSource>(image.Source).PixelWidth);
            });
            return Task.CompletedTask;
        });

        Assert.Single(server.Asked);
    }

    /// <summary>Runs <paramref name="body"/> with <paramref name="server"/> as the download client, then puts the old one back.</summary>
    private static async Task Online(ArtServer server, Func<string, string?>? otherSource, Func<Task> body)
    {
        var (http, fallback) = (WpfArt.Http, WpfArt.FallbackUrl);
        using var client = new HttpClient(server);
        WpfArt.Http = client;
        WpfArt.FallbackUrl = otherSource;
        try
        {
            await body();
        }
        finally
        {
            WpfArt.Http = http;
            WpfArt.FallbackUrl = fallback;
        }
    }

    /// <summary>
    /// Answers the card's art requests with <paramref name="answer"/> and records them; anything else (other tests' art
    /// while this client is set) is a 404.
    /// </summary>
    private sealed class ArtServer(string cardId, Func<string, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<string> _asked = new();

        public IReadOnlyCollection<string> Asked => _asked;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            if (!url.Contains(cardId, StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            _asked.Enqueue(url);
            return answer(url);
        }
    }

    /// <summary>A new card id with a picture of <paramref name="kind"/> on disk (the test data folder).</summary>
    private static string Card(ArtKind kind)
    {
        var id = "ZOOM_" + Guid.NewGuid().ToString("N");
        var (_, file) = CardImageFiles.Art(kind, id, WpfArt.Locale, AppPaths.Images);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Convert.FromBase64String(Png));
        return id;
    }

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

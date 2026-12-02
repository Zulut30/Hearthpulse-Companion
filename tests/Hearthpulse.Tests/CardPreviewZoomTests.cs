using System.Collections.Concurrent;
using System.Net;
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
/// 256 px picture when the 512 px render cannot be had (offline, 404, a failed fetch, asked for again no sooner than the
/// miss window), shows that picture at once while the 512 px render is on its way and takes the render when it comes,
/// and it draws a Battlegrounds card 280 wide (a Constructed card stays 236). The tests set the process-wide download
/// client, so they stay in this one class, which runs its tests one at a time.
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

    /// <summary>
    /// HearthstoneJSON has no 512 px render of the card (404): the preview takes the 256 px picture, the next hover asks no
    /// second time, and the 512 px render is never taken from the other source a list picture may come from.
    /// </summary>
    [Fact]
    public async Task Avalonia_preview_takes_the_list_picture_on_a_404_and_does_not_ask_again()
    {
        LocBindingTests.Headless.Run(() => { });
        var id = Card(ArtKind.BattlegroundsCard);
        var server = new ArtServer(id, _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        var otherSource = 0;
        await Online(server, cardId => cardId == id ? $"https://other.test/{++otherSource}.png" : null, async () =>
        {
            Assert.Equal(200, (await CardArt.GetZoomAsync(id))?.PixelSize.Width);
            Assert.Equal(200, (await CardArt.GetZoomAsync(id))?.PixelSize.Width);
        });

        Assert.Single(server.Asked, url => url.Contains("/512x/", StringComparison.Ordinal));
        Assert.Equal(0, otherSource);
    }

    /// <summary>
    /// The network fails (no 404, nothing remembered by the download itself): the preview takes the 256 px picture, and
    /// a hover inside the miss window does not ask the network again.
    /// </summary>
    [Fact]
    public async Task Avalonia_preview_does_not_ask_a_failing_network_on_every_hover()
    {
        LocBindingTests.Headless.Run(() => { });
        var id = Card(ArtKind.BattlegroundsCard);
        var server = new ArtServer(id, _ => Task.FromException<HttpResponseMessage>(new HttpRequestException("offline")));
        await Online(server, null, async () =>
        {
            Assert.Equal(200, (await CardArt.GetZoomAsync(id))?.PixelSize.Width);
            Assert.Equal(200, (await CardArt.GetZoomAsync(id))?.PixelSize.Width);
        });

        Assert.Single(server.Asked);
    }

    /// <summary>
    /// The 512 px render hangs on the network: the preview shows the 256 px picture memory holds at once and takes the
    /// render in its place when it comes.
    /// </summary>
    [Fact]
    public async Task Avalonia_preview_shows_the_list_picture_at_once_and_takes_the_render_when_it_comes()
    {
        LocBindingTests.Headless.Run(() => { });
        var id = Card(ArtKind.BattlegroundsCard);
        var list = await CardArt.GetAsync(ArtKind.BattlegroundsCard, id);
        Assert.NotNull(list);
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = new ArtServer(id, _ => held.Task);
        await Online(server, null, () =>
        {
            LocBindingTests.Headless.Run(() =>
            {
                var image = new Image();
                CardArt.SetBattlegroundsZoom(image, id);
                Assert.Same(list, image.Source);

                held.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Convert.FromBase64String(Png)) });
                using var stop = new CancellationTokenSource();
                image.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Image.SourceProperty)
                    {
                        stop.Cancel();
                    }
                };
                // Only bounds a hang; the swap decides.
                DispatcherTimer.RunOnce(stop.Cancel, TimeSpan.FromSeconds(10));
                Dispatcher.UIThread.MainLoop(stop.Token);
                Assert.Equal(512, Assert.IsAssignableFrom<Avalonia.Media.Imaging.Bitmap>(image.Source).PixelSize.Width);
            });
            return Task.CompletedTask;
        });

        Assert.Single(server.Asked);
    }

    /// <summary>Runs <paramref name="body"/> with <paramref name="server"/> as the download client, then puts the old one back.</summary>
    private static async Task Online(ArtServer server, Func<string, string?>? otherSource, Func<Task> body)
    {
        var (http, fallback) = (CardArt.Http, CardArt.FallbackUrl);
        using var client = new HttpClient(server);
        CardArt.Http = client;
        CardArt.FallbackUrl = otherSource;
        try
        {
            await body();
        }
        finally
        {
            CardArt.Http = http;
            CardArt.FallbackUrl = fallback;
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

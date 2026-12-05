using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Avalonia.Threading;
using Hearthpulse.Core.Battlegrounds;
using Xunit.Abstractions;
using AvaPortraits = Hearthpulse.UI.Overlay.TokenPortraits;
using AvaToken = Hearthpulse.UI.Overlay.MinionToken;
using WpfPortraits = Hearthpulse.App.Overlay.TokenPortraits;
using WpfToken = Hearthpulse.App.Overlay.MinionToken;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Rounds tab of a long Battlegrounds game opened for the first time (QA Q3 of TASK-2026-12-05-bg-board-tokens): the
/// list is not virtualized, so every token of every round draws in one pass, in the page's order. The shape is the
/// longest game of the owner's data (14 rounds, 594 tokens, 167 different cards, more than the cache's 128): a portrait is
/// composed once per card, again only when the cache pushed it out before the card came back, as an LRU of 128 over the
/// page's order counts (that game: 187, 12 % over its cards). The UI thread's time for the pass, with the art still
/// loading and with it in memory, goes to the test output.
/// </summary>
[Collection(nameof(TokenPortraitCacheTests))]
public sealed class MatchRoundsPortraitsTests(ITestOutputHelper output)
{
    private const int Cards = 167;
    private const int Tokens = 594;

    [Fact]
    public void Wpf_rounds_of_a_long_game_compose_each_portrait_about_once() => WpfThread.RunThemed(() =>
    {
        var faces = Faces();
        WpfPortraits.Clear();
        var art = WpfArt();
        var held = false;
        var (inMemory, arrival) = (WpfToken.ArtInMemory, WpfToken.ArtArrival);
        WpfToken.ArtInMemory = id => !id.StartsWith("ROUND_", StringComparison.Ordinal) ? inMemory(id) : held ? art : null;
        WpfToken.ArtArrival = id => id.StartsWith("ROUND_", StringComparison.Ordinal) ? new TaskCompletionSource<ImageSource?>().Task : arrival(id);
        try
        {
            // The art not loaded yet (the slots filled, nothing composed), then held in memory (a game opened again).
            var waiting = Pass();
            held = true;
            var composed = Pass();
            Report("WPF", WpfPortraits.Builds, waiting, composed, faces);
        }
        finally
        {
            (WpfToken.ArtInMemory, WpfToken.ArtArrival) = (inMemory, arrival);
            WpfPortraits.Clear();
        }

        TimeSpan Pass()
        {
            var panel = new System.Windows.Controls.WrapPanel { Width = 40 * 56 };
            foreach (var face in faces)
            {
                panel.Children.Add(new WpfToken { Face = face, Height = 76 });
            }

            var clock = Stopwatch.StartNew();
            panel.Measure(new Size(40 * 56, double.PositiveInfinity));
            panel.Arrange(new Rect(panel.DesiredSize));
            panel.UpdateLayout();
            return clock.Elapsed;
        }
    });

    [Fact]
    public void Avalonia_rounds_of_a_long_game_compose_each_portrait_about_once() => AvaloniaSkia.Run(() =>
    {
        var faces = Faces();
        AvaPortraits.Clear();
        using var art = AvaArt();
        var held = false;
        var (inMemory, arrival) = (AvaToken.ArtInMemory, AvaToken.ArtArrival);
        AvaToken.ArtInMemory = id => !id.StartsWith("ROUND_", StringComparison.Ordinal) ? inMemory(id) : held ? art : null;
        AvaToken.ArtArrival = id => id.StartsWith("ROUND_", StringComparison.Ordinal) ? new TaskCompletionSource<Avalonia.Media.Imaging.Bitmap?>().Task : arrival(id);
        try
        {
            var waiting = Pass();
            held = true;
            var composed = Pass();
            Report("Avalonia", AvaPortraits.Builds, waiting, composed, faces);
        }
        finally
        {
            (AvaToken.ArtInMemory, AvaToken.ArtArrival) = (inMemory, arrival);
            Dispatcher.UIThread.RunJobs();
            AvaPortraits.Clear();
        }

        TimeSpan Pass()
        {
            var panel = new Avalonia.Controls.WrapPanel { Width = 40 * 56 };
            foreach (var face in faces)
            {
                panel.Children.Add(new AvaToken { Face = face, Height = 76 });
            }

            var window = new Avalonia.Controls.Window { Width = 40 * 56, Height = 16 * 76, Content = panel };
            try
            {
                var clock = Stopwatch.StartNew();
                window.Show();
                Dispatcher.UIThread.RunJobs();
                using (Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window))
                {
                    return clock.Elapsed;
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    /// <summary>
    /// The page's tokens in order: each round's boards with the cards of the rounds around it and its offers from the
    /// whole pool, so cards come back after more than 128 others, as in a real game.
    /// </summary>
    private static List<MinionFace> Faces()
    {
        var random = new Random(167);
        var faces = new List<MinionFace>(Tokens);
        for (var round = 0; faces.Count < Tokens; round++)
        {
            for (var minion = 0; minion < 14 && faces.Count < Tokens; minion++)
            {
                faces.Add(Face(Math.Min(Cards - 1, (round * 9) + random.Next(18))));
            }

            for (var offer = 0; offer < 28 && faces.Count < Tokens; offer++)
            {
                faces.Add(Face(random.Next(Cards)));
            }
        }

        return faces;

        static MinionFace Face(int card) => new($"ROUND_{card:000}", 3, 4, false);
    }

    /// <summary>What an LRU of the cache's size composes over <paramref name="faces"/> in order.</summary>
    private static int LruBuilds(IReadOnlyList<MinionFace> faces, int capacity)
    {
        var order = new LinkedList<string>();
        var builds = 0;
        foreach (var id in faces.Select(f => f.CardId))
        {
            if (order.Remove(id))
            {
                order.AddLast(id);
                continue;
            }

            builds++;
            order.AddLast(id);
            if (order.Count > capacity)
            {
                order.RemoveFirst();
            }
        }

        return builds;
    }

    private void Report(string ui, int builds, TimeSpan waiting, TimeSpan held, IReadOnlyList<MinionFace> faces)
    {
        var cards = faces.Select(f => f.CardId).Distinct(StringComparer.Ordinal).Count();
        var lru = LruBuilds(faces, WpfPortraits.Capacity);
        output.WriteLine($"{ui}: {faces.Count} tokens, {cards} cards, {builds} portraits composed (LRU model {lru}); "
            + $"first pass {waiting.TotalMilliseconds:0} ms with the art still loading, {held.TotalMilliseconds:0} ms with it in memory");
        Assert.True(cards > WpfPortraits.Capacity, "the sample must outgrow the cache");
        Assert.InRange(builds, cards, lru);
        Assert.True(lru <= cards * 1.25, $"{lru} compositions for {cards} cards");
    }

    private static BitmapSource WpfArt()
    {
        var pixels = Enumerable.Repeat(unchecked((int)0xFFE02020), 200 * 200).ToArray();
        var art = BitmapSource.Create(200, 200, 96, 96, PixelFormats.Bgra32, null, pixels, 200 * 4);
        art.Freeze();
        return art;
    }

    private static Avalonia.Media.Imaging.WriteableBitmap AvaArt()
    {
        var art = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(200, 200), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var buffer = art.Lock();
        System.Runtime.InteropServices.Marshal.Copy(Enumerable.Repeat(unchecked((int)0xFFE02020), 200 * 200).ToArray(), 0, buffer.Address, 200 * 200);
        return art;
    }
}

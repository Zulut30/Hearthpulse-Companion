using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The minion token's frame pictures (Assets/BgKeywords, cut at 3 pixels a unit round the frame's centre 44, 62 with outer
/// semi-axes 33 x 44.3) as the game draws its frame: the ring as thick on the right as on the left, so the portrait sits in
/// its middle, and nothing outside the ring - no mount poking out above the attack gem, no board shadow under it. The same
/// bytes in both UIs.
/// </summary>
public sealed class MinionTokenFrameTests
{
    private const int K = 3;
    private const double CentreX = 44 * K;
    private const double CentreY = 62 * K;
    private const double OuterX = 33 * K;
    private const double OuterY = 44.3 * K;

    [Theory]
    [InlineData("frame.png")]
    [InlineData("frame-golden.png")]
    public void The_ring_is_even_round_the_portrait_and_nothing_hangs_outside_it(string name)
    {
        var wpf = Path.Combine(Root(), "src", "Hearthpulse.App", "Assets", "BgKeywords", name);
        Assert.Equal(File.ReadAllBytes(wpf), File.ReadAllBytes(Path.Combine(Root(), "src", "Hearthpulse.UI", "Assets", "BgKeywords", name)));
        var (alpha, width, height) = Alpha(wpf);
        Assert.Equal((88 * K, 120 * K), (width, height));

        // Rows from the ring's upper third to its lower third (the gems cover the rest): the ring's outer and inner edges on
        // the left mirror those on the right round the centre, within a pixel.
        for (var dy = -0.6; dy <= 0.45; dy += 0.15)
        {
            var y = (int)Math.Round(CentreY + (dy * OuterY));
            var row = Enumerable.Range(0, width).Select(x => alpha[(y * width) + x] >= 128).ToArray();
            var outerLeft = Array.IndexOf(row, true);
            var outerRight = Array.LastIndexOf(row, true);
            var holeLeft = Array.IndexOf(row, false, outerLeft);
            var holeRight = Array.LastIndexOf(row, false, outerRight);
            Assert.True(holeLeft < CentreX && holeRight > CentreX, $"row {y}: no hole round the centre");
            Assert.InRange(outerLeft + outerRight - (2 * CentreX), -2.5, 1.5);
            Assert.InRange(holeLeft + holeRight - (2 * CentreX), -2.5, 1.5);
        }

        // Past 1.06 of the outer semi-axes every pixel is clear.
        var stray = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var u = (x + 0.5 - CentreX) / OuterX;
                var v = (y + 0.5 - CentreY) / OuterY;
                if ((u * u) + (v * v) > 1.06 * 1.06 && alpha[(y * width) + x] > 12)
                {
                    stray++;
                }
            }
        }

        Assert.Equal(0, stray);
    }

    /// <summary>
    /// AC1: the portrait masks are the frames' slots as the script cuts them, the same bytes in both UIs: a 4-connected fill
    /// from the slot's middle over pixels with alpha 145 or less, grown 2 pixels each way, opaque inside and clear outside,
    /// so no frame pixel more than 2 pixels from the slot shows art. Its bounds are TokenGeometry's slot grown by those 2
    /// pixels, and the slot is the size of a real one: a fill that leaked through the ring would take the whole cell.
    /// </summary>
    [Theory]
    [InlineData("frame.png", "portrait-mask.png", false)]
    [InlineData("frame-golden.png", "portrait-mask-golden.png", true)]
    public void The_portrait_mask_is_the_frames_slot_grown_two_pixels(string frameName, string maskName, bool golden)
    {
        var folder = Path.Combine(Root(), "src", "Hearthpulse.App", "Assets", "BgKeywords");
        Assert.Equal(File.ReadAllBytes(Path.Combine(folder, maskName)), File.ReadAllBytes(Path.Combine(Root(), "src", "Hearthpulse.UI", "Assets", "BgKeywords", maskName)));
        var (frame, width, height) = Alpha(Path.Combine(folder, frameName));
        var (mask, maskWidth, maskHeight) = Alpha(Path.Combine(folder, maskName));
        Assert.Equal((88 * K, 120 * K), (maskWidth, maskHeight));
        Assert.Equal(255, mask[(186 * width) + 132]);

        var slot = new bool[width * height];
        var queue = new Queue<int>([(186 * width) + 132]);
        slot[queue.Peek()] = true;
        while (queue.TryDequeue(out var at))
        {
            var (x, y) = (at % width, at / width);
            foreach (var next in new[] { x > 0 ? at - 1 : -1, x < width - 1 ? at + 1 : -1, y > 0 ? at - width : -1, y < height - 1 ? at + width : -1 })
            {
                if (next >= 0 && !slot[next] && frame[next] <= 145)
                {
                    slot[next] = true;
                    queue.Enqueue(next);
                }
            }
        }

        bool NearSlot(int x, int y) =>
            Enumerable.Range(Math.Max(y - 2, 0), Math.Min(y + 2, height - 1) - Math.Max(y - 2, 0) + 1)
                .Any(ny => Enumerable.Range(Math.Max(x - 2, 0), Math.Min(x + 2, width - 1) - Math.Max(x - 2, 0) + 1).Any(nx => slot[(ny * width) + nx]));
        var wrong = Enumerable.Range(0, width * height).Count(i => mask[i] != (NearSlot(i % width, i / width) ? 255 : 0));
        Assert.Equal(0, wrong);

        var opaque = Enumerable.Range(0, width * height).Where(i => mask[i] == 255).ToList();
        var (left, right) = (opaque.Min(i => i % width), opaque.Max(i => i % width) + 1);
        var (top, bottom) = (opaque.Min(i => i / width), opaque.Max(i => i / width) + 1);
        var wpf = golden ? Hearthpulse.App.Overlay.TokenGeometry.GoldenAperture : Hearthpulse.App.Overlay.TokenGeometry.Aperture;
        var ava = golden ? Hearthpulse.UI.Overlay.TokenGeometry.GoldenAperture : Hearthpulse.UI.Overlay.TokenGeometry.Aperture;
        Assert.Equal((wpf.X, wpf.Y, wpf.Width, wpf.Height), (ava.X, ava.Y, ava.Width, ava.Height));
        Assert.InRange(left - ((wpf.X * K) - 2), -1, 1);
        Assert.InRange(top - ((wpf.Y * K) - 2), -1, 1);
        Assert.InRange(right - (((wpf.X + wpf.Width) * K) + 2), -1, 1);
        Assert.InRange(bottom - (((wpf.Y + wpf.Height) * K) + 2), -1, 1);
        Assert.InRange(wpf.Width, 50, 66);
        Assert.InRange(wpf.Height, 70, 86);
    }

    /// <summary>The Deathrattle mark (AC6, AC14): the same bytes in both UIs, its box the picture's aspect, centred on the rim.</summary>
    [Fact]
    public void The_deathrattle_mark_sits_centred_on_the_frames_lower_rim()
    {
        var path = Path.Combine(Root(), "src", "Hearthpulse.App", "Assets", "BgKeywords", "deathrattle.png");
        Assert.Equal(File.ReadAllBytes(path), File.ReadAllBytes(Path.Combine(Root(), "src", "Hearthpulse.UI", "Assets", "BgKeywords", "deathrattle.png")));
        var (_, width, height) = Alpha(path);
        var box = Hearthpulse.App.Overlay.TokenGeometry.Deathrattle;
        Assert.Equal((44.0, 107.0), (box.X + (box.Width / 2), Math.Round(box.Y + (box.Height / 2), 1)));
        Assert.Equal((double)height / width, box.Height / box.Width, 2);
    }

    private static (byte[] Alpha, int Width, int Height) Alpha(string path)
    {
        using var stream = File.OpenRead(path);
        var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4];
        new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, frame.PixelWidth * 4, 0);
        return (pixels.Where((_, i) => i % 4 == 3).ToArray(), frame.PixelWidth, frame.PixelHeight);
    }

    /// <summary>The folder with <c>Hearthpulse.slnx</c>, found above this source file.</summary>
    private static string Root([CallerFilePath] string source = "")
    {
        var dir = Path.GetDirectoryName(source);
        while (dir is not null && !File.Exists(Path.Combine(dir, "Hearthpulse.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Hearthpulse.slnx not found above " + source);
    }
}

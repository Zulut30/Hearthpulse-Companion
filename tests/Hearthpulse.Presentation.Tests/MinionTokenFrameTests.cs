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

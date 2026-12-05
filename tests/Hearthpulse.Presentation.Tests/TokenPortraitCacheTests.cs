using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Avalonia.Threading;
using Hearthpulse.Core.Battlegrounds;
using WpfPortraits = Hearthpulse.App.Overlay.TokenPortraits;
using AvaPortraits = Hearthpulse.UI.Overlay.TokenPortraits;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The token's composed portraits (AC11, AC12 of TASK-2026-12-05-bg-board-tokens), in both UIs: one composition per card
/// and frame however often it is drawn, at most 128 kept, 2 pixels a unit over the slot's box only, cut to the slot; a token
/// whose art is not in memory fills the slot with Surface4 and draws the portrait once it is there.
/// </summary>
[Collection(nameof(TokenPortraitCacheTests))]
public sealed class TokenPortraitCacheTests
{
    private const int Red = unchecked((int)0xFFE02020);

    [Fact]
    public void Wpf_composes_a_portrait_once_and_keeps_128() => WpfThread.RunThemed(() =>
    {
        WpfPortraits.Clear();
        var art = WpfArt();
        var first = WpfPortraits.For("CACHE_A", golden: false, art);
        for (var draw = 0; draw < 49; draw++)
        {
            Assert.Same(first, WpfPortraits.For("CACHE_A", golden: false, art));
        }

        Assert.Equal(1, WpfPortraits.Builds);
        // The golden frame is its own entry.
        _ = WpfPortraits.For("CACHE_A", golden: true, art);
        Assert.Equal(2, WpfPortraits.Builds);

        var composed = (BitmapSource)((ImageDrawing)((DrawingGroup)first).Children.Single()).ImageSource;
        var box = Hearthpulse.App.Overlay.TokenGeometry.PortraitBox(golden: false);
        Assert.Equal(((int)Math.Ceiling(box.Width * 2), (int)Math.Ceiling(box.Height * 2)), (composed.PixelWidth, composed.PixelHeight));
        Assert.Equal(new Rect(box.X, box.Y, box.Width, box.Height), ((ImageDrawing)((DrawingGroup)first).Children.Single()).Rect);
        // Cut to the slot: the box's corner is outside the frame's oval, its middle is art.
        Assert.Equal(0, WpfPixel(composed, 1, 1) >>> 24);
        Assert.Equal(Red, WpfPixel(composed, composed.PixelWidth / 2, composed.PixelHeight / 2));

        WpfPortraits.Clear();
        for (var card = 0; card < 129; card++)
        {
            _ = WpfPortraits.For($"CACHE_{card}", golden: false, art);
        }

        Assert.Equal((128, 129), (WpfPortraits.Count, WpfPortraits.Builds));
        Assert.False(WpfPortraits.TryGet("CACHE_0", golden: false, out _));
        Assert.True(WpfPortraits.TryGet("CACHE_1", golden: false, out _));
        Assert.True(WpfPortraits.TryGet("CACHE_128", golden: false, out _));
        WpfPortraits.Clear();
    });

    [Fact]
    public void Avalonia_composes_a_portrait_once_and_keeps_128() => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        using var art = AvaArt();
        var first = AvaPortraits.For("CACHE_A", golden: false, art);
        for (var draw = 0; draw < 49; draw++)
        {
            Assert.Same(first, AvaPortraits.For("CACHE_A", golden: false, art));
        }

        Assert.Equal(1, AvaPortraits.Builds);
        _ = AvaPortraits.For("CACHE_A", golden: true, art);
        Assert.Equal(2, AvaPortraits.Builds);

        var box = Hearthpulse.UI.Overlay.TokenGeometry.PortraitBox(golden: false);
        Assert.Equal(new Avalonia.PixelSize((int)Math.Ceiling(box.Width * 2), (int)Math.Ceiling(box.Height * 2)), first.PixelSize);
        var composed = Decoded(first);
        Assert.Equal(0, WpfPixel(composed, 1, 1) >>> 24);
        Assert.Equal(Red, WpfPixel(composed, composed.PixelWidth / 2, composed.PixelHeight / 2));

        AvaPortraits.Clear();
        for (var card = 0; card < 129; card++)
        {
            _ = AvaPortraits.For($"CACHE_{card}", golden: false, art);
        }

        Assert.Equal((128, 129), (AvaPortraits.Count, AvaPortraits.Builds));
        Assert.False(AvaPortraits.TryGet("CACHE_0", golden: false, out _));
        Assert.True(AvaPortraits.TryGet("CACHE_1", golden: false, out _));
        Assert.True(AvaPortraits.TryGet("CACHE_128", golden: false, out _));
        AvaPortraits.Clear();
    });

    private static readonly MinionFace NoArt = new("CACHE_NOART", 3, 2, false) { Marks = FaceMarks.Taunt };

    /// <summary>
    /// AC12: no art in memory, the slot is Surface4 under the frame, the frame and the attack gem drawn as ever; once the
    /// portrait is composed the same token draws it in the slot.
    /// </summary>
    [Fact]
    public void Wpf_token_without_art_fills_the_slot_and_draws_the_portrait_once_composed() => WpfThread.RunThemed(() =>
    {
        WpfPortraits.Clear();
        var token = new Hearthpulse.App.Overlay.MinionToken { Face = NoArt };
        var host = new System.Windows.Controls.Border { Child = token };
        host.Measure(new Size(88, 120));
        host.Arrange(new Rect(0, 0, 88, 120));
        BitmapSource Drawn()
        {
            token.InvalidateVisual();
            host.UpdateLayout();
            var bitmap = new RenderTargetBitmap(88, 120, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(token);
            return bitmap;
        }

        var surface = ((SolidColorBrush)Application.Current.FindResource("Surface4")).Color;
        var empty = Drawn();
        Assert.Equal(Argb(surface), WpfPixel(empty, 44, 62));
        Assert.True(WpfPixel(empty, 13, 62) >>> 24 >= 200);
        Assert.Equal(0, WpfPixel(empty, 1, 1) >>> 24);

        _ = WpfPortraits.For(NoArt.CardId, golden: false, WpfArt());
        Assert.Equal(Red, WpfPixel(Drawn(), 44, 62));
        WpfPortraits.Clear();
    });

    [Fact]
    public void Avalonia_token_without_art_fills_the_slot_and_draws_the_portrait_once_composed() => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        var token = new Hearthpulse.UI.Overlay.MinionToken { Face = NoArt };
        var window = new Avalonia.Controls.Window { Width = 200, Height = 200, Content = new Avalonia.Controls.Panel
        {
            Width = 88,
            Height = 120,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Children = { token },
        },
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            BitmapSource Drawn()
            {
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(88, 120));
                bitmap.Render(token);
                return Decoded(bitmap);
            }

            var surface = (Avalonia.Media.ISolidColorBrush)Hearthpulse.UI.Infrastructure.ThemeBrushes.Get("Surface4");
            var empty = Drawn();
            Assert.Equal(unchecked((int)surface.Color.ToUInt32()), WpfPixel(empty, 44, 62));
            Assert.True(WpfPixel(empty, 13, 62) >>> 24 >= 200);
            Assert.Equal(0, WpfPixel(empty, 1, 1) >>> 24);

            using var art = AvaArt();
            _ = AvaPortraits.For(NoArt.CardId, golden: false, art);
            Assert.Equal(Red, WpfPixel(Drawn(), 44, 62));
        }
        finally
        {
            window.Close();
            AvaPortraits.Clear();
        }
    });

    /// <summary>A plain red picture the size CardArt decodes portraits at.</summary>
    private static BitmapSource WpfArt()
    {
        var pixels = Enumerable.Repeat(Red, 200 * 200).ToArray();
        var art = BitmapSource.Create(200, 200, 96, 96, PixelFormats.Bgra32, null, pixels, 200 * 4);
        art.Freeze();
        return art;
    }

    private static Avalonia.Media.Imaging.WriteableBitmap AvaArt()
    {
        var art = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(200, 200), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var buffer = art.Lock();
        System.Runtime.InteropServices.Marshal.Copy(Enumerable.Repeat(Red, 200 * 200).ToArray(), 0, buffer.Address, 200 * 200);
        return art;
    }

    /// <summary>An Avalonia bitmap read back through PNG, so both UIs' pixels are checked the same way.</summary>
    private static BitmapSource Decoded(Avalonia.Media.Imaging.Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        png.Position = 0;
        return new PngBitmapDecoder(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
    }

    /// <summary>The pixel as 0xAARRGGBB, un-premultiplied.</summary>
    private static int WpfPixel(BitmapSource bitmap, int x, int y)
    {
        var pixel = new int[1];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel[0];
    }

    private static int Argb(System.Windows.Media.Color c) => (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
}

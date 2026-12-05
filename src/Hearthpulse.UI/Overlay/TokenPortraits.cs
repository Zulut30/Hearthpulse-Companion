using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// A token's portrait, composed once per card and frame: the art CardArt holds in memory, cut to
/// <see cref="TokenGeometry.ArtSource"/>, scaled with the high-quality filter onto <see cref="TokenGeometry.PortraitBox"/> at
/// <see cref="PixelsPerUnit"/> and masked by the frame's slot (<see cref="TokenEffects.PortraitMask"/>). The popup and every
/// step of a replay draw the same card again and again: a draw takes it from here and never decodes art or builds a mask.
/// UI thread only; at most <see cref="Capacity"/>, the one used longest ago goes first. Same as the WPF one.
/// </summary>
internal static class TokenPortraits
{
    public const int Capacity = 128;

    public const double PixelsPerUnit = 2;

    private static readonly Dictionary<(string CardId, bool Golden), LinkedListNode<((string CardId, bool Golden) Key, Bitmap Portrait)>> Index = [];
    private static readonly LinkedList<((string CardId, bool Golden) Key, Bitmap Portrait)> Used = new();
    private static readonly IBrush[] Masks = [MaskOver(golden: false), MaskOver(golden: true)];

    /// <summary>Portraits composed so far (tests).</summary>
    internal static int Builds { get; private set; }

    internal static int Count => Index.Count;

    /// <summary>Evicted portraits disposed so far (tests).</summary>
    internal static int Released { get; private set; }

    /// <summary>
    /// The slot's mask over <see cref="TokenGeometry.PortraitBox"/>: pushed as an opacity mask on that box while something
    /// fills it (the portrait being composed, or <c>Surface4</c> while the art is missing).
    /// </summary>
    public static IBrush MaskOf(bool golden) => Masks[golden ? 1 : 0];

    public static bool TryGet(string cardId, bool golden, [NotNullWhen(true)] out Bitmap? portrait)
    {
        if (Index.TryGetValue((cardId, golden), out var node))
        {
            Used.Remove(node);
            Used.AddFirst(node);
            portrait = node.Value.Portrait;
            return true;
        }

        portrait = null;
        return false;
    }

    /// <summary>The card's portrait, composed from <paramref name="art"/> the first time it is asked for.</summary>
    public static Bitmap For(string cardId, bool golden, Bitmap art)
    {
        if (TryGet(cardId, golden, out var portrait))
        {
            return portrait;
        }

        portrait = Compose(art, golden);
        Index[(cardId, golden)] = Used.AddFirst(((cardId, golden), portrait));
        if (Index.Count > Capacity)
        {
            var oldest = Used.Last!;
            Used.RemoveLast();
            Index.Remove(oldest.Value.Key);
            // Its Skia surface is native memory the collector does not see; the frames drawn with it hold their own
            // reference, and the dispose waits until the render pass that asked for this portrait is over.
            var gone = oldest.Value.Portrait;
            Dispatcher.UIThread.Post(() =>
            {
                gone.Dispose();
                Released++;
            }, DispatcherPriority.Background);
        }

        return portrait;
    }

    internal static void Clear()
    {
        Index.Clear();
        Used.Clear();
        Builds = 0;
        Released = 0;
    }

    private static RenderTargetBitmap Compose(Bitmap art, bool golden)
    {
        var box = TokenGeometry.PortraitBox(golden);
        var size = new PixelSize((int)Math.Ceiling(box.Width * PixelsPerUnit), (int)Math.Ceiling(box.Height * PixelsPerUnit));
        var source = TokenGeometry.ArtSource(art.Size.Width, art.Size.Height, golden);
        var target = new Rect(0, 0, size.Width, size.Height);
        var composed = new RenderTargetBitmap(size, new Vector(96, 96));
        using (var context = composed.CreateDrawingContext())
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
        using (context.PushOpacityMask(MaskOf(golden), target))
        {
            context.DrawImage(art, new Rect(source.X, source.Y, source.Width, source.Height), target);
        }

        Builds++;
        return composed;
    }

    private static IBrush MaskOver(bool golden)
    {
        var box = TokenGeometry.PortraitBox(golden);
        return new ImageBrush(TokenEffects.PortraitMask(golden))
        {
            SourceRect = new RelativeRect(box.X / TokenGeometry.Width, box.Y / TokenGeometry.Height, box.Width / TokenGeometry.Width, box.Height / TokenGeometry.Height, RelativeUnit.Relative),
            Stretch = Stretch.Fill,
        }.ToImmutable();
    }
}

using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// A token's portrait, composed once per card and frame: the art CardArt holds in memory, cut to
/// <see cref="TokenGeometry.ArtSource"/>, scaled with the high-quality filter onto <see cref="TokenGeometry.PortraitBox"/> at
/// <see cref="PixelsPerUnit"/> and masked by the frame's slot (<see cref="TokenEffects.PortraitMask"/>), frozen. The popup
/// and every step of a replay draw the same card again and again: a draw takes it from here and never decodes art or builds a
/// mask. UI thread only; at most <see cref="Capacity"/>, the one used longest ago goes first. Same as the Avalonia one.
/// </summary>
internal static class TokenPortraits
{
    public const int Capacity = 128;

    public const double PixelsPerUnit = 2;

    private static readonly Dictionary<(string CardId, bool Golden), LinkedListNode<((string CardId, bool Golden) Key, Drawing Portrait)>> Index = [];
    private static readonly LinkedList<((string CardId, bool Golden) Key, Drawing Portrait)> Used = new();
    private static readonly Brush[] Masks = [MaskOver(golden: false), MaskOver(golden: true)];

    /// <summary>Portraits composed so far (tests).</summary>
    internal static int Builds { get; private set; }

    internal static int Count => Index.Count;

    /// <summary>
    /// The slot's mask over <see cref="TokenGeometry.PortraitBox"/>: pushed as an opacity mask while something fills that box
    /// (the portrait being composed, or <c>Surface4</c> while the art is missing).
    /// </summary>
    public static Brush MaskOf(bool golden) => Masks[golden ? 1 : 0];

    public static bool TryGet(string cardId, bool golden, [NotNullWhen(true)] out Drawing? portrait)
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
    public static Drawing For(string cardId, bool golden, ImageSource art)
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
        }

        return portrait;
    }

    internal static void Clear()
    {
        Index.Clear();
        Used.Clear();
        Builds = 0;
    }

    private static Drawing Compose(ImageSource art, bool golden)
    {
        var box = TokenGeometry.PortraitBox(golden);
        var width = (int)Math.Ceiling(box.Width * PixelsPerUnit);
        var height = (int)Math.Ceiling(box.Height * PixelsPerUnit);
        var source = TokenGeometry.ArtSource(art.Width, art.Height, golden);
        var fill = new ImageBrush(art)
        {
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(source.X, source.Y, source.Width, source.Height),
            Stretch = Stretch.Fill,
        };
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.PushOpacityMask(MaskOf(golden));
            dc.DrawRectangle(fill, null, new Rect(0, 0, width, height));
            dc.Pop();
        }

        var composed = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        composed.Render(visual);
        composed.Freeze();
        // Drawn on the token with the default filter: the high-quality one softened the art at the overlay's scale 0.7.
        var portrait = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(portrait, BitmapScalingMode.Linear);
        portrait.Children.Add(new ImageDrawing(composed, new Rect(box.X, box.Y, box.Width, box.Height)));
        portrait.Freeze();
        Builds++;
        return portrait;
    }

    private static ImageBrush MaskOver(bool golden)
    {
        var box = TokenGeometry.PortraitBox(golden);
        var mask = new ImageBrush(TokenEffects.PortraitMask(golden))
        {
            Viewbox = new Rect(box.X / TokenGeometry.Width, box.Y / TokenGeometry.Height, box.Width / TokenGeometry.Width, box.Height / TokenGeometry.Height),
            Stretch = Stretch.Fill,
        };
        mask.Freeze();
        return mask;
    }
}

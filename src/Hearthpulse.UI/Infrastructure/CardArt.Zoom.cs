using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// The Battlegrounds hover preview's pictures: its 512 px render, and the lists' 256 px picture that stands in until the
/// render comes or when it cannot be had (<see cref="ArtMotion"/>).
/// </summary>
public static partial class CardArt
{
    /// <summary>
    /// A Battlegrounds card's preview without its 512 px render in memory: the lists' 256 px picture at once if memory
    /// has it, else the first picture to come (fading in); the 512 px render takes its place when it comes, without a fade.
    /// </summary>
    private static async Task ApplyZoomAsync(Control target, string cardId)
    {
        var sharp = GetAsync(ArtKind.BattlegroundsZoom, cardId);
        Memory.TryGetValue(Key(ArtKind.BattlegroundsCard, cardId), out var shown);
        SetSource(target, shown);
        if (shown is null)
        {
            shown = await ArtMotion.FirstAsync(sharp, GetAsync(ArtKind.BattlegroundsCard, cardId));
            var first = shown;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (first is not null && Equals(target.GetValue(BattlegroundsZoomProperty), cardId))
                {
                    SetSource(target, first);
                    FadeIn(target);
                }
            });
            if (first is null)
            {
                return;
            }
        }

        if (await sharp is { } image && !ReferenceEquals(image, shown))
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (Equals(target.GetValue(BattlegroundsZoomProperty), cardId))
                {
                    Settle(target);
                    SetSource(target, image);
                }
            });
        }
    }

    /// <summary>
    /// Whether the art can be drawn at once: memory holds it, or, for the Battlegrounds preview, the lists' 256 px
    /// picture that stands in until the 512 px render comes.
    /// </summary>
    internal static bool Drawable(ArtKind kind, string cardId) =>
        TryGetCached(kind, cardId, out _) || (kind == ArtKind.BattlegroundsZoom && TryGetCached(ArtKind.BattlegroundsCard, cardId, out _));

    /// <summary>The first picture the preview can draw: the art, or for a Battlegrounds card whichever of its two comes first.</summary>
    internal static Task<Bitmap?> GetFirstAsync(ArtKind kind, string cardId) => kind == ArtKind.BattlegroundsZoom
        ? ArtMotion.FirstAsync(GetAsync(ArtKind.BattlegroundsZoom, cardId), GetAsync(ArtKind.BattlegroundsCard, cardId))
        : GetAsync(kind, cardId);

    /// <summary>
    /// A Battlegrounds card's hover preview: the 512 px render, or the 256 px one the lists use when HearthstoneJSON has
    /// no 512 px render or cannot be reached.
    /// </summary>
    internal static async Task<Bitmap?> GetZoomAsync(string cardId) =>
        await GetAsync(ArtKind.BattlegroundsZoom, cardId).ConfigureAwait(false) ?? await GetAsync(ArtKind.BattlegroundsCard, cardId).ConfigureAwait(false);
}

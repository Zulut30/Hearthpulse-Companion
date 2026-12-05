using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.UI.Main.Match;

/// <summary>
/// The card id of a Battlegrounds table or round card that has no minion token (a spell in Bob's offer), else null: the
/// cell draws that card's round portrait in place of the token, and a minion's cell never loads a portrait it does not
/// show (the WPF templates do the same with a trigger on <c>Face</c>).
/// </summary>
internal static class SpellCard
{
    public static readonly IValueConverter Id = new FuncValueConverter<object?, string?>(card => card switch
    {
        MatchBgCardItem { Face: null } item => item.CardId,
        MatchCardView { Face: null } view => view.CardId,
        _ => null,
    });

    /// <summary>Bob's tier of such a card as the shield a token draws it on (<see cref="TokenEffects.Tier"/>), none at 0.</summary>
    public static readonly IValueConverter Tier = new FuncValueConverter<object?, Bitmap?>(card =>
        card is MatchBgCardItem { Face: null, Tier: > 0 } item ? TokenEffects.Tier(item.Tier) : null);
}

using System.Globalization;
using System.Text.Json;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Bench;

/// <summary>
/// How <c>simmatrix</c> reads a card data snapshot of tools/effects/fetch_bg_data.py where CardDb does not: raw
/// HearthstoneJSON flags and the API's "blizzard:&lt;dbfId&gt;" ids. Shared with the tests as source.
/// </summary>
internal static class SnapshotCards
{
    /// <summary>The prefix the Hearthpulse data API v1 gives a card it knows only by dbfId (the season's new Timewarped at 258741).</summary>
    public const string BlizzardPrefix = "blizzard:";

    /// <summary>A HearthstoneJSON flag of a raw card: written as 1 (<c>battlegroundsTimewarpCard</c> in 258741) or as true.</summary>
    public static bool Flag(JsonElement card, string name) =>
        card.TryGetProperty(name, out var value)
        && (value.ValueKind == JsonValueKind.True || (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && number != 0));

    /// <summary>
    /// The card an API item names: by its card id, or by the dbfId of "blizzard:&lt;dbfId&gt;"; a golden card gives its normal
    /// one (<paramref name="golden"/> true). Null when the snapshot's HearthstoneJSON has no such card.
    /// </summary>
    public static Card? Resolve(CardDb cards, string apiId, out bool golden)
    {
        golden = false;
        if (!apiId.StartsWith(BlizzardPrefix, StringComparison.Ordinal))
        {
            return cards.Get(apiId);
        }

        if (!int.TryParse(apiId.AsSpan(BlizzardPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var dbf)
            || cards.Get(dbf) is not { } card)
        {
            return null;
        }

        if (card.BattlegroundsNormalDbfId > 0 && cards.Get(card.BattlegroundsNormalDbfId) is { } normal)
        {
            golden = true;
            return normal;
        }

        return card;
    }
}

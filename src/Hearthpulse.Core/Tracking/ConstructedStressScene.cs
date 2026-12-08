using Hearthpulse.Core.Cards;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// <c>overlay-constructed-stress</c>: 30 deck cards with the locale's longest names plus two added, a long opponent name,
/// more played cards than the panel lists and ten hand marks of every origin. Made up from the card database, so it
/// renders without a kept Constructed log; null without cards.
/// </summary>
public static class ConstructedStressScene
{
    public static ConstructedView? Build(CardDb cards)
    {
        var longest = cards.All
            .Where(c => c.Collectible && c.Type is "MINION" or "SPELL" && c.Name.Length > 0)
            .OrderByDescending(c => c.Name.Length).ThenBy(c => c.Id, StringComparer.Ordinal)
            .DistinctBy(c => c.Name)
            .Take(48)
            .ToList();
        if (longest.Count < 48)
        {
            return null;
        }

        const int deckCount = 18;
        var deck = longest.Take(30)
            .Select((c, i) =>
            {
                var total = i % 3 == 0 && c.Rarity != "LEGENDARY" ? 2 : 1;
                var remaining = i % 4 == 1 ? 0 : i % 5 == 2 && total == 2 ? 1 : total;
                return new DeckCardRow(c.Id, c.Name, c.Cost + (i == 7 ? 10 : 0), remaining, total, c.Rarity, remaining / (double)deckCount, false);
            })
            .Concat(longest.Skip(30).Take(2).Select(c => new DeckCardRow(c.Id, c.Name, c.Cost, 1, 1, c.Rarity, 1.0 / deckCount, true)))
            .OrderBy(r => r.Cost).ThenBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();

        var played = longest.Skip(28).Take(20)
            .Select((c, i) => new PlayedCard(c.Id, c.Name, c.Cost, i % 6 == 0 ? 2 : 1, 1 + (i / 2), i % 5 == 3) { FromDeck = i % 5 == 3 ? 0 : 1 })
            .OrderBy(p => p.Cost).ThenBy(p => p.Name, StringComparer.CurrentCulture)
            .ToList();

        var creator = longest[40];
        var shown = longest[41];
        HandCardOrigin[] origins =
        [
            HandCardOrigin.Mulligan, HandCardOrigin.Mulligan, HandCardOrigin.Coin, HandCardOrigin.Drawn, HandCardOrigin.Created,
            HandCardOrigin.Returned, HandCardOrigin.Shuffled, HandCardOrigin.Stolen, HandCardOrigin.Drawn, HandCardOrigin.Created,
        ];
        var hand = origins
            .Select((origin, i) =>
            {
                var cardId = origin switch
                {
                    HandCardOrigin.Coin => "GAME_005",
                    HandCardOrigin.Returned or HandCardOrigin.Stolen => shown.Id,
                    _ => null,
                };
                var createdBy = origin == HandCardOrigin.Created ? creator.Id : null;
                return new HandSlot(i + 1, origin is HandCardOrigin.Mulligan or HandCardOrigin.Coin ? 1 : 2 + i, cardId, cardId is null ? null : cards.NameOf(cardId),
                    origin is HandCardOrigin.Mulligan or HandCardOrigin.Coin, origin == HandCardOrigin.Coin, createdBy is null ? null : creator.Name)
                {
                    EntityId = 60 + i,
                    CreatedById = createdBy,
                    Origin = origin,
                };
            })
            .ToList();

        return new ConstructedView(11, "Жрец тьмы на воскрешениях и очень длинных комбинациях", true, "HERO_09", "PRIEST", "HERO_07", "WARLOCK",
            "Чернокнижникисключительнодлинноеимя#12345", deck, deckCount, 6, played, hand, 9, hand.Count, 0, null, null);
    }
}

using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>Minions pinned in the hub's Library: the tavern slots that offer one, and how many tiers the Library has.</summary>
public sealed class BgMinionPinsTests
{
    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"BG_A","dbfId":1,"name":"A","type":"MINION","techLevel":2,"isBattlegroundsPoolMinion":true,"battlegroundsPremiumDbfId":2},
          {"id":"BG_A_G","dbfId":2,"name":"A","type":"MINION","techLevel":2,"battlegroundsNormalDbfId":1},
          {"id":"BG_B","dbfId":3,"name":"B","type":"MINION","techLevel":3,"isBattlegroundsPoolMinion":true},
          {"id":"BG_SEVEN","dbfId":4,"name":"Seven","type":"MINION","techLevel":7,"isBattlegroundsPoolMinion":true}
        ]
        """)));

    private static BgMinion M(string id) => new(id, id, 1, 1, false, 2, []);

    [Fact]
    public void A_pinned_minion_is_found_in_the_tavern_golden_or_not()
    {
        Assert.Equal([0, 2], ShopSlots([M("BG_A"), M("BG_B"), M("BG_A_G")], ["BG_A"]));
        Assert.Empty(ShopSlots([M("BG_A"), M("BG_B")], []));
        Assert.Empty(ShopSlots([], ["BG_A"]));

        static IReadOnlyList<int> ShopSlots(IReadOnlyList<BgMinion> shop, IReadOnlyCollection<string> pins) =>
            [.. BgMinionPins.ShopSlots(shop, pins, Cards).Order()];
    }

    [Fact]
    public void The_library_has_tier_seven_while_the_pool_or_the_lobby_has_it()
    {
        Assert.Equal(7, BgMinionPins.LibraryTiers(6, Cards.BattlegroundsMinions));
        Assert.Equal(6, BgMinionPins.LibraryTiers(6, Cards.BattlegroundsMinions.Where(c => c.TechLevel < 7)));
        Assert.Equal(7, BgMinionPins.LibraryTiers(7, []));
        Assert.Equal(6, BgMinionPins.LibraryTiers(0, []));
    }
}

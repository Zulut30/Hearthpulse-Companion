using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The main tribe of the player's own board (contract K1 of TASK-2026-12-02-bg-overlay-redesign): what a Battlegrounds
/// choice records as its table and what the Timewarped tavern's letters are looked up by.
/// </summary>
public sealed class BgTableTribeTests
{
    [Fact]
    public void An_empty_board_has_no_table()
    {
        Assert.Null(BgTableTribe.Of([]));
    }

    [Fact]
    public void The_tribe_most_minions_share_is_the_table()
    {
        var table = BgTableTribe.Of([["BEAST"], ["BEAST"], ["MECHANICAL"], ["BEAST"], ["MECHANICAL"]]);

        Assert.Equal(new BgTableTribe("BEAST", 3, 5), table);
        Assert.Equal("BEAST", table!.Key);
    }

    [Fact]
    public void An_amalgam_counts_for_every_tribe()
    {
        var table = BgTableTribe.Of([["ALL"], ["PIRATE"], ["ALL"], ["DEMON"], ["PIRATE"]]);

        Assert.Equal(new BgTableTribe("PIRATE", 4, 5), table);
    }

    [Fact]
    public void A_minion_of_two_tribes_counts_for_both_once()
    {
        var table = BgTableTribe.Of([["MECHANICAL", "PIRATE"], ["PIRATE", "PIRATE"], ["MECHANICAL"], ["PIRATE"]]);

        Assert.Equal(new BgTableTribe("PIRATE", 3, 4), table);
    }

    [Fact]
    public void A_tie_goes_to_the_first_tribe_in_ordinal_order()
    {
        Assert.Equal(new BgTableTribe("DEMON", 1, 2), BgTableTribe.Of([["MURLOC"], ["DEMON"]]));
        Assert.Equal(new BgTableTribe("BEAST", 2, 3), BgTableTribe.Of([["MECHANICAL"], ["ALL"], ["BEAST"]]));
    }

    [Fact]
    public void A_board_without_tribes_is_mixed_with_no_count()
    {
        var table = BgTableTribe.Of([[], ["INVALID"], [""]]);

        Assert.Equal(new BgTableTribe("MIXED", 0, 3), table);
        Assert.Equal("MIXED", table!.Key);
    }

    [Fact]
    public void A_board_of_amalgams_alone_is_mixed()
    {
        Assert.Equal(new BgTableTribe("MIXED", 0, 2), BgTableTribe.Of([["ALL"], ["ALL"]]));
    }

    [Fact]
    public void Under_the_minimum_the_key_is_mixed_and_the_tribe_stays()
    {
        var table = BgTableTribe.Of([["UNDEAD"], ["UNDEAD"], ["NAGA"], [], ["DRAGON"], ["QUILBOAR"], ["ELEMENTAL"]])!;

        Assert.Equal(BgTableTribe.MinCount - 1, table.Count);
        Assert.Equal("UNDEAD", table.Tribe);
        Assert.Equal(7, table.Size);
        Assert.Equal("MIXED", table.Key);
        Assert.Equal("UNDEAD", (table with { Count = BgTableTribe.MinCount }).Key);
    }
}

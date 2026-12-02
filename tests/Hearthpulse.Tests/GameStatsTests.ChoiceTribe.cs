using System.Text.Json;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Pool;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The 6th element of a Battlegrounds choice in the game record (TASK-2026-12-02-bg-overlay-redesign AC11a, contract K2):
/// [tribe, n, size], the main tribe of the player's own board when the choice opened, in <c>bg.choices</c> of the record
/// only; the shared game of <c>/v1/games</c> keeps its five elements.
/// </summary>
public sealed partial class GameStatsTests
{
    // The Timewarped tavern's offer of the owner's log of 2026-12-02, 11:15:48 (choice id=2).
    private static readonly string[] TavernOffer = ["BG37_Giant_805", "BG37_Giant_911", "BG34_Treasure_610", "BG34_Giant_202", "BG37_HeroPowerSpell_000"];

    private static BgChoice[] TableChoices() =>
    [
        new BgChoice(9, "discover", "BG34_BlackMarket", TavernOffer, ["BG37_Giant_911"]) { Table = new BgTableTribe("MECHANICAL", 4, 6) },
        // An empty board when it opened: no element.
        new BgChoice(1, "discover", "BG25_032", ["BG24_017", "BG26_174"], ["BG26_174"]),
        new BgChoice(6, "trinket", null, ["BG30_MagicItem_401", "BG30_MagicItem_402"], ["BG30_MagicItem_401"]) { Table = new BgTableTribe("MIXED", 0, 2) },
    ];

    [Fact]
    public void A_battlegrounds_choice_carries_the_board_tribe_as_its_sixth_element_and_the_shared_game_keeps_five()
    {
        var details = new PoolDetails(12, 5, 1, null, ["BEAST", "MECHANICAL"], "MECHANICAL", [new PoolMinion("BG_BEAST_1", false, 4, 4)], [], [], [], [])
        {
            Choices = TableChoices(),
        };
        var game = new GameRecord { Key = "k", Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS", Result = "Win", Placement = 3, HeroCardId = "BG_HERO_1" };
        var pool = new PoolGame(new string('b', 32), "solo", 6500, ["BG_HERO_1", "BG_HERO_2"], "BG_HERO_1", 3) { Details = details };

        var record = GameStatsRecord.Build(game, new string('c', 32), null, pool, null, "0.30.0")!;

        const string offer = """["BG37_Giant_805","BG37_Giant_911","BG34_Treasure_610","BG34_Giant_202","BG37_HeroPowerSpell_000"]""";
        Assert.Equal(
            $$"""[[9,"discover","BG34_BlackMarket",{{offer}},["BG37_Giant_911"],["MECHANICAL",4,6]],"""
            + """[1,"discover","BG25_032",["BG24_017","BG26_174"],["BG26_174"]],"""
            + """[6,"trinket",null,["BG30_MagicItem_401","BG30_MagicItem_402"],["BG30_MagicItem_401"],["MIXED",0,2]]]""",
            record["bg"]!["choices"]!.ToJsonString());
        Assert.Equal(
            $$"""[[9,"discover","BG34_BlackMarket",{{offer}},["BG37_Giant_911"]],"""
            + """[1,"discover","BG25_032",["BG24_017","BG26_174"],["BG26_174"]],"""
            + """[6,"trinket",null,["BG30_MagicItem_401","BG30_MagicItem_402"],["BG30_MagicItem_401"]]]""",
            JsonSerializer.Serialize(PoolClient.Row(pool)["choices"]));
    }

    [Fact]
    public void The_table_of_a_live_choice_reaches_the_record_through_the_pool_game()
    {
        var outcome = new GameOutcome("Battlegrounds", "Win", 3, 6500, null, "BG_HERO_1", ["BG_HERO_1", "BG_HERO_2"])
        {
            GameType = "GT_BATTLEGROUNDS",
            Details = new BgGameDetails(12, 5, 1, null, ["BEAST", "MECHANICAL"], [new BgMinion("BG_BEAST_1", "Beast", 4, 4, false, 1, [])], [], [], [], [])
            {
                Choices = TableChoices(),
            },
        };
        var pool = PoolGame.From(outcome, id => id, _ => [], details: true, secret: new string('5', 64))!;
        Assert.Equal([new BgTableTribe("MECHANICAL", 4, 6), null, new BgTableTribe("MIXED", 0, 2)], pool.Details!.Choices.Select(c => c.Table));

        var game = new GameRecord { Key = "k", Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS", Result = "Win", Placement = 3, HeroCardId = "BG_HERO_1" };
        var choices = GameStatsRecord.Build(game, new string('c', 32), null, pool, null, "0.30.0")!["bg"]!["choices"]!.AsArray();
        Assert.Equal([6, 5, 6], choices.Select(c => c!.AsArray().Count));
        Assert.Equal("""["MECHANICAL",4,6]""", choices[0]![5]!.ToJsonString());
    }
}

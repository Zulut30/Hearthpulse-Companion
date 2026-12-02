using System.Globalization;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Pool;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The hero power presses of a Battlegrounds game record, <c>bg.hp</c> (TASK-2026-12-02-bg-overlay-redesign AC13a,
/// contract K3): a synthetic log through a <see cref="GameSession"/> to the record the uploader builds. Only a game the
/// app saw from the hero pick has the field ([] without a press); one picked up after a reconnect or found when the app
/// started has none.
/// </summary>
public sealed partial class GameStatsTests
{
    private const string HeroPower = "TB_BaconShop_HP_050";

    private static readonly CardDb HeroPowerCards = CardDb.Parse("enUS", new MemoryStream("""
        [
          {"id":"TB_BaconShop_HERO_50","dbfId":59000,"name":"Tess","type":"HERO"},
          {"id":"BG20_HERO_102","dbfId":59001,"name":"Other","type":"HERO"}
        ]
        """u8.ToArray()));

    /// <summary>
    /// A Battlegrounds game placed 5th: with <paramref name="pick"/> the hero pick (two heroes in hand under the placeholder,
    /// then Tess), else Tess from the first line, as after a reconnect; the hero power pressed on each turn of
    /// <paramref name="presses"/> (a Battlegrounds round), a reroll on turn 2 and a passive power's trigger on turn 3.
    /// </summary>
    private static List<string> HeroPowerGame(bool pick, params int[] presses)
    {
        var lines = new List<string>
        {
            "DebugPrintPower() - CREATE_GAME",
            "DebugPrintPower() -     GameEntity EntityID=1",
            "DebugPrintPower() -         tag=CARDTYPE value=GAME",
            "DebugPrintPower() -     Player EntityID=2 PlayerID=1 GameAccountId=[hi=144115198130930503 lo=11]",
            "DebugPrintPower() -         tag=CONTROLLER value=1",
            "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            $"DebugPrintPower() -         tag=HERO_ENTITY value={(pick ? 5 : 10)}",
            "DebugPrintPower() -     Player EntityID=3 PlayerID=9 GameAccountId=[hi=0 lo=0]",
            "DebugPrintPower() -         tag=CONTROLLER value=9",
            "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            "DebugPrintPower() -         tag=BACON_DUMMY_PLAYER value=1",
            "DebugPrintGame() - GameType=GT_BATTLEGROUNDS",
            "DebugPrintGame() - PlayerID=1, PlayerName=Me#1234",
            "DebugPrintGame() - PlayerID=9, PlayerName=Rival#4321",
        };
        if (pick)
        {
            lines.AddRange(HeroEntity(5, "TB_BaconShop_HERO_PH", "PLAY", 0));
            lines.AddRange(HeroEntity(6, "TB_BaconShop_HERO_50", "HAND", 1));
            lines.AddRange(HeroEntity(7, "BG20_HERO_102", "HAND", 2));
            // Lines enough for the pick to be on screen for a publication.
            lines.AddRange(Enumerable.Repeat("DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=BEGIN_MULLIGAN ", 10));
            lines.Add("DebugPrintPower() - TAG_CHANGE Entity=[entityName=X id=7 zone=HAND zonePos=2 cardId=BG20_HERO_102 player=1] tag=ZONE value=SETASIDE ");
            lines.Add("DebugPrintPower() - TAG_CHANGE Entity=[entityName=X id=6 zone=HAND zonePos=1 cardId=TB_BaconShop_HERO_50 player=1] tag=ZONE value=SETASIDE ");
            lines.Add("DebugPrintPower() - TAG_CHANGE Entity=Me#1234 tag=HERO_ENTITY value=10 ");
        }

        lines.AddRange(HeroEntity(10, "TB_BaconShop_HERO_50", "PLAY", 0, "tag=PLAYER_ID value=1", "tag=HEALTH value=30", "tag=PLAYER_LEADERBOARD_PLACE value=1"));
        lines.AddRange([
            "DebugPrintPower() - FULL_ENTITY - Creating ID=11 CardID=" + HeroPower,
            "DebugPrintPower() -     tag=CONTROLLER value=1",
            "DebugPrintPower() -     tag=CARDTYPE value=HERO_POWER",
            "DebugPrintPower() -     tag=ZONE value=PLAY",
            "DebugPrintPower() - FULL_ENTITY - Creating ID=12 CardID=TB_BaconShop_HP_056",
            "DebugPrintPower() -     tag=CONTROLLER value=1",
            "DebugPrintPower() -     tag=CARDTYPE value=HERO_POWER",
            "DebugPrintPower() -     tag=ZONE value=PLAY",
            "DebugPrintPower() - FULL_ENTITY - Creating ID=42 CardID=TB_BaconShop_8p_Reroll_Button",
            "DebugPrintPower() -     tag=CONTROLLER value=1",
            "DebugPrintPower() -     tag=CARDTYPE value=GAME_MODE_BUTTON",
            "DebugPrintPower() -     tag=ZONE value=PLAY",
        ]);
        for (var turn = 1; turn <= 8; turn++)
        {
            lines.Add($"DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=TURN value={(2 * turn) - 1} ");
            if (turn == 2)
            {
                lines.AddRange(HeroPowerBlock("PLAY", 42, "TB_BaconShop_8p_Reroll_Button"));
            }

            if (turn == 3)
            {
                lines.AddRange(HeroPowerBlock("TRIGGER", 12, "TB_BaconShop_HP_056"));
            }

            for (var i = presses.Count(p => p == turn); i > 0; i--)
            {
                lines.AddRange(HeroPowerBlock("PLAY", 11, HeroPower));
            }
        }

        lines.AddRange([
            "DebugPrintPower() - TAG_CHANGE Entity=Me#1234 tag=PLAYSTATE value=LOST ",
            "DebugPrintPower() - TAG_CHANGE Entity=10 tag=PLAYER_LEADERBOARD_PLACE value=5 ",
            "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE ",
        ]);
        return lines;
    }

    private static string[] HeroEntity(int id, string cardId, string zone, int position, params string[] tags) =>
    [
        $"DebugPrintPower() - FULL_ENTITY - Creating ID={id} CardID={cardId}",
        "DebugPrintPower() -     tag=CONTROLLER value=1",
        "DebugPrintPower() -     tag=CARDTYPE value=HERO",
        .. position > 0 ? [$"DebugPrintPower() -     tag=ZONE_POSITION value={position}"] : Array.Empty<string>(),
        .. tags.Select(t => "DebugPrintPower() -     " + t),
        $"DebugPrintPower() -     tag=ZONE value={zone}",
    ];

    /// <summary>A block whose source is our entity, as a real log writes it; a PLAY of a hero power holds its POWER block.</summary>
    private static string[] HeroPowerBlock(string type, int id, string cardId)
    {
        var source = $"[entityName=X id={id} zone=PLAY zonePos=0 cardId={cardId} player=1]";
        const string Tail = " EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ";
        return type == "PLAY"
            ?
            [
                $"DebugPrintPower() - BLOCK_START BlockType=PLAY Entity={source}{Tail}",
                $"DebugPrintPower() -     BLOCK_START BlockType=POWER Entity={source}{Tail}",
                "DebugPrintPower() -     BLOCK_END",
                "DebugPrintPower() - BLOCK_END",
            ]
            : [$"DebugPrintPower() - BLOCK_START BlockType={type} Entity={source}{Tail}", "DebugPrintPower() - BLOCK_END"];
    }

    /// <summary>
    /// The log through a session (batches of 5 lines, 200 ms of clock apart, a tick after each, as LiveOddsTests replays
    /// one), then the record the uploader builds from its history row and the finished game.
    /// </summary>
    private JsonObject? HeroPowerRecord(IEnumerable<string> body, bool recovered = false)
    {
        var history = new HistoryStore(Path.Combine(_folder, $"hp-{Guid.NewGuid():N}.db"));
        using var memory = new HearthstoneMemory();
        var now = new DateTime(2026, 12, 2, 12, 30, 0, DateTimeKind.Utc);
        var session = new GameSession(history, memory)
        {
            Clock = () => now,
            IsHearthstoneRunning = () => true,
            ReadsMemory = false,
            WarmUpSimulator = () => { },
            Cards = HeroPowerCards,
        };
        GameOutcome? finished = null;
        session.GameFinished += o => finished = o;
        session.OnSessionStarted("Hearthstone_" + now.ToString("yyyy_MM_dd_HH_mm_ss", CultureInfo.InvariantCulture), now, attachedMidSession: false);
        foreach (var batch in body.Select(l => "D 12:30:00.0000000 GameState." + l).Chunk(5))
        {
            now = now.AddMilliseconds(200);
            session.OnLines("Power.log", batch, catchingUp: false);
            session.OnTick();
        }

        foreach (var wait in new[] { 1, 60 })
        {
            now = now.AddSeconds(wait);
            session.OnTick();
        }

        Assert.NotNull(finished);
        using var uploader = FieldsUploader(history, HeroPowerCards);
        return uploader.Build(recovered ? finished with { Recovered = true, Details = null, OfferedHeroes = null } : finished)?["bg"]?.AsObject();
    }

    private static JsonArray Presses(params int[] turns) => new(turns.Select(t => (JsonNode?)new JsonArray(t, HeroPower)).ToArray());

    [Fact]
    public void A_game_seen_from_the_hero_pick_sends_each_press_with_its_turn_and_hero_power()
    {
        var bg = HeroPowerRecord(HeroPowerGame(pick: true, 2, 4, 4, 7))!;
        Assert.True(JsonNode.DeepEquals(Presses(2, 4, 4, 7), bg["hp"]), bg["hp"]?.ToJsonString());
        Assert.Equal(5, (int)bg["placement"]!);
        Assert.Equal(2, bg["offered"]!.AsArray().Count);
    }

    [Fact]
    public void A_game_seen_from_the_hero_pick_without_a_press_sends_an_empty_list()
    {
        var bg = HeroPowerRecord(HeroPowerGame(pick: true))!;
        Assert.Equal("[]", bg["hp"]!.ToJsonString());
    }

    [Fact]
    public void A_game_picked_up_after_the_hero_pick_or_found_at_start_sends_no_presses()
    {
        var reconnect = HeroPowerRecord(HeroPowerGame(pick: false, 2, 4))!;
        Assert.False(reconnect.ContainsKey("hp"));
        Assert.True(reconnect.ContainsKey("tierups") || reconnect.ContainsKey("plays"), "the rest of the live details are still sent");

        var recovered = HeroPowerRecord(HeroPowerGame(pick: true, 2, 4), recovered: true)!;
        Assert.False(recovered.ContainsKey("hp"));
    }

    [Fact]
    public void At_most_200_presses_reach_the_record()
    {
        var details = new PoolDetails(9, 3, 0, null, [], null, [], [], [], [], [])
        {
            HeroPowers = Enumerable.Range(0, 230).Select(i => new BgHeroPower(i / 10, HeroPower)).ToList(),
        };
        var game = new GameRecord { Key = "k", Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS", Result = "Loss", Placement = 5, HeroCardId = "TB_BaconShop_HERO_50" };
        var pool = new PoolGame(new string('b', 32), "solo", 6500, ["TB_BaconShop_HERO_50"], "TB_BaconShop_HERO_50", 5) { Details = details };
        var hp = GameStatsRecord.Build(game, new string('c', 32), null, pool, null, "0.30.0")!["bg"]!["hp"]!.AsArray();
        Assert.Equal(PoolDetails.MaxHeroPowers, hp.Count);
        Assert.Equal("[19,\"TB_BaconShop_HP_050\"]", hp[^1]!.ToJsonString());
    }
}

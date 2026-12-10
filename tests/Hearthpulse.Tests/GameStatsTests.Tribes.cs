using System.Globalization;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Pool;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// Lobby tribes leave the PC only as read from the game client's memory. Without a read (macOS, Linux without ptrace,
/// memory reading off) the overlay lists the tribes seen in the shop, a partial guess: neither the game record nor the
/// shared game carries it, as the history row does not.
/// </summary>
public sealed partial class GameStatsTests
{
    private static readonly CardDb TribeCards = CardDb.Parse("enUS", new MemoryStream("""
        [
          {"id":"TB_BaconShop_HERO_50","dbfId":59000,"name":"Tess","type":"HERO"},
          {"id":"BG20_HERO_102","dbfId":59001,"name":"Other","type":"HERO"},
          {"id":"BGS_Murloc","dbfId":59100,"name":"Shop Murloc","type":"MINION","races":["MURLOC"],"techLevel":1,"isBattlegroundsPoolMinion":true}
        ]
        """u8.ToArray()));

    /// <summary>The hero power game with a Murloc dealt to Bob's shop on the first turn.</summary>
    private static List<string> GameWithAShopMurloc()
    {
        var lines = HeroPowerGame(pick: true);
        var turnOne = lines.IndexOf("DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=TURN value=1 ");
        lines.InsertRange(turnOne + 1,
        [
            "DebugPrintPower() - FULL_ENTITY - Creating ID=50 CardID=BGS_Murloc",
            "DebugPrintPower() -     tag=CONTROLLER value=9",
            "DebugPrintPower() -     tag=CARDTYPE value=MINION",
            "DebugPrintPower() -     tag=ZONE value=PLAY",
        ]);
        return lines;
    }

    [Fact]
    public void Tribes_seen_only_in_the_shop_reach_neither_the_game_record_nor_the_shared_game()
    {
        var history = TestHistory.At(Path.Combine(_folder, $"tribes-{Guid.NewGuid():N}.db"));
        using var memory = new HearthstoneMemory();
        var now = new DateTime(2026, 12, 2, 12, 30, 0, DateTimeKind.Utc);
        var session = new GameSession(history, memory)
        {
            Clock = () => now,
            IsHearthstoneRunning = () => true,
            ReadsMemory = false,
            WarmUpSimulator = () => { },
            Cards = TribeCards,
        };
        GameOutcome? finished = null;
        BattlegroundsView? seen = null;
        session.GameFinished += o => finished = o;
        session.SnapshotChanged += s => seen = s.Battlegrounds ?? seen;
        session.OnSessionStarted("Hearthstone_" + now.ToString("yyyy_MM_dd_HH_mm_ss", CultureInfo.InvariantCulture), now, attachedMidSession: false);
        foreach (var batch in GameWithAShopMurloc().Select(l => "D 12:30:00.0000000 GameState." + l).Chunk(5))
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

        // The overlay showed the shop's guess, unconfirmed.
        Assert.NotNull(seen);
        Assert.Contains("MURLOC", seen.Races);
        Assert.False(seen.RacesConfirmed);

        Assert.NotNull(finished);
        Assert.Null(history.Game(finished.Key!)!.Races);
        Assert.Empty(finished.Details!.Tribes);

        using var uploader = FieldsUploader(history, TribeCards);
        var bg = uploader.Build(finished)!["bg"]!.AsObject();
        Assert.False(bg.ContainsKey("tribes"), bg.ToJsonString());
        Assert.True(bg.ContainsKey("tierups") || bg.ContainsKey("plays"), "the rest of the live details are still sent");

        var shared = PoolGame.From(finished, TribeCards.BaseHeroId, id => TribeCards.Get(id)?.Races ?? [], details: true, new string('a', 64))!;
        Assert.Empty(shared.Details!.Tribes);
    }

    [Fact]
    public void Tribes_read_from_the_client_are_sent()
    {
        var details = new PoolDetails(9, 3, 0, null, ["BEAST", "MURLOC"], null, [], [], [], [], []);
        var game = new GameRecord { Key = "k", Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS", Result = "Loss", Placement = 5, HeroCardId = "TB_BaconShop_HERO_50" };
        var pool = new PoolGame(new string('b', 32), "solo", 6500, ["TB_BaconShop_HERO_50"], "TB_BaconShop_HERO_50", 5) { Details = details };

        var bg = GameStatsRecord.Build(game, new string('c', 32), null, pool, null, "0.30.0")!["bg"]!;

        Assert.Equal("[\"BEAST\",\"MURLOC\"]", bg["tribes"]!.ToJsonString());
    }

    /// <summary>Records take a fight's damage only in 0-100 (server/pool/src/events.js): a larger value is clamped, not dropped.</summary>
    [Fact]
    public void Fight_damage_is_clamped_to_what_game_records_take()
    {
        var combats = new List<CombatRecord>
        {
            new(4, 3, "BG20_HERO_102", "Loss", 140, 0),
            new(5, 3, "BG20_HERO_102", "Win", 0, 12),
        };
        var d = new BgGameDetails(9, 3, 0, null, [], [], [], [], [], combats);

        var fights = PoolDetails.From(d, races: null).Combats;

        Assert.Equal([(PoolDetails.MaxDamage, 0), (0, 12)], fights.Select(f => (f.Taken, f.Dealt)));
        Assert.Equal(100, PoolDetails.MaxDamage);
    }
}

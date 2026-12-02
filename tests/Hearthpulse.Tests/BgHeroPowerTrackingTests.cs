using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Pool;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The player's hero power presses in Battlegrounds as the tracker records them (TASK-2026-12-02-bg-overlay-redesign
/// AC13a, contract K3), and the MEGA_WINDFURY keyword of a minion (the tag AC8 needs). A press is the PLAY block of a hero
/// power the local player controls, in the tavern: the rule of the replay's POWER step and the capture's hero_power. The
/// block lines are those of a real log (a hero power used in a Ranked game of 2026-11-25: its PLAY block holds a POWER
/// block); in the owner's Battlegrounds games of 2026-12-02 the heroes' powers were passive and opened TRIGGER blocks only.
/// </summary>
public sealed class BgHeroPowerTrackingTests
{
    private const int Me = 5;
    private const int Bob = 13;
    private const int Partner = 6;
    private const string Power = "TB_BaconShop_HP_050";

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream("""
        [
          {"id":"TB_BaconShop_HERO_50","dbfId":59000,"name":"Tess","type":"HERO"},
          {"id":"BG_WIND","dbfId":59001,"name":"Wind","type":"MINION","techLevel":3}
        ]
        """u8.ToArray()));

    /// <summary>
    /// A game of <paramref name="gameType"/> on the tavern of turn 1, with the player's hero, hero power 21 and the tavern
    /// buttons (reroll 22, freeze 23, upgrade 24: GAME_MODE_BUTTON; buy 25: MOVE_MINION_HOVER_TARGET) as a real log has
    /// them, a passive hero power 26 of the player's, and a Duos partner's hero power 27.
    /// </summary>
    private static (PowerParser Parser, BattlegroundsTracker Tracker) Start(string gameType, params string[] bodies)
    {
        var parser = new PowerParser(new DateOnly(2026, 12, 2));
        var tracker = new BattlegroundsTracker { Cards = Cards };
        parser.AddListener(tracker);
        string[] setup =
        [
            "DebugPrintPower() - CREATE_GAME",
            "DebugPrintPower() -     GameEntity EntityID=4",
            "DebugPrintPower() -         tag=CARDTYPE value=GAME",
            "DebugPrintPower() -         tag=TURN value=1",
            $"DebugPrintPower() -     Player EntityID=14 PlayerID={Me} GameAccountId=[hi=144115198130930503 lo=11]",
            $"DebugPrintPower() -         tag=CONTROLLER value={Me}",
            "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            "DebugPrintPower() -         tag=HERO_ENTITY value=20",
            $"DebugPrintPower() -     Player EntityID=15 PlayerID={Bob} GameAccountId=[hi=0 lo=0]",
            $"DebugPrintPower() -         tag=CONTROLLER value={Bob}",
            "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            "DebugPrintPower() -         tag=BACON_DUMMY_PLAYER value=1",
            $"DebugPrintGame() - GameType={gameType}",
            $"DebugPrintGame() - PlayerID={Me}, PlayerName=Me#1234",
            $"DebugPrintGame() - PlayerID={Bob}, PlayerName=The Innkeeper",
            .. Entity(20, "TB_BaconShop_HERO_50", Me, "PLAY", "HERO"),
            .. Entity(21, Power, Me, "PLAY", "HERO_POWER"),
            .. Entity(22, "TB_BaconShop_8p_Reroll_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
            .. Entity(23, "TB_BaconShopLockAll_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
            .. Entity(24, "TB_BaconShopTechUp02_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
            .. Entity(25, "TB_BaconShop_DragBuy", Me, "PLAY", "MOVE_MINION_HOVER_TARGET"),
            .. Entity(26, "TB_BaconShop_HP_056", Me, "PLAY", "HERO_POWER"),
            .. Entity(27, "TB_BaconShop_HP_085", Partner, "PLAY", "HERO_POWER"),
        ];
        var lines = setup.Concat(bodies);
        foreach (var line in lines)
        {
            parser.Feed("D 12:30:00.0000000 GameState." + line);
        }

        parser.Flush();
        return (parser, tracker);
    }

    private static string[] Entity(int id, string cardId, int controller, string zone, string type, params string[] tags) =>
    [
        $"DebugPrintPower() - FULL_ENTITY - Creating ID={id} CardID={cardId}",
        $"DebugPrintPower() -     tag=ZONE value={zone}",
        $"DebugPrintPower() -     tag=CONTROLLER value={controller}",
        $"DebugPrintPower() -     tag=CARDTYPE value={type}",
        .. tags.Select(t => "DebugPrintPower() -     " + t),
    ];

    private static string Source(int id, string cardId, int player) => $"[entityName=X id={id} zone=PLAY zonePos=0 cardId={cardId} player={player}]";

    /// <summary>A PLAY block with the POWER block inside it, as a hero power used in a real log.</summary>
    private static string[] Press(int id = 21, string cardId = Power, int player = Me) =>
    [
        $"DebugPrintPower() - BLOCK_START BlockType=PLAY Entity={Source(id, cardId, player)} EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        "DebugPrintPower() -     TAG_CHANGE Entity=Me#1234 tag=RESOURCES_USED value=2 ",
        $"DebugPrintPower() -     BLOCK_START BlockType=POWER Entity={Source(id, cardId, player)} EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        "DebugPrintPower() -     BLOCK_END",
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>A block of another type: a passive power's TRIGGER, a button's PLAY.</summary>
    private static string[] Block(string type, int id, string cardId, int player = Me) =>
    [
        $"DebugPrintPower() - BLOCK_START BlockType={type} Entity={Source(id, cardId, player)} EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        "DebugPrintPower() - BLOCK_END",
    ];

    /// <summary>The tavern of Battlegrounds turn <paramref name="turn"/> (game TURN 2·turn − 1).</summary>
    private static string Tavern(int turn) => $"DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=TURN value={(2 * turn) - 1} ";

    private static string Fight(bool on) => $"DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=BOARD_VISUAL_STATE value={(on ? 2 : 1)} ";

    private static IReadOnlyList<BgHeroPower> Presses((PowerParser Parser, BattlegroundsTracker Tracker) game) =>
        game.Tracker.BuildView(game.Parser.Game!).HeroPowers;

    [Fact]
    public void Each_press_is_kept_with_its_turn_and_hero_power_twice_in_one_turn_too()
    {
        var game = Start("GT_BATTLEGROUNDS",
        [
            Tavern(2), .. Press(),
            Tavern(4), .. Press(), .. Press(),
            Tavern(7), .. Press(),
        ]);

        Assert.Equal([new BgHeroPower(2, Power), new BgHeroPower(4, Power), new BgHeroPower(4, Power), new BgHeroPower(7, Power)], Presses(game));
    }

    [Fact]
    public void Tavern_buttons_buying_a_passive_power_a_partners_power_and_one_used_in_a_fight_are_no_press()
    {
        var game = Start("GT_BATTLEGROUNDS_DUO",
        [
            Tavern(3),
            .. Block("PLAY", 22, "TB_BaconShop_8p_Reroll_Button"),
            .. Block("PLAY", 23, "TB_BaconShopLockAll_Button"),
            .. Block("PLAY", 24, "TB_BaconShopTechUp02_Button"),
            .. Block("PLAY", 25, "TB_BaconShop_DragBuy"),
            .. Block("TRIGGER", 26, "TB_BaconShop_HP_056"),
            .. Block("TRIGGER", 21, Power),
            .. Press(27, "TB_BaconShop_HP_085", Partner),
            Fight(on: true), .. Press(), Fight(on: false),
            Tavern(4), .. Press(),
        ]);

        Assert.Equal([new BgHeroPower(4, Power)], Presses(game));
    }

    [Fact]
    public void A_second_hero_power_of_the_player_counts_under_its_own_card()
    {
        var game = Start("GT_BATTLEGROUNDS", [Tavern(5), .. Press(26, "TB_BaconShop_HP_056"), .. Press()]);
        Assert.Equal([new BgHeroPower(5, "TB_BaconShop_HP_056"), new BgHeroPower(5, Power)], Presses(game));
    }

    [Fact]
    public void A_game_without_a_press_has_none_and_a_ranked_hero_power_is_no_battlegrounds_press()
    {
        Assert.Empty(Presses(Start("GT_BATTLEGROUNDS", Tavern(2), Tavern(3))));

        // The player's own card in hand names the local player of a Ranked game: the power is the player's, the mode is not.
        var ranked = Start("GT_RANKED", [.. Entity(40, "CS2_029", Me, "HAND", "SPELL"), Tavern(2), .. Press()]);
        Assert.Equal(Me, ranked.Parser.Game!.LocalPlayerId);
        Assert.Empty(Presses(ranked));
    }

    [Fact]
    public void At_most_200_presses_are_kept_the_first_ones()
    {
        var bodies = new List<string>();
        for (var turn = 1; turn <= 21; turn++)
        {
            bodies.Add(Tavern(turn));
            for (var i = 0; i < 10; i++)
            {
                bodies.AddRange(Press());
            }
        }

        var presses = Presses(Start("GT_BATTLEGROUNDS", [.. bodies]));
        Assert.Equal(PoolDetails.MaxHeroPowers, presses.Count);
        Assert.Equal(new BgHeroPower(20, Power), presses[^1]);
    }

    [Fact]
    public void A_new_game_starts_without_the_last_ones_presses()
    {
        var game = Start("GT_BATTLEGROUNDS", [Tavern(2), .. Press()]);
        Assert.Single(Presses(game));
        game.Parser.Feed("D 12:40:00.0000000 GameState.DebugPrintPower() - CREATE_GAME");
        game.Parser.Feed("D 12:40:00.0000000 GameState.DebugPrintPower() -     GameEntity EntityID=4");
        game.Parser.Feed("D 12:40:00.0000000 GameState.DebugPrintPower() -         tag=CARDTYPE value=GAME");
        game.Parser.Flush();
        Assert.Empty(Presses(game));
    }

    [Fact]
    public void A_golden_minion_with_mega_windfury_lists_it_after_windfury()
    {
        var game = Start("GT_BATTLEGROUNDS",
        [
            Tavern(6),
            .. Entity(30, "BG_WIND", Me, "PLAY", "MINION", "tag=ATK value=8", "tag=HEALTH value=8", "tag=PREMIUM value=1", "tag=ZONE_POSITION value=1",
                "tag=WINDFURY value=1", "tag=MEGA_WINDFURY value=1", "tag=TAUNT value=1"),
        ]);

        var minion = Assert.Single(game.Tracker.BuildView(game.Parser.Game!).Board);
        Assert.Equal(["TAUNT", "WINDFURY", "MEGA_WINDFURY"], minion.Keywords);
    }
}

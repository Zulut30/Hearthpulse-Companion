using System.Text;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

/// <summary>
/// The tests that read and, with <c>HEARTHPULSE_GOLDEN_UPDATE=1</c>, write the golden replays: one at a time, so an update
/// never writes a kept log while the other class reads it.
/// </summary>
[CollectionDefinition(nameof(GoldenFiles))]
public sealed class GoldenFiles;

/// <summary>
/// Golden replays (plan R5): each kept Power.log in <c>Fixtures/Replay/Golden</c> is recorded the way the app does it
/// (<see cref="LogBackfill.Parse"/> with a replay store) and must give its <c>.hpr</c> byte for byte; the import filter
/// must give its <c>.import.hpr</c>. A change to what is written fails here first: if it is meant, run the tests once
/// with <c>HEARTHPULSE_GOLDEN_UPDATE=1</c> (the files are written into the source folder) and review the diff.
/// The files are kept with LF endings whatever the checkout does (<c>.gitattributes</c>). The one value that depends on
/// the machine, the game's start (the log's local time written in UTC), is kept as <c>@STARTED@</c>.
/// </summary>
[Collection(nameof(GoldenFiles))]
public sealed class GoldenReplayTests : IDisposable
{
    private static readonly DateTime Day = new(2026, 11, 5);

    private readonly string _dir = TestDataFolder.Scratch("hp-golden");

    public void Dispose() => TestDataFolder.TryDelete(_dir);

    internal static bool Update => Environment.GetEnvironmentVariable("HEARTHPULSE_GOLDEN_UPDATE") == "1";

    /// <summary>
    /// The kept games: a short Constructed win (HPR4), a Battlegrounds game out in 5th (HPR4), a Duos win with the
    /// partner's table (HPR5), a Battlegrounds game with every kind of step (HPR4).
    /// </summary>
    public static TheoryData<string, string> Games => new()
    {
        { "constructed-win", ReplayFile.Magic },
        { "battlegrounds-5th", ReplayFile.Magic },
        { "duos-partner", ReplayFile.Magic5 },
        { "battlegrounds-steps", ReplayFile.Magic },
    };

    [Theory]
    [MemberData(nameof(Games))]
    public void A_kept_log_records_its_golden_replay_byte_for_byte(string name, string magic)
    {
        var folder = Folder();
        var text = Record(folder, name, _dir);
        Assert.StartsWith(magic + "\n", text, StringComparison.Ordinal);
        var clean = ReplayImport.Sanitize(text, CardDb.Empty, out var error);
        Assert.True(clean is not null, error.ToString());

        Same(folder, name + ".hpr", Golden(text));
        Same(folder, name + ".import.hpr", Golden(clean!));
        // The filter keeps a replay it rebuilt as it is: an imported file imported again is the same file.
        Assert.Equal(clean, ReplayImport.Sanitize(clean!, CardDb.Empty, out _));
    }

    /// <summary>Where the golden files are read: the build output, or the source folder when updating.</summary>
    internal static string Folder() => Update ? SourceFolder() : Path.Combine(AppContext.BaseDirectory, "Fixtures", "Replay", "Golden");

    /// <summary>The kept log of <paramref name="name"/>; an update writes it from <see cref="Bodies"/> when it is missing.</summary>
    internal static string Log(string folder, string name)
    {
        var log = Path.Combine(folder, name + ".log");
        if (Update && !File.Exists(log))
        {
            var lines = Bodies(name).Select(b => b.StartsWith("D ", StringComparison.Ordinal) ? b : "D 12:30:00.0000000 GameState." + b);
            File.WriteAllText(log, string.Join('\n', lines) + "\n");
        }

        return log;
    }

    /// <summary>The replay the app records from the kept log of <paramref name="name"/>.</summary>
    internal static string Record(string folder, string name, string scratch)
    {
        var store = new ReplayStore(Path.Combine(scratch, "replays")) { AutoPrune = false };
        var record = Assert.Single(LogBackfill.Parse(Log(folder, name), Day, CardDb.Empty, replays: store), r => r.Replay is not null);
        return store.Load(record.Replay)!;
    }

    /// <summary>A recorded text as its golden file keeps it: the game's start as <c>@STARTED@</c>.</summary>
    internal static string Golden(string written)
    {
        var started = new DateTime(Day.Year, Day.Month, Day.Day, 12, 30, 0, DateTimeKind.Local).ToUniversalTime()
            .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"\"startedAt\":\"{started}\"", written, StringComparison.Ordinal);
        return written.Replace(started, "@STARTED@", StringComparison.Ordinal);
    }

    /// <summary>The golden file must hold <paramref name="text"/> byte for byte; an update writes it first.</summary>
    internal static void Same(string folder, string file, string text)
    {
        var path = Path.Combine(folder, file);
        var bytes = Encoding.UTF8.GetBytes(text);
        if (Update)
        {
            File.WriteAllBytes(path, bytes);
        }

        var golden = File.ReadAllBytes(path);
        if (golden.AsSpan().SequenceEqual(bytes))
        {
            return;
        }

        // The first line that differs, for the failure message.
        var want = Encoding.UTF8.GetString(golden).Split('\n');
        var got = text.Split('\n');
        var line = Enumerable.Range(0, Math.Max(want.Length, got.Length)).First(i => i >= want.Length || i >= got.Length || want[i] != got[i]);
        Assert.Fail($"{file} differs at line {line + 1}: golden «{(line < want.Length ? want[line] : "<end>")}», written «{(line < got.Length ? got[line] : "<end>")}»");
    }

    private static string[] Bodies(string name) => name switch
    {
        "constructed-win" =>
        [
            // The test setup's real-looking name replaced by the suite's placeholder one (review m11).
            .. ReplayRecorderTests.Setup.Select(line => line.Replace("velox#21276", "Me#1234", StringComparison.Ordinal)),
            "DebugPrintPower() - TAG_CHANGE Entity=Me#1234 tag=PLAYSTATE value=WON ",
            "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE ",
        ],
        "battlegrounds-5th" => Game5th(),
        "duos-partner" =>
        [
            .. DuosReplayTests.DuosBodies(),
            Player("PLAYSTATE", "WON"),
            Tag(10, "PLAYER_LEADERBOARD_PLACE", 1),
            Game("STATE", "COMPLETE"),
        ],
        "battlegrounds-steps" => StepsGame(),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    /// <summary>
    /// Every kind of Battlegrounds step for the web player's parity check (<see cref="BgFramesGoldenTests"/>). Its fights
    /// have only top-level blocks and no TriggerKeyword: format 6 beats, written for nested blocks, leave it as it is.
    /// </summary>
    private static string[] StepsGame() =>
    [
        // The pick goes into play in the player's own block, as in the 23.10 fixture (BattlegroundsGame/power.log.gz).
        .. At("12:30:00",
        [
            .. Setup.Take(14),
            .. Entity(10, "TB_BaconShop_HERO_PH", Me, "PLAY", "HERO", "HEALTH=30"),
            .. Entity(12, "BG22_HERO_305", Me, "HAND", "HERO", "HEALTH=30", "ZONE_POSITION=1"),
            .. Entity(13, "TB_BaconShop_HERO_01", Me, "HAND", "HERO", "HEALTH=30", "ARMOR=10", "ZONE_POSITION=2"),
            .. Offer("MULLIGAN", null, 12, 13),
        ]),
        .. At("12:30:14",
        [
            .. Chosen(13),
            Start("TRIGGER", 2),
            Tag(12, "ZONE", "SETASIDE"),
            Tag(13, "ZONE_POSITION", 0), Tag(13, "ZONE", "PLAY"),
            Tag(10, "ZONE", "SETASIDE"),
            Player("HERO_ENTITY", 13),
            Tag(13, "PLAYER_ID", 1), Tag(13, "PLAYER_LEADERBOARD_PLACE", 1),
            .. Entity(14, "TB_BaconShop_HP_001", Me, "PLAY", "HERO_POWER"),
            End,
            .. Entity(20, "BG20_HERO_102", Bob, "SETASIDE", "HERO", "PLAYER_ID=4", "HEALTH=30", "PLAYER_LEADERBOARD_PLACE=2", "PLAYER_TECH_LEVEL=1"),
            .. Entity(21, "TB_BaconShop_HERO_50", Bob, "SETASIDE", "HERO", "PLAYER_ID=6", "HEALTH=30", "PLAYER_LEADERBOARD_PLACE=3", "PLAYER_TECH_LEVEL=2"),
            .. Entity(30, "TB_BaconShopBob", Bob, "PLAY", "HERO"),
            .. Entity(40, "TB_BaconShop_DragBuy", Me, "PLAY", "MOVE_MINION_HOVER_TARGET"),
            .. Entity(41, "TB_BaconShop_DragSell", Me, "PLAY", "MOVE_MINION_HOVER_TARGET"),
            .. Entity(42, "TB_BaconShop_8p_Reroll_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
            .. Entity(43, "TB_BaconShopLockAll_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
            .. Entity(44, "TB_BaconShopTechUp02_Button", Me, "PLAY", "GAME_MODE_BUTTON"),
            .. Entity(45, "TB_BaconShop_DragBuy_Spell", Me, "PLAY", "MOVE_MINION_HOVER_TARGET"),
            .. Entity(46, "TB_BaconShop_8P_PlayerE", Me, "PLAY", "ENCHANTMENT"),
        ]),

        .. At("12:30:20",
        [
            Game("TURN", 1),
            Game("STEP", "MAIN_READY"),
            .. Entity(50, "BG26_146", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=2", "ZONE_POSITION=1", "TECH_LEVEL=1"),
            .. Entity(51, "BG36_345", Bob, "PLAY", "MINION", "ATK=3", "HEALTH=3", "ZONE_POSITION=2", "TECH_LEVEL=1"),
            .. Entity(52, "BG28_897", Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=3", "TECH_LEVEL=1"),
            Player("RESOURCES", 3),
            Player("PLAYER_TECH_LEVEL", 1),
            Game("STEP", "MAIN_ACTION"),
        ]),
        .. At("12:30:28", Start("PLAY", 43), Tag(50, "FROZEN", 1), Tag(51, "FROZEN", 1), Tag(52, "FROZEN", 1), End),
        .. At("12:30:31", Start("PLAY", 43), Tag(50, "FROZEN", 0), Tag(51, "FROZEN", 0), Tag(52, "FROZEN", 0), End),
        .. At("12:30:37", BuyFromBob(50, 3)),
        .. At("12:30:44", Start("PLAY", 50), Tag(50, "ZONE", "PLAY"), Tag(50, "ZONE_POSITION", 1), End),
        .. At("12:30:58", Game("STEP", "MAIN_END"), Start("TRIGGER", 50), Tag(50, "HEALTH", 3), End),

        // Their survivors carry the keywords no tier 1 card prints, as buffs give them.
        .. At("12:31:00",
        [
            Game("TURN", 2),
            Game("BOARD_VISUAL_STATE", 2),
            Tag(51, "ZONE", "REMOVEDFROMGAME"), Tag(52, "ZONE", "REMOVEDFROMGAME"),
            Game("BACON_IN_COMBAT_PHASE", 1),
            Game("STEP", "MAIN_READY"),
            Start("TRIGGER", 46),
            Tag(30, "ZONE", "SETASIDE"),
            .. Entity(110, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30"),
            Tag(110, "PLAYER_ID", 4),
            .. Entity(111, "BG32_236", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=2", "PREMIUM=1", "DIVINE_SHIELD=1", "MEGA_WINDFURY=1", "ZONE_POSITION=1", "TECH_LEVEL=1"),
            .. Entity(112, "BG31_803", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=1", "TAUNT=1", "POISONOUS=1", "ZONE_POSITION=2", "TECH_LEVEL=1"),
            .. Entity(114, "BGS_131", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=1", "VENOMOUS=1", "STEALTH=1", "ZONE_POSITION=3", "TECH_LEVEL=3"),
            End,
            Game("STEP", "MAIN_START"),
        ]),
        .. At("12:31:04",
            Start("ATTACK", 111), Game("PROPOSED_DEFENDER", 50), Tag(50, "DEFENDING", 1),
            Tag(111, "DIVINE_SHIELD", 0), Tag(50, "DAMAGE", 2), Tag(50, "DEFENDING", 0), End),
        .. At("12:31:06", Start("ATTACK", 50), Game("PROPOSED_DEFENDER", 112), Tag(112, "DAMAGE", 2), Tag(50, "DAMAGE", 3), End),
        .. At("12:31:07",
        [
            Start("DEATHS", 1), Tag(50, "ZONE", "GRAVEYARD"), Tag(112, "ZONE", "GRAVEYARD"),
            // The deathrattle's beetle right in the deaths block: a nested trigger would be a format 6 beat.
            .. Entity(113, "BG28_603t", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=2", "ZONE_POSITION=2", "TECH_LEVEL=1"),
            End,
        ]),
        // Tier 1 and survivors of tiers 1, 1 and 3: the armor takes it all.
        .. At("12:31:09", Start("ATTACK", 110), Game("PROPOSED_DEFENDER", 13), Tag(13, "ARMOR", 4), End),
        .. At("12:31:12",
            Tag(111, "ZONE", "REMOVEDFROMGAME"), Tag(113, "ZONE", "REMOVEDFROMGAME"), Tag(114, "ZONE", "REMOVEDFROMGAME"),
            Tag(110, "ZONE", "REMOVEDFROMGAME"),
            Game("BOARD_VISUAL_STATE", 1),
            Tag(30, "ZONE", "PLAY")),

        .. At("12:31:20",
        [
            Game("TURN", 3),
            Game("STEP", "MAIN_READY"),
            Game("BACON_IN_COMBAT_PHASE", 0),
            // Our minion that died in the fight is back as a new entity.
            .. Entity(120, "BG26_146", Me, "PLAY", "MINION", "ATK=2", "HEALTH=3", "ZONE_POSITION=1", "TECH_LEVEL=1"),
            Player("RESOURCES", 4), Player("RESOURCES_USED", 0),
            .. Entity(53, "BG31_803", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=1", "TAUNT=1", "ZONE_POSITION=1", "TECH_LEVEL=1"),
            .. Entity(54, "BGS_119", Bob, "PLAY", "MINION", "ATK=2", "HEALTH=1", "DIVINE_SHIELD=1", "WINDFURY=1", "ZONE_POSITION=2", "TECH_LEVEL=1"),
            .. Entity(55, "BG28_810", Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=3", "TECH_LEVEL=1"),
            Game("STEP", "MAIN_ACTION"),
        ]),
        .. At("12:31:26",
        [
            Start("PLAY", 42), Player("RESOURCES_USED", 1),
            Tag(53, "ZONE", "REMOVEDFROMGAME"), Tag(54, "ZONE", "REMOVEDFROMGAME"), Tag(55, "ZONE", "REMOVEDFROMGAME"),
            .. Entity(56, "BG36_345", Bob, "PLAY", "MINION", "ATK=3", "HEALTH=3", "ZONE_POSITION=1", "TECH_LEVEL=1"),
            .. Entity(57, "BG28_897", Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=2", "TECH_LEVEL=1"),
            .. Entity(58, "BG33_101", Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=3", "TECH_LEVEL=1"),
            End,
        ]),
        .. At("12:31:30", BuyFromBob(56, 4)),
        .. At("12:31:35", Start("PLAY", 56), Tag(56, "ZONE", "PLAY"), Tag(56, "ZONE_POSITION", 2), End),
        .. At("12:31:41", Start("PLAY", 14), Tag(14, "CARD_TARGET", 120), Tag(120, "ATK", 4), Tag(120, "HEALTH", 5), End),
        .. At("12:31:46", Start("MOVE_MINION", 56), Tag(120, "ZONE_POSITION", 2), Tag(56, "ZONE_POSITION", 1), End),
        .. At("12:32:15", Game("STEP", "MAIN_END"), Start("TRIGGER", 120), Tag(120, "HEALTH", 6), End),

        .. At("12:32:20",
        [
            Game("TURN", 4),
            Game("BOARD_VISUAL_STATE", 2),
            Tag(57, "ZONE", "REMOVEDFROMGAME"), Tag(58, "ZONE", "REMOVEDFROMGAME"),
            Game("BACON_IN_COMBAT_PHASE", 1),
            Game("STEP", "MAIN_READY"),
            Start("TRIGGER", 46),
            Tag(30, "ZONE", "SETASIDE"),
            .. Entity(130, "TB_BaconShop_HERO_50", Bob, "PLAY", "HERO", "HEALTH=30"),
            Tag(130, "PLAYER_ID", 6),
            .. Entity(131, "BG26_805", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=4", "ZONE_POSITION=1", "TECH_LEVEL=2"),
            End,
            Game("STEP", "MAIN_START"),
        ]),
        .. At("12:32:24", Start("TRIGGER", 131), Tag(131, "ATK", 2), End),
        .. At("12:32:26", Start("ATTACK", 56), Game("PROPOSED_DEFENDER", 131), Tag(131, "DAMAGE", 3), Tag(56, "DAMAGE", 2), End),
        .. At("12:32:28", Start("ATTACK", 131), Game("PROPOSED_DEFENDER", 120), Tag(120, "DAMAGE", 2), Tag(131, "DAMAGE", 7), End),
        .. At("12:32:29", Start("DEATHS", 1), Tag(131, "ZONE", "GRAVEYARD"), End),
        .. At("12:32:31", Start("ATTACK", 13), Game("PROPOSED_DEFENDER", 130), Tag(130, "DAMAGE", 3), End, Tag(21, "DAMAGE", 3)),
        .. At("12:32:34",
            Tag(130, "ZONE", "REMOVEDFROMGAME"),
            Game("BOARD_VISUAL_STATE", 1),
            Tag(56, "DAMAGE", 0), Tag(120, "DAMAGE", 0),
            Tag(30, "ZONE", "PLAY")),

        // A gold from the turn before (TEMP_RESOURCES) on top of the turn's five.
        .. At("12:32:40",
        [
            Game("TURN", 5),
            Game("STEP", "MAIN_READY"),
            Game("BACON_IN_COMBAT_PHASE", 0),
            Player("RESOURCES", 5), Player("RESOURCES_USED", 0), Player("TEMP_RESOURCES", 1),
            .. Entity(60, "BG28_897", Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=1", "TECH_LEVEL=1"),
            .. Entity(61, "BG33_101", Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=2", "TECH_LEVEL=1"),
            .. Entity(62, "BG31_803", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=1", "TAUNT=1", "ZONE_POSITION=3", "TECH_LEVEL=1"),
            Game("STEP", "MAIN_ACTION"),
        ]),
        .. At("12:32:45", BuyFromBob(60, 1, spell: true)),
        .. At("12:32:49",
            Start("PLAY", 60), Tag(60, "CARD_TARGET", 56), Tag(60, "ZONE", "PLAY"),
            Tag(56, "ATK", 5), Tag(56, "HEALTH", 5), Tag(60, "ZONE", "GRAVEYARD"), End),
        .. At("12:32:54", BuyFromBob(61, 2, spell: true)),
        .. At("12:32:58",
        [
            Start("PLAY", 61), Tag(61, "ZONE", "PLAY"),
            .. Entity(63, "BG25_001", Me, "SETASIDE", "MINION", "ATK=2", "HEALTH=1", "TAUNT=1", "REBORN=1", "TECH_LEVEL=1"),
            .. Entity(64, "BG29_611", Me, "SETASIDE", "MINION", "ATK=1", "HEALTH=1", "DIVINE_SHIELD=1", "TECH_LEVEL=1"),
            .. Entity(65, "BG32_330", Me, "SETASIDE", "MINION", "ATK=3", "HEALTH=3", "TECH_LEVEL=1"),
            .. Offer("GENERAL", 61, 63, 64, 65),
        ]),
        .. At("12:33:06",
        [
            .. Chosen(63),
            Tag(63, "ZONE", "HAND"), Tag(63, "ZONE_POSITION", 1),
            Tag(61, "ZONE", "GRAVEYARD"),
            End,
        ]),
        .. At("12:33:11", Start("PLAY", 56), Tag(56, "CARD_TARGET", 120), Player("RESOURCES_USED", 3), Tag(120, "ATK", 7), Tag(120, "HEALTH", 9), End),
        .. At("12:33:15", Start("PLAY", 41), Tag(41, "CARD_TARGET", 56), Tag(56, "ZONE", "SETASIDE"), Tag(120, "ZONE_POSITION", 1), Player("RESOURCES_USED", 2), End),
        .. At("12:33:20", Start("PLAY", 44), Player("RESOURCES_USED", 5), Player("PLAYER_TECH_LEVEL", 2), End),
        .. At("12:33:24", Start("PLAY", 63), Tag(63, "ZONE", "PLAY"), Tag(63, "ZONE_POSITION", 2), End),
        // The player concedes: 3rd, the other two move up.
        .. At("12:33:40",
            Player("PLAYSTATE", "CONCEDED"),
            Tag(13, "PLAYER_LEADERBOARD_PLACE", 3), Tag(20, "PLAYER_LEADERBOARD_PLACE", 1), Tag(21, "PLAYER_LEADERBOARD_PLACE", 2),
            Game("STATE", "COMPLETE")),
    ];

    /// <summary>Lines with their own time, which the log keeps: steps of a later turn or fight carry later seconds.</summary>
    private static IEnumerable<string> At(string time, params string[] bodies) =>
        bodies.Select(b => $"D {time}.0000000 GameState.{b}");

    /// <summary>
    /// A buy of Bob's card <paramref name="offer"/> that leaves <paramref name="used"/> gold spent, as the 28.10 log writes
    /// it; a tavern spell is bought by its own button and is a SPELL in hand (05.12 log).
    /// </summary>
    private static string[] BuyFromBob(int offer, int used, bool spell = false)
    {
        var button = spell ? 45 : 40;
        return
        [
            Start("PLAY", button), Player("RESOURCES_USED", used), Tag(button, "CARD_TARGET", offer),
            Tag(offer, "CONTROLLER", Me), Tag(offer, "ZONE_POSITION", 0), Tag(offer, "ZONE", "HAND"), Tag(offer, "ZONE_POSITION", 1),
            .. spell ? [Start("TRIGGER", 46), $"DebugPrintPower() - TAG_CHANGE Entity={offer} tag=CARDTYPE value=SPELL DEF CHANGE", End] : Array.Empty<string>(),
            End,
        ];
    }

    /// <summary>The fixtures' folder in the repository (the update writes there, not into the build output).</summary>
    private static string SourceFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "Hearthpulse.Tests", "Fixtures", "Replay", "Golden");
            if (Directory.Exists(Path.Combine(dir.FullName, "tests", "Hearthpulse.Tests")))
            {
                Directory.CreateDirectory(candidate);
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("The repository's tests folder");
    }
}

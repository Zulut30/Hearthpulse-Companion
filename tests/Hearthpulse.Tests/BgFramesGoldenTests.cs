using System.Text.Json;
using System.Text.Json.Serialization;
using Hearthpulse.Core.Replay;

namespace Hearthpulse.Tests;

/// <summary>
/// The web player's parity contract («Кадры JSON», TASK-2026-12-05-web-replay-player): the frames of each golden
/// Battlegrounds game as JSON, which the player's TypeScript parser must give too (<c>docs/match-replay.md</c>, "Model").
/// </summary>
[Collection(nameof(GoldenFiles))]
public sealed class BgFramesGoldenTests : IDisposable
{
    /// <summary>The start the web file carries for <c>@STARTED@</c>, which the summary would not read as a date.</summary>
    private const string StartedAt = "2026-11-05T12:30:00Z";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _dir = TestDataFolder.Scratch("hp-bg-frames");

    public void Dispose() => TestDataFolder.TryDelete(_dir);

    public static TheoryData<string> Games => new() { "battlegrounds-5th", "duos-partner", "battlegrounds-steps" };

    [Theory]
    [MemberData(nameof(Games))]
    public void A_golden_battlegrounds_replay_gives_its_frames_json_byte_for_byte(string name)
    {
        var folder = GoldenReplayTests.Folder();
        // An update records the game itself: the other class may not have rewritten the .hpr yet.
        var hpr = GoldenReplayTests.Update
            ? GoldenReplayTests.Golden(GoldenReplayTests.Record(folder, name, _dir))
            : File.ReadAllText(Path.Combine(folder, name + ".hpr"));
        var web = hpr.Replace("@STARTED@", StartedAt, StringComparison.Ordinal);
        GoldenReplayTests.Same(folder, name + ".web.hpr", web);

        var replay = BattlegroundsMatchReplay.Parse(web);
        Assert.NotNull(replay);
        GoldenReplayTests.Same(folder, name + ".frames.json", JsonSerializer.Serialize(replay.Frames, Json) + "\n");
    }

    [Fact]
    public void The_steps_game_has_every_kind_of_battlegrounds_step()
    {
        var text = GoldenReplayTests.Record(GoldenReplayTests.Folder(), "battlegrounds-steps", _dir);
        var frames = BattlegroundsMatchReplay.Parse(text)!.Frames;

        Assert.Equal((MatchStepKind.Choice, "HERO", 1), (frames[0].Kind, frames[0].Choice?.Kind, frames[0].Choice?.Picked.Count));
        Assert.Contains(frames, f => f is { Kind: MatchStepKind.Choice, Choice: { Kind: "DISCOVER", Picked.Count: 1 } });
        foreach (var kind in new[] { MatchStepKind.Buy, MatchStepKind.Sell, MatchStepKind.Refresh, MatchStepKind.Upgrade, MatchStepKind.CombatStart })
        {
            Assert.Contains(frames, f => f.Kind == kind);
        }

        Assert.Contains(frames, f => f is { Kind: MatchStepKind.Play, Target: not null });
        Assert.Contains(frames, f => f is { Kind: MatchStepKind.HeroPower, Target: not null });
        Assert.Contains(frames, f => f is { Kind: MatchStepKind.Use, Target: not null });
        Assert.Contains(frames, f => f is { Kind: MatchStepKind.Move, MovedFrom: > 0 });
        var freezes = frames.Where(f => f.Kind == MatchStepKind.Freeze).ToList();
        Assert.Contains(freezes, f => f.Cards.Any(c => c is { Side: 'B', Frozen: true }));
        Assert.Contains(freezes, f => f.Cards.Any(c => c.Side == 'B') && f.Cards.All(c => !c.Frozen));
        Assert.Contains(frames, f => f is { Kind: MatchStepKind.Trigger, Phase: MatchPhase.Shop });
        Assert.Contains(frames, f => f is { Kind: MatchStepKind.Trigger, Phase: MatchPhase.Combat, Actor: { } actor }
                                     && Before(frames, f, actor.Id) is { } was && actor.Attack > was.Attack);
        Assert.Contains(frames, f => f.Kind == MatchStepKind.Attack
                                     && f.Cards.Any(c => !c.DivineShield && Before(frames, f, c.Id) is { DivineShield: true })
                                     && f.Cards.Any(c => Before(frames, f, c.Id) is { } was && c.Health < was.Health));
        Assert.Contains(frames, f => f.Kind == MatchStepKind.Deaths && f.Cards.Any(c => c.Dying)
                                     && f.Cards.Any(c => Before(frames, f, c.Id) is null));

        Assert.Equal(["LOSS", "WIN"], frames.Where(f => f.Kind == MatchStepKind.CombatEnd).Select(f => f.Result));
        Assert.Contains(text.Split('\n'), line => line.StartsWith("L ", StringComparison.Ordinal));
        Assert.Equal((MatchStepKind.End, 3), (frames[^1].Kind, frames[^1].Place));
        Assert.Equal([1, 2, 3], frames[^1].Leaderboard.Select(l => l.Place).Order());
    }

    /// <summary>Every field of a frame takes a value other than its default somewhere, so the parity check compares it.</summary>
    [Fact]
    public void The_steps_game_sets_every_field_of_a_frame()
    {
        var frames = BattlegroundsMatchReplay.Parse(GoldenReplayTests.Record(GoldenReplayTests.Folder(), "battlegrounds-steps", _dir))!.Frames;
        var cards = frames.SelectMany(f => f.Cards).ToList();

        Assert.Contains(cards, c => c.Reborn);
        Assert.Contains(cards, c => c is { Poisonous: true, Venomous: true });
        Assert.Contains(cards, c => c is { Venomous: true, Poisonous: false });
        Assert.Contains(cards, c => c is { MegaWindfury: true, Windfury: true });
        Assert.Contains(cards, c => c is { Windfury: true, MegaWindfury: false });
        Assert.Contains(cards, c => c.Stealth);
        Assert.Contains(cards, c => c is { Type: "HERO", Side: 'L', Armor: > 0 });
        Assert.Contains(cards, c => c is { Side: 'L', Zone: "HAND", Type: "SPELL" });
        Assert.Contains(frames, f => f.Leaderboard.Any(l => l is { Local: true, Armor: > 0 }));
        Assert.Contains(frames, f => f.Gold > f.MaxGold);

        // Steps take the time of their tavern or combat (the T or F line), which only goes forward.
        Assert.Equal(frames.Select(f => f.Seconds).Order(), frames.Select(f => f.Seconds));
        Assert.All(frames.Where(f => f.Kind is not (MatchStepKind.TurnStart or MatchStepKind.CombatStart) && f.Index > 0),
            f => Assert.Equal(frames[f.Index - 1].Seconds, f.Seconds));
        Assert.True(frames.Select(f => f.Seconds).Distinct().Count() > 3);
    }

    /// <summary>
    /// The format 6 beats are lines for blocks nested in a combat step and for a trigger's keyword: the steps game has
    /// neither, so its golden files stay as they are when the recorder writes beats.
    /// </summary>
    [Fact]
    public void The_steps_game_fights_only_in_top_level_blocks_without_a_trigger_keyword()
    {
        var (depth, combat) = (0, false);
        foreach (var line in File.ReadLines(GoldenReplayTests.Log(GoldenReplayTests.Folder(), "battlegrounds-steps")))
        {
            Assert.DoesNotContain("TriggerKeyword=", line, StringComparison.Ordinal);
            if (line.Contains("tag=BOARD_VISUAL_STATE ", StringComparison.Ordinal))
            {
                combat = line.Contains("value=2 ", StringComparison.Ordinal);
            }

            if (line.Contains("BLOCK_START", StringComparison.Ordinal))
            {
                Assert.False(combat && depth > 0, $"a nested block in a fight: {line}");
                depth++;
            }
            else if (line.EndsWith("BLOCK_END", StringComparison.Ordinal))
            {
                depth--;
            }
        }

        Assert.Equal(0, depth);
    }

    /// <summary>The card as the step before <paramref name="frame"/> showed it; null when it was not shown.</summary>
    private static BgReplayCard? Before(IReadOnlyList<BgReplayFrame> frames, BgReplayFrame frame, int id) =>
        frames[frame.Index - 1].Cards.FirstOrDefault(c => c.Id == id);
}

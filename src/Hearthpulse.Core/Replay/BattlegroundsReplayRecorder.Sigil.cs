using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Replay;

/// <summary>
/// The Deity's sigil, the medallion by a hero: ours all game, the combat opponent's copy from its reveal to the end of
/// the fight. Tags as the 2026-12-05..08 logs print them (<c>docs/match-replay.md</c>, "The Deity's sigil").
/// </summary>
public sealed partial class BattlegroundsReplayRecorder
{
    private const string DeitySigil = "BACON_DEITY_SIGIL";

    /// <summary>
    /// The sigil's tags that change its look, in line order. Not TAG_SCRIPT_DATA_NUM_1 ("N more"): always the total minus
    /// the progress.
    /// </summary>
    private static readonly string[] SigilTags =
    [
        "BACON_EVOLUTION_CARD_ID", "EXHAUSTED", "QUEST_PROGRESS", "QUEST_PROGRESS_TOTAL", GameTag.ScriptData2, GameTag.ScriptData3,
    ];

    private static bool IsSigil(Entity entity) =>
        entity.Zone == "SECRET" && entity.CardType == "SPELL" && entity.GetInt(DeitySigil) == 1;
}

using Hearthpulse.Core.Power;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.ReplayRecorderTests;

namespace Hearthpulse.Tests;

/// <summary>
/// A rewind (a GAME_RESET block with RESET_GAME) takes the game back to an earlier point; the ids handed out since then
/// are handed out again to new cards. The line order follows a kept Ranked game of 2026-12-04: an option of the rewind
/// card is created set aside and shown, the reset restores the table, and a later spell creates two card backs in the
/// opponent's hand under the option's ids, which they play turns later.
/// </summary>
public sealed class GameResetTests
{
    private const string PlayBlock =
        "DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id={0} zone=HAND zonePos=1 cardId= player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ";

    private static string Turn(int turn) => $"DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=TURN value={turn} ";

    /// <summary>
    /// Turn 7: they play 62 (a rewind card); its option 70 is created set aside, chosen and shown, then the reset restores
    /// the game, re-sending their hidden 64 inside the block. 66 then creates 70 anew as a card back in their hand; turn 9
    /// they play it as <c>CS2_182</c>.
    /// </summary>
    private static string[] Lines() =>
    [
        .. Setup[..^1],
        .. Card(62, "", "DECK", 2, ""),
        .. Card(64, "", "DECK", 2, ""),
        .. Card(66, "", "DECK", 2, ""),
        Setup[^1],
        Zone(62, "HAND"),
        Zone(64, "HAND"),
        Zone(66, "HAND"),
        Turn(6),
        Turn(7),
        string.Format(PlayBlock, 62),
        .. Show(62, "TIME_602", "tag=CARDTYPE value=SPELL", "tag=ZONE value=PLAY"),
        "DebugPrintPower() -     BLOCK_START BlockType=POWER Entity=62 EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        .. Card(70, "", "SETASIDE", 2, ""),
        "DebugPrintPower() -     BLOCK_END",
        "DebugPrintPower() - BLOCK_END",
        "DebugPrintPower() - SHOW_ENTITY - Updating Entity=[entityName=UNKNOWN ENTITY [cardType=INVALID] id=70 zone=SETASIDE zonePos=0 cardId= player=2] CardID=TIME_000tb",
        "DebugPrintPower() -     tag=CARDTYPE value=SPELL",
        "DebugPrintPower() -     tag=ZONE value=GRAVEYARD",
        "DebugPrintPower() -     tag=CREATOR value=62",
        "DebugPrintPower() -     tag=CREATOR_DBID value=120501",
        "DebugPrintPower() - BLOCK_START BlockType=GAME_RESET Entity=[entityName=X id=62 zone=PLAY zonePos=0 cardId=TIME_602 player=2] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        "DebugPrintPower() -     RESET_GAME",
        "DebugPrintPower() -     FULL_ENTITY - Creating ID=64 CardID=",
        "DebugPrintPower() -         tag=ZONE value=HAND",
        "DebugPrintPower() -         tag=CONTROLLER value=2",
        "DebugPrintPower() - BLOCK_END",
        string.Format(PlayBlock, 66),
        .. Show(66, "CORE_EX1_339", "tag=CARDTYPE value=SPELL", "tag=ZONE value=PLAY"),
        "DebugPrintPower() -     BLOCK_START BlockType=POWER Entity=66 EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ",
        "DebugPrintPower() -         FULL_ENTITY - Creating ID=70 CardID=",
        "DebugPrintPower() -             tag=ZONE value=HAND",
        "DebugPrintPower() -             tag=CONTROLLER value=2",
        "DebugPrintPower() -             tag=ENTITY_ID value=70",
        "DebugPrintPower() -         TAG_CHANGE Entity=70 tag=DISPLAYED_CREATOR value=66 ",
        "DebugPrintPower() -     BLOCK_END",
        Zone(66, "GRAVEYARD", "CORE_EX1_339"),
        "DebugPrintPower() - BLOCK_END",
        Turn(8),
        Turn(9),
        string.Format(PlayBlock, 70),
        .. Show(70, "CS2_182", "tag=CARDTYPE value=MINION", "tag=ATK value=4", "tag=HEALTH value=5"),
        Zone(70, "PLAY", "CS2_182"),
        "DebugPrintPower() - BLOCK_END",
    ];

    [Fact]
    public void An_id_handed_out_again_after_a_rewind_is_a_new_card_back()
    {
        var parser = new PowerParser(new DateOnly(2026, 10, 23));
        // Up to turn 9, before they play 70.
        Feed(parser, Lines()[..^7]);
        parser.Flush();
        var entity = parser.Game!.Entities[70];

        Assert.Equal("HAND", entity.Zone);
        Assert.Equal(string.Empty, entity.CardId);
        Assert.Equal(string.Empty, entity.FirstCardId);
        Assert.False(entity.WasRevealed);
        Assert.Equal(0, entity.GetInt("CREATOR"));
        Assert.Equal(0, entity.GetInt("CREATOR_DBID"));
        Assert.Equal(66, entity.GetInt("DISPLAYED_CREATOR"));
        Assert.Equal(7, entity.EnteredHandTurn);
        // Re-sent inside the reset block: the same hidden card, still in their hand.
        Assert.Equal("HAND", parser.Game.Entities[64].Zone);
    }

    [Fact]
    public void A_card_played_under_a_reused_id_is_named_after_the_game_as_what_it_was()
    {
        var parser = new PowerParser(new DateOnly(2026, 10, 23));
        var recorder = new ReplayRecorder();
        parser.AddListener(recorder);
        Feed(parser, Lines());
        parser.Flush();
        ReplayChecks.AssertNothingHidden(recorder.Events);
        var text = recorder.Text(new ReplayHeader());

        Assert.Contains("K 70 CS2_182 ", text);
        Assert.DoesNotContain("K 70 TIME_000tb", text);
        var replay = MatchReplay.Parse(text)!;
        var played = Assert.Single(replay.OpponentPlayed, c => c.CardId == "CS2_182");
        var reveal = Assert.Single(replay.Reveals, r => r.EntityId == 70);
        Assert.Equal(played.CardId, reveal.CardId);
        Assert.Equal("played", reveal.How);
        Assert.True(reveal.Created);
        // Before it was played it was a card back in their hand that the post-game part names.
        var back = replay.Frames.SelectMany(f => f.Opponent.Hand).Where(c => c.Reveal?.EntityId == 70).ToList();
        Assert.NotEmpty(back);
        Assert.All(back, c => Assert.True(c.IsCardBack));
        Assert.All(back, c => Assert.Equal("CS2_182", c.Reveal!.CardId));
    }
}

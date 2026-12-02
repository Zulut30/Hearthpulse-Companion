using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;
using Xunit.Abstractions;

namespace Hearthpulse.Tests;

/// <summary>
/// The opponent popup over the kept Battlegrounds games (task TASK-2026-12-02 AC8): every board the player saw in a
/// fight reaches the popup minion by minion with exactly the keywords the tracker read when that fight showed it. The
/// minions with Divine Shield and Windfury go to the output for the handover.
/// </summary>
public sealed class LobbyPopupRealLogTests(ITestOutputHelper output)
{
    [RealLogsFact(gameType: "GT_BATTLEGROUNDS")]
    public void Every_board_seen_in_a_kept_game_reaches_the_popup_with_its_keywords()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var boards = 0;
        var marked = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var log in BattlegroundsLogs())
        {
            var parser = new PowerParser(DateOnly.FromDateTime(File.GetLastWriteTime(log)));
            var tracker = new BattlegroundsTracker { Cards = CardDb.Empty };
            parser.AddListener(tracker);
            parser.AddListener(tracker.Counters);
            var model = new OverlayViewModel();
            var checkedTurn = new Dictionary<int, int>();
            var lines = 0;
            foreach (var line in RealLogTests.SharedLines(log))
            {
                parser.Feed(line);
                if (++lines % 2000 != 0 || parser.Game is not { IsBattlegrounds: true, LocalPlayerId: > 0 } game)
                {
                    continue;
                }

                parser.Flush();
                var view = tracker.BuildView(game);
                foreach (var opponent in view.Opponents.Where(o => o is { LastBoardTurn: > 0, Place: > 0, LastBoard.Count: > 0 }
                                                                  && checkedTurn.GetValueOrDefault(o.PlayerId) != o.LastBoardTurn))
                {
                    checkedTurn[opponent.PlayerId] = opponent.LastBoardTurn;
                    model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true }, CardDb.Empty, new AppSettings(), null);
                    model.HoverLeaderboard(opponent.Place);
                    var popup = Assert.IsType<LobbyPopup>(model.Lobby);
                    Assert.Equal(opponent.LastBoard.Select(m => m.Keywords.Where(k => BgIconSet.Keyword(k) is not null).Distinct()),
                        popup.Board.Select(m => m.Keywords));
                    Assert.Equal(opponent.LastBoard.Select(m => m.Keywords.Contains("DIVINE_SHIELD")), popup.Board.Select(m => m.DivineShield));
                    Assert.Equal(opponent.LastBoard.Select(m => m.Keywords.Contains("WINDFURY")), popup.Board.Select(m => m.Windfury || m.MegaWindfury));
                    boards++;
                    foreach (var minion in popup.Board.Where(m => m.DivineShield || m.Windfury || m.MegaWindfury))
                    {
                        marked.Add($"{Path.GetFileName(Path.GetDirectoryName(log))} turn {opponent.LastBoardTurn}, {opponent.HeroCardId}: {minion.CardId} {minion.Attack}/{minion.Health}"
                                   + $"{(minion.Golden ? " golden" : string.Empty)} [{string.Join(", ", minion.Keywords)}]");
                    }
                }
            }
        }

        output.WriteLine($"{boards} boards checked");
        foreach (var line in marked)
        {
            output.WriteLine(line);
        }

        Assert.True(boards > 0, "no board of a fight in the kept Battlegrounds logs");
    }

    private static IEnumerable<string> BattlegroundsLogs() =>
        Directory.EnumerateDirectories(RealLogTests.LogRoot, "Hearthstone_*")
            .SelectMany(d => new[] { Path.Combine(d, "Power_old.log"), Path.Combine(d, "Power.log") })
            .Where(File.Exists)
            .Where(f => RealLogTests.SharedLines(f).Any(l => l.Contains("GameType=GT_BATTLEGROUNDS", StringComparison.Ordinal)));
}

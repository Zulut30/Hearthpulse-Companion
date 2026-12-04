using System.IO.Compression;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;
using Xunit.Abstractions;

namespace Hearthpulse.Tests;

/// <summary>
/// The tribe medallions beside the leaderboard over the Battlegrounds game kept in the repository
/// (Fixtures/BattlegroundsGame; task TASK-2026-12-04 P5): Power.log shows an opponent's board only in the player's own
/// fight with them, so the opponent fought on turn one gets the tribe of its one-minion board and the others the tier
/// shield alone.
/// </summary>
public sealed class LeaderboardTribeFixtureTests(ITestOutputHelper output)
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Fixtures", "BattlegroundsGame");

    [Fact]
    public void Only_the_opponent_the_player_fought_has_a_tribe_and_one_minion_is_enough()
    {
        Loc.Instance.SetLanguage(Loc.English);
        CardDb cards;
        using (var gz = new GZipStream(File.OpenRead(Path.Combine(Folder, "cards.json.gz")), CompressionMode.Decompress))
        {
            cards = CardDb.Parse("ruRU", gz);
        }

        var parser = new PowerParser(new DateOnly(2026, 10, 23));
        var tracker = new BattlegroundsTracker { Cards = cards };
        parser.AddListener(tracker);
        var model = new OverlayViewModel();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        var checkedViews = 0;
        foreach (var line in BattlegroundsFixtureTests.Lines())
        {
            parser.Feed(line);
            if (!line.Contains(" TAG_CHANGE ", StringComparison.Ordinal) || parser.Game is not { IsBattlegrounds: true, LocalPlayerId: > 0 } game)
            {
                continue;
            }

            parser.Flush();
            var view = tracker.BuildView(game);
            if (view.IsHeroSelection || view.Opponents.Count == 0)
            {
                continue;
            }

            model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true }, cards, settings, null);
            // Before the leaderboard is dealt several players share a place: a badge is matched to its player by place.
            var badges = (IEnumerable<BgBadge>)model.BgBadges;
            if (badges.DistinctBy(b => b.Place).Count() != badges.Count())
            {
                continue;
            }

            foreach (var opponent in view.Opponents.Where(o => !o.Dead && o.TechLevel > 0))
            {
                var badge = badges.SingleOrDefault(b => b.Place == opponent.Place);
                // Never fought: nothing about the board, whatever the log holds.
                if (opponent.LastBoardTurn == 0)
                {
                    Assert.True(badge is null or { HasTribe: false }, $"{opponent.HeroCardId} has a tribe before any fight");
                }
                else if (badge is not null)
                {
                    Assert.Equal(Tribal(opponent.LastBoard, cards), badge.HasTribe);
                }
            }

            checkedViews++;
        }

        var final = tracker.BuildView(parser.Game!);
        var fought = Assert.Single(final.Opponents, o => o.LastBoardTurn > 0);
        var minion = Assert.Single(fought.LastBoard);
        output.WriteLine($"{checkedViews} views; fought {fought.HeroCardId} on turn {fought.LastBoardTurn}: {minion.CardId} [{string.Join(",", cards.Get(minion.CardId)?.Races ?? [])}]");
        var shown = ((IEnumerable<BgBadge>)model.BgBadges).Single(b => b.Place == fought.Place);
        Assert.Equal(cards.Get(minion.CardId)!.Races.Single(), shown.TribeKey);
        Assert.EndsWith(": 1 of 1", shown.Tribe, StringComparison.Ordinal);
        var others = ((IEnumerable<BgBadge>)model.BgBadges).Where(b => b.Place != fought.Place && b.Place != final.Place).ToList();
        Assert.NotEmpty(others);
        Assert.All(others, b => Assert.False(b.HasTribe));
    }

    private static bool Tribal(IReadOnlyList<BgMinion> board, CardDb cards) =>
        board.Any(m => cards.Get(m.CardId)?.Races is { Count: > 0 } races && !races.Contains("ALL"));
}

using System.Windows;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using WpfRow = Hearthpulse.App.Overlay.PickRowLayout;

namespace Hearthpulse.Presentation.Tests;

/// <summary>The medals of a choice and of the mulligan in the WPF overlay window, and a place the player saved for a row.</summary>
public sealed partial class PickRowLayoutTests
{
    [Fact]
    public void Wpf_choice_medals_stay_over_their_options_and_leave_the_mouse_to_the_game() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        foreach (var scale in new[] { 0.7, 1.0, 1.6 })
        {
            foreach (var count in new[] { 2, 3, 4 })
            {
                var (root, _) = Overlay(scale, Choice(count));
                var medals = Descendants<GradeMedal>(Panel(root, "choice-row")).Where(Shown).Select(m => Bounds(m, root)).OrderBy(b => b.Left).ToList();
                var expected = WpfRow.Choices.OnScreen(count, 1920, 1080, scale);
                Assert.Equal(count, medals.Count);
                for (var i = 0; i < count; i++)
                {
                    Assert.True(Math.Abs(((medals[i].Left + medals[i].Right) / 2) - expected[i].Centre) <= 1.5, $"scale {scale}, {count}: medal {i} at {medals[i]}");
                    Assert.InRange(medals[i].Top, 221, 224);
                }

                Assert.DoesNotContain(Descendants<GradeMedal>(Panel(root, "choice-row")), m => OverlayHit.GetInteractive(m) || OverlayHit.GetHover(m));
            }
        }
    });

    [Fact]
    public void Wpf_mulligan_medals_stand_over_their_cards_at_every_scale() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            foreach (var scale in new[] { 0.7, 1.0, 1.6 })
            {
                var (root, _) = Overlay(scale, LiveSnapshot.Empty with
                {
                    Scene = "GAMEPLAY", InGame = true, HearthstoneRunning = true, GameType = "GT_RANKED", Constructed = MulliganReplay.DeckSample(CardDb.Empty, near: false),
                });
                var medals = Descendants<GradeMedal>(Panel(root, "mulligan-bars")).Where(Shown).Select(m => Bounds(m, root)).OrderBy(b => b.Left).ToList();
                var step = WpfOverlay.MulliganRowGameWidth / medals.Count;
                Assert.NotEmpty(medals);
                for (var i = 0; i < medals.Count; i++)
                {
                    // The panel's centre is 6 right of the screen's: its default margin.
                    Assert.True(Math.Abs(((medals[i].Left + medals[i].Right) / 2) - (966 + ((i - ((medals.Count - 1) / 2.0)) * step))) <= 1.5, $"scale {scale}: medal {i} at {medals[i]}");
                    // Hung from the top edge of the cards.
                    Assert.InRange(medals[i].Bottom, 306, 310);
                }

                // The token under the cards ends above Confirm.
                var token = Bounds(Assert.Single(Descendants<ValueToken>(Panel(root, "mulligan-summary")), Shown), root);
                Assert.InRange(token.Bottom, WpfOverlay.MulliganSummaryTop, WpfOverlay.MulliganConfirmTop);
            }
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    /// <summary>Settings saved by an earlier version: a row the player moved stands where they left it, at the size they gave it.</summary>
    [Fact]
    public void Wpf_rows_the_player_moved_stay_where_they_were() => WpfThread.RunThemed(() =>
    {
        const string Saved = """{"OverlayScale":1.2,"Panels":{"choice-row":{"X":0.2,"Y":0.5,"Scale":0.8},"mulligan-bars":{"X":0.1,"Y":0.6,"Scale":1.1}}}""";
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(Saved)!;
        foreach (var (id, snapshot, x, y) in new[]
                 {
                     ("choice-row", Live(Choice(3)), 0.2, 0.5),
                     ("mulligan-bars", LiveSnapshot.Empty with { Scene = "GAMEPLAY", InGame = true, HearthstoneRunning = true, GameType = "GT_RANKED", Constructed = MulliganReplay.DeckSample(CardDb.Empty, near: false) }, 0.1, 0.6),
                 })
        {
            var (root, _) = Overlay(settings, snapshot, 1920, 1080);
            var panel = Bounds(Panel(root, id), root);
            Assert.True(Math.Abs(panel.Left - (x * 1920)) <= 2 && Math.Abs(panel.Top - (y * 1080)) <= 2, $"{id} at {panel}");
        }
    });

    /// <summary>A Discover of <paramref name="count"/> options with numbers.</summary>
    private static BattlegroundsView Choice(int count) => TavernShop(5) with
    {
        DiscoverOptions = [.. Enumerable.Range(0, count).Select(i => new BgDiscoverOption($"BG_D_{i}", $"Option {i}", 3, null))],
        DiscoverAdvice = [.. Enumerable.Range(0, count).Select(i => new ShopPick($"BG_D_{i}", $"Option {i}", 3, 50, string.Empty, i == 0, i) { Placement = 3.6 + (i * 0.3) })],
    };
}

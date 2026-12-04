using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia leaderboard badges (task TASK-2026-12-02 AC2) stand on the calibrated tiles: the tier shield of every
    /// player still in, the player's own too, and the main tribe's medallion, both centred on the tile within 2 units in
    /// solo and in Duos, the medallion faded once its board is three turns old, no words on the screen.
    /// </summary>
    [Fact]
    public void Bg_badges_draw_the_tier_shield_and_the_tribe_medallion_on_the_leaderboard_tiles() => Headless.Run(BgBadgesBindings);

    /// <summary>
    /// The Avalonia hover popup (AC8): the header's numbers, the fight dots 10 across, the tribe icon, and one 88 x 120 token per
    /// minion showing exactly the effects and marks of its keywords, Mega-Windfury's two gusts a side in place of Windfury's one.
    /// </summary>
    [Fact]
    public void Lobby_popup_draws_each_token_with_exactly_its_keyword_effects() => Headless.Run(LobbyPopupBindings);

    private static readonly CardDb BadgeCards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"BG_MURLOC","dbfId":21,"name":"Murloc","type":"MINION","races":["MURLOC"]},
          {"id":"BG_NEUTRAL","dbfId":22,"name":"Neutral","type":"MINION"},
          {"id":"HERO_ME","dbfId":26,"name":"Me","type":"HERO"}
        ]
        """)));

    private static void BgBadgesBindings()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 1920, Height = 1080 };
        try
        {
            BgMinion murloc = new("BG_MURLOC", "Murloc", 2, 2, false, 1, []);
            // Alice's board was seen on turn 6.
            var fought = new BgOpponent(2, "HERO_A", "Alice", 20, 0, 4, 1, false, 0, [murloc, murloc, murloc], 6, "Win", 3, false);
            var dead = new BgOpponent(3, "HERO_B", "Bob", 0, 0, 2, 3, true, 0, [], 0, null, 0, false);
            BattlegroundsView View(int turn, bool duos) => new(turn, 5, 6, "HERO_ME", 20, 0, 2, duos, false, false, [], ["MURLOC", "BEAST"], true,
                [fought, dead], [], [], [murloc], null, 0, [], []);
            var settings = new AppSettings();
            var model = new OverlayViewModel();
            model.ArrangeLeaderboard(1920, 1080, settings);

            var layer = new BgBadgesLayer { DataContext = model };
            window.Content = layer;
            window.Show();
            foreach (var (duos, turn, stale) in new[] { (false, 7, false), (true, 7, false), (false, 9, true) })
            {
                model.Update(LiveSnapshot.Empty with { Battlegrounds = View(turn, duos), InGame = true, HearthstoneRunning = true }, BadgeCards, settings, null);
                Dispatcher.UIThread.RunJobs();
                layer.UpdateLayout();
                var tested = $"duos {duos}, turn {turn}";

                Assert.False(layer.IsHitTestVisible);
                var items = layer.GetVisualDescendants().OfType<ContentPresenter>().Where(p => p.DataContext is BgBadge).ToList();
                // Alice and the player (second place); not Bob, who is out.
                Assert.Equal([1, 2], items.Select(i => ((BgBadge)i.DataContext!).Place));
                foreach (var item in items)
                {
                    var badge = (BgBadge)item.DataContext!;
                    var (top, height) = LeaderboardGeometry.Tile(badge.Place - 1, 1080, settings, duos);
                    var centre = top + (height / 2);
                    Assert.Equal(240 + (0.112 * 1080), Canvas.GetLeft(item), 6);
                    Assert.Equal(top, Canvas.GetTop(item), 6);

                    var shield = item.GetVisualDescendants().OfType<BgIcon>().Single(i => i.Name == "Tier");
                    Assert.Equal(badge.Tier, shield.Tier);
                    Assert.Equal((BgIconSet.TierWidth(31), 31.0), (shield.Bounds.Width, shield.Bounds.Height));
                    Assert.Equal(badge.Tier, Assert.IsType<TavernTierShield>(shield.Child).Tier);
                    Assert.InRange(Middle(shield, layer), centre - 2, centre + 2);
                    Assert.Equal(Loc.F("Overlay.BgIcon.Tier", badge.Tier), AutomationProperties.GetName(shield));

                    // Alice's three murlocs and the player's one (one minion of a tribe is enough, P5); only Alice's board grows old.
                    var medallion = item.GetVisualDescendants().OfType<TribeMedallion>().Single();
                    Assert.True(badge.HasTribe);
                    Assert.True(medallion.IsEffectivelyVisible);
                    Assert.Equal(("MURLOC", 28.0, 28.0), (medallion.Tribe, medallion.Bounds.Width, medallion.Bounds.Height));
                    Assert.InRange(Middle(medallion, layer), centre - 2, centre + 2);
                    Assert.Equal(BgIconSet.TierWidth(31) + 4, medallion.TranslatePoint(default, shield.GetVisualParent()!)!.Value.X, 6);
                    Assert.Equal(badge.Place == 1 ? "Murlocs: 3 of 3" : "Murlocs: 1 of 1", AutomationProperties.GetName(medallion));
                    Assert.Equal(stale && badge.Place == 1 ? 0.6 : 1.0, medallion.Opacity);

                    // On the screen only the tier's number, drawn on the shield: no "Tavern", no tribe or count in words.
                    Assert.Empty(item.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
                    Assert.True(item.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Label").Bounds is { Width: <= OverlayViewModel.BgBadgeLabelWidth, Height: <= OverlayViewModel.BgBadgeLabelHeight },
                        tested);
                }
            }

            settings.ShowBgLeaderboardBadges = false;
            model.Update(LiveSnapshot.Empty with { Battlegrounds = View(7, false), InGame = true, HearthstoneRunning = true }, BadgeCards, settings, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(layer.GetVisualDescendants().OfType<ItemsControl>().Single().IsVisible);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }

        static double Middle(Control control, Visual root) => control.TranslatePoint(new Point(0, control.Bounds.Height / 2), root)!.Value.Y;
    }

    /// <summary>The tokens the popup draws: its seven slots less the empty ones.</summary>
    private static List<Panel> Tokens(Control panel) => panel.GetVisualDescendants().OfType<Panel>().Where(p => p.Name == "Token" && p.IsVisible).ToList();

    private static void LobbyPopupBindings()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 1920, Height = 1080 };
        try
        {
            static BgMinion M(string name, params string[] keywords) => new("BG_MURLOC", name, 3, 5, false, 2, keywords);
            IReadOnlyList<BgMinion> board =
            [
                M("Plain"), M("T", "TAUNT"), M("DS", "DIVINE_SHIELD"), M("W", "WINDFURY"), M("MW", "WINDFURY", "MEGA_WINDFURY"),
                M("RS", "REBORN", "STEALTH"), M("PV", "POISONOUS", "VENOMOUS"),
            ];
            // Seen on turn 6, three turns before turn 9: the tokens fade.
            var bob = new BgOpponent(5, "HERO_BOB", "Bob", 9, 4, 4, 1, false, 0, board, 6, "Win", 6, IsNextOpponent: true);
            var view = new BattlegroundsView(9, 4, 6, "HERO_ME", 20, 0, 2, false, false, false, [], ["MURLOC"], true, [bob],
                [new CombatRecord(4, 5, "HERO_BOB", "Loss", 3, 0), new CombatRecord(6, 5, "HERO_BOB", "Win", 0, 6)], [], [], null, 0, [], []);
            var model = new OverlayViewModel();
            model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true }, BadgeCards, new AppSettings(), null);
            model.HoverLeaderboard(1);

            var panel = new LobbyPopupPanel { DataContext = model, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            panel.UpdateLayout();

            Assert.Equal(672, panel.Bounds.Width, 6);
            var tokens = Tokens(panel);
            Assert.Equal(7, tokens.Count);
            Assert.All(tokens, t => Assert.Equal((88.0, 120.0), (t.Bounds.Width, t.Bounds.Height)));
            string[] effects = ["TauntShield", "ShieldBubble", "WindGusts", "MegaGusts", "RebornRing", "PoisonVial", "VenomVial", "StealthMist", "GoldenStar"];
            string[] Shown(Control token) => effects.Where(name => token.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name).IsEffectivelyVisible).ToArray();
            Assert.Equal([[], ["TauntShield"], ["ShieldBubble"], ["WindGusts"], ["MegaGusts"], ["RebornRing", "StealthMist"], ["PoisonVial"]], tokens.Select(Shown));
            string?[] Marks(Control token) => token.GetVisualDescendants().OfType<BgIcon>().Where(i => i.Keyword is not null && i.IsEffectivelyVisible).Select(i => i.Keyword).ToArray();
            Assert.Equal([[], ["TAUNT"], ["DIVINE_SHIELD"], ["WINDFURY"], ["MEGA_WINDFURY"], ["REBORN", "STEALTH"], ["POISONOUS"]], tokens.Select(Marks));
            // Seven tokens fill the plate's 628 with 2 between them: the health of one never touches the next one's attack.
            Control Part(Control token, string name) => token.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            double Left(Control c) => c.TranslatePoint(default, panel)!.Value.X;
            Assert.All(tokens.Zip(tokens.Skip(1)), pair =>
            {
                Assert.Equal(90, Left(pair.Second) - Left(pair.First), 3);
                var health = Part(pair.First, "HealthBadge");
                Assert.True(Left(Part(pair.Second, "AttackBadge")) - (Left(health) + health.Bounds.Width) >= 2 - 0.001);
            });
            Assert.All(tokens, t => Assert.Equal(2, t.GetVisualDescendants().OfType<BgIcon>().Single(i => i.Name == "TierShield").Tier));
            Assert.Equal("MW, 3/5, Windfury, Mega-Windfury", AutomationProperties.GetName(tokens[4]));
            // Three turns old: the board fades.
            Assert.Equal(0.6, panel.GetVisualDescendants().OfType<StackPanel>().Single(i => i.Name == "Board").Opacity);

            // The header: place 1 on the portrait in the first place's gold, 9 health in the danger colour, 4 armor, the
            // words kept for UI Automation; the "next opponent" plate.
            var texts = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            Assert.Contains(texts, t => t.Text == "9" && t.Classes.Contains("low"));
            Assert.Contains(texts, t => t.Text == "4" && !t.Classes.Contains("low"));
            Assert.Contains(texts, t => t.Text == "1");
            Assert.Contains("first", panel.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Place").Classes);
            Assert.DoesNotContain(texts, t => t.Text?.Contains("HP", StringComparison.Ordinal) == true);
            Assert.Equal("Place 1 · 9 HP + 4 armor", AutomationProperties.GetName(panel.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "Health")));
            Assert.Contains(texts, t => t.Text == Loc.T("Overlay.LobbyPopup.Next"));
            // The fights as dots 10 across, the main tribe as its icon beside its words.
            var dots = panel.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.ItemsSource == model.Lobby!.History).GetVisualDescendants().OfType<Border>().Where(d => d.DataContext is CombatDot).ToList();
            Assert.Equal(2, dots.Count);
            Assert.All(dots, d => Assert.Equal((10.0, 10.0), (d.Bounds.Width, d.Bounds.Height)));
            Assert.Contains(panel.GetVisualDescendants().OfType<BgIcon>(), i => i.Tribe == "MURLOC" && i.IsEffectivelyVisible);
            Assert.Contains(texts, t => t.Text == "Murlocs: 7 of 7");

            // One keyword a token, so each effect is tied to its own flag: Venomous's vial only for Venomous, Poisonous's only
            // for Poisonous, the mist only for Stealth, the spectral ring only for Reborn.
            bob = bob with { LastBoard = [M("V", "VENOMOUS"), M("P", "POISONOUS"), M("S", "STEALTH"), M("R", "REBORN")] };
            model.Update(LiveSnapshot.Empty with { Battlegrounds = view with { Opponents = [bob] }, InGame = true, HearthstoneRunning = true }, BadgeCards, new AppSettings(), null);
            model.HoverLeaderboard(1);
            var built = tokens;
            Dispatcher.UIThread.RunJobs();
            panel.UpdateLayout();
            tokens = Tokens(panel);
            // The same token trees, rebound: a hover never builds them again. Four tokens: the row is theirs and the card narrows
            // to the wider of the row and the header (the headless test font makes the header the wider one here).
            Assert.Equal(built.Take(4), tokens);
            Assert.Equal(4 * 90, panel.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "Board").Bounds.Width, 3);
            Assert.InRange(panel.Bounds.Width, 360, 672 - 1);
            Assert.Equal([["VenomVial"], ["PoisonVial"], ["StealthMist"], ["RebornRing"]], tokens.Select(Shown));
            Assert.Equal([["VENOMOUS"], ["POISONOUS"], ["STEALTH"], ["REBORN"]], tokens.Select(Marks));

            // Late game, every effect on golden minions, stats to int.MaxValue: the portrait, the tier shield and the badges'
            // line stay where they are, the badges ("2.1B") stay in the cell, apart, and clear of the vial; the six marks shrink
            // to fit the cell's width below the badges.
            // The widest badges: "9999", "999K", "2.1B".
            bob = bob with
            {
                LastBoard = new (int Attack, int Health)[] { (1_234_567, int.MaxValue), (9_999, 9_999), (99_999, 999_999), (int.MaxValue, 1_000_000), (9_999, 999_999), (1, 1), (99, 99) }
                    .Select(s => new BgMinion("BG_MURLOC", "Huge", s.Attack, s.Health, true, 6, ["TAUNT", "DIVINE_SHIELD", "WINDFURY", "REBORN", "POISONOUS", "STEALTH"]))
                    .ToList(),
            };
            model.Update(LiveSnapshot.Empty with { Battlegrounds = view with { Opponents = [bob] }, InGame = true, HearthstoneRunning = true }, BadgeCards, new AppSettings(), null);
            model.HoverLeaderboard(1);
            Dispatcher.UIThread.RunJobs();
            panel.UpdateLayout();
            tokens = Tokens(panel);
            Rect Box(Control token, string name)
            {
                var part = Part(token, name);
                return new Rect(part.TranslatePoint(default, token)!.Value, part.TranslatePoint(new Point(part.Bounds.Width, part.Bounds.Height), token)!.Value);
            }

            Assert.Equal(7, tokens.Count);
            Assert.All(tokens, token =>
            {
                Assert.Equal((88.0, 120.0), (token.Bounds.Width, token.Bounds.Height));
                Assert.Equal(new Rect(12, 7, 64, 78), Box(token, "Ring"));
                Assert.Equal(new Point(2, 2), Box(token, "TierShield").TopLeft);
                Assert.True(Part(token, "GoldenStar").IsEffectivelyVisible);
                var (attack, health, vial, marks) = (Box(token, "AttackBadge"), Box(token, "HealthBadge"), Box(token, "PoisonVial"), Box(token, "Marks"));
                // Centred on one line (the headless test font is wider than the real one, so a badge's height is checked in
                // the WPF test).
                Assert.Equal(85, attack.Center.Y, 0.5);
                Assert.Equal(85, health.Center.Y, 0.5);
                Assert.True(attack.Left >= 0 && health.Right <= 88 && health.Left - attack.Right >= 2, $"{attack} {health}");
                Assert.False(vial.Intersects(attack) || vial.Intersects(health));
                Assert.Equal(6, Marks(token).Length);
                Assert.True(marks.Left >= 0 && marks.Right <= 88 && marks.Top >= attack.Bottom && marks.Bottom <= 120, $"{marks}");
            });
            Assert.Equal([StatNumber.Short(1_234_567), StatNumber.Short(int.MaxValue)], new[] { "AttackBadge", "HealthBadge" }.Select(n => Part(tokens[0], n).GetVisualDescendants().OfType<TextBlock>().Single().Text));

            // Out: the place beside "Out" instead of a 0 health, the portrait faded under a skull, the board faded more.
            Control Named(string name) => panel.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            Assert.True(Named("Health").IsEffectivelyVisible);
            Assert.Equal((4, true), (((BgIcon)Named("Tier")).Tier, Named("Tier").IsEffectivelyVisible));
            model.Update(LiveSnapshot.Empty with { Battlegrounds = view with { Opponents = [bob with { Dead = true, Health = 0, Place = 7, IsNextOpponent = false }] }, InGame = true, HearthstoneRunning = true },
                BadgeCards, new AppSettings(), null);
            model.HoverLeaderboard(7);
            Dispatcher.UIThread.RunJobs();
            panel.UpdateLayout();
            Assert.False(Named("Health").IsEffectivelyVisible);
            Assert.True(Named("Skull").IsEffectivelyVisible);
            Assert.Contains(Named("Out").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Out · place 7" && t.IsEffectivelyVisible);
            Assert.Equal(0.4, Named("Hero").Opacity);
            Assert.Equal(0.45, Named("Board").Opacity);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }
}

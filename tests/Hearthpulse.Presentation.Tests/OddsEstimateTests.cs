using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The combat odds' estimate mark in both hosts: "≈" after the loss share when the simulator estimated values the player
/// cannot see (<see cref="CombatOdds.Estimated"/>) or left effects out (<see cref="CombatOdds.Unsimulated"/>), a tooltip
/// saying how many effects and naming the estimates without their values (O-24); in WPF the mark takes the pointer for
/// its tooltip and leaves the card's size alone. And the panel of AC6 (TASK-2026-12-02): whole percents, gaps on the
/// bar, one grow-in per fight, two rows within 64 high and 420 wide.
/// </summary>
public sealed class OddsEstimateTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static BattlegroundsView View(CombatOdds odds, IReadOnlyList<EstimatedItem> estimates) =>
        new(11, 5, 6, "TB_BaconShop_HERO_72", 5, 2, 6, false, true, false, [], ["BEAST"], true, [], [], [], [], null, 0, [], [])
        { CombatOdds = odds, CombatEstimates = estimates };

    private static CombatOdds Odds(int estimated, int unsimulated = 0) =>
        new(0.355, 0.324, 0.321, unsimulated) { Runs = 4000, Estimated = estimated };

    private static EstimatedItem Item(string input, bool opponent = true) => new(input, 11, 5, "hidden from the player: our own value", opponent);

    /// <summary>The estimates of a fight: the opponent's Deity and Blood Gems, two of their trinkets, the lobby's tribes on both sides.</summary>
    private static readonly EstimatedItem[] Estimates =
    [
        Item(SimInputs.DeityStats), Item(SimInputs.BloodGemBonus), Item(SimInputs.TrinketValue), Item(SimInputs.TrinketValue),
        Item(SimInputs.LobbyTribes, opponent: false), Item(SimInputs.LobbyTribes),
    ];

    private static dynamic Model(bool wpf, BattlegroundsView view)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        Update(model, view);
        return model;
    }

    private static void Update(dynamic model, BattlegroundsView view) =>
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true }, CardDb.Empty,
            new AppSettings { ShowTurnTimer = false, ShowCombatOdds = true }, null);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_mark_names_what_was_estimated_once_each_and_never_a_value(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf, View(Odds(estimated: Estimates.Length), Estimates));

        Assert.True((bool)model.ShowOdds);
        Assert.True((bool)model.OddsEstimated);
        Assert.Equal(
            "Шансы с оценкой — эти значения неизвестны точно:\n• Характеристики Божества соперника\n• Кровавые самоцветы соперника\n"
            + "• Число на безделушке соперника\n• Расы лобби (ещё не считаны)",
            (string)model.OddsEstimatedTip);
        // The estimate used (11/5 here) is the opponent's hidden value's stand-in: only the names reach the player.
        Assert.DoesNotContain(((string)model.OddsEstimatedTip).ToCharArray(), char.IsDigit);

        Loc.Instance.SetLanguage(Loc.English);
        model = Model(wpf, View(Odds(estimated: 3), [Item(SimInputs.BeetleStats), Item(SimInputs.TavernSpellBonus), Item("some_future_input")]));
        Assert.Equal(
            "Odds include estimates — these values aren't known exactly:\n• The opponent's Beetle stats\n• The opponent's Tavern spells\n• Other values",
            (string)model.OddsEstimatedTip);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_opponents_secrets_are_named_without_how_many(bool wpf)
    {
        // E7a: the player sees how many Secrets the opponent has, not which; the line names the estimate, not the count.
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf, View(Odds(estimated: 1), [Item(SimInputs.OpponentSecrets)]));
        Assert.Equal("Шансы с оценкой — эти значения неизвестны точно:\n• Секреты соперника (известно только, сколько их)", (string)model.OddsEstimatedTip);

        Loc.Instance.SetLanguage(Loc.English);
        model = Model(wpf, View(Odds(estimated: 1), [Item(SimInputs.OpponentSecrets)]));
        Assert.Equal("Odds include estimates — these values aren't known exactly:\n• The opponent's Secrets (only how many is known)", (string)model.OddsEstimatedTip);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_duos_second_board_never_seen_is_named_as_left_out_and_a_seen_one_as_last_seen(bool wpf)
    {
        // TASK-2026-11-26 P3 Q1: a second board never seen is not in the odds (its estimate holds no minions,
        // SimInputs.IsUnseenBoard); one seen in an earlier fight is, as last seen. Our side's and the opponent's, ru and en.
        static EstimatedItem Unseen(string input, bool opponent) => new(input, 0, 0, "not seen yet: the fight has no second board", opponent);
        static EstimatedItem Seen(string input, bool opponent) => new(input, 4, 3, "the board as last seen on turn 4", opponent);

        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf, View(Odds(estimated: 2), [Unseen(SimInputs.DuosPartnerBoard, false), Unseen(SimInputs.DuosOpponentTeammate, true)]));
        Assert.Equal(
            "Шансы с оценкой — эти значения неизвестны точно:\n• Второй борт вашей команды (ещё не виден — шансы без него)\n"
            + "• Борт напарника соперника (ещё не виден — шансы без него)",
            (string)model.OddsEstimatedTip);

        model = Model(wpf, View(Odds(estimated: 2), [Seen(SimInputs.DuosPartnerBoard, false), Seen(SimInputs.DuosOpponentTeammate, true)]));
        Assert.Equal(
            "Шансы с оценкой — эти значения неизвестны точно:\n• Второй борт вашей команды (последний увиденный)\n• Борт напарника соперника (последний увиденный)",
            (string)model.OddsEstimatedTip);

        Loc.Instance.SetLanguage(Loc.English);
        model = Model(wpf, View(Odds(estimated: 2), [Unseen(SimInputs.DuosPartnerBoard, false), Seen(SimInputs.DuosOpponentTeammate, true)]));
        Assert.Equal(
            "Odds include estimates — these values aren't known exactly:\n• Your team's second board (not seen yet — odds without it)\n"
            + "• The opponent teammate's board (last seen)",
            (string)model.OddsEstimatedTip);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Estimates_and_unsimulated_effects_share_the_mark(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf, View(Odds(estimated: 1, unsimulated: 2), [Item(SimInputs.BloodGemBonus)]));
        Assert.True((bool)model.OddsEstimated);
        Assert.Equal("2 эффекта не учтены\nШансы с оценкой — эти значения неизвестны точно:\n• Кровавые самоцветы соперника", (string)model.OddsEstimatedTip);
        Assert.Equal(string.Empty, (string)model.OddsNote);

        // Only unsimulated effects: the mark, its tooltip says how many; no bottom line.
        Update(model, View(Odds(estimated: 0, unsimulated: 1), []));
        Assert.True((bool)model.OddsEstimated);
        Assert.Equal("1 эффект не учтён", (string)model.OddsEstimatedTip);
        Assert.Equal(string.Empty, (string)model.OddsNote);

        // Only estimates: the mark without a bottom line.
        Update(model, View(Odds(estimated: 1), [Item(SimInputs.DeityStats)]));
        Assert.True((bool)model.OddsEstimated);
        Assert.Equal(string.Empty, (string)model.OddsNote);

        // The next fight estimates nothing: the mark goes.
        Update(model, View(Odds(estimated: 0), []));
        Assert.False((bool)model.OddsEstimated);
        Assert.Equal(string.Empty, (string)model.OddsEstimatedTip);
    }

    /// <summary>
    /// The WPF panel: the mark shows with the tooltip and an accessible name, takes the pointer over the click-through
    /// overlay (its tooltip needs it), and the card measures the same with and without it.
    /// </summary>
    [Fact]
    public void Wpf_mark_shows_its_tooltip_and_keeps_the_card_size() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = new WpfOverlay();
        Update(model, View(Odds(estimated: 0), []));
        var panel = new Hearthpulse.App.Overlay.OddsPanel { DataContext = model };
        var card = (FrameworkElement)panel.FindName("OddsCard");
        var mark = (Border)panel.FindName("EstimateMark");
        var plain = Layout(panel, card);
        Assert.Equal(Visibility.Collapsed, mark.Visibility);

        Update(model, View(Odds(estimated: 2, unsimulated: 1), [Item(SimInputs.BloodGemBonus), Item(SimInputs.DeityStats)]));
        var marked = Layout(panel, card);

        Assert.Equal(Visibility.Visible, mark.Visibility);
        Assert.Equal(model.OddsEstimatedTip, mark.ToolTip);
        Assert.Equal("Шансы приблизительные", AutomationProperties.GetName(mark));
        Assert.True(Hearthpulse.App.Overlay.OverlayHit.GetHover(mark));
        Assert.True(mark.ActualWidth > 0);
        Assert.Equal(plain, marked);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Odds_are_whole_percents_with_a_decimal_near_the_ends_and_open_bounds(bool wpf)
    {
        static string Pct(double share, int decimals = 0) => Hearthpulse.App.Overlay.OverlayFormat.Percent(share, decimals);
        static (string Win, string Tie, string Loss) Shares(dynamic model) => ((string)model.OddsWin, (string)model.OddsTie, (string)model.OddsLoss);

        Assert.Equal((Pct(0.6612), Pct(0.0042, 1), Pct(0.3346)), Shares(Model(wpf, View(new CombatOdds(0.6612, 0.0042, 0.3346, 0) { Runs = 4000 }, []))));
        // 0.97 % rounds to a whole 1 %, 0.94 % keeps its decimal; near 100 % one decimal, never "100 %".
        Assert.Equal((Pct(0.9851), Pct(0.0097), Pct(0.0052, 1)), Shares(Model(wpf, View(new CombatOdds(0.9851, 0.0097, 0.0052, 0) { Runs = 4000 }, []))));
        Assert.Equal((Pct(0.9957, 1), Hearthpulse.App.Overlay.OverlayFormat.Below(0.001, 1), Pct(0.0042, 1)),
            Shares(Model(wpf, View(new CombatOdds(0.9957, 0.0001, 0.0042, 0) { Runs = 4000 }, []))));
        Assert.Equal(Hearthpulse.App.Overlay.OverlayFormat.Above(0.999, 1), (string)Model(wpf, View(new CombatOdds(0.99996, 0, 0.00004, 0) { Runs = 4000 }, [])).OddsWin);
        // An exact board (no simulation) may say 100 %.
        Assert.Equal(Pct(1), (string)Model(wpf, View(new CombatOdds(1, 0, 0, 0), [])).OddsWin);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_bar_has_a_gap_only_between_shares_that_are_there(bool wpf)
    {
        static (bool AfterWin, bool AfterTie) Gaps(dynamic model) => ((bool)model.OddsWinGap, (bool)model.OddsTieGap);

        Assert.Equal((true, true), Gaps(Model(wpf, View(Odds(estimated: 0), []))));
        Assert.Equal((true, false), Gaps(Model(wpf, View(new CombatOdds(0.6, 0, 0.4, 0) { Runs = 4000 }, []))));
        Assert.Equal((false, true), Gaps(Model(wpf, View(new CombatOdds(0, 0.3, 0.7, 0) { Runs = 4000 }, []))));
        Assert.Equal((false, false), Gaps(Model(wpf, View(new CombatOdds(1, 0, 0, 0), []))));
    }

    /// <summary>The bar grows in once per fight: the first odds of a fight count it, its refinements do not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_fight_is_counted_once_for_the_bar_to_grow_in(bool wpf)
    {
        var model = Model(wpf, View(Odds(estimated: 0), []));
        Assert.Equal(1, (int)model.OddsFight);
        Update(model, View(Odds(estimated: 0) with { Runs = 8000 }, []));
        Assert.Equal(1, (int)model.OddsFight);

        // The recruit turn between fights has no odds; the next fight counts again.
        Update(model, View(Odds(estimated: 0), []) with { InCombat = false, CombatOdds = null });
        Assert.Equal(1, (int)model.OddsFight);
        Update(model, View(Odds(estimated: 0), []));
        Assert.Equal(2, (int)model.OddsFight);
    }

    /// <summary>
    /// The WPF panel's size (AC6): two rows at most 64 high; the widest state (both skull chips, a cap's glyph by both
    /// ranges, the mark, two-digit ranges, in Russian) within the card's 420 (the old card reached 494) with its bottom
    /// row whole on one line; only the mark, the skulls and the caps take the pointer; compact, the top row with the red
    /// edge and the strip of damage and skulls, gone with none.
    /// </summary>
    [Fact]
    public void Wpf_panel_is_two_rows_and_its_widest_state_fits() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = new WpfOverlay();
        Update(model, View(Odds(estimated: 0), []));
        // At its own height, as in the panel that hosts it on the overlay.
        var panel = new Hearthpulse.App.Overlay.OddsPanel { DataContext = model, VerticalAlignment = VerticalAlignment.Top };
        var card = (Border)panel.FindName("OddsCard");
        var details = (FrameworkElement)panel.FindName("Details");
        var plain = Layout(panel, card);
        Assert.InRange(plain.Height, 40, 64);
        Assert.InRange(plain.Width, 320, 420);

        Update(model, View(Widest(), [Item(SimInputs.BloodGemBonus)]));
        var widest = Layout(panel, card);
        Assert.InRange(widest.Height, 40, 64);
        Assert.InRange(widest.Width, 320, 420);
        var marks = new[] { "EstimateMark", "DealtCap", "TakenCap", "KillChip", "LethalChip" }.Select(n => (FrameworkElement)panel.FindName(n)).ToList();
        Assert.All(marks, m => Assert.Equal(Visibility.Visible, m.Visibility));
        Assert.All(marks, m => Assert.True(Hearthpulse.App.Overlay.OverlayHit.GetHover(m)));
        Assert.Equal(("Вы добиваете", "Вы погибнете"), (AutomationProperties.GetName(marks[3]), AutomationProperties.GetName(marks[4])));
        Assert.Equal(model.OddsNote, ((FrameworkElement)panel.FindName("TakenCap")).ToolTip);
        // The bottom row on one line: its own width with the card's padding (12 a side) and edge (1 a side).
        details.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.True(details.DesiredSize.Width + 26 <= 420, details.DesiredSize.ToString());

        // Compact: the strip of glyphs and numbers instead of the worded row, every mark named, the card no taller.
        Hearthpulse.App.Overlay.MovablePanel.SetCompact(panel, true);
        var compact = Layout(panel, card);
        Assert.Equal(Visibility.Collapsed, details.Visibility);
        Assert.InRange(compact.Height, 40, 64);
        Assert.InRange(compact.Width, 320, 420);
        // Graphite: the danger is a 2 px red bar along the card's top, no longer a red outline round the whole card.
        var lethalBar = (Border)panel.FindName("LethalBar");
        Assert.Equal(Visibility.Visible, lethalBar.Visibility);
        Assert.Equal(Application.Current.FindResource("Negative"), lethalBar.Background);
        var strip = new[] { "StripDealt", "StripKill", "StripLethal", "StripTaken" }.Select(n => (FrameworkElement)panel.FindName(n)).ToList();
        Assert.Equal(Visibility.Visible, ((FrameworkElement)panel.FindName("Strip")).Visibility);
        Assert.Equal(Visibility.Visible, ((FrameworkElement)panel.FindName("StripLine")).Visibility);
        Assert.All(strip, m => Assert.Equal(Visibility.Visible, m.Visibility));
        Assert.All(strip, m => Assert.True(Hearthpulse.App.Overlay.OverlayHit.GetHover(m)));
        Assert.Equal(("Нанесёте 10–15", "Вы добиваете", "Вы погибнете", "Получите 12–15"),
            (AutomationProperties.GetName(strip[0]), AutomationProperties.GetName(strip[1]), AutomationProperties.GetName(strip[2]), AutomationProperties.GetName(strip[3])));
        Assert.Equal(model.OddsDamageLossTip, strip[3].ToolTip);

        // No lethal either way: the damage alone.
        Update(model, View(Widest() with { LethalDealt = 0, LethalTaken = 0 }, []));
        Layout(panel, card);
        Assert.Equal(new[] { Visibility.Visible, Visibility.Collapsed, Visibility.Collapsed, Visibility.Visible }, strip.Select(m => m.Visibility));

        // A sure tie: no damage, no lethal, the top row alone.
        Update(model, View(new CombatOdds(0, 1, 0, 0) { Runs = 4000 }, []));
        var calm = Layout(panel, card);
        Assert.Equal(Visibility.Collapsed, ((FrameworkElement)panel.FindName("StripLine")).Visibility);
        Assert.InRange(calm.Height, 30, plain.Height - 14);
    });

    /// <summary>
    /// The compact look's strip (owner, 2026-12-03): the damage as numbers alone, the line only while damage or a kill
    /// chance either way is there.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_compact_strip_has_bare_numbers_and_goes_with_nothing_to_show(bool wpf)
    {
        var model = Model(wpf, View(Widest(), []));
        Assert.Equal(("10–15", "12–15"), ((string)model.OddsDealt, (string)model.OddsTaken));
        Assert.True((bool)model.OddsCompactLine);

        Update(model, View(Widest() with { LethalDealt = 0, LethalTaken = 0, DamageDealt = null }, []));
        Assert.Equal(string.Empty, (string)model.OddsDealt);
        Assert.True((bool)model.OddsCompactLine);

        Update(model, View(new CombatOdds(0, 1, 0, 0) { Runs = 4000 }, []));
        Assert.Equal((string.Empty, string.Empty), ((string)model.OddsDealt, (string)model.OddsTaken));
        Assert.False((bool)model.OddsCompactLine);
    }

    /// <summary>
    /// Everything at once, as the render's widest scene: a kill chance and a lethal risk, ranges up to the hero damage cap
    /// (15) both ways, one effect not simulated.
    /// </summary>
    private static CombatOdds Widest() => new(0.355, 0.324, 0.321, 1)
    {
        Runs = 4000,
        Estimated = 1,
        LethalDealt = 0.197,
        LethalTaken = 0.311,
        DamageCap = 15,
        DamageDealt = new DamageSpread(13, 10, 15, 15, [1]),
        DamageTaken = new DamageSpread(14, 12, 15, 15, [1]),
    };

    private static Size Layout(UIElement panel, FrameworkElement card)
    {
        panel.Measure(new Size(600, 400));
        panel.Arrange(new Rect(0, 0, 600, 400));
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        panel.UpdateLayout();
        return new Size(card.ActualWidth, card.ActualHeight);
    }
}

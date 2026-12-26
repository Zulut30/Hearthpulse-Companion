using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia odds panel's estimate mark: "≈" at the share bar's end with the effects not simulated and the names of
    /// what was estimated in its tooltip and an accessible name, taking the pointer over the click-through overlay; the
    /// card measures the same with and without it, and no bottom line repeats the effects (O-24).
    /// </summary>
    [Fact]
    public void Avalonia_odds_estimate_mark_binds_its_tooltip_and_keeps_the_card_size() => Headless.Run(OddsEstimateMark);

    private static void OddsEstimateMark()
    {
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 800, Height = 400 };
        window.Resources["UiFont"] = Avalonia.Media.FontFamily.Default;
        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            var model = new OverlayViewModel();
            var panel = new OddsPanel { DataContext = model, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            window.Content = panel;
            window.Show();
            var card = panel.FindControl<Border>("OddsCard")!;
            var mark = panel.FindControl<Border>("EstimateMark")!;

            OddsUpdate(model, new CombatOdds(0.4, 0.2, 0.4, 0) { Runs = 1000 }, []);
            var plain = OddsLayout(window, card);
            Assert.False(mark.IsVisible);
            Assert.Equal(string.Empty, model.OddsNote);

            OddsUpdate(model, new CombatOdds(0.4, 0.2, 0.4, 1) { Runs = 1000, Estimated = 2 },
                [new EstimatedItem(SimInputs.BloodGemBonus, 2, 3, "hidden from the player: our own value", true), new EstimatedItem(SimInputs.DeityStats, 10, 12, "hidden", true)]);
            var marked = OddsLayout(window, card);

            Assert.True(mark.IsVisible);
            Assert.Equal("1 эффект не учтён\nШансы с оценкой — эти значения неизвестны точно:\n• Кровавые самоцветы соперника\n• Характеристики Божества соперника",
                ToolTip.GetTip(mark));
            Assert.Equal("Шансы приблизительные", AutomationProperties.GetName(mark));
            Assert.True(OverlayHit.GetHover(mark));
            Assert.True(mark.Bounds.Width > 0);
            Assert.Equal(string.Empty, model.OddsNote);
            Assert.Equal(plain, marked);
        }
        finally
        {
            window.Close();
            Loc.Instance.SetLanguage(Loc.English);
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>
    /// The Avalonia odds panel as the overlay shows it (AC6): two rows at most 64 high and at most 420 wide in its widest
    /// state; only the mark, the skull chips and the caps' glyphs take the pointer, the chips named for whose death they
    /// count; compact (its tag's button), the top row with the red edge and the strip of damage and skulls, gone with none.
    /// </summary>
    [Fact]
    public void Avalonia_odds_panel_is_two_rows_and_compact_keeps_the_top_row() => Headless.Run(OddsRows);

    private static void OddsRows()
    {
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 1920, Height = 1080 };
        window.Resources["UiFont"] = Avalonia.Media.FontFamily.Default;
        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            var model = new OverlayViewModel();
            var view = new OverlayView { DataContext = model };
            window.Content = view;
            window.Show();
            view.Fit(1920, 1080);
            var widest = new CombatOdds(0.355, 0.324, 0.321, 1)
            {
                Runs = 4000, Estimated = 1, LethalDealt = 0.197, LethalTaken = 0.311, DamageCap = 15,
                DamageDealt = new DamageSpread(13, 10, 15, 15, [1]), DamageTaken = new DamageSpread(14, 12, 15, 15, [1]),
            };
            OddsUpdate(model, widest, [new EstimatedItem(SimInputs.BloodGemBonus, 2, 3, "hidden from the player: our own value", true)]);
            Assert.True(model.ShowOdds);
            OddsLayout(window, view);
            var panel = view.GetVisualDescendants().OfType<OddsPanel>().Single();
            var card = panel.FindControl<Border>("OddsCard")!;
            var full = OddsLayout(window, card);
            Assert.InRange(full.Height, 40, 64);
            Assert.InRange(full.Width, 320, 420);
            foreach (var name in new[] { "EstimateMark", "DealtCap", "TakenCap", "KillChip", "LethalChip" })
            {
                var mark = panel.FindControl<Border>(name)!;
                Assert.True(mark.IsVisible, name);
                Assert.True(OverlayHit.GetHover(mark), name);
            }

            Assert.Equal("Вы добиваете", AutomationProperties.GetName(panel.FindControl<Border>("KillChip")!));
            Assert.Equal("Вы погибнете", AutomationProperties.GetName(panel.FindControl<Border>("LethalChip")!));
            Assert.Equal(model.OddsNote, ToolTip.GetTip(panel.FindControl<Border>("DealtCap")!));
            Assert.Equal("Ничья " + OverlayFormat.Percent(0.324), panel.FindControl<TextBlock>("TieLine")!.Text);

            // Compact: the strip of glyphs and numbers instead of the worded row, every mark named, the card no taller.
            view.GetVisualDescendants().OfType<MovablePanel>().Single(p => p.Id == "odds").ApplyLook(new PanelLook { Compact = true });
            var compact = OddsLayout(window, card);
            Assert.False(panel.FindControl<Grid>("Details")!.IsVisible);
            Assert.InRange(compact.Height, 40, 64);
            Assert.InRange(compact.Width, 320, 420);
            // Graphite: the danger is a 2 px red bar along the card's top, not a red outline
            Assert.True(panel.FindControl<Border>("LethalBar")!.IsVisible);
            var strip = new[] { "StripDealt", "StripKill", "StripLethal", "StripTaken" }.Select(n => panel.FindControl<Border>(n)!).ToList();
            Assert.All(strip, m => Assert.True(m.IsEffectivelyVisible, m.Name));
            Assert.All(strip, m => Assert.True(OverlayHit.GetHover(m), m.Name));
            Assert.Equal(new[] { "Нанесёте 10–15", "Вы добиваете", "Вы погибнете", "Получите 12–15" }, strip.Select(m => AutomationProperties.GetName(m)));
            Assert.Equal(model.OddsDamageLossTip, ToolTip.GetTip(strip[3]));

            // No lethal either way: the damage alone.
            OddsUpdate(model, widest with { LethalDealt = 0, LethalTaken = 0 }, []);
            OddsLayout(window, card);
            Assert.Equal(new[] { true, false, false, true }, strip.Select(m => m.IsEffectivelyVisible));

            // A sure tie: no damage, no lethal, the top row alone.
            OddsUpdate(model, new CombatOdds(0, 1, 0, 0) { Runs = 4000 }, []);
            var calm = OddsLayout(window, card);
            Assert.False(panel.FindControl<Grid>("StripLine")!.IsVisible);
            Assert.InRange(calm.Height, 30, full.Height - 14);
        }
        finally
        {
            window.Close();
            Loc.Instance.SetLanguage(Loc.English);
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void OddsUpdate(OverlayViewModel model, CombatOdds odds, IReadOnlyList<EstimatedItem> estimates)
    {
        var view = new BattlegroundsView(11, 5, 6, "TB_BaconShop_HERO_72", 5, 2, 6, false, true, false, [], ["BEAST"], true, [], [], [], [], null, 0, [], [])
        {
            CombatOdds = odds,
            CombatEstimates = estimates,
        };
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true }, CardDb.Empty, new AppSettings { ShowTurnTimer = false, ShowCombatOdds = true }, null);
    }

    private static Size OddsLayout(Window window, Control card)
    {
        for (var round = 0; round < 3; round++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        return card.Bounds.Size;
    }
}

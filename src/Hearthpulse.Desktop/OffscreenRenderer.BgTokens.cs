using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// <c>bg-tokens</c> (render group <c>bgtokens</c>, TASK-2026-12-05-bg-board-tokens design section 7): the sixteen cases of
/// <see cref="BgTokenCases"/> as MinionToken draws them, in three bands - 120 high on the popup's plate, 96 and 76 on a
/// card as the match page has them - two rows of eight each, the case's number under every token. The theme is the one
/// the render runs in (<c>HEARTHPULSE_THEME</c>). Same sheet as the WPF one.
/// </summary>
internal static partial class OffscreenRenderer
{
    /// <summary>The token's heights on the sheet and the step between tokens: the popup (on its plate), the match table, the rounds tab.</summary>
    private static readonly (double Height, double Step, bool OnPlate)[] BgTokenBands = [(120, 90, true), (96, 74, false), (76, 56, false)];

    private static async Task RenderBgTokensAsync(string folder, CardDb cards)
    {
        var cases = BgTokenCases(cards);
        // The art first, as a player's popup has it by the time it shows; the last case has none on purpose.
        await Task.WhenAll(cases.Select(c => c.Face.CardId).Distinct(StringComparer.Ordinal).Select(id => CardArt.GetAsync(ArtKind.Portrait, id)));

        var sheet = new StackPanel { Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        foreach (var (height, step, onPlate) in BgTokenBands)
        {
            var rows = new StackPanel();
            foreach (var row in cases.Chunk(8))
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                foreach (var (number, face) in row)
                {
                    line.Children.Add(new StackPanel
                    {
                        Width = step,
                        Children =
                        {
                            new MinionToken { Face = face, Height = height, HorizontalAlignment = HorizontalAlignment.Center },
                            new TextBlock
                            {
                                Text = number.ToString(CultureInfo.InvariantCulture),
                                HorizontalAlignment = HorizontalAlignment.Center,
                                FontSize = BgIcons.FontSize("FontSizeMicro"),
                                Foreground = ThemeBrushes.Get("Muted"),
                            },
                        },
                    });
                }

                rows.Children.Add(line);
            }

            if (onPlate)
            {
                // The popup's plate inside its solid card.
                var band = new Border
                {
                    Child = rows,
                    Padding = new Thickness(8, 6, 8, 6),
                    Background = ThemeBrushes.Get("GrooveFill"),
                    BorderBrush = ThemeBrushes.Get("GrooveEdge"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                };
                sheet.Children.Add(new Border
                {
                    Child = band,
                    Padding = new Thickness(12),
                    Margin = new Thickness(0, 0, 0, 16),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = ThemeBrushes.Get("OverlayPanelSolid"),
                    BorderBrush = ThemeBrushes.Get("OverlayEdge"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                });
            }
            else
            {
                sheet.Children.Add(new Border { Child = rows, Margin = new Thickness(0, 0, 0, 16), HorizontalAlignment = HorizontalAlignment.Left, Classes = { "card" } });
            }
        }

        var window = new Window { Width = 1600, Height = 1400, Content = sheet, Background = ThemeBrushes.Get("Bg") };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        // The window takes the sheet's size, so the frame has no empty margin to the right or below.
        window.Width = Math.Ceiling(sheet.Bounds.Width + 32);
        window.Height = Math.Ceiling(sheet.Bounds.Height + 32);
        Dispatcher.UIThread.RunJobs();
        await Save(window, Path.Combine(folder, "bg-tokens.png"));
        window.Close();
    }

    /// <summary>The sheet's cases, built from the card data as the popup and the replay build them; the same as DevRender.BgTokens.cs.</summary>
    private static IReadOnlyList<(int Number, MinionFace Face)> BgTokenCases(CardDb cards)
    {
        MinionFace Printed(string id, bool golden = false, FaceMarks marks = FaceMarks.None, int tier = 0)
        {
            var probe = MinionFaces.Build(cards, id, 0, 0, golden, marks, tier: tier);
            return MinionFaces.Build(cards, id, Math.Max(probe.BaseAttack, 1), Math.Max(probe.BaseHealth, 1), golden, marks, tier: tier);
        }

        MinionFace With(string id, int attack, int health, FaceMarks marks = FaceMarks.None, int tier = 0, bool damaged = false) =>
            MinionFaces.Build(cards, id, attack, health, golden: false, marks, damaged, tier);

        MinionFace[] faces =
        [
            Printed("BG20_104"),
            With("BGS_071", 574, 527, tier: 3),
            Printed("BG21_004", golden: true, tier: 2),
            Printed("BG28_583", marks: FaceMarks.Taunt | FaceMarks.DivineShield, tier: 4),
            Printed("BG25_009", marks: FaceMarks.Windfury),
            Printed("BG25_009", marks: FaceMarks.MegaWindfury),
            Printed("BG26_175", marks: FaceMarks.Reborn),
            Printed("BG22_403", marks: FaceMarks.Stealth),
            Printed("BG19_010"),
            Printed("BG21_004", marks: FaceMarks.Poisonous),
            Printed("BG19_010", marks: FaceMarks.Venomous),
            With("BG26_175", 30, 3, damaged: true),
            With("BG20_104", 1_383, 12_345),
            With("BG25_034", 1_234_567, int.MaxValue),
            Printed("BG19_010", golden: true, marks: FaceMarks.Taunt | FaceMarks.DivineShield | FaceMarks.MegaWindfury | FaceMarks.Reborn | FaceMarks.Stealth, tier: 7),
            With("BG_SCENE_NO_ART", 3, 2, FaceMarks.Taunt),
        ];
        return [.. faces.Select((face, i) => (i + 1, face))];
    }
}

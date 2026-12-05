using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.App;

/// <summary>
/// <c>bg-tokens</c> (render group <c>bgtokens</c>, TASK-2026-12-05-bg-board-tokens design section 7): the sixteen cases of
/// <see cref="BgTokenCases"/> as MinionToken draws them, in three bands - 120 high on the popup's plate, 96 and 76 on a
/// card as the match page has them - two rows of eight each, the case's number under every token. The theme is the one
/// the render runs in (<c>HEARTHPULSE_THEME</c>). Same sheet as the Avalonia one.
/// </summary>
public partial class App
{
    private async Task RenderBgTokensAsync(string folder)
    {
        var cases = BgTokenCases(_cards);
        // The art first, as a player's popup has it by the time it shows; the last case has none on purpose.
        await Task.WhenAll(cases.Select(c => c.Face.CardId).Distinct(StringComparer.Ordinal).Select(id => CardArt.GetAsync(ArtKind.Portrait, id)));

        var sheet = new StackPanel { Margin = new Thickness(16) };
        foreach (var (height, step, onPlate) in BgTokenBands)
        {
            var rows = new StackPanel();
            foreach (var row in cases.Chunk(8))
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                foreach (var (number, face) in row)
                {
                    var label = new TextBlock { Text = number.ToString(CultureInfo.InvariantCulture), HorizontalAlignment = HorizontalAlignment.Center };
                    label.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeMicro");
                    label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                    line.Children.Add(new StackPanel
                    {
                        Width = step,
                        Children = { new MinionToken { Face = face, Height = height, HorizontalAlignment = HorizontalAlignment.Center }, label },
                    });
                }

                rows.Children.Add(line);
            }

            var band = new Border { Child = rows, Margin = new Thickness(0, 0, 0, 16), HorizontalAlignment = HorizontalAlignment.Left };
            if (onPlate)
            {
                // The popup's plate inside its solid card.
                band.Padding = new Thickness(8, 6, 8, 6);
                band.BorderThickness = new Thickness(1);
                band.SetResourceReference(Border.BackgroundProperty, "GrooveFill");
                band.SetResourceReference(Border.BorderBrushProperty, "GrooveEdge");
                band.SetResourceReference(Border.CornerRadiusProperty, "RadiusMedium");
                var plate = new Border { Child = band, Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 16), HorizontalAlignment = HorizontalAlignment.Left };
                plate.SetResourceReference(FrameworkElement.StyleProperty, "OverlayCardSolid");
                sheet.Children.Add(plate);
            }
            else
            {
                band.SetResourceReference(FrameworkElement.StyleProperty, "Card");
                sheet.Children.Add(band);
            }
        }

        var root = new Border { Child = sheet };
        root.SetResourceReference(Border.BackgroundProperty, "Bg");
        TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
        for (var pass = 0; pass < 2; pass++)
        {
            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            root.Arrange(new Rect(root.DesiredSize));
            root.UpdateLayout();
            // A token draws again once its art has come in: let those redraws run before the frame is taken.
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        Save(root, Path.Combine(folder, "bg-tokens.png"));
    }

    /// <summary>The token's heights on the sheet and the step between tokens: the popup (on its plate), the match table, the rounds tab.</summary>
    private static readonly (double Height, double Step, bool OnPlate)[] BgTokenBands = [(120, 90, true), (96, 74, false), (76, 56, false)];

    /// <summary>
    /// The sheet's cases, built from the card data as the popup and the replay build them (base stats, Deathrattle): plain,
    /// buffed, golden, Taunt with Divine Shield, Windfury, Mega-Windfury, Reborn, Stealth, Deathrattle, Poisonous, Venomous
    /// with Deathrattle, buffed attack with damaged health, 1383 / 12345, 1234567 / int.MaxValue, every mark but poison on a
    /// golden tier 7, and a card with no art.
    /// </summary>
    internal static IReadOnlyList<(int Number, MinionFace Face)> BgTokenCases(CardDb cards)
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
            Printed("BG35_431", marks: FaceMarks.Windfury),
            Printed("BG35_431", marks: FaceMarks.MegaWindfury),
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

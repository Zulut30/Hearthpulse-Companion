using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using AvaIcon = Hearthpulse.UI.Overlay.BgIcon;
using AvaMark = Hearthpulse.UI.Overlay.TierMark;
using AvaMedallion = Hearthpulse.UI.Overlay.TribeMedallion;
using ShapePath = System.Windows.Shapes.Path;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds icons in WPF (task TASK-2026-12-02, AC15): <see cref="BgIcon"/> builds every tribe, keyword and tier
/// at 12 to 32 units with its name and the theme's brush, and an unknown key builds nothing; a tribe's emblem is drawn
/// around the centre of its box at every size, with its cross and dashed rim (TASK-2026-12-05 P1, AC1-AC4); the medal
/// keeps its sizes and states; the WPF theme engine leaves the keyword and tribe colours in every preset, the same
/// values as Avalonia's (AC5); both UIs have the same API and the same tier shield. The Avalonia controls:
/// Hearthpulse.Tests BgIconSetTests.
/// </summary>
public sealed class BgIconTests
{
    private static readonly double[] Sizes = [12, 16, 24, 32];

    /// <summary>Every size a tribe's emblem is drawn at (design section 1), 26 between and 40 the top.</summary>
    private static readonly double[] EmblemSizes = [14, 16, 20, 24, 26, 28, 32, 40];

    [Fact]
    public void Wpf_builds_every_icon_at_every_size_named_and_painted_from_the_theme() => WpfThread.RunThemed(() =>
    {
        var app = Application.Current;
        foreach (var size in Sizes)
        {
            foreach (var tribe in BgIconSet.Tribes)
            {
                var icon = Laid(new BgIcon { Tribe = tribe, Size = size });
                Assert.Equal(new Size(size, size), icon.DesiredSize);
                Assert.Equal(BgIconSet.Name("tribe", tribe), AutomationProperties.GetName(icon));
                // AC4: a tribe's icon is the emblem itself, the medallion of the same size; Muted is its "not in the lobby".
                var emblem = Assert.IsType<TribeMedallion>(icon.Child);
                Assert.Equal((tribe, size, false, false), (emblem.Tribe, emblem.Size, emblem.Missing, emblem.Guessed));
                if (BgIconSet.Tribe(tribe)!.Picture is { } name)
                {
                    var picture = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(BgIcons.Picture(name));
                    Assert.Equal((128, 128), (picture.PixelWidth, picture.PixelHeight));
                }

                var muted = Laid(new BgIcon { Tribe = tribe, Size = size, Muted = true });
                Assert.True(Assert.IsType<TribeMedallion>(muted.Child).Missing);
                Assert.Equal(new Size(size, size), muted.DesiredSize);
            }

            foreach (var keyword in BgIconSet.Keywords)
            {
                var icon = Laid(new BgIcon { Keyword = keyword, Size = size });
                Assert.Equal(new Size(size, size), icon.DesiredSize);
                var mark = Assert.IsType<ShapePath>(Assert.IsType<Viewbox>(icon.Child).Child);
                Assert.Same(app.FindResource(BgIconSet.Keyword(keyword)!.BrushKey), mark.Fill);
                Assert.Equal(BgIconSet.Name("keyword", keyword), AutomationProperties.GetName(icon));
            }

            for (var tier = 1; tier <= BgIconSet.MaxTier; tier++)
            {
                var icon = Laid(new BgIcon { Tier = tier, Size = size });
                Assert.Equal(new Size(BgIconSet.TierWidth(size), size), icon.DesiredSize);
                Assert.Equal(tier, Assert.IsType<TavernTierShield>(icon.Child).Tier);
                Assert.Equal(BgIconSet.Name("tier", tier.ToString(CultureInfo.InvariantCulture)), AutomationProperties.GetName(icon));
            }
        }

        foreach (var unknown in new[] { new BgIcon { Tribe = "TOTEM" }, new BgIcon { Keyword = "BEAST" }, new BgIcon { Tier = 8 }, new BgIcon() })
        {
            Assert.Null(Laid(unknown).Child);
            Assert.Equal(default, unknown.DesiredSize);
            Assert.Equal(string.Empty, AutomationProperties.GetName(unknown));
        }

        // A key that changes rebuilds the icon; a name the markup gives stays.
        var named = new BgIcon { Tribe = "BEAST" };
        named.Tribe = "MURLOC";
        Assert.Equal(BgIconSet.Name("tribe", "MURLOC"), AutomationProperties.GetName(named));
        AutomationProperties.SetName(named, "Opponent's main tribe");
        named.Tribe = "NAGA";
        Assert.Equal("Opponent's main tribe", AutomationProperties.GetName(named));
    });

    [Fact]
    public void Wpf_medallions_and_medals_have_their_sizes_states_and_names() => WpfThread.RunThemed(() =>
    {
        var app = Application.Current;
        foreach (var tribe in BgIconSet.Tribes)
        {
            var medallion = Laid(new TribeMedallion { Tribe = tribe, Size = 28 });
            Assert.Equal(new Size(28, 28), medallion.DesiredSize);
            Assert.Equal(BgIconSet.Name("tribe", tribe), AutomationProperties.GetName(medallion));
        }

        var missing = Laid(new TribeMedallion { Tribe = "DRAGON", Missing = true });
        Assert.Equal(Loc.F("Overlay.BgIcon.Missing", BgIconSet.Name("tribe", "DRAGON")), AutomationProperties.GetName(missing));
        var guessed = Laid(new TribeMedallion { Tribe = "DRAGON", Guessed = true });
        Assert.Equal(Loc.F("Overlay.BgIcon.Guessed", BgIconSet.Name("tribe", "DRAGON")), AutomationProperties.GetName(guessed));
        Assert.Equal(default, Laid(new TribeMedallion { Tribe = "TOTEM" }).DesiredSize);

        foreach (var (size, width, height) in new[] { (TierMarkSize.Large, 156.0, 56.0), (TierMarkSize.Medium, 112.0, 40.0), (TierMarkSize.Small, 22.0, 22.0) })
        {
            var graded = Laid(new TierMark { Size = size, Letter = "S", Value = "3,62" });
            Assert.True(graded.DesiredSize.Width >= width, $"{size}: {graded.DesiredSize}");
            Assert.Equal(height, graded.DesiredSize.Height);
            Assert.Equal(Loc.F("Overlay.BgIcon.Mark", "S", "3,62"), AutomationProperties.GetName(graded));
            Assert.Same(app.FindResource("TierS"), Descendants<Scallop>(graded).Single().Fill);

            // No grade: a grey cookie with a dash, the note muted; a longer note widens the capsule, never cut.
            var ungraded = Laid(new TierMark { Size = size, Value = Loc.T("Overlay.Badge.NoDataYet") });
            Assert.Same(app.FindResource("Surface4"), Descendants<Scallop>(ungraded).Single().Fill);
            Assert.Contains(Descendants<TextBlock>(ungraded), t => t.Text == "–" && ReferenceEquals(t.Foreground, app.FindResource("Muted")));
            Assert.True(ungraded.DesiredSize.Width >= width);
            Assert.Equal(Loc.F("Overlay.BgIcon.MarkNoData", Loc.T("Overlay.Badge.NoDataYet")), AutomationProperties.GetName(ungraded));
        }

        var best = Laid(new TierMark { Size = TierMarkSize.Large, Letter = "A", Value = "4,01", Best = true });
        Assert.Contains(Descendants<Border>(best), b => ReferenceEquals(b.BorderBrush, app.FindResource("BestEdge")));
        Assert.Contains(Descendants<TextBlock>(best), t => t.Text == Loc.T("Overlay.Badge.BestPick"));
    });

    /// <summary>
    /// AC1, AC3 (design section 1): every emblem, at every size it is drawn at and in a cell wider and taller than itself,
    /// draws plate, face and rim around the centre of its box (0.5 at most off), the rim as thick as its size asks, the
    /// picture cut to the disc, a symbol's bounds within 3 % of the diameter of the centre; not in the lobby the emblem
    /// fades under the red cross on a dark stroke crossing at the same centre; guessed, the rim is dashed. The emblem a
    /// tribe's BgIcon shows is the same drawing (AC4).
    /// </summary>
    [Fact]
    public void Wpf_emblems_are_drawn_around_the_centre_at_every_size() => WpfThread.RunThemed(() =>
    {
        var app = Application.Current;
        foreach (var size in EmblemSizes)
        {
            var metrics = BgIconSet.Emblem(size);
            foreach (var tribe in BgIconSet.Tribes.Append("ALL"))
            {
                var shape = BgIconSet.Tribe(tribe)!;
                foreach (var box in new[] { new Size(size, size), new Size(size + 7, size + 3) })
                {
                    var centre = new Point(box.Width / 2, box.Height / 2);
                    var marks = Drawn(new TribeMedallion { Tribe = tribe, Size = size }, box);
                    // QA Q1: the tribe's BgIcon draws the same emblem at the same place in its own box.
                    var icon = new BgIcon { Tribe = tribe, Size = size };
                    Drawn(icon, box);
                    var offset = VisualTreeHelper.GetOffset(icon.Child);
                    Assert.Equal(marks.Select(m => (m.Kind, m.Bounds)), Drawn((FrameworkElement)icon.Child, null).Select(m => (m.Kind, Rect.Offset(m.Bounds, offset))));
                    var disc = marks.Single(m => m.Kind == "ellipse" && m.Pen is null);
                    var rim = marks.Single(m => m.Kind == "ellipse" && m.Pen is not null);
                    Assert.Same(app.FindResource(shape.Picture is null ? shape.DiscKey : BgIconSet.PlateKey), disc.Fill);
                    Assert.Same(app.FindResource(BgIconSet.RimKey), rim.Pen!.Brush);
                    Assert.Equal(metrics.Rim, rim.Pen.Thickness);
                    Assert.False(Dashed(rim.Pen));
                    foreach (var round in new[] { disc, rim })
                    {
                        Near(centre, Centre(round.Bounds), 0.5, $"{tribe} {size} {box}");
                        Assert.Equal(size - metrics.Rim, round.Bounds.Width, 6);
                    }

                    if (shape.Picture is not null)
                    {
                        var face = marks.Single(m => m.Kind == "picture");
                        var brush = Assert.IsType<ImageBrush>(face.Fill);
                        Assert.Same(BgIcons.Picture(shape.Picture), brush.ImageSource);
                        Assert.Equal(Stretch.Fill, brush.Stretch);
                        Near(centre, Centre(face.Bounds), 0.5, $"{tribe} {size} picture");
                        Assert.Equal(disc.Bounds, face.Bounds);
                        Assert.DoesNotContain(marks, m => m.Kind == "symbol");
                    }
                    else
                    {
                        var symbol = marks.Single(m => m.Kind == "symbol");
                        Assert.Same(app.FindResource(BgIconSet.SymbolKey), symbol.Fill);
                        Near(centre, Centre(symbol.Bounds), 0.03 * size, $"{tribe} {size} symbol");
                        Assert.Equal(metrics.SymbolSide, Math.Max(symbol.Bounds.Width, symbol.Bounds.Height), 3);
                        Assert.DoesNotContain(marks, m => m.Kind == "picture");
                    }

                    Assert.DoesNotContain(marks, m => m.Kind == "line");
                    Assert.All(marks, m => Assert.Equal(1, m.Opacity));

                    // Not in the lobby: the same emblem at AbsentOpacity, the cross over it at full strength.
                    var absent = Drawn(new TribeMedallion { Tribe = tribe, Size = size, Missing = true }, box);
                    Assert.All(absent.Where(m => m.Kind != "line"), m => Assert.Equal(BgIconSet.AbsentOpacity, m.Opacity));
                    var cross = absent.Where(m => m.Kind == "line").ToList();
                    Assert.Equal([app.FindResource("Bg"), app.FindResource("Bg"), app.FindResource("Negative"), app.FindResource("Negative")], cross.Select(m => (object)m.Pen!.Brush));
                    Assert.Equal(BgIconSet.AbsentCrossStroke(size) + 2, cross[0].Pen!.Thickness);
                    Assert.Equal(BgIconSet.AbsentCrossStroke(size), cross[3].Pen!.Thickness);
                    foreach (var line in cross)
                    {
                        Assert.Equal(1, line.Opacity);
                        Near(centre, new Point((line.Start.X + line.End.X) / 2, (line.Start.Y + line.End.Y) / 2), 0.5, $"{tribe} {size} cross");
                        Assert.Equal(BgIconSet.AbsentCrossReach(size), Math.Abs(line.End.X - centre.X), 6);
                        Assert.Equal(BgIconSet.AbsentCrossReach(size), Math.Abs(line.End.Y - centre.Y), 6);
                    }

                    var dashed = Drawn(new TribeMedallion { Tribe = tribe, Size = size, Guessed = true }, box).Single(m => m.Kind == "ellipse" && m.Pen is not null);
                    Assert.Equal(new[] { 2.0, 2.0 }, dashed.Pen!.DashStyle.Dashes);
                }
            }
        }
    });

    /// <summary>
    /// AC5: the tribe tokens (plate, rim, symbol, every disc) have the same values in Theme.xaml and Theme.axaml, so the
    /// emblem looks the same in both UIs.
    /// The contrast and the presets of Avalonia's engine: Hearthpulse.Tests BgIconSetTests.
    /// </summary>
    [Fact]
    public void Both_theme_files_give_the_tribe_tokens_the_same_values()
    {
        Dictionary<string, string> Tribe(string file) => XDocument.Load(Path.Combine(Root(), file)).Descendants()
            .Select(e => ((string?)e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")), (string?)e.Attribute("Color")))
            .Where(p => p.Item1?.StartsWith("Tribe", StringComparison.Ordinal) == true)
            .ToDictionary(p => p.Item1!, p => p.Item2 ?? string.Empty, StringComparer.Ordinal);
        var wpf = Tribe("src/Hearthpulse.App/Themes/Theme.xaml");
        string[] keys = [BgIconSet.PlateKey, BgIconSet.RimKey, BgIconSet.SymbolKey, .. BgIconSet.Tribes.Select(t => BgIconSet.Tribe(t)!.DiscKey).Distinct()];
        Assert.Equal(keys.Order(StringComparer.Ordinal), wpf.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(wpf, Tribe("src/Hearthpulse.UI/Themes/Theme.axaml"));
    }

    /// <summary>
    /// Review U0 m3-m5, QA U0 Q3-Q4: the words follow a language switch while the icon is in a window and stop once it
    /// leaves; the icon takes the mouse over its whole box, between a ring's strokes too; an icon that draws nothing, or a
    /// medal with no data at all, is no element of the automation tree; the tier shield keeps its picture's aspect on the
    /// leaderboard (31) and on a minion (19), and the picture is the 120 px one cut for scale 1.6.
    /// </summary>
    [Fact]
    public void Wpf_icons_follow_the_language_take_the_mouse_and_stay_out_of_the_tree_when_empty() => WpfThread.RunThemed(() =>
    {
        var app = Application.Current;
        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            var tribe = Laid(new BgIcon { Tribe = "BEAST" });
            var medallion = Laid(new TribeMedallion { Tribe = "DRAGON", Missing = true });
            var best = Laid(new TierMark { Size = TierMarkSize.Large, Letter = "A", Value = "4,01", Best = true });
            FrameworkElement[] icons = [tribe, medallion, best];
            string Ribbon() => Descendants<TextBlock>(Descendants<Border>(best).Single(b => ReferenceEquals(b.Background, app.FindResource("PrimaryFill")))).Last().Text;
            (string, string, string, string) Words() => (AutomationProperties.GetName(tribe), AutomationProperties.GetName(medallion), AutomationProperties.GetName(best), Ribbon());
            var russian = Words();
            foreach (var icon in icons)
            {
                icon.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            }

            Loc.Instance.SetLanguage(Loc.English);
            var english = Words();
            Assert.Equal((BgIconSet.Name("tribe", "BEAST"), Loc.F("Overlay.BgIcon.Missing", BgIconSet.Name("tribe", "DRAGON")), Loc.F("Overlay.BgIcon.Mark", "A", "4,01"),
                Loc.T("Overlay.Badge.BestPick")), english);
            Assert.NotEqual(russian, english);

            // Out of the window they no longer listen: the app-wide event keeps no closed window.
            foreach (var icon in icons)
            {
                icon.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            }

            Loc.Instance.SetLanguage(Loc.Russian);
            Assert.Equal(english, Words());
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }

        // A ring is hollow, yet a tooltip on it holds in the middle; an unknown key takes no room and no mouse.
        Assert.NotNull(VisualTreeHelper.HitTest(Laid(new BgIcon { Keyword = "REBORN", Size = 24 }), new Point(12, 12)));
        Assert.NotNull(VisualTreeHelper.HitTest(Laid(new BgIcon { Keyword = "STEALTH", Size = 16 }), new Point(8, 8)));
        Assert.Null(VisualTreeHelper.HitTest(Laid(new BgIcon { Tribe = "TOTEM" }), new Point(0, 0)));

        bool Element(FrameworkElement e) => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(e) is { } peer && peer.IsControlElement() && peer.IsContentElement();
        Assert.True(Element(Laid(new BgIcon { Tribe = "BEAST" })));
        Assert.True(Element(Laid(new TierMark { Size = TierMarkSize.Small, Value = Loc.T("Overlay.Badge.NoData") })));
        Assert.False(Element(Laid(new BgIcon { Keyword = "BEAST" })));
        Assert.False(Element(Laid(new BgIcon())));
        Assert.False(Element(Laid(new TribeMedallion { Tribe = "TOTEM" })));
        Assert.False(Element(Laid(new TierMark { Size = TierMarkSize.Medium })));

        foreach (var (height, width) in new[] { (31.0, 29.0), (19.0, 18.0) })
        {
            var shield = Assert.IsType<TavernTierShield>(Laid(new BgIcon { Tier = 3, Size = height }).Child);
            Assert.Equal((width, height), (shield.Width, shield.Height));
        }

        var plate = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(BgIcons.Picture(BgIconSet.TierPicture));
        Assert.Equal((111, 120), (plate.PixelWidth, plate.PixelHeight));
    });

    /// <summary>
    /// The keyword colours are the game's and a tribe's emblem means the tribe (AC5): no preset of the WPF theme engine moves
    /// them, nor the triple glow.
    /// </summary>
    [Fact]
    public void Wpf_theme_engine_leaves_the_keyword_and_triple_colours_in_every_preset() => WpfThread.Run(() =>
    {
        var tavern = ThemeEngine.Build(ThemePalette.Resolve(ThemePalette.DefaultName, 0, 0, 1));
        var keys = tavern.Keys.OfType<string>().Where(k => k.StartsWith("Keyword", StringComparison.Ordinal) || k.StartsWith("TierTriple", StringComparison.Ordinal)
            || k.StartsWith("Tribe", StringComparison.Ordinal)).ToList();
        Assert.Contains("TribeRim", keys);
        Assert.Contains("TribeNeutral", keys);
        Assert.Contains("KeywordShield", keys);
        Assert.Contains("KeywordReborn", keys);
        Assert.Contains("TierTripleGlow", keys);
        foreach (var preset in ThemePalette.Presets)
        {
            var themed = ThemeEngine.Build(preset);
            Assert.All(keys, k => Assert.Equal(Colours(tavern[k]), Colours(themed[k])));
        }

        // The themed gold does follow a preset (the test would pass on an engine that recolours nothing).
        Assert.NotEqual(Colours(tavern["GlyphGoldEdge"]), Colours(ThemeEngine.Build(ThemePalette.Presets.Single(p => p.Name == "Arcane"))["GlyphGoldEdge"]));
    });

    [Fact]
    public void Both_uis_have_the_same_icon_api_and_tier_shield() => WpfThread.RunThemed(() =>
    {
        foreach (var (wpf, avalonia) in new[] { (typeof(BgIcon), typeof(AvaIcon)), (typeof(TribeMedallion), typeof(AvaMedallion)), (typeof(TierMark), typeof(AvaMark)) })
        {
            Assert.Equal(Api(wpf), Api(avalonia));
        }

        foreach (var (look, panels, element) in new[]
                 {
                     ("src/Hearthpulse.App/Overlay/BgLook.xaml", "src/Hearthpulse.App/Overlay/OverlayPanels.xaml", "Geometry"),
                     ("src/Hearthpulse.UI/Overlay/BgLook.axaml", "src/Hearthpulse.UI/Overlay/OverlayPanels.axaml", "StreamGeometry"),
                 })
        {
            var shield = XDocument.Load(Path.Combine(Root(), look)).Root!.Elements()
                .Single(e => (string?)e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) == "TierShieldGeometry");
            Assert.Equal(element, shield.Name.LocalName);
            Assert.Equal(BgIconSet.ShieldPath, shield.Value.Trim());
            Assert.Contains(Path.GetFileName(look), File.ReadAllText(Path.Combine(Root(), panels)), StringComparison.Ordinal);
        }

        // The overlay's panels find it through OverlayPanels.xaml.
        var merged = new ResourceDictionary { Source = new Uri("/Hearthpulse;component/Overlay/OverlayPanels.xaml", UriKind.Relative) };
        Assert.Equal(BgIcons.Parse(BgIconSet.ShieldPath).Bounds, Assert.IsAssignableFrom<Geometry>(merged["TierShieldGeometry"]).Bounds);
    });

    private static string[] Api(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(p => p.Name + ":" + p.PropertyType.Name).Order(StringComparer.Ordinal)];

    private sealed record Mark(string Kind, Rect Bounds, Brush? Fill, Pen? Pen, double Opacity, Point Start, Point End);

    private static bool Dashed(Pen pen) => pen.DashStyle is { Dashes.Count: > 0 };

    /// <summary>
    /// What <paramref name="element"/> draws (OnRender) laid out in <paramref name="box"/>, or as it was laid out when the box
    /// is null, flattened into its own units.
    /// </summary>
    private static List<Mark> Drawn(FrameworkElement element, Size? box)
    {
        if (box is { } size)
        {
            element.Measure(size);
            element.Arrange(new Rect(size));
            element.UpdateLayout();
        }

        var marks = new List<Mark>();
        if (VisualTreeHelper.GetDrawing(element) is { } drawing)
        {
            Walk(drawing, Matrix.Identity, 1, marks);
        }

        return marks;
    }

    private static void Walk(DrawingGroup group, Matrix outer, double opacity, List<Mark> marks)
    {
        var matrix = (group.Transform?.Value ?? Matrix.Identity) * outer;
        opacity *= group.Opacity;
        foreach (var drawing in group.Children)
        {
            switch (drawing)
            {
                case DrawingGroup nested:
                    Walk(nested, matrix, opacity, marks);
                    break;
                case GeometryDrawing { Geometry: LineGeometry line } lined:
                    marks.Add(new("line", Rect.Transform(line.Bounds, matrix), lined.Brush, lined.Pen, opacity, matrix.Transform(line.StartPoint), matrix.Transform(line.EndPoint)));
                    break;
                case GeometryDrawing { Geometry: { } geometry } shaped:
                    marks.Add(new(Kind(geometry, shaped.Brush), Rect.Transform(geometry.Bounds, matrix), shaped.Brush, shaped.Pen, opacity, default, default));
                    break;
            }
        }
    }

    private static Point Centre(Rect rect) => new(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));

    // An emblem's picture is a disc filled with it; its plate and rim are plain discs; anything else is the symbol.
    private static string Kind(Geometry geometry, Brush? fill) => geometry is EllipseGeometry ? fill is ImageBrush ? "picture" : "ellipse" : "symbol";

    private static void Near(Point expected, Point actual, double tolerance, string what) =>
        Assert.True(Math.Abs(expected.X - actual.X) <= tolerance && Math.Abs(expected.Y - actual.Y) <= tolerance, $"{what}: {actual}, expected {expected} ±{tolerance}");

    private static T Laid<T>(T element) where T : FrameworkElement
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
        return element;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static string Colours(object? value) => value switch
    {
        Color color => color.ToString(CultureInfo.InvariantCulture),
        SolidColorBrush solid => solid.Color.ToString(CultureInfo.InvariantCulture) + " " + solid.Opacity.ToString(CultureInfo.InvariantCulture),
        GradientBrush gradient => string.Join(" ", gradient.GradientStops.Select(s => s.Color.ToString(CultureInfo.InvariantCulture) + "@" + s.Offset.ToString(CultureInfo.InvariantCulture)))
                                  + " " + gradient.Opacity.ToString(CultureInfo.InvariantCulture),
        _ => value?.ToString() ?? "null",
    };

    /// <summary>The folder with <c>Hearthpulse.slnx</c>, found above this source file.</summary>
    private static string Root([CallerFilePath] string source = "")
    {
        var dir = Path.GetDirectoryName(source);
        while (dir is not null && !File.Exists(Path.Combine(dir, "Hearthpulse.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Hearthpulse.slnx not found above " + source);
    }
}

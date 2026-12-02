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
using Line = System.Windows.Shapes.Line;
using ShapePath = System.Windows.Shapes.Path;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds icons in WPF (task TASK-2026-12-02, AC15): <see cref="BgIcon"/> builds every tribe, keyword and tier
/// at 12 to 32 units with its name and the theme's brush, and an unknown key builds nothing; the medallion and the medal
/// keep their sizes and states; the WPF theme engine leaves the keyword colours in every preset; both UIs have the same
/// API and the same tier shield. The Avalonia controls: Hearthpulse.Tests BgIconSetTests.
/// </summary>
public sealed class BgIconTests
{
    private static readonly double[] Sizes = [12, 16, 24, 32];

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
                if (BgIconSet.Tribe(tribe)!.PathData is not null)
                {
                    Assert.NotNull(Assert.IsType<GoldGlyph>(icon.Child).Glyph);
                }
                else
                {
                    Assert.Same(app.FindResource("Muted"), Assert.IsType<TextBlock>(icon.Child).Foreground);
                }

                var muted = Laid(new BgIcon { Tribe = tribe, Size = size, Muted = true });
                var struck = Assert.IsType<Grid>(muted.Child);
                Assert.Equal(BgIconSet.MutedOpacity, struck.Children[0].Opacity);
                Assert.Same(app.FindResource("Muted"), Assert.IsType<Line>(struck.Children[1]).Stroke);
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
                Assert.Equal(new Size(Math.Round(size * 20 / 24), size), icon.DesiredSize);
                var shield = Assert.IsType<Grid>(icon.Child);
                Assert.Same(app.FindResource("AccentDeep"), Assert.IsType<ShapePath>(shield.Children[0]).Stroke);
                Assert.Equal(tier.ToString(CultureInfo.InvariantCulture), Assert.IsType<TextBlock>(shield.Children[1]).Text);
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
        foreach (var (size, glyph) in new[] { (24.0, 16.0), (28.0, 18.0) })
        {
            var medallion = Laid(new TribeMedallion { Tribe = "DRAGON", Size = size });
            Assert.Equal(new Size(size, size), medallion.DesiredSize);
            var icon = Assert.IsType<BgIcon>(medallion.Child);
            Assert.Equal(glyph, icon.Size);
            Assert.False(icon.Muted);
            Assert.Equal(BgIconSet.Name("tribe", "DRAGON"), AutomationProperties.GetName(medallion));
        }

        var missing = Laid(new TribeMedallion { Tribe = "DRAGON", Missing = true });
        Assert.True(Assert.IsType<BgIcon>(missing.Child).Muted);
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
            Assert.Equal(Loc.T("Overlay.Badge.NoDataYet"), AutomationProperties.GetName(ungraded));
        }

        var best = Laid(new TierMark { Size = TierMarkSize.Large, Letter = "A", Value = "4,01", Best = true });
        Assert.Contains(Descendants<Border>(best), b => ReferenceEquals(b.BorderBrush, app.FindResource("BestEdge")));
        Assert.Contains(Descendants<TextBlock>(best), t => t.Text == Loc.T("Overlay.Badge.BestPick"));
    });

    /// <summary>The keyword colours are the game's: no preset of the WPF theme engine moves them, nor the triple glow.</summary>
    [Fact]
    public void Wpf_theme_engine_leaves_the_keyword_and_triple_colours_in_every_preset() => WpfThread.Run(() =>
    {
        var tavern = ThemeEngine.Build(ThemePalette.Resolve(ThemePalette.DefaultName, 0, 0, 1));
        var keys = tavern.Keys.OfType<string>().Where(k => k.StartsWith("Keyword", StringComparison.Ordinal) || k.StartsWith("TierTriple", StringComparison.Ordinal)).ToList();
        Assert.Contains("KeywordShield", keys);
        Assert.Contains("KeywordRebornWash", keys);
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

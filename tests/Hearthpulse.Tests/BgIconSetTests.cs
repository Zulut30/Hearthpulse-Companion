using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;
using Path = Avalonia.Controls.Shapes.Path;

namespace Hearthpulse.Tests;

/// <summary>
/// The Battlegrounds icons (task TASK-2026-12-02, AC15): every tribe but ALL, MIXED, every keyword the tracker reads plus
/// Mega-Windfury, and tavern tiers 1 to 7 have a vector shape, a name in both languages and a theme colour; an unknown key
/// has none. The game's tribe pictures and tier shield (TASK-2026-12-03 P1) are in both UIs. The Avalonia controls build
/// every icon (the WPF ones: Presentation.Tests BgIconTests), and the Avalonia theme engine leaves the keyword colours
/// alone in every preset.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class BgIconSetTests
{
    private static readonly int[] Sizes = [12, 16, 24, 32];

    public static TheoryData<string> Languages() => new(Loc.English, Loc.Russian);

    [Fact]
    public void Tribes_are_the_tracker_tribes_but_all_and_mixed_and_keywords_cover_the_tracker_keywords()
    {
        Assert.Equal(Races.ById.Values.Where(r => r != "ALL").Append(BgIconSet.Mixed).Order(StringComparer.Ordinal),
            BgIconSet.Tribes.Order(StringComparer.Ordinal));
        Assert.Contains("ABERRATION", BgIconSet.Tribes);
        Assert.Contains("NAGA", BgIconSet.Tribes);

        // BgMinion.Keywords come from the tracker's keyword tags: each has its mark, and so has Mega-Windfury.
        var tags = (Array)typeof(BattlegroundsTracker).GetField("KeywordTags", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var labels = tags.Cast<object>().Select(t => (string)t.GetType().GetField("Item2")!.GetValue(t)!).ToList();
        Assert.NotEmpty(labels);
        Assert.All(labels, label => Assert.Contains(label, BgIconSet.Keywords));
        Assert.Contains("MEGA_WINDFURY", BgIconSet.Keywords);
        Assert.Equal(8, BgIconSet.Keywords.Count);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_icon_has_one_vector_shape_a_theme_brush_and_a_name(string language)
    {
        Loc.Instance.SetLanguage(language);
        try
        {
            foreach (var (kind, key, shape) in BgIconSet.Tribes.Select(k => ("tribe", k, BgIconSet.Tribe(k)))
                         .Concat(BgIconSet.Keywords.Select(k => ("keyword", k, BgIconSet.Keyword(k)))))
            {
                Assert.NotNull(shape);
                Assert.True((shape.PathData is null) != (shape.MdiGlyph is null), $"{key}: exactly one of a path and a glyph");
                Assert.False(string.IsNullOrEmpty(shape.BrushKey), key);
                var name = BgIconSet.Name(kind, key);
                Assert.False(string.IsNullOrWhiteSpace(name), $"{kind} {key} has no name in {language}");
                Assert.NotEqual(key, name);
                Assert.DoesNotContain('{', name);
            }

            for (var tier = 1; tier <= BgIconSet.MaxTier; tier++)
            {
                Assert.True(BgIconSet.IsTier(tier));
                Assert.Contains(tier.ToString(CultureInfo.InvariantCulture), BgIconSet.Name("tier", tier.ToString(CultureInfo.InvariantCulture)), StringComparison.Ordinal);
            }

            Assert.Equal(BgIconSet.Tribe(BgIconSet.Mixed), BgIconSet.Tribe("ALL"));
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Fact]
    public void Tribes_are_game_icons_glyphs_and_keywords_stay_in_their_24_unit_box()
    {
        foreach (var tribe in BgIconSet.Tribes.Where(t => t != BgIconSet.Mixed))
        {
            var shape = BgIconSet.Tribe(tribe)!;
            Assert.Equal(BgIconSet.Gold, shape.BrushKey);
            // A GameIconData glyph (credited in the notices): game-icons.net's 512 x 512 box.
            Assert.Contains(typeof(GameIconData).GetFields(BindingFlags.Public | BindingFlags.Static), f => Equals(f.GetValue(null), shape.PathData));
        }

        // Told apart by shape: no two tribes, no two keywords draw the same thing.
        Assert.Equal(BgIconSet.Tribes.Count, BgIconSet.Tribes.Select(t => BgIconSet.Tribe(t)!.PathData ?? BgIconSet.Tribe(t)!.MdiGlyph).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(BgIconSet.Keywords.Count, BgIconSet.Keywords.Select(k => BgIconSet.Keyword(k)!.PathData).Distinct(StringComparer.Ordinal).Count());
        foreach (var keyword in BgIconSet.Keywords)
        {
            var numbers = Regex.Matches(BgIconSet.Keyword(keyword)!.PathData!, "-?[0-9.]+").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture));
            Assert.All(numbers, n => Assert.InRange(n, 0, 24));
            Assert.StartsWith("Keyword", BgIconSet.Keyword(keyword)!.BrushKey, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// TASK-2026-12-03 P1: every tribe of the game has its picture, the same file in both UIs, a disc of 96 px (two pixels
    /// a unit for a 28-unit medallion at scale 1.6); Aberration, MIXED and ALL keep their vectors. The tier shield's aspect
    /// is the one the views lay it out with. The WPF app embeds the folder, and each picture is credited in the notices.
    /// </summary>
    [Fact]
    public void Tribes_have_the_games_pictures_and_the_tier_its_shield_in_both_uis()
    {
        var pictured = BgIconSet.Tribes.Where(t => BgIconSet.Tribe(t)!.Picture is not null).ToList();
        Assert.Equal(["BEAST", "DEMON", "DRAGON", "ELEMENTAL", "MECHANICAL", "MURLOC", "NAGA", "PIRATE", "QUILBOAR", "UNDEAD"], pictured.Order(StringComparer.Ordinal));
        var notices = File.ReadAllText(System.IO.Path.Combine(RepoFiles.Root, "THIRD-PARTY-NOTICES.txt"));
        foreach (var picture in pictured.Select(t => BgIconSet.Tribe(t)!.Picture!).Append(BgIconSet.TierPicture))
        {
            var wpf = File.ReadAllBytes(System.IO.Path.Combine(RepoFiles.Root, "src/Hearthpulse.App/Assets/BgIcons", picture + ".png"));
            Assert.Equal(wpf, File.ReadAllBytes(System.IO.Path.Combine(RepoFiles.Root, "src/Hearthpulse.UI/Assets/BgIcons", picture + ".png")));
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, wpf[..4]);
            var (width, height) = (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(wpf.AsSpan(16)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(wpf.AsSpan(20)));
            if (picture == BgIconSet.TierPicture)
            {
                Assert.Equal(BgIconSet.TierPictureAspect, (double)width / height, 3);
                Assert.True(height >= 31 * 1.6 * 2, $"{picture}: {height} px");
            }
            else
            {
                Assert.Equal((96, 96), (width, height));
            }

            Assert.Contains(picture + ".png", notices, StringComparison.Ordinal);
        }

        Assert.All(new[] { "ABERRATION", BgIconSet.Mixed, "ALL" }, t => Assert.Null(BgIconSet.Tribe(t)!.Picture));
        Assert.Contains("Assets\\BgIcons\\*.png", File.ReadAllText(System.IO.Path.Combine(RepoFiles.Root, "src/Hearthpulse.App/Hearthpulse.App.csproj")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("beast")]
    [InlineData("taunt")]
    [InlineData("TOTEM")]
    public void Unknown_keys_have_no_shape_and_no_name(string? key)
    {
        Assert.Null(BgIconSet.Tribe(key));
        Assert.Null(BgIconSet.Keyword(key));
        Assert.Equal(string.Empty, BgIconSet.Name("tribe", key ?? string.Empty));
        Assert.Equal(string.Empty, BgIconSet.Name("keyword", key ?? string.Empty));
        // A key of the other kind, a kind of its own and a tier outside 1..7 are unknown too.
        Assert.Null(BgIconSet.Tribe("TAUNT"));
        Assert.Null(BgIconSet.Keyword("BEAST"));
        Assert.Equal(string.Empty, BgIconSet.Name("hero", "BEAST"));
        Assert.All(new[] { -1, 0, 8 }, t => Assert.False(BgIconSet.IsTier(t)));
        Assert.Equal(string.Empty, BgIconSet.Name("tier", "8"));
        Assert.Equal(string.Empty, BgIconSet.Name("tier", "three"));
    }

    [Fact]
    public void Avalonia_builds_every_icon_at_every_size_named_and_painted_from_the_theme() => LocBindingTests.Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") };
        Application.Current!.Styles.Add(theme);
        try
        {
            foreach (var size in Sizes)
            {
                foreach (var tribe in BgIconSet.Tribes)
                {
                    var icon = Laid(new BgIcon { Tribe = tribe, Size = size });
                    Assert.Equal(new Size(size, size), icon.DesiredSize);
                    Assert.Equal(BgIconSet.Name("tribe", tribe), AutomationProperties.GetName(icon));
                    var shape = BgIconSet.Tribe(tribe)!;
                    if (shape.Picture is not null)
                    {
                        Assert.Same(BgIcons.Picture(shape.Picture), Assert.IsType<TribePicture>(icon.Child).Source);
                    }
                    else if (shape.PathData is not null)
                    {
                        Assert.NotNull(Assert.IsType<GoldGlyph>(icon.Child).Glyph);
                    }
                    else
                    {
                        Assert.Same(ThemeBrushes.Get("Muted"), Assert.IsType<TextBlock>(icon.Child).Foreground);
                    }

                    var muted = Laid(new BgIcon { Tribe = tribe, Size = size, Muted = true });
                    var struck = Assert.IsType<Grid>(muted.Child);
                    Assert.Equal(BgIconSet.MutedOpacity, struck.Children[0].Opacity);
                    Assert.Same(ThemeBrushes.Get("Muted"), Assert.IsType<Line>(struck.Children[1]).Stroke);
                    Assert.Equal(new Size(size, size), muted.DesiredSize);
                }

                foreach (var keyword in BgIconSet.Keywords)
                {
                    var icon = Laid(new BgIcon { Keyword = keyword, Size = size });
                    Assert.Equal(new Size(size, size), icon.DesiredSize);
                    var mark = Assert.IsType<Path>(Assert.IsType<Viewbox>(icon.Child).Child);
                    Assert.Same(ThemeBrushes.Get(BgIconSet.Keyword(keyword)!.BrushKey), mark.Fill);
                    Assert.NotSame(Brushes.Gray, mark.Fill);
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

            // An unknown key, or two keys at once of which the first is unknown, draws nothing and takes no room.
            foreach (var unknown in new[] { new BgIcon { Tribe = "TOTEM" }, new BgIcon { Keyword = "BEAST" }, new BgIcon { Tier = 8 }, new BgIcon() })
            {
                Assert.Null(Laid(unknown).Child);
                Assert.Equal(default, unknown.DesiredSize);
                Assert.Equal(string.Empty, AutomationProperties.GetName(unknown) ?? string.Empty);
            }

            // A key that changes rebuilds the icon; a name the markup gives stays.
            var named = new BgIcon { Tribe = "BEAST" };
            named.Tribe = "MURLOC";
            Assert.Equal(BgIconSet.Name("tribe", "MURLOC"), AutomationProperties.GetName(named));
            AutomationProperties.SetName(named, "Opponent's main tribe");
            named.Tribe = "NAGA";
            Assert.Equal("Opponent's main tribe", AutomationProperties.GetName(named));
        }
        finally
        {
            Application.Current.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public void Avalonia_medallions_and_medals_have_their_sizes_states_and_names() => LocBindingTests.Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") };
        Application.Current!.Styles.Add(theme);
        try
        {
            // A picture is drawn by the plate itself, with its rim around one centre, so layout rounding cannot shift it off
            // the rim; a glyph (Aberration) is the child, with its margin.
            foreach (var (tribe, size, inner) in new[] { ("DRAGON", 24.0, 16.0), ("DRAGON", 28.0, 18.0), ("ABERRATION", 24.0, 16.0), ("ABERRATION", 28.0, 18.0) })
            {
                var medallion = Laid(new TribeMedallion { Tribe = tribe, Size = size });
                Assert.Equal(new Size(size, size), medallion.DesiredSize);
                var icon = Assert.IsType<Panel>(medallion.Child).Children.OfType<BgIcon>().Single();
                var pictured = BgIconSet.Tribe(tribe)!.Picture;
                Assert.Equal(pictured is null ? tribe : null, icon.Tribe);
                Assert.Same(pictured is null ? null : BgIcons.Picture(pictured), medallion.Picture);
                Assert.Equal(inner, icon.Size);
                Assert.Equal(1, icon.Opacity);
                Assert.All(Assert.IsType<Panel>(medallion.Child).Children.OfType<Path>(), p => Assert.False(p.IsVisible));
                Assert.Equal(BgIconSet.Name("tribe", tribe), AutomationProperties.GetName(medallion));
            }

            // Not in the lobby (task 2026-12-04): the picture faded under a red cross on a dark stroke, no slash.
            var missing = Laid(new TribeMedallion { Tribe = "DRAGON", Missing = true });
            var plate = Assert.IsType<Panel>(missing.Child);
            var faded = Assert.IsType<Panel>(Laid(new TribeMedallion { Tribe = "ABERRATION", Missing = true }).Child).Children.OfType<BgIcon>().Single();
            Assert.Equal((BgIconSet.AbsentOpacity, false), (faded.Opacity, faded.Muted));
            var cross = plate.Children.OfType<Path>().ToList();
            Assert.All(cross, p => Assert.True(p.IsVisible));
            Assert.Equal([ThemeBrushes.Get("Bg"), ThemeBrushes.Get("Negative")], cross.Select(p => p.Stroke));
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
                var cookie = graded.GetVisualDescendants().OfType<Scallop>().Single();
                Assert.Same(ThemeBrushes.Get("TierS"), cookie.Fill);

                // No grade: a grey cookie with a dash, the note muted; a longer note widens the capsule, never cut.
                var ungraded = Laid(new TierMark { Size = size, Value = Loc.T("Overlay.Badge.NoDataYet") });
                Assert.Same(ThemeBrushes.Get("Surface4"), ungraded.GetVisualDescendants().OfType<Scallop>().Single().Fill);
                Assert.Contains(ungraded.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "–" && ReferenceEquals(t.Foreground, ThemeBrushes.Get("Muted")));
                Assert.True(ungraded.DesiredSize.Width >= width);
                Assert.Equal(Loc.F("Overlay.BgIcon.MarkNoData", Loc.T("Overlay.Badge.NoDataYet")), AutomationProperties.GetName(ungraded));
            }

            var best = Laid(new TierMark { Size = TierMarkSize.Large, Letter = "A", Value = "4,01", Best = true });
            Assert.Contains(best.GetVisualDescendants().OfType<Border>(), b => ReferenceEquals(b.BorderBrush, ThemeBrushes.Get("BestEdge")));
            Assert.Contains(best.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Loc.T("Overlay.Badge.BestPick"));
        }
        finally
        {
            Application.Current.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// Review U0 m3-m4, QA U0 Q3-Q4: the words follow a language switch while the icon is in a window and stop once it
    /// leaves; an icon that draws nothing, or a medal with no data at all, is no element of the automation tree; the tier
    /// shield keeps its picture's aspect on the leaderboard (31) and on a minion (19).
    /// </summary>
    [Fact]
    public void Avalonia_icons_follow_the_language_and_stay_out_of_the_tree_when_empty() => LocBindingTests.Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") };
        Application.Current!.Styles.Add(theme);
        var window = new Window { Width = 400, Height = 200 };
        try
        {
            Loc.Instance.SetLanguage(Loc.Russian);
            var tribe = new BgIcon { Tribe = "BEAST" };
            var medallion = new TribeMedallion { Tribe = "DRAGON", Missing = true };
            var best = new TierMark { Size = TierMarkSize.Large, Letter = "A", Value = "4,01", Best = true };
            string Ribbon() => best.GetVisualDescendants().OfType<Border>().Single(b => ReferenceEquals(b.Background, ThemeBrushes.Get("PrimaryFill")))
                .GetVisualDescendants().OfType<TextBlock>().Last().Text!;
            (string, string, string, string) Words() => (AutomationProperties.GetName(tribe) ?? "", AutomationProperties.GetName(medallion) ?? "", AutomationProperties.GetName(best) ?? "", Ribbon());
            var panel = new StackPanel { Children = { tribe, medallion, best } };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var russian = Words();

            Loc.Instance.SetLanguage(Loc.English);
            var english = Words();
            Assert.Equal((BgIconSet.Name("tribe", "BEAST"), Loc.F("Overlay.BgIcon.Missing", BgIconSet.Name("tribe", "DRAGON")), Loc.F("Overlay.BgIcon.Mark", "A", "4,01"),
                Loc.T("Overlay.Badge.BestPick")), english);
            Assert.NotEqual(russian, english);

            // Out of the window they no longer listen: the app-wide event keeps no closed window.
            panel.Children.Clear();
            Loc.Instance.SetLanguage(Loc.Russian);
            Assert.Equal(english, Words());
            Loc.Instance.SetLanguage(Loc.English);

            static bool Element(Control c) => ControlAutomationPeer.CreatePeerForElement(c) is { } peer && peer.IsControlElement() && peer.IsContentElement();
            Assert.True(Element(Laid(new BgIcon { Tribe = "BEAST" })));
            Assert.True(Element(Laid(new TierMark { Size = TierMarkSize.Small, Value = Loc.T("Overlay.Badge.NoData") })));
            Assert.False(Element(Laid(new BgIcon { Keyword = "BEAST" })));
            Assert.False(Element(Laid(new BgIcon())));
            Assert.False(Element(Laid(new TribeMedallion { Tribe = "TOTEM" })));
            Assert.False(Element(Laid(new TierMark { Size = TierMarkSize.Medium })));

            // The leaderboard's shield (31) and a minion's (19): the picture at the aspect it was cut to.
            foreach (var (height, width) in new[] { (31.0, 29.0), (19.0, 18.0) })
            {
                var shield = Assert.IsType<TavernTierShield>(Laid(new BgIcon { Tier = 3, Size = height }).Child);
                Assert.Equal((width, height), (shield.Width, shield.Height));
            }
        }
        finally
        {
            window.Close();
            Loc.Instance.SetLanguage(Loc.English);
            Application.Current.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>The keyword colours are the game's: no preset of the Avalonia theme engine moves them, nor the triple glow.</summary>
    [Fact]
    public void Avalonia_theme_engine_leaves_the_keyword_and_triple_colours_in_every_preset() => LocBindingTests.Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") };
        var app = Application.Current!;
        app.Styles.Add(theme);
        try
        {
            var resources = ((Styles)theme.Loaded).Resources;
            var keys = resources.Keys.OfType<string>().Where(k => k.StartsWith("Keyword", StringComparison.Ordinal) || k.StartsWith("TierTriple", StringComparison.Ordinal)).ToList();
            Assert.Contains("KeywordShield", keys);
            Assert.Contains("TierTripleGlow", keys);
            var before = keys.ToDictionary(k => k, k => Colours(resources[k]));
            foreach (var preset in ThemePalette.Presets)
            {
                ThemeEngine.Apply(resources, preset);
                Assert.All(keys, k => Assert.Equal(before[k], Colours(resources[k])));
            }

            // The themed gold does follow a preset (the test would pass on an engine that recolours nothing).
            var gold = Colours(resources["GlyphGoldEdge"]);
            ThemeEngine.Apply(resources, ThemePalette.Presets.Single(p => p.Name == "Arcane"));
            Assert.NotEqual(gold, Colours(resources["GlyphGoldEdge"]));
        }
        finally
        {
            ThemeEngine.Apply(((Styles)theme.Loaded).Resources, ThemePalette.Presets[0]);
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public void Avalonia_overlay_panels_carry_the_tier_shield_geometry() => LocBindingTests.Headless.Run(() =>
    {
        var panels = (IResourceDictionary)new ResourceInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Overlay/OverlayPanels.axaml") }.Loaded;
        Assert.True(panels.TryGetResource("TierShieldGeometry", null, out var shield));
        Assert.Equal(BgIcons.Parse(BgIconSet.ShieldPath).Bounds, Assert.IsAssignableFrom<Geometry>(shield).Bounds);
    });

    private static T Laid<T>(T control) where T : Control
    {
        control.Measure(Size.Infinity);
        control.Arrange(new Rect(control.DesiredSize));
        return control;
    }

    private static string Colours(object? value) => value switch
    {
        Color color => color.ToString(),
        ISolidColorBrush solid => solid.Color.ToString(),
        IGradientBrush gradient => string.Join(" ", gradient.GradientStops.Select(s => s.Color + "@" + s.Offset.ToString(CultureInfo.InvariantCulture))),
        _ => value?.ToString() ?? "null",
    };
}

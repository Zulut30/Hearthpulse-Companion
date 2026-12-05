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
/// Mega-Windfury, and tavern tiers 1 to 7 have a shape, a name in both languages and a theme colour; an unknown key has
/// none. Tribes are emblems of one construction (TASK-2026-12-05 P1, AC1-AC5): a HearthstoneJSON card-portrait crop for every tribe,
/// Aberration included, on one centre with the rim, the cross and the symbol. The Avalonia controls build and draw every
/// icon (the WPF ones: Presentation.Tests BgIconTests), and the Avalonia theme engine leaves the keyword and tribe colours
/// alone in every preset.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class BgIconSetTests
{
    private static readonly int[] Sizes = [12, 16, 24, 32];

    /// <summary>Every size a tribe's emblem is drawn at (design section 1), 26 between and 40 the top.</summary>
    private static readonly double[] EmblemSizes = [14, 16, 20, 24, 26, 28, 32, 40];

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
    public void Every_icon_has_a_shape_a_theme_brush_and_a_name(string language)
    {
        Loc.Instance.SetLanguage(language);
        try
        {
            foreach (var (kind, key, brush) in BgIconSet.Tribes.Select(k => ("tribe", k, BgIconSet.Tribe(k)?.DiscKey))
                         .Concat(BgIconSet.Keywords.Select(k => ("keyword", k, BgIconSet.Keyword(k)?.BrushKey))))
            {
                Assert.False(string.IsNullOrEmpty(brush), key);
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

    /// <summary>
    /// AC2 (instead of the old "Aberration keeps its vector"): every tribe the tracker knows has an emblem picture; its
    /// game-icons.net silhouette on the tribe's own colour stays the fallback symbol (credited in the notices, review m3).
    /// MIXED and ALL draw the all-inclusive symbol on the neutral disc.
    /// </summary>
    [Fact]
    public void Every_tribe_has_an_emblem_and_keywords_stay_in_their_24_unit_box()
    {
        foreach (var tribe in BgIconSet.Tribes.Where(t => t != BgIconSet.Mixed))
        {
            var shape = BgIconSet.Tribe(tribe)!;
            Assert.Equal(("tribe-" + tribe.ToLowerInvariant(), "Tribe" + tribe[0] + tribe[1..].ToLowerInvariant()), (shape.Picture, shape.DiscKey));
            Assert.Contains(typeof(GameIconData).GetFields(BindingFlags.Public | BindingFlags.Static), f => Equals(f.GetValue(null), shape.Symbol));
        }

        Assert.Equal(new TribeEmblemShape(null, BgIconSet.MixedSymbol, "TribeNeutral"), BgIconSet.Tribe(BgIconSet.Mixed));
        Assert.NotNull(BgIconSet.Tribe("ABERRATION")!.Picture);

        // Told apart: no two tribes show the same picture or symbol, no two keywords draw the same thing.
        Assert.Equal(BgIconSet.Tribes.Count, BgIconSet.Tribes.Select(t => BgIconSet.Tribe(t)!.Picture ?? BgIconSet.Tribe(t)!.Symbol).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(BgIconSet.Keywords.Count, BgIconSet.Keywords.Select(k => BgIconSet.Keyword(k)!.PathData).Distinct(StringComparer.Ordinal).Count());
        foreach (var keyword in BgIconSet.Keywords)
        {
            var numbers = Regex.Matches(BgIconSet.Keyword(keyword)!.PathData, "-?[0-9.]+").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture));
            Assert.All(numbers, n => Assert.InRange(n, 0, 24));
            Assert.StartsWith("Keyword", BgIconSet.Keyword(keyword)!.BrushKey, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// AC2: every tribe of the game, Aberration included, has its emblem, the same file in both UIs: 128 px RGBA, the disc
    /// the whole square (centred by fetch_tribe_emblems.py), transparent outside it. MIXED and ALL are the only vectors.
    /// The tier shield's aspect is the one the views lay it out with. The WPF app embeds the folder, and each picture is
    /// credited in the notices.
    /// </summary>
    [Fact]
    public void Every_tribe_has_its_emblem_picture_and_the_tier_its_shield_in_both_uis()
    {
        var pictured = BgIconSet.Tribes.Where(t => BgIconSet.Tribe(t)!.Picture is not null).ToList();
        Assert.Equal(Races.ById.Values.Where(r => r != "ALL").Order(StringComparer.Ordinal), pictured.Order(StringComparer.Ordinal));
        Assert.Contains("ABERRATION", pictured);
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
                Assert.Equal((128, 128), (width, height));
                var alpha = PngAlpha(wpf);
                byte Alpha(int x, int y) => alpha[(y * 128) + x];
                Assert.Equal((0, 0, 0, 0), (Alpha(0, 0), Alpha(127, 0), Alpha(0, 127), Alpha(127, 127)));
                Assert.Equal((255, 255, 255, 255, 255), (Alpha(64, 64), Alpha(64, 2), Alpha(64, 125), Alpha(2, 64), Alpha(125, 64)));
            }

            Assert.Contains(picture + ".png", notices, StringComparison.Ordinal);
        }

        Assert.All(new[] { BgIconSet.Mixed, "ALL" }, t => Assert.Null(BgIconSet.Tribe(t)!.Picture));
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
                    // AC4: a tribe's icon is the emblem itself, the medallion of the same size; Muted is its "not in the lobby".
                    var emblem = Assert.IsType<TribeMedallion>(icon.Child);
                    Assert.Equal((tribe, (double)size, false, false), (emblem.Tribe, emblem.Size, emblem.Missing, emblem.Guessed));

                    var muted = Laid(new BgIcon { Tribe = tribe, Size = size, Muted = true });
                    Assert.True(Assert.IsType<TribeMedallion>(muted.Child).Missing);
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
    /// AC1, AC3 (design section 1): every emblem, at every size it is drawn at and in a cell wider and taller than itself,
    /// draws plate, face and rim around the centre of its box (0.5 at most off), the rim as thick as its size asks, the
    /// picture cut to the disc, a symbol's bounds within 3 % of the diameter of the centre; not in the lobby the emblem
    /// fades under the red cross on a dark stroke crossing at the same centre; guessed, the rim is dashed. The emblem a
    /// tribe's BgIcon shows is the same drawing (AC4).
    /// </summary>
    [Fact]
    public void Avalonia_emblems_are_drawn_around_the_centre_at_every_size() => LocBindingTests.Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") };
        Application.Current!.Styles.Add(theme);
        try
        {
            foreach (var size in EmblemSizes)
            {
                var metrics = BgIconSet.Emblem(size);
                Assert.Equal(size < 24 ? 1 : size < 40 ? 1.5 : 2, metrics.Rim);
                foreach (var tribe in BgIconSet.Tribes.Append("ALL"))
                {
                    var shape = BgIconSet.Tribe(tribe)!;
                    foreach (var box in new[] { new Size(size, size), new Size(size + 7, size + 3) })
                    {
                        var centre = new Point(box.Width / 2, box.Height / 2);
                        var marks = Drawn(new TribeMedallion { Tribe = tribe, Size = size }, box);
                        // QA Q1: the tribe's BgIcon draws the same emblem at the same place in its own box.
                        var icon = new BgIcon { Tribe = tribe, Size = size };
                        var inIcon = Drawn(icon, box, own => ((BgIcon)own).Child!);
                        var offset = icon.Child!.Bounds.Position;
                        Assert.Equal(marks.Select(m => (m.Kind, m.Bounds)), inIcon.Select(m => (m.Kind, m.Bounds.Translate(new Vector(offset.X, offset.Y)))));
                        var disc = marks.Single(m => m.Kind == "ellipse" && m.Pen is null);
                        var rim = marks.Single(m => m.Kind == "ellipse" && m.Pen is not null);
                        Assert.Same(ThemeBrushes.Get(shape.Picture is null ? shape.DiscKey : BgIconSet.PlateKey), disc.Fill);
                        Assert.Same(ThemeBrushes.Get(BgIconSet.RimKey), rim.Pen!.Brush);
                        Assert.Equal(metrics.Rim, rim.Pen.Thickness);
                        Assert.False(Dashed(rim.Pen));
                        foreach (var round in new[] { disc, rim })
                        {
                            Near(centre, round.Bounds.Center, 0.5, $"{tribe} {size} {box}");
                            Assert.Equal(size - metrics.Rim, round.Bounds.Width, 6);
                        }

                        if (shape.Picture is not null)
                        {
                            var face = marks.Single(m => m.Kind == "picture");
                            var brush = Assert.IsType<ImageBrush>(face.Fill);
                            Assert.Same(BgIcons.Picture(shape.Picture), brush.Source);
                            Assert.Equal(Stretch.Fill, brush.Stretch);
                            Near(centre, face.Bounds.Center, 0.5, $"{tribe} {size} picture");
                            Assert.Equal(disc.Bounds, face.Bounds);
                            Assert.DoesNotContain(marks, m => m.Kind == "symbol");
                        }
                        else
                        {
                            var symbol = marks.Single(m => m.Kind == "symbol");
                            Assert.Same(ThemeBrushes.Get(BgIconSet.SymbolKey), symbol.Fill);
                            Near(centre, symbol.Bounds.Center, 0.03 * size, $"{tribe} {size} symbol");
                            Assert.Equal(metrics.SymbolSide, Math.Max(symbol.Bounds.Width, symbol.Bounds.Height), 3);
                            Assert.DoesNotContain(marks, m => m.Kind == "picture");
                        }

                        Assert.DoesNotContain(marks, m => m.Kind == "line");
                        Assert.All(marks, m => Assert.Equal(1, m.Opacity));

                        // Not in the lobby: the same emblem at AbsentOpacity, the cross over it at full strength.
                        var absent = Drawn(new TribeMedallion { Tribe = tribe, Size = size, Missing = true }, box);
                        Assert.All(absent.Where(m => m.Kind != "line"), m => Assert.Equal(BgIconSet.AbsentOpacity, m.Opacity));
                        var cross = absent.Where(m => m.Kind == "line").ToList();
                        Assert.Equal([ThemeBrushes.Get("Bg"), ThemeBrushes.Get("Bg"), ThemeBrushes.Get("Negative"), ThemeBrushes.Get("Negative")], cross.Select(m => m.Pen!.Brush));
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
                        Assert.Equal(new[] { 2.0, 2.0 }, dashed.Pen!.DashStyle!.Dashes!);
                    }
                }
            }
        }
        finally
        {
            Application.Current.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>
    /// AC1 for the symbols: each one (a tribe's fallback silhouette, all-inclusive) is fitted by its own bounds, not by its
    /// box, so its middle lands on the centre and its larger side on <see cref="BgIconSet.SymbolShare"/> of the disc.
    /// </summary>
    [Fact]
    public void Every_symbol_is_fitted_by_its_bounds()
    {
        foreach (var symbol in BgIconSet.Tribes.Select(t => BgIconSet.Tribe(t)!.Symbol))
        {
            var bounds = BgIcons.Parse(symbol).Bounds;
            foreach (var size in EmblemSizes)
            {
                var side = BgIconSet.Emblem(size).SymbolSide;
                Assert.Equal(2 * BgIconSet.Emblem(size).Radius * BgIconSet.SymbolShare, side, 6);
                var (scale, x, y) = BgIconSet.PlaceSymbol(bounds.X, bounds.Y, bounds.Width, bounds.Height, side, size / 2, size / 2);
                var placed = bounds.TransformToAABB(new Matrix(scale, 0, 0, scale, x, y));
                Near(new Point(size / 2, size / 2), placed.Center, 1e-6, symbol[..12]);
                Assert.Equal(side, Math.Max(placed.Width, placed.Height), 6);
            }
        }
    }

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

    /// <summary>
    /// The keyword colours are the game's and a tribe's emblem means the tribe (AC5): no preset of the Avalonia theme engine
    /// moves them, nor the triple glow.
    /// </summary>
    [Fact]
    public void Avalonia_theme_engine_leaves_the_keyword_and_triple_colours_in_every_preset() => LocBindingTests.Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") };
        var app = Application.Current!;
        app.Styles.Add(theme);
        try
        {
            var resources = ((Styles)theme.Loaded).Resources;
            var keys = resources.Keys.OfType<string>().Where(k => k.StartsWith("Keyword", StringComparison.Ordinal) || k.StartsWith("TierTriple", StringComparison.Ordinal)
                || k.StartsWith("Tribe", StringComparison.Ordinal)).ToList();
            Assert.Contains("KeywordShield", keys);
            Assert.Contains("TierTripleGlow", keys);
            Assert.Superset(new HashSet<string>(["TribePlate", "TribeRim", "TribeSymbol", "TribeNeutral", "TribeAberration", "TribeUndead"]), keys.ToHashSet());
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

    /// <summary>
    /// AC5: the emblem's colours are the same tokens in every theme, the symbol reads at 3:1 and more on every disc (MIXED's
    /// and each tribe's fallback colour),
    /// and the rim at 3:1 and more on the overlay panel and Surface2 of every preset (they follow the theme, the rim does not).
    /// </summary>
    [Fact]
    public void Avalonia_emblem_colours_keep_their_contrast_in_every_preset() => LocBindingTests.Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/")) { Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml") };
        Application.Current!.Styles.Add(theme);
        try
        {
            var resources = ((Styles)theme.Loaded).Resources;
            Color Solid(string key) => Assert.IsAssignableFrom<ISolidColorBrush>(resources[key]).Color;
            foreach (var disc in BgIconSet.Tribes.Select(t => BgIconSet.Tribe(t)!.DiscKey).Distinct())
            {
                Assert.True(Contrast(Solid("TribeSymbol"), Solid(disc)) >= 3, $"TribeSymbol on {disc}");
            }

            foreach (var preset in ThemePalette.Presets)
            {
                ThemeEngine.Apply(resources, preset);
                foreach (var surface in new[] { "OverlayPanel", "Surface2" })
                {
                    var ratio = Contrast(Solid("TribeRim"), Solid(surface));
                    Assert.True(ratio >= 3, $"TribeRim on {surface} in {preset.Name}: {ratio:0.00}");
                }
            }
        }
        finally
        {
            ThemeEngine.Apply(((Styles)theme.Loaded).Resources, ThemePalette.Presets[0]);
            Application.Current.Styles.Remove(theme);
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

    private sealed record Mark(string Kind, Rect Bounds, IBrush? Fill, IPen? Pen, double Opacity, Point Start, Point End);

    private static bool Dashed(IPen pen) => pen.DashStyle?.Dashes is { Count: > 0 };

    /// <summary>What <paramref name="control"/> draws laid out in <paramref name="box"/>, flattened into its box's units.</summary>
    private static List<Mark> Drawn(Control control, Size box, Func<Control, Control>? part = null)
    {
        control.Measure(box);
        control.Arrange(new Rect(box));
        var group = new DrawingGroup();
        using (var context = group.Open())
        {
            (part?.Invoke(control) ?? control).Render(context);
        }

        var marks = new List<Mark>();
        Walk(group, Matrix.Identity, 1, marks);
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
                case GeometryDrawing { Geometry: { } geometry } shaped:
                    // A recorded ellipse or line is an opaque platform geometry: the part is told by its brush, a line's
                    // ends by its bounds (the cross's strokes run corner to corner).
                    var bounds = geometry.Bounds.TransformToAABB(matrix);
                    marks.Add(new(Kind(shaped.Brush, shaped.Pen), bounds, shaped.Brush, shaped.Pen, opacity, bounds.TopLeft, bounds.BottomRight));
                    break;
            }
        }
    }

    private static string Kind(IBrush? fill, IPen? pen) =>
        fill is ImageBrush ? "picture"
        : ReferenceEquals(fill, ThemeBrushes.Get(BgIconSet.SymbolKey)) ? "symbol"
        : pen is not null && !ReferenceEquals(pen.Brush, ThemeBrushes.Get(BgIconSet.RimKey)) ? "line"
        : "ellipse";

    private static void Near(Point expected, Point actual, double tolerance, string what) =>
        Assert.True(Math.Abs(expected.X - actual.X) <= tolerance && Math.Abs(expected.Y - actual.Y) <= tolerance, $"{what}: {actual}, expected {expected} ±{tolerance}");

    /// <summary>The alpha of every pixel of an 8-bit RGBA PNG without interlace, row by row (PNG spec, filters 0 to 4).</summary>
    private static byte[] PngAlpha(byte[] png)
    {
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        Assert.Equal((8, 6, 0), (png[24], png[25], png[28]));
        using var data = new MemoryStream();
        for (var at = 8; at < png.Length;)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (png.AsSpan(at + 4, 4).SequenceEqual("IDAT"u8))
            {
                data.Write(png, at + 8, length);
            }

            at += length + 12;
        }

        data.Position = 0;
        using var inflate = new System.IO.Compression.ZLibStream(data, System.IO.Compression.CompressionMode.Decompress);
        using var raw = new MemoryStream();
        inflate.CopyTo(raw);
        var bytes = raw.ToArray();
        const int Bpp = 4;
        var stride = width * Bpp;
        var previous = new byte[stride];
        var alpha = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var filter = bytes[y * (stride + 1)];
            var row = bytes.AsSpan((y * (stride + 1)) + 1, stride).ToArray();
            for (var i = 0; i < stride; i++)
            {
                int a = i >= Bpp ? row[i - Bpp] : 0, b = previous[i], c = i >= Bpp ? previous[i - Bpp] : 0;
                int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                row[i] += (byte)(filter switch
                {
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c,
                    _ => 0,
                });
            }

            for (var x = 0; x < width; x++)
            {
                alpha[(y * width) + x] = row[(x * Bpp) + 3];
            }

            previous = row;
        }

        return alpha;
    }

    private static T Laid<T>(T control) where T : Control
    {
        control.Measure(Size.Infinity);
        control.Arrange(new Rect(control.DesiredSize));
        return control;
    }

    /// <summary>The WCAG contrast of two colours; a translucent one counts as laid over white, the game at its lightest.</summary>
    private static double Contrast(Color a, Color b)
    {
        static double Luminance(Color c)
        {
            static double Channel(byte v, byte alpha)
            {
                var x = ((v * alpha) + (255 * (255 - alpha))) / 255.0 / 255.0;
                return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * Channel(c.R, c.A)) + (0.7152 * Channel(c.G, c.A)) + (0.0722 * Channel(c.B, c.A));
        }

        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static string Colours(object? value) => value switch
    {
        Color color => color.ToString(),
        ISolidColorBrush solid => solid.Color.ToString(),
        IGradientBrush gradient => string.Join(" ", gradient.GradientStops.Select(s => s.Color + "@" + s.Offset.ToString(CultureInfo.InvariantCulture))),
        _ => value?.ToString() ?? "null",
    };
}

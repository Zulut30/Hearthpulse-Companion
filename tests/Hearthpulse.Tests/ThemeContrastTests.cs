using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Hearthpulse.Core;

namespace Hearthpulse.Tests;

/// <summary>
/// Every preset keeps text readable: the colours of Theme.xaml are recoloured as ThemeEngine does, and text tokens are
/// checked against every surface they sit on (every stop of a gradient) for the WCAG contrast ratio - 4.5:1 (AA body
/// text) for text, 3:1 for the faint tertiary text.
/// </summary>
public sealed class ThemeContrastTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly (string Text, string[] On, double Min)[] Pairs =
    [
        // GrooveFill: the plate of the segments and icons in a PageBanner's actions (BannerSegmentBar), over the hero's art
        ("Text", ["Bg", "Surface", "Surface2", "Surface3", "Surface4", "Row", "CardFill", "GhostFill", "SelectedFill", "GrooveFill", "OverlayCardFill", "OverlayPanelSolid", "OverlayBadgeShade"], 4.5),
        ("Muted", ["Bg", "Surface", "Surface2", "Surface3", "Surface4", "Row", "CardFill", "GrooveFill", "OverlayCardFill", "OverlayPanelSolid", "OverlayBadgeShade"], 4.5),
        ("Accent", ["Bg", "Surface", "Surface2", "CardFill", "SelectedFill", "GrooveFill", "OverlayCardFill", "OverlayPanelSolid", "OverlayBadgeShade"], 4.5),
        // A KPI tile's result line (KpiTile on Surface2) in the colours no theme moves
        ("Positive", ["Surface2"], 4.5),
        ("Negative", ["Surface2"], 4.5),
        ("OnAccent", ["Accent", "PrimaryFill", "PrimaryFillHover"], 4.5),
        ("OnSecondaryContainer", ["SecondaryContainer", "GhostFill"], 4.5),
        ("OnAccentContainer", ["AccentContainer"], 4.5),
        // Faint also draws the counters' move grip at rest on the overlay card: graphics that say the panel moves without Ctrl
        ("Faint", ["Bg", "Surface", "Surface2", "CardFill", "OverlayCardFill", "OverlayPanelSolid"], 3.0),
        // V3 card rows: a legendary name (and its star) in the rarity colour on the row's plate
        ("RarityLegendary", ["Row", "OverlayBadgeShade"], 4.5),
        // A Battlegrounds token's numbers against their dark outline (the gem and the drop under them vary): the Keyword colours
        // no theme moves, kept here in case a value is tuned later
        ("KeywordStatPlain", ["KeywordStatOutline"], 4.5),
        ("KeywordStatBuffed", ["KeywordStatOutline"], 4.5),
        ("KeywordStatDamaged", ["KeywordStatOutline"], 4.5),
        // The replay table's step badges: a glyph in its meaning colour on a solid Surface3 disc (graphics, 3:1)
        ("Accent", ["Surface3"], 3.0),
        ("Negative", ["Surface3"], 3.0),
        ("Info", ["Surface3"], 3.0),
        // The replay table's dying minion: the skull glyph on its OverlayBadgeShade disc over the faded token (3:1)
        ("Negative", ["OverlayBadgeShade"], 3.0),
    ];

    /// <summary>Every preset on its own and with every accent swatch over its accent ("Frost+Rose").</summary>
    public static TheoryData<string> Presets() => new(ThemePalette.Presets.Select(p => p.Name)
        .Concat(ThemePalette.Presets.SelectMany(p => ThemePalette.Accents.Select(a => p.Name + "+" + a.Key))));

    private static ThemeSpec Theme(string name) => name.Split('+') is [var preset, var accent]
        ? ThemePalette.WithAccent(ThemePalette.Resolve(preset, 0, 0, 1), accent)
        : ThemePalette.Resolve(name, 0, 0, 1);

    [Theory]
    [MemberData(nameof(Presets))]
    public void Text_meets_wcag_contrast_on_every_surface(string preset)
    {
        var theme = Theme(preset);
        var colours = Colours();
        var failures = new List<string>();
        foreach (var (text, surfaces, min) in Pairs)
        {
            foreach (var fg in colours[text])
            {
                var ink = Fixed(text) ? fg : ThemePalette.Map(fg, theme);
                foreach (var surface in surfaces)
                {
                    foreach (var bg in colours[surface])
                    {
                        var ratio = Contrast(ink, ThemePalette.Map(bg, theme));
                        if (ratio < min)
                        {
                            failures.Add($"{text} on {surface} #{ThemePalette.Map(bg, theme):X8}: {ratio:0.00}");
                        }
                    }
                }
            }
        }

        Assert.Empty(failures);
    }

    /// <summary>
    /// Battlegrounds icons are graphics on the overlay's plates and keep 3:1 there (WCAG 1.4.11) in every preset: the
    /// keyword marks in the game's colours, which no theme moves (laid over the plate at their own alpha), and the tribe
    /// glyphs' flat gold and its edge, which follow the theme.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void Battlegrounds_icons_keep_three_to_one_on_the_overlay_plates(string preset)
    {
        var theme = Theme(preset);
        var colours = Colours();
        var marks = new[] { "KeywordShield", "KeywordTaunt", "KeywordWindfury", "KeywordReborn", "KeywordPoison", "KeywordStealth" }
            .SelectMany(k => colours[k].Select(c => (Key: k, Colour: c)))
            .Concat(new[] { "GlyphGoldFlat", "GlyphGoldEdge" }.SelectMany(k => colours[k].Select(c => (Key: k, Colour: ThemePalette.Map(c, theme)))))
            .ToList();
        var failures = new List<string>();
        foreach (var surface in new[] { "OverlayPanelSolid", "OverlayBadgeShade" })
        {
            foreach (var plate in colours[surface].Select(c => ThemePalette.Map(c, theme) | 0xFF000000))
            {
                foreach (var (key, colour) in marks)
                {
                    var ratio = Contrast(Over(colour, plate, (colour >> 24) / 255.0), plate);
                    if (ratio < 3.0)
                    {
                        failures.Add($"{key} on {surface} #{plate:X8}: {ratio:0.00}");
                    }
                }
            }
        }

        Assert.Empty(failures);
    }

    /// <summary>
    /// The tavern capsule (overlay redesign, design section 6, AC5): its place reads at 4.5:1 and its marks - the copies'
    /// dots (filled, gold and the hollow one), the flexed arm - stand out at 3:1, on the neutral capsule and, as
    /// <c>OnAccent</c>, on the best buy's gold one.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void Tavern_capsule_marks_keep_their_contrast(string preset)
    {
        var theme = Theme(preset);
        var colours = Colours();
        uint Themed(string key, uint colour) => key.StartsWith("Tier", StringComparison.Ordinal) ? colour : ThemePalette.Map(colour, theme);
        var failures = new List<string>();
        foreach (var (surface, marks) in new[]
                 {
                     ("OverlayPanelSolid", new[] { ("Text", 4.5), ("Muted", 3.0), ("Faint", 3.0), ("TierS", 3.0) }),
                     ("Accent", new[] { ("OnAccent", 4.5) }),
                 })
        {
            foreach (var plate in colours[surface].Select(c => ThemePalette.Map(c, theme) | 0xFF000000))
            {
                foreach (var (key, least) in marks)
                {
                    foreach (var colour in colours[key].Select(c => Themed(key, c)))
                    {
                        var ratio = Contrast(Over(colour, plate, (colour >> 24) / 255.0), plate);
                        if (ratio < least)
                        {
                            failures.Add($"{key} on {surface} #{plate:X8}: {ratio:0.00}");
                        }
                    }
                }
            }
        }

        Assert.Empty(failures);
    }

    /// <summary>
    /// Cards are opaque now that no hero lies under them (the hero lives in the PageBanner); their edge is the Border tone.
    /// </summary>
    [Fact]
    public void Cards_are_opaque_with_a_plain_edge()
    {
        var colours = Colours();
        Assert.All(colours["CardFill"], stop => Assert.Equal(0xFFu, stop >> 24));
        Assert.Equal(colours["Border"], colours["CardEdge"]);
        Assert.Equal(0xFFu, Assert.Single(colours["GrooveFill"]) >> 24);
        Assert.Equal(0xFFu, Assert.Single(colours["Surface2"]) >> 24);
    }

    /// <summary>
    /// The title and the subtitle in a PageBanner's left column read at the window's narrowest plate (790), the default
    /// (1010) and a wide one (1500): the brightest art (white) at the art box's opacity, faded by BannerArtFade across the
    /// box (the right 52 % of the banner, at most 640; 44 % when the banner is narrower than 640), over every stop of
    /// CardFill, then BannerShade rising from the bottom. The text column ends 8 before the box, so the art never lies under
    /// it; this checks that the column and the box stay apart as PageBanner lays them out.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void Text_in_the_banner_reads_beside_the_brightest_hero(string preset)
    {
        var (opacity, textShare, artShare, max) = Hero();
        var theme = Theme(preset);
        var root = XDocument.Load(RepoFile("src/Hearthpulse.App/Themes/Theme.xaml")).Root!;
        var fade = Stops(root, "BannerArtFade");
        var shade = Stops(root, "BannerShade");
        var colours = Colours();
        var failures = new List<string>();
        foreach (var plate in new[] { 790.0, 1010.0, 1500.0 })
        {
            // The page's 40 margins either side, the banner's 1 px edge
            var inner = plate - 80 - 2;
            var narrow = plate - 80 < 640;
            var share = narrow ? 44 / 100.0 : artShare / (textShare + artShare);
            var box = Math.Min(max, inner * share);
            var padding = narrow ? 16.0 : 24.0;
            var column = inner - box - 8 - padding;
            Assert.True(column > 200, $"a {plate} plate leaves the banner's text {column:0}");
            for (var x = padding; x <= padding + column; x += column / 10)
            {
                var inBox = x - (inner - box);
                var art = inBox < 0 ? 0 : opacity * At(fade, inBox / box);
                for (var y = 0.0; y <= 1.0; y += 0.05)
                {
                    foreach (var stop in colours["CardFill"])
                    {
                        var back = Over(0xFFFFFFFF, ThemePalette.Map(stop, theme), art);
                        back = Over(ThemePalette.Map(shade[^1].Color, theme), back, At(shade, y));
                        foreach (var text in new[] { "Text", "Muted" })
                        {
                            var ratio = Contrast(ThemePalette.Map(colours[text][0], theme), back);
                            if (ratio < 4.5)
                            {
                                failures.Add($"{text} at {x:0},{y:0.00} of a {plate} plate: {ratio:0.00}");
                            }
                        }
                    }
                }
            }
        }

        Assert.Empty(failures);
    }

    /// <summary>
    /// The PageBanner art box's opacity, the star shares of the text side and the box and the box's widest, read from the
    /// banner's template in the WPF MainLook.xaml; the Avalonia Theme.axaml must say the same.
    /// </summary>
    private static (double Opacity, double TextShare, double ArtShare, double Max) Hero()
    {
        (double, double, double, double) Read(string path)
        {
            var box = XDocument.Load(RepoFile(path)).Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "PART_ArtBox"));
            var columns = box.Parent!.Descendants().Where(e => e.Name.LocalName == "ColumnDefinition").ToList();
            double Star(XElement c) => double.Parse(((string)c.Attribute("Width")!).TrimEnd('*'), CultureInfo.InvariantCulture);
            return (double.Parse((string)box.Attribute("Opacity")!, CultureInfo.InvariantCulture), Star(columns[0]), Star(columns[1]),
                double.Parse((string)columns[1].Attribute("MaxWidth")!, CultureInfo.InvariantCulture));
        }

        var wpf = Read("src/Hearthpulse.App/Main/MainLook.xaml");
        Assert.Equal(wpf, Read("src/Hearthpulse.UI/Themes/Theme.axaml"));
        return wpf;
    }

    /// <summary>Colours whose key starts with a fixed prefix keep their meaning: no theme recolours them (ThemeEngine).</summary>
    private static bool Fixed(string key) =>
        new[] { "Positive", "Negative", "Info", "Rarity", "Tier", "ManaGem", "PoolStat", "Keyword" }.Any(p => key.StartsWith(p, StringComparison.Ordinal));

    /// <summary>A gradient's stops (offset, colour) by key.</summary>
    private static List<(double Offset, uint Color)> Stops(XElement root, string key) =>
        root.Elements().Single(e => (string?)e.Attribute(X + "Key") == key).Elements()
            .Select(s => (double.Parse((string)s.Attribute("Offset")!, CultureInfo.InvariantCulture), Parse((string)s.Attribute("Color")!)))
            .ToList();

    /// <summary>The alpha of a gradient (0..1) at <paramref name="offset"/>, linear between its stops.</summary>
    private static double At(List<(double Offset, uint Color)> stops, double offset)
    {
        double Alpha(uint c) => (c >> 24) / 255.0;
        if (offset <= stops[0].Offset)
        {
            return Alpha(stops[0].Color);
        }

        for (var i = 1; i < stops.Count; i++)
        {
            if (offset <= stops[i].Offset)
            {
                var t = (offset - stops[i - 1].Offset) / (stops[i].Offset - stops[i - 1].Offset);
                return Alpha(stops[i - 1].Color) + (t * (Alpha(stops[i].Color) - Alpha(stops[i - 1].Color)));
            }
        }

        return Alpha(stops[^1].Color);
    }

    /// <summary><paramref name="top"/> at <paramref name="alpha"/> over an opaque <paramref name="bottom"/>.</summary>
    private static uint Over(uint top, uint bottom, double alpha)
    {
        uint Channel(int shift) => (uint)Math.Round((((top >> shift) & 0xFF) * alpha) + (((bottom >> shift) & 0xFF) * (1 - alpha)));
        return 0xFF000000 | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }

    [Fact]
    public void Presets_differ_in_accent_second_accent_surface_and_motif()
    {
        var colours = Colours();
        var looks = ThemePalette.Presets.Select(p => (
            Accent: ThemePalette.Map(colours["Accent"][0], p),
            Second: ThemePalette.Map(colours["Accent2"][0], p),
            Surface: ThemePalette.Map(colours["Surface3"][0], p),
            p.Motif)).ToList();

        Assert.Equal(looks.Count, looks.Select(l => l.Second).Distinct().Count());
        Assert.Equal(looks.Count, looks.Select(l => l.Surface).Distinct().Count());
        Assert.Equal(looks.Count, looks.Select(l => l.Motif).Distinct().Count());
        // Shadow keeps Tavern's gold on purpose; every other accent is its own.
        Assert.Equal(looks.Count - 1, looks.Select(l => l.Accent).Distinct().Count());
    }

    /// <summary>Every colour token of Theme.xaml as 0xAARRGGBB values: one for a colour or brush, one per gradient stop.</summary>
    private static Dictionary<string, uint[]> Colours()
    {
        var root = XDocument.Load(RepoFile("src/Hearthpulse.App/Themes/Theme.xaml")).Root!;
        var named = root.Elements().Where(e => e.Name.LocalName == "Color")
            .ToDictionary(e => (string)e.Attribute(X + "Key")!, e => Parse(e.Value));
        uint Value(string text) => text.StartsWith('{') ? named[text.Split(' ')[1].TrimEnd('}')] : Parse(text);

        var colours = new Dictionary<string, uint[]>();
        foreach (var e in root.Elements())
        {
            var key = (string?)e.Attribute(X + "Key");
            uint[]? values = e.Name.LocalName switch
            {
                "Color" => [Parse(e.Value)],
                "SolidColorBrush" => [Value((string)e.Attribute("Color")!)],
                "LinearGradientBrush" or "RadialGradientBrush" => e.Elements().Select(s => Value((string)s.Attribute("Color")!)).ToArray(),
                _ => null,
            };
            if (key is not null && values is not null)
            {
                colours[key] = values;
            }
        }

        return colours;
    }

    private static uint Parse(string hex)
    {
        var value = uint.Parse(hex.Trim().AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return hex.Trim().Length == 7 ? value | 0xFF000000 : value;
    }

    private static double Contrast(uint a, uint b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(uint argb)
    {
        static double Channel(byte v)
        {
            var c = v / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel((byte)(argb >> 16))) + (0.7152 * Channel((byte)(argb >> 8))) + (0.0722 * Channel((byte)argb));
    }

    private static string RepoFile(string relative, [CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", relative));
}

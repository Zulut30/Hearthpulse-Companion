using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Tests;

/// <summary>
/// Layout mode shows every panel at once, each as a placeholder at its default spot. The placeholders are laid out here
/// from both overlay files (alignment, margin, minimum width, placeholder alignment) with an estimated label width, and
/// must not lie on top of each other in either language: the last render had "Choice" over "Tavern hints" and "Secrets"
/// over "Opponent's hand". No fonts or windows are needed, so it runs on every platform.
/// </summary>
public sealed class OverlayLayoutTests
{
    private const double SurfaceWidth = 1920;
    private const double SurfaceHeight = 1080;

    // The placeholder template: MinWidth 200, MinHeight 36, 16,8 padding around a 13 px title (and an 11 px hint line),
    // a dashed frame 4 units outside it (two frames may touch: 3 units are counted).
    private const double MinWidth = 200;
    private const double MinHeight = 36;
    private const double HintedHeight = 50;
    private const double FramePad = 3;

    public static TheoryData<string, string> Surfaces() => new()
    {
        { "src/Hearthpulse.App/Overlay/OverlayWindow.xaml", Loc.English },
        { "src/Hearthpulse.App/Overlay/OverlayWindow.xaml", Loc.Russian },
        { "src/Hearthpulse.UI/Overlay/OverlayView.axaml", Loc.English },
        { "src/Hearthpulse.UI/Overlay/OverlayView.axaml", Loc.Russian },
    };

    [Theory]
    [MemberData(nameof(Surfaces))]
    public void Layout_placeholders_do_not_overlap(string file, string language)
    {
        var placeholders = Panels(file).Select(p => (p.Id, Rect: Placeholder(p, Loc.Table(language)))).ToList();
        var overlaps = new List<string>();
        for (var i = 0; i < placeholders.Count; i++)
        {
            for (var j = i + 1; j < placeholders.Count; j++)
            {
                if (Intersects(placeholders[i].Rect, placeholders[j].Rect))
                {
                    overlaps.Add($"{placeholders[i].Id} {placeholders[i].Rect} / {placeholders[j].Id} {placeholders[j].Rect}");
                }
            }
        }

        Assert.True(overlaps.Count == 0, string.Join(Environment.NewLine, overlaps));
    }

    [Fact]
    public void Both_overlays_place_their_panels_and_placeholders_alike()
    {
        var wpf = Panels("src/Hearthpulse.App/Overlay/OverlayWindow.xaml").ToDictionary(p => p.Id);
        var ava = Panels("src/Hearthpulse.UI/Overlay/OverlayView.axaml").ToDictionary(p => p.Id);

        Assert.Equal(wpf.Keys.Order(StringComparer.Ordinal), ava.Keys.Order(StringComparer.Ordinal));
        Assert.All(wpf.Values, p => Assert.Equal(p, ava[p.Id]));
    }

    /// <summary>
    /// Panels declared later draw on top. The opponent's window ("lobby-popup") opens over the tab strip (its open panel)
    /// and the lobby panel, so both are declared before it.
    /// </summary>
    [Theory]
    [InlineData("src/Hearthpulse.App/Overlay/OverlayWindow.xaml")]
    [InlineData("src/Hearthpulse.UI/Overlay/OverlayView.axaml")]
    public void The_opponent_window_draws_over_the_strip_and_the_lobby(string file)
    {
        var ids = Panels(file).Select(p => p.Id).ToList();
        Assert.InRange(ids.IndexOf("bg-hub"), 0, ids.IndexOf("lobby-popup") - 1);
        Assert.InRange(ids.IndexOf("bg-lobby"), 0, ids.IndexOf("lobby-popup") - 1);
        Assert.DoesNotContain("bgbar", ids);
        Assert.DoesNotContain("bg-timewarp-pool", ids);
    }

    /// <summary>
    /// Task 2026-12-04: the tab strip and the lobby panel at their default spots, in their default state, on 16:9, 16:10,
    /// 4:3 and 21:9 screens at overlay scales 0.7, 1 and 1.6 (the surface is 1080 / scale units high, its width follows
    /// the screen; the game, the leaderboard and the tavern with it, keeps its size on screen). The strip (all tabs
    /// folded) is flush with the top edge at the right, above the tavern's cards and right of the leaderboard; its open
    /// panel has room for its lists. The lobby panel is open where it fits left of the leaderboard and folded to its title
    /// elsewhere, its title above the first tile at any scale, and clear of the counters. Both
    /// hold to the screen's height (FitsHeight).
    /// </summary>
    [Theory]
    [InlineData(1920.0)]
    [InlineData(1728.0)]
    [InlineData(1440.0)]
    [InlineData(2520.0)]
    public void Strip_and_lobby_default_spots_keep_clear_of_the_leaderboard_tavern_and_counters_at_every_scale(double screenWidth)
    {
        foreach (var file in new[] { "src/Hearthpulse.App/Overlay/OverlayWindow.xaml", "src/Hearthpulse.UI/Overlay/OverlayView.axaml" })
        {
            var panels = Panels(file).ToDictionary(p => p.Id);
            var attributes = PanelAttributes(file);
            Assert.Equal("True", attributes["bg-hub"].GetValueOrDefault("FitsHeight"));
            Assert.Equal("True", attributes["bg-lobby"].GetValueOrDefault("FitsHeight"));
            // The lobby's spot is one on the game's screen, beside the leaderboard: it keeps it at any overlay scale.
            Assert.Equal("True", attributes["bg-lobby"].GetValueOrDefault("GameSpot"));
            var lobbySpot = panels["bg-lobby"];
            Assert.Equal(("Left", "Top", Hearthpulse.UI.Overlay.OverlayViewModel.LobbySpotLeft, Hearthpulse.UI.Overlay.OverlayViewModel.LobbySpotTop),
                (lobbySpot.Horizontal, lobbySpot.Vertical, lobbySpot.Margin.Left, lobbySpot.Margin.Top));
            Assert.Equal(("Right", "Top", 0.0), (panels["bg-hub"].Horizontal, panels["bg-hub"].Vertical, panels["bg-hub"].Margin.Top));

            foreach (var scale in new[] { 0.7, 1.0, 1.6 })
            {
                var width = screenWidth / scale;
                var height = SurfaceHeight / scale;
                var at = $"{file} {screenWidth}x1080 at {scale}";
                var tiles = (X: (width - (height * 4 / 3)) / 2, Y: AppSettings.DefaultLeaderboardTop * height,
                    W: (AppSettings.DefaultLeaderboardWidth + 0.012) * height, H: AppSettings.DefaultLeaderboardSlotHeight * 8 * height);
                var badges = (tiles.X, tiles.Y, tiles.W + Hearthpulse.UI.Overlay.OverlayViewModel.BgBadgeLabelWidth, tiles.H);
                var counters = Box(panels["bg-counters"], 600, 60, width, height);

                var strip = Box(panels["bg-hub"], StripWidth, StripHeight, width, height);
                Assert.True(strip.X >= 0 && strip.X + strip.W <= width, $"{at}: strip {strip} off the side of {width}");
                Assert.False(Intersects(strip, badges), $"{at}: strip {strip} / leaderboard {badges}");
                Assert.True(strip.Y + strip.H <= TavernRowTop * height, $"{at}: strip {strip} over the tavern's cards");
                var open = (X: width - 12 - StripWidth, Y: 0.0, W: StripWidth, H: height - Hearthpulse.UI.Overlay.PanelLayout.FitGap);
                Assert.True(open.H >= 400, $"{at}: the open panel has room for its lists ({open.H})");
                Assert.False(Intersects(open, badges), $"{at}: open strip {open} / leaderboard {badges}");

                var folded = Hearthpulse.UI.Overlay.OverlayViewModel.LobbyFoldsByDefault(width, height);
                var lobby = Box(lobbySpot, Hearthpulse.UI.Overlay.OverlayViewModel.LobbyWidth, folded ? LobbyTitleHeight : Hearthpulse.UI.Overlay.OverlayViewModel.LobbyOpenHeight,
                    width, height, 1 / scale);
                Assert.False(Intersects(lobby, tiles), $"{at}: lobby {lobby} (folded {folded}) / leaderboard {tiles}");
                Assert.False(Intersects(lobby, counters), $"{at}: lobby / bg-counters");
                Assert.False(Intersects(lobby, strip), $"{at}: lobby / strip");
                // Folded, the title ends above the first tile.
                Assert.True(!folded || lobby.Y + lobby.H <= tiles.Y, $"{at}: folded lobby title over the first tile");
                // Open on 16:9 and 21:9 at the usual scales; folded on 4:3 and 16:10, and at a large scale.
                if (screenWidth >= 1920 && scale <= 1)
                {
                    Assert.False(folded, $"{at}: folded");
                }
                else if (screenWidth / SurfaceHeight < (16.0 / 9) - 0.01 || scale > 1.4)
                {
                    Assert.True(folded, $"{at}: open");
                }
            }
        }
    }

    // The strip with the turn and three tabs in Russian, the longest: 16 + "Ход 99" + the tabs with their 12 + 12 padding.
    private const double StripWidth = 440;
    private const double StripHeight = 40;

    // The tavern's cards start at 0.297 of the game's height (HDT).
    private const double TavernRowTop = 0.297;

    // The lobby panel's 32-unit title with the card's frame.
    private const double LobbyTitleHeight = 34;

    private static Dictionary<string, Dictionary<string, string>> PanelAttributes(string file) =>
        XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!.Descendants()
            .Where(e => e.Name.LocalName == "MovablePanel")
            .ToDictionary(e => e.Attribute("Id")!.Value, e => e.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value));

    private static (double X, double Y, double W, double H) Box(Panel panel, double width, double height, double surfaceWidth, double surfaceHeight, double marginScale = 1) =>
        (Place(panel.Horizontal, panel.Margin.Left * marginScale, panel.Margin.Right * marginScale, width, surfaceWidth),
         Place(panel.Vertical, panel.Margin.Top * marginScale, panel.Margin.Bottom * marginScale, height, surfaceHeight), width, height);

    private sealed record Panel(string Id, string TitleKey, bool Hinted, string Horizontal, string Vertical, (double Left, double Top, double Right, double Bottom) Margin, double MinWidth, string PlaceholderAlignment);

    private static List<Panel> Panels(string file)
    {
        var root = XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!;
        var surface = root.Descendants().Single(e => e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "Surface"
                                                      || e.Attribute("Name")?.Value == "Surface");
        return surface.Elements()
            .Where(e => e.Name.LocalName == "MovablePanel")
            .Select(e => new Panel(
                e.Attribute("Id")!.Value,
                LocKey(e.Attribute("Title")!.Value),
                e.Attribute("Hint") is not null,
                e.Attribute("HorizontalAlignment")?.Value ?? "Stretch",
                e.Attribute("VerticalAlignment")?.Value ?? "Stretch",
                Margin(e.Attribute("Margin")?.Value),
                e.Attribute("MinWidth")?.Value switch
                {
                    null => 0,
                    var v when v.Contains("HandPanelWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.OverlayViewModel.HandPanelWidth,
                    // The pick rows are as wide as four cards of the game: at overlay scale 1 (this test's surface) 1360 and 1108.
                    var v when v.Contains("HeroRowWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.PickRowLayout.Heroes.RowWidth(1),
                    var v when v.Contains("TrinketRowWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.PickRowLayout.Trinkets.RowWidth(1),
                    // The tavern row is seven cards of the game wide on screen: at overlay scale 1, 966.
                    var v when v.Contains("TavernRowWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.OverlayViewModel.ShopRowWidth,
                    var v => double.Parse(v, CultureInfo.InvariantCulture),
                },
                e.Attribute("PlaceholderAlignment")?.Value ?? "Stretch"))
            .ToList();
    }

    private static (double, double, double, double) Margin(string? value)
    {
        var parts = (value ?? "0").Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        return parts.Length == 4 ? (parts[0], parts[1], parts[2], parts[3]) : (parts[0], parts[0], parts[0], parts[0]);
    }

    private static string LocKey(string title) => Regex.Match(title, @"\{i:Loc\s+([A-Za-z0-9_.-]+)\s*\}").Groups[1].Value;

    /// <summary>The placeholder's frame on the surface, from the panel's default alignment and margin.</summary>
    private static (double X, double Y, double W, double H) Placeholder(Panel panel, IReadOnlyDictionary<string, string> texts)
    {
        // A 13 px SemiBold title runs about 7.4 units a character; the label never gets narrower than the template's minimum.
        var label = Math.Max(MinWidth, (texts[panel.TitleKey].Length * 7.4) + 34);
        var height = panel.Hinted ? HintedHeight : MinHeight;
        var box = Math.Max(panel.MinWidth, label);
        var x = Place(panel.Horizontal, panel.Margin.Left, panel.Margin.Right, box, SurfaceWidth);
        var y = Place(panel.Vertical, panel.Margin.Top, panel.Margin.Bottom, height, SurfaceHeight);
        var labelX = panel.PlaceholderAlignment switch
        {
            "Left" => x,
            "Right" => x + box - label,
            "Center" => x + ((box - label) / 2),
            _ => x,
        };
        var width = panel.PlaceholderAlignment == "Stretch" ? box : label;
        return (labelX - FramePad, y - FramePad, width + (2 * FramePad), height + (2 * FramePad));
    }

    private static double Place(string alignment, double before, double after, double size, double room) => alignment switch
    {
        "Left" or "Top" => before,
        "Right" or "Bottom" => room - after - size,
        _ => before + ((room - before - after - size) / 2),
    };

    private static bool Intersects((double X, double Y, double W, double H) a, (double X, double Y, double W, double H) b) =>
        a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
}

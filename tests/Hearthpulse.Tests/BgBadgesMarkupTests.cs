using System.Text.RegularExpressions;
using System.Xml.Linq;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Tests;

/// <summary>
/// The leaderboard badges ("bg-badges") never take the mouse, sit under the hover popup and are icons (the tier shield and
/// the tribe medallion), the hover popup draws the tribe icon and the keyword effects, the "bg-lobby" panel draws its tribes as
/// medallions, and the badges' switch stands next to the lobby panel's in both settings pages. Read from the markup, so it
/// runs on every platform.
/// </summary>
public sealed class BgBadgesMarkupTests
{
    [Theory]
    [InlineData("src/Hearthpulse.App/Overlay/OverlayWindow.xaml", "src/Hearthpulse.App/Overlay/BgBadgesLayer.xaml")]
    [InlineData("src/Hearthpulse.UI/Overlay/OverlayView.axaml", "src/Hearthpulse.UI/Overlay/BgBadgesLayer.axaml")]
    public void The_badge_layer_lets_every_click_through_and_draws_under_the_hover_popup(string overlay, string layer)
    {
        var markup = XDocument.Load(Path.Combine(RepoFiles.Root, layer)).Root!;
        Assert.Equal("False", (string?)markup.Attribute("IsHitTestVisible"));
        Assert.DoesNotContain(markup.DescendantsAndSelf().SelectMany(e => e.Attributes()), a => a.Name.LocalName.Contains("Interactive", StringComparison.Ordinal));

        var elements = XDocument.Load(Path.Combine(RepoFiles.Root, overlay)).Root!.Descendants().ToList();
        var badges = Assert.Single(elements, e => e.Name.LocalName == "BgBadgesLayer");
        // Not a panel: it is not moved or armed with Ctrl, it follows the leaderboard calibration.
        Assert.DoesNotContain(badges.Ancestors(), e => e.Name.LocalName == "MovablePanel");
        Assert.DoesNotContain(elements, e => NameOf(e) == "LobbyLayer");
        var popup = Assert.Single(elements, e => e.Name.LocalName == "MovablePanel" && (string?)e.Attribute("Id") == "lobby-popup");
        Assert.True(elements.IndexOf(badges) < elements.IndexOf(popup), "the hover popup must draw over the badges");
        Assert.Same(popup.Parent, badges.Parent);
        // The bottom layer of the surface: the tavern bar's tier list, the counters and the pick rows draw over it.
        Assert.Equal("Surface", NameOf(badges.Parent!));
        Assert.Same(badges, badges.Parent!.Elements().First(e => !e.Name.LocalName.Contains('.', StringComparison.Ordinal)));
    }

    /// <summary>
    /// The owner asked for icons beside the leaderboard (task TASK-2026-12-02, AC2): the badges draw the tier shield and
    /// the tribe medallion, with no word or count on them; the tribe's words stay for UI Automation.
    /// </summary>
    [Theory]
    [InlineData("src/Hearthpulse.App/Overlay/BgBadgesLayer.xaml")]
    [InlineData("src/Hearthpulse.UI/Overlay/BgBadgesLayer.axaml")]
    public void The_badges_are_a_tier_shield_and_a_tribe_medallion(string file)
    {
        var elements = XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!.Descendants().ToList();
        var shield = Assert.Single(elements, e => e.Name.LocalName == "BgIcon");
        Assert.Equal("{Binding Tier}", (string?)shield.Attribute("Tier"));
        Assert.Equal("31", (string?)shield.Attribute("Size"));
        var medallion = Assert.Single(elements, e => e.Name.LocalName == "TribeMedallion");
        Assert.Equal("{Binding TribeKey}", (string?)medallion.Attribute("Tribe"));
        Assert.Equal("28", (string?)medallion.Attribute("Size"));
        Assert.Equal("{Binding Tribe}", (string?)medallion.Attribute("AutomationProperties.Name"));
        Assert.DoesNotContain(elements, e => e.Name.LocalName == "TextBlock");
        Assert.DoesNotContain("Overlay.LeaderboardBadge", File.ReadAllText(Path.Combine(RepoFiles.Root, file)), StringComparison.Ordinal);
    }

    /// <summary>
    /// The popup names the main tribe with its icon and its words, and draws every keyword's effect on the tokens, the golden
    /// star on golden ones, and under each token the marks of its keywords.
    /// </summary>
    [Theory]
    [InlineData("src/Hearthpulse.App/Overlay/LobbyPopupPanel.xaml")]
    [InlineData("src/Hearthpulse.UI/Overlay/LobbyPopupPanel.axaml")]
    public void The_popup_draws_the_tribe_icon_and_the_keyword_effects(string file)
    {
        var elements = XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!.Descendants().ToList();
        Assert.Contains(elements, e => e.Name.LocalName == "BgIcon" && (string?)e.Attribute("Tribe") == "{Binding TribeKey}");
        Assert.Contains(elements, e => e.Name.LocalName == "BgIcon" && (string?)e.Attribute("Tier") == "{Binding Tier}" && (string?)e.Attribute("Size") == "22");
        Assert.Contains(elements, e => e.Name.LocalName == "TextBlock" && (string?)e.Attribute("Text") == "{Binding Tribe}");
        // Each effect shows on its own keyword's flag and on no other (a swapped pair of bindings fails here).
        foreach (var (effect, keyword) in new[]
                 {
                     ("TauntShield", "Taunt"), ("ShieldBubble", "DivineShield"), ("WindGusts", "Windfury"), ("MegaGusts", "MegaWindfury"),
                     ("RebornRing", "Reborn"), ("PoisonVial", "Poisonous"), ("VenomVial", "Venomous"), ("StealthMist", "Stealth"), ("GoldenStar", "Golden"),
                     ("Marks", "Marks"),
                 })
        {
            var shown = Assert.Single(elements, e => NameOf(e) == effect).Attributes().Single(a => a.Name.LocalName is "Visibility" or "IsVisible").Value;
            Assert.True(Regex.IsMatch(shown, @"^\{Binding " + keyword + @"(\}|,)", RegexOptions.None, TimeSpan.FromSeconds(1)), $"{effect}: {shown}");
        }

        var marks = Assert.Single(elements, e => NameOf(e) == "Marks").Descendants().ToList();
        Assert.Contains(marks, e => e.Name.LocalName == "ItemsControl" && (string?)e.Attribute("ItemsSource") == "{Binding Marks}");
        Assert.Contains(marks, e => e.Name.LocalName == "BgIcon" && (string?)e.Attribute("Keyword") == "{Binding}");
    }

    /// <summary>
    /// The "bg-lobby" panel left of the leaderboard (task 2026-12-04) draws the lobby's and the missing tribes as
    /// medallions named in their tooltips, as HSReplay does; no player lines with tribes in words any more.
    /// </summary>
    [Theory]
    [InlineData("src/Hearthpulse.App/Overlay/BgLobbyPanel.xaml")]
    [InlineData("src/Hearthpulse.UI/Overlay/BgLobbyPanel.axaml")]
    public void The_lobby_panel_draws_tribes_as_medallions(string file)
    {
        var markup = File.ReadAllText(Path.Combine(RepoFiles.Root, file));
        Assert.Contains("TribeMedallion", markup, StringComparison.Ordinal);
        Assert.Contains("{Binding LobbyMissingTribes}", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("LobbyRows", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("TribeCount}", markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/SettingsTabs/OverlaySettings.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/SettingsTabs/OverlaySettings.axaml")]
    public void The_switch_follows_the_lobby_panels_and_is_on_by_default(string file)
    {
        var switches = XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!.Descendants().Where(e => e.Name.LocalName == "CheckBox").ToList();
        var lobby = switches.FindIndex(e => (string?)e.Attribute("IsChecked") == "{Binding ShowBgLobbyPanel}");
        var badges = switches.FindIndex(e => (string?)e.Attribute("IsChecked") == "{Binding ShowBgLeaderboardBadges}");
        Assert.True(lobby >= 0 && badges == lobby + 1, $"{file}: lobby {lobby}, badges {badges}");
        Assert.Equal("{i:Loc Settings.Overlay.BgBadges}", (string?)switches[badges].Attribute("Content"));
        Assert.Contains("{i:Loc Settings.Overlay.BgBadgesTip}", switches[badges].Attributes().Select(a => a.Value));

        Assert.True(new AppSettings().ShowBgLeaderboardBadges);
        foreach (var language in new[] { Loc.English, Loc.Russian })
        {
            Assert.False(string.IsNullOrWhiteSpace(Loc.Table(language)["Settings.Overlay.BgBadges"]));
            Assert.False(string.IsNullOrWhiteSpace(Loc.Table(language)["Settings.Overlay.BgBadgesTip"]));
        }
    }

    private static string? NameOf(XElement element) =>
        (string?)element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) ?? (string?)element.Attribute("Name");
}

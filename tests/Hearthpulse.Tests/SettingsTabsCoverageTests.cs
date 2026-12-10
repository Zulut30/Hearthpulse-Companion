using System.Xml.Linq;

namespace Hearthpulse.Tests;

/// <summary>
/// No setting is lost when a Settings tab is regrouped: each tab of both main windows still binds every setting it held
/// (switches, choices and sliders by their bound path, with the commands and lists its rows come from), whether a row
/// is in view or under a disclosure. Read from the markup, so it runs on every platform.
/// </summary>
public sealed class SettingsTabsCoverageTests
{
    /// <summary>What each tab binds, as "Property:path" (the last segment of the binding's path); the tab's own sub-cards included.</summary>
    public static TheoryData<string, string[], string[]> Tabs => new()
    {
        {
            "General", ["GeneralSettings"],
            [
                "Command:OpenSetup", "Command:ResetSettingsGroup", "IsChecked:AutoUpdate", "IsChecked:LanguageAuto", "IsChecked:LanguageEnglish",
                "IsChecked:LanguageRussian", "IsChecked:MinimizeToTray", "IsChecked:StartMinimized", "IsChecked:StartWithWindows",
            ]
        },
        {
            "Appearance", ["AppearanceSettings"],
            [
                "Command:ApplyCustomTheme", "Command:ResetSettingsGroup", "Command:SelectAccent", "Command:SelectBackgroundHero", "Command:SelectTheme",
                "IsChecked:BackgroundAuto", "IsChecked:BackgroundChosen", "IsChecked:BackgroundOff", "IsChecked:CornersRounded", "IsChecked:CornersSharp",
                "IsChecked:InterfaceComfortable", "IsChecked:InterfaceCompact", "IsChecked:ReduceMotion", "ItemsSource:AccentChoices",
                "ItemsSource:BackgroundHeroes", "ItemsSource:Themes", "Value:AccentHue", "Value:BackgroundIntensity", "Value:BaseHue", "Value:BaseTint",
                "Value:InterfaceScale",
            ]
        },
        {
            "Overlay", ["OverlaySettings"],
            [
                "Command:ResetSettingsGroup", "IsChecked:CardPoolHoverAlways", "IsChecked:CardPoolHoverCtrl", "IsChecked:CardPoolHoverOff",
                "IsChecked:CardPoolOnDiscover", "IsChecked:DensityCompact", "IsChecked:DensityLarge", "IsChecked:DensityNormal", "IsChecked:OverlayEnabled",
                "IsChecked:OverlayPanelsUnlocked", "IsChecked:PickHintsHighlight", "IsChecked:PickHintsOff", "IsChecked:PickHintsStatsOnly",
                "IsChecked:ShowArenaDraft", "IsChecked:ShowBgHub", "IsChecked:ShowBgLeaderboardBadges", "IsChecked:ShowBgLobbyPanel",
                "IsChecked:ShowBgOpponentMmr", "IsChecked:ShowCardPool", "IsChecked:ShowCombatOdds", "IsChecked:ShowDeckTracker", "IsChecked:ShowDrawChance",
                "IsChecked:ShowGameToasts", "IsChecked:ShowGraveyard", "IsChecked:ShowLadderSession", "IsChecked:ShowLeaderboardGuides",
                "IsChecked:ShowLikelyDeck", "IsChecked:ShowLobbyPanel", "IsChecked:ShowOpponentArchetype", "IsChecked:ShowOpponentBoards",
                "IsChecked:ShowOpponentTracker", "IsChecked:ShowSecrets", "IsChecked:ShowSessionPanel", "IsChecked:ShowTimewarpPool", "IsChecked:ShowTripleGlow",
                "IsChecked:ShowTurnTimer", "Value:LadderSessionBreakHours", "Value:LeaderboardSlotHeight", "Value:LeaderboardTop", "Value:LeaderboardWidth",
                "Value:OverlayOpacity", "Value:OverlayScale",
            ]
        },
        {
            "Tracker", ["TrackerSettings"],
            [
                "Command:ResetSettingsGroup", "Command:SetCounterMode", "Command:SetMulliganRank", "IsChecked:IsAlways", "IsChecked:IsAuto", "IsChecked:IsOff",
                "IsChecked:Selected", "IsChecked:ShowCounters", "IsChecked:ShowMulligan", "IsChecked:ShowOpponentCounters", "ItemsSource:BgCounterRows",
                "ItemsSource:CounterRows", "ItemsSource:MulliganRanks",
            ]
        },
        {
            "Stream", ["StreamSettings", "TwitchSettingsCard", "StreamSessionSettings"],
            [
                "Command:LinkTwitch", "Command:ResetSettingsGroup", "IsChecked:StreamBackgroundGreen", "IsChecked:StreamBackgroundMagenta",
                "IsChecked:StreamBackgroundTheme", "IsChecked:StreamDeckWindow", "IsChecked:StreamLobbyWindow", "IsChecked:StreamOddsWindow",
                "IsChecked:StreamSessionWindow", "IsChecked:StreamWindowsOnTop", "IsChecked:StreamerMode", "IsChecked:TwitchExtension",
            ]
        },
        {
            "Account", ["AccountSettings"],
            [
                "Command:CancelSignIn", "Command:CheckAccountNow", "Command:ConfirmUploadOff", "Command:KeepUploadOn", "Command:OpenAccountProfile",
                "Command:OpenAccountReplays", "Command:OpenAccountSubscription", "Command:OpenPrivacy", "Command:OpenSignInPage", "Command:OpenTrackerData",
                "Command:SignIn", "Command:SignOut", "Command:UploadPastGames", "IsChecked:UploadGames",
            ]
        },
        {
            "Data", ["DataSettings"],
            [
                "Command:AskResetAll", "Command:CancelResetAll", "Command:CheckDataHealth", "Command:ConfirmResetAll", "IsChecked:CrashReports",
                "IsChecked:GameStatsSharing", "IsChecked:PoolSharing", "IsChecked:ReadGameMemory", "ItemsSource:DataHealthRows",
            ]
        },
        {
            "About", ["AboutSettings"],
            ["Command:CheckUpdatesNow", "Command:DownloadUpdate", "Command:OpenLicence", "Command:OpenNotices", "Command:OpenReleasePage", "Command:ToggleReleaseNotes"]
        },
    };

    [Theory]
    [MemberData(nameof(Tabs))]
    public void Every_tab_still_binds_each_of_its_settings_in_both_windows(string tab, string[] controls, string[] expected)
    {
        foreach (var (folder, extension) in new[] { ("src/Hearthpulse.App/Main/SettingsTabs", ".xaml"), ("src/Hearthpulse.UI/Main/SettingsTabs", ".axaml") })
        {
            var bound = controls.SelectMany(c => Bindings(Path.Combine(RepoFiles.Root, folder, c + extension))).ToHashSet(StringComparer.Ordinal);
            var missing = expected.Where(e => !bound.Contains(e)).ToList();
            Assert.True(missing.Count == 0, $"{tab} ({extension}) lost {string.Join(", ", missing)}");
        }
    }

    /// <summary>The tags the window restores from AppSettings.SettingsTab still name a tab of each window.</summary>
    [Fact]
    public void Every_saved_tab_name_still_opens_a_tab()
    {
        var wpf = XDocument.Load(Path.Combine(RepoFiles.Root, "src/Hearthpulse.App/Main/Pages/SettingsPage.xaml")).Root!.Descendants()
            .Where(e => e.Name.LocalName == "RadioButton" && (string?)e.Attribute("GroupName") == "SettingsTab").Select(e => (string?)e.Attribute("Tag"));
        Assert.Equal(Tabs.Select(row => (string)row[0]), wpf);
    }

    /// <summary>"Property:path" of each data binding on a switch, choice, slider, list or command; element bindings left out.</summary>
    private static IEnumerable<string> Bindings(string file)
    {
        string[] properties = ["IsChecked", "Value", "Command", "ItemsSource"];
        foreach (var attribute in XDocument.Load(file).Root!.Descendants().SelectMany(e => e.Attributes()))
        {
            var value = attribute.Value;
            if (!properties.Contains(attribute.Name.LocalName) || !value.StartsWith("{Binding", StringComparison.Ordinal))
            {
                continue;
            }

            var body = value["{Binding".Length..].Trim().TrimEnd('}');
            if (body.Contains("ElementName=", StringComparison.Ordinal) || body.StartsWith('#'))
            {
                continue;
            }

            var path = body.Split(',')[0].Trim();
            var last = path.Split('.')[^1].Split(')')[^1];
            if (last.Length > 0)
            {
                yield return $"{attribute.Name.LocalName}:{last}";
            }
        }
    }
}

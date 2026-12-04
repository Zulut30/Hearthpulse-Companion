using Hearthpulse.Core;

namespace Hearthpulse.Tests;

/// <summary>
/// Panels that repeat what the game already shows went off by default in 0.16.0: the turn timers, the end-of-game toast
/// and the Battlegrounds lobby list; version 2 (task 2026-12-04) turned the lobby panel left of the leaderboard on; version 3 (2026-12-04) shows a hand card's
/// pool on any hover, not only with Ctrl. A
/// settings file stores every switch, so the new defaults reach an existing install only through the one-time migration
/// (<see cref="AppSettings.OverlayDefaultsVersion"/>); a switch the player turns back afterwards stays as set.
/// </summary>
public sealed class OverlayDefaultsMigrationTests
{
    [Fact]
    public void A_new_install_starts_with_the_three_panels_off()
    {
        var settings = new AppSettings();
        Assert.Equal((false, false, false), (settings.ShowTurnTimer, settings.ShowGameToasts, settings.ShowLobbyPanel));

        // A first start without a file runs the same migration: the version is recorded, nothing else changes.
        var path = Path.Combine(Directory.CreateTempSubdirectory("hp-defaults-").FullName, "settings.json");
        try
        {
            var loaded = AppSettings.Load(path);
            Assert.Equal((false, false, false, 3), (loaded.ShowTurnTimer, loaded.ShowGameToasts, loaded.ShowLobbyPanel, loaded.OverlayDefaultsVersion));
            Assert.True(loaded.ShowBgLobbyPanel);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void An_older_file_turns_the_three_panels_off_once()
    {
        // An install from before 0.16.0 wrote every switch, "on" included, and no version.
        var settings = AppSettings.FromJson("""
            { "ShowTurnTimer": true, "ShowGameToasts": true, "ShowLobbyPanel": true, "ShowDeckTracker": true, "ShowSessionPanel": true }
            """);

        Assert.Equal((false, false, false), (settings.ShowTurnTimer, settings.ShowGameToasts, settings.ShowLobbyPanel));
        Assert.Equal(3, settings.OverlayDefaultsVersion);
        Assert.True(settings.ShowBgLobbyPanel);
        // Only those: the player's other switches stay as they were.
        Assert.True(settings.ShowDeckTracker);
        Assert.True(settings.ShowSessionPanel);
        Assert.Contains("\"OverlayDefaultsVersion\": 3", settings.ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_panel_turned_back_on_after_the_migration_stays_on()
    {
        var migrated = AppSettings.FromJson("""{ "ShowTurnTimer": true, "ShowLobbyPanel": true }""");
        migrated.ShowTurnTimer = true;
        migrated.ShowGameToasts = true;

        var again = AppSettings.FromJson(migrated.ToJson());

        Assert.Equal((true, true, false, 3), (again.ShowTurnTimer, again.ShowGameToasts, again.ShowLobbyPanel, again.OverlayDefaultsVersion));

        // The lobby panel turned off after version 2 stays off.
        again.ShowBgLobbyPanel = false;
        Assert.False(AppSettings.FromJson(again.ToJson()).ShowBgLobbyPanel);
    }

    [Fact]
    public void A_file_with_the_version_keeps_its_switches()
    {
        var settings = AppSettings.FromJson("""{ "OverlayDefaultsVersion": 3, "ShowTurnTimer": true, "ShowGameToasts": true, "ShowLobbyPanel": true }""");

        Assert.Equal((true, true, true), (settings.ShowTurnTimer, settings.ShowGameToasts, settings.ShowLobbyPanel));
    }

    [Fact]
    public void A_new_install_shows_a_hand_cards_pool_on_any_hover()
    {
        Assert.Equal(CardPoolHover.Always, new AppSettings().CardPoolHover);
        Assert.Equal(CardPoolHover.Always, AppSettings.FromJson("{}").CardPoolHover);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void An_older_files_ctrl_becomes_always_once_and_a_later_ctrl_stays(int version)
    {
        var migrated = AppSettings.FromJson($$"""{ "OverlayDefaultsVersion": {{version}}, "CardPoolHover": "Ctrl", "ShowDeckTracker": true }""");

        Assert.Equal((CardPoolHover.Always, 3), (migrated.CardPoolHover, migrated.OverlayDefaultsVersion));
        Assert.True(migrated.ShowDeckTracker);

        // The player picks "With Ctrl" again: the next start keeps it.
        migrated.CardPoolHover = CardPoolHover.Ctrl;
        var again = AppSettings.FromJson(migrated.ToJson());
        Assert.Equal((CardPoolHover.Ctrl, 3), (again.CardPoolHover, again.OverlayDefaultsVersion));
    }

    [Fact]
    public void Version_two_keeps_its_panels_while_ctrl_moves_to_always()
    {
        var settings = AppSettings.FromJson("""{ "OverlayDefaultsVersion": 2, "CardPoolHover": "Ctrl", "ShowTurnTimer": true, "ShowGameToasts": true, "ShowLobbyPanel": true }""");

        Assert.Equal((true, true, true), (settings.ShowTurnTimer, settings.ShowGameToasts, settings.ShowLobbyPanel));
        Assert.Equal(CardPoolHover.Always, settings.CardPoolHover);
    }

    [Theory]
    [InlineData(0, "Off", CardPoolHover.Off)]
    [InlineData(1, "Off", CardPoolHover.Off)]
    [InlineData(1, "Always", CardPoolHover.Always)]
    [InlineData(2, "Always", CardPoolHover.Always)]
    [InlineData(3, "Ctrl", CardPoolHover.Ctrl)]
    public void Off_and_a_migrated_files_choice_stay(int version, string stored, CardPoolHover expected)
    {
        var settings = AppSettings.FromJson($$"""{ "OverlayDefaultsVersion": {{version}}, "CardPoolHover": "{{stored}}" }""");

        Assert.Equal(expected, settings.CardPoolHover);
    }
}

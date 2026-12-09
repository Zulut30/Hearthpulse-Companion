using Avalonia.Controls;
using Avalonia.Threading;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Tests;

/// <summary>What the Avalonia host tells the player about the overlay on a desktop that cannot run it (Linux without X11).</summary>
public sealed partial class LocBindingTests
{
    [Fact]
    public void Settings_say_when_this_session_cannot_run_the_overlay_and_how_to_get_it() => Headless.Run(() => WithMainView((view, _) =>
    {
        var banner = Named<Border>(view, "OverlayUnavailableBanner");
        Assert.False(view.SettingsOverlay.OverlayUnavailable);
        Assert.False(banner.IsVisible);

        view.SettingsOverlay.OverlayUnavailable = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(banner.IsVisible);
        Assert.Equal(Loc.T("Host.Overlay.Unavailable"), Named<TextBlock>(view, "OverlayUnavailableNote").Text);
        // Right under the overlay switch, before the panels' settings.
        var card = (StackPanel)Named<CheckBox>(view, "OverlaySetting").Parent!;
        Assert.True(card.Children.IndexOf(banner) > card.Children.IndexOf(Named<CheckBox>(view, "OverlaySetting")));
    }));

    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void Overlay_unavailable_notice_names_the_session_it_needs(string language)
    {
        var table = Loc.Table(language);
        var text = table["Host.Overlay.Unavailable"];
        Assert.All(new[] { "X11", "Xorg", "XWayland", "Wine/Proton" }, word => Assert.Contains(word, text, StringComparison.Ordinal));
        Assert.False(string.IsNullOrWhiteSpace(table["Host.Overlay.UnavailableTitle"]));
        Assert.DoesNotContain("Ctrl+Shift+R", table["Host.Tray.HardRefreshNoKey"], StringComparison.Ordinal);
    }
}

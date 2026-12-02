using Hearthpulse.Core;
using Hearthpulse.Core.Hearthstone;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Share;

namespace Hearthpulse.Tests;

/// <summary>
/// An isolated run (visual baselines) finds no Hearthstone of the PC's, never sees it running and keeps one day.
/// </summary>
public sealed class IsolationTests
{
    [Fact]
    public void An_isolated_run_finds_only_the_install_the_settings_name()
    {
        var install = TestDataFolder.Scratch("isolated-hs");
        Directory.CreateDirectory(install);
        File.WriteAllBytes(Path.Combine(install, "Hearthstone.exe"), []);
        Isolation.Forced.Value = true;
        try
        {
            Assert.True(Isolation.On);
            Assert.Null(HearthstoneInstall.FindInstallDirectory());
            Assert.Null(HearthstoneInstall.FindInstallDirectory(Path.Combine(install, "missing")));
            Assert.Equal(install, HearthstoneInstall.FindInstallDirectory(install));
            Assert.False(HearthstoneInstall.IsRunning());
        }
        finally
        {
            Isolation.Forced.Value = null;
        }
    }

    /// <summary>
    /// The baseline frames are compared on every day of the year: an isolated run keeps one day whatever the PC's clock
    /// says, a day without the year in review and with the made-up games of the baselines neither today nor yesterday.
    /// </summary>
    [Fact]
    public void An_isolated_run_keeps_one_day_whatever_the_clock_says()
    {
        var december = new DateTime(2026, 12, 2, 10, 0, 0);
        try
        {
            Isolation.Clock.Value = december;
            Isolation.Forced.Value = false;
            Assert.Equal(december, Isolation.Now);

            Isolation.Forced.Value = true;
            var day = Isolation.Now;
            Isolation.Clock.Value = new DateTime(2027, 1, 20, 23, 0, 0);
            Assert.Equal(day, Isolation.Now);
            Assert.Null(YearInReview.ShownYear(day));
            Assert.All(VisualBaseline.Games, game => Assert.True(game.StartedAt.Date < day.Date.AddDays(-1), game.Key));
        }
        finally
        {
            Isolation.Forced.Value = null;
            Isolation.Clock.Value = null;
        }
    }
}

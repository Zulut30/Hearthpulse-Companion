using Hearthpulse.Core.Hosting;

namespace Hearthpulse.Tests;

/// <summary>
/// Notifications of the Avalonia host while its dashboard is hidden: the queue it shows when the dashboard opens, and
/// the desktop notification commands for Linux (notify-send) and macOS (osascript).
/// </summary>
public sealed class PlayerNotificationsTests
{
    [Fact]
    public void Missed_notifications_keep_the_newest_few_in_order_and_are_shown_once()
    {
        var missed = new MissedNotifications(capacity: 3);
        for (var i = 1; i <= 5; i++)
        {
            missed.Add("Title " + i, "Text " + i);
        }

        Assert.Equal(3, missed.Count);
        Assert.Equal(["Title 3", "Title 4", "Title 5"], missed.TakeAll().Select(n => n.Title));
        Assert.Empty(missed.TakeAll());
    }

    [Theory]
    [InlineData("Plain", "\"Plain\"")]
    [InlineData("Say \"hi\"", "\"Say \\\"hi\\\"\"")]
    [InlineData(@"C:\path\", "\"C:\\\\path\\\\\"")]
    [InlineData("two\r\nlines\nhere", "\"two lines here\"")]
    [InlineData("\" & do shell script \"rm -rf ~\" & \"", "\"\\\" & do shell script \\\"rm -rf ~\\\" & \\\"\"")]
    public void AppleScript_literals_cannot_be_ended_by_the_text(string text, string literal)
    {
        Assert.Equal(literal, OsNotification.AppleScriptString(text));
    }

    [Fact]
    public void Each_desktop_gets_its_command_with_the_text_as_separate_arguments()
    {
        var mac = OsNotification.For(DesktopOs.MacOS, "Restart \"Hearthstone\"", "Line one\nline two", notifySend: null)!;
        Assert.Equal("/usr/bin/osascript", mac.FileName);
        Assert.Equal(["-e", "display notification \"Line one line two\" with title \"Restart \\\"Hearthstone\\\"\""], mac.Arguments);

        var linux = OsNotification.For(DesktopOs.Linux, "-t 0", "Text; rm -rf ~", "/usr/bin/notify-send")!;
        Assert.Equal("/usr/bin/notify-send", linux.FileName);
        // "--" ends the options: a title that starts with a dash stays a title.
        Assert.Equal(["--app-name=Hearthpulse", "--", "-t 0", "Text; rm -rf ~"], linux.Arguments);

        Assert.Null(OsNotification.For(DesktopOs.Linux, "Title", "Text", notifySend: null));
        Assert.Null(OsNotification.For(DesktopOs.Other, "Title", "Text", "/usr/bin/notify-send"));
    }

    [Fact]
    public void A_program_is_found_only_in_absolute_folders_of_the_path()
    {
        var root = Path.Combine(Path.GetTempPath(), "hp-notify-" + Guid.NewGuid().ToString("N"));
        var bin = Path.Combine(root, "bin");
        Directory.CreateDirectory(bin);
        try
        {
            File.WriteAllText(Path.Combine(bin, "notify-send"), string.Empty);
            var empty = Path.Combine(root, "empty");
            Directory.CreateDirectory(empty);

            Assert.Equal(Path.Combine(bin, "notify-send"), OsNotification.FindOnPath("notify-send", string.Join(Path.PathSeparator, empty, bin)));
            Assert.Null(OsNotification.FindOnPath("notify-send", empty));
            Assert.Null(OsNotification.FindOnPath("notify-send", null));
            Assert.Null(OsNotification.FindOnPath("notify-send", string.Empty));
            // A relative entry would run whatever lies in the current folder.
            var relative = "hp-notify-relative-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(relative);
            try
            {
                File.WriteAllText(Path.Combine(relative, "notify-send"), string.Empty);
                Assert.Null(OsNotification.FindOnPath("notify-send", relative));
            }
            finally
            {
                Directory.Delete(relative, recursive: true);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

namespace Hearthpulse.Core.Hosting;

/// <summary>A notification for the player: a short title and one or two sentences.</summary>
public sealed record PlayerNotice(string Title, string Text);

/// <summary>
/// Notifications raised while the dashboard was in the tray or minimized: the newest few wait here and are shown when it
/// opens next, so nothing the player should know is only in the log. Used on the UI thread only.
/// </summary>
public sealed class MissedNotifications(int capacity = 3)
{
    private readonly Queue<PlayerNotice> _items = new();

    public int Count => _items.Count;

    /// <summary>Keeps the notification; the oldest one goes when more than the capacity wait.</summary>
    public void Add(string title, string text)
    {
        _items.Enqueue(new PlayerNotice(title, text));
        while (_items.Count > capacity)
        {
            _items.Dequeue();
        }
    }

    /// <summary>Everything waiting, oldest first; the queue is empty afterwards.</summary>
    public IReadOnlyList<PlayerNotice> TakeAll()
    {
        var all = _items.ToArray();
        _items.Clear();
        return all;
    }
}

/// <summary>The desktop systems the Avalonia app runs on, as far as notifications differ.</summary>
public enum DesktopOs
{
    Other,
    Linux,
    MacOS,
}

/// <summary>A program and its arguments, passed one by one (never through a shell).</summary>
public sealed record OsCommand(string FileName, IReadOnlyList<string> Arguments);

/// <summary>
/// How the Avalonia app shows a desktop notification while its dashboard is hidden: <c>notify-send</c> on Linux when
/// it is installed, <c>osascript</c>'s <c>display notification</c> on macOS. The text goes in as separate arguments;
/// on macOS it is an AppleScript string literal inside the one script argument.
/// </summary>
public static class OsNotification
{
    public const string OsaScript = "/usr/bin/osascript";

    public static DesktopOs Current =>
        OperatingSystem.IsMacOS() ? DesktopOs.MacOS : OperatingSystem.IsLinux() ? DesktopOs.Linux : DesktopOs.Other;

    /// <summary>
    /// The command that shows <paramref name="title"/> and <paramref name="text"/> on <paramref name="os"/>, or null where
    /// there is none (Linux without notify-send, Windows: the Avalonia host has no balloon there).
    /// </summary>
    public static OsCommand? For(DesktopOs os, string title, string text, string? notifySend) => os switch
    {
        DesktopOs.Linux when notifySend is not null => new OsCommand(notifySend, ["--app-name=Hearthpulse", "--", title, text]),
        DesktopOs.MacOS => new OsCommand(OsaScript, ["-e", $"display notification {AppleScriptString(text)} with title {AppleScriptString(title)}"]),
        _ => null,
    };

    /// <summary>
    /// <paramref name="value"/> as an AppleScript string literal: quoted, with backslashes and quotes escaped and line
    /// breaks made spaces, so no text can end the literal and run as script.
    /// </summary>
    public static string AppleScriptString(string value)
    {
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .ReplaceLineEndings(" ");
        return "\"" + escaped + "\"";
    }

    /// <summary>The full path of the program <paramref name="name"/> in one of the absolute folders of <paramref name="path"/> (PATH), or null.</summary>
    public static string? FindOnPath(string name, string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var folder in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // A relative entry ("." or empty) would run whatever lies in the current folder.
            if (!Path.IsPathRooted(folder))
            {
                continue;
            }

            var candidate = Path.Combine(folder, name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}

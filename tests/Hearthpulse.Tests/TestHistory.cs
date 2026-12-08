using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;

namespace Hearthpulse.Tests;

/// <summary>
/// File histories for tests. A new history file builds its schema in some thirty statements, each committed to disk on
/// its own (about 0.3 s on the 16-core PC), and hundreds of tests start with one. The schema is built once per run into
/// a template, and a test's new file is a copy of it, which the store opens as it opens any current history (3 ms).
/// </summary>
internal static class TestHistory
{
    private static readonly Lazy<string> Template = new(() =>
    {
        var folder = TestDataFolder.Scratch("hp-history-template");
        Directory.CreateDirectory(folder);
        var path = System.IO.Path.Combine(folder, "history.db");
        _ = new HistoryStore(path);
        return path;
    });

    /// <summary>
    /// The history at <paramref name="path"/>, as <c>new HistoryStore(path)</c> opens it; a file that does not exist yet
    /// starts as a copy of the template. Tests of creating or upgrading the schema itself keep the constructor.
    /// </summary>
    public static HistoryStore At(string path, ReplayStore? replays = null)
    {
        if (!File.Exists(path))
        {
            File.Copy(Template.Value, path);
        }

        return new HistoryStore(path) { Replays = replays };
    }
}

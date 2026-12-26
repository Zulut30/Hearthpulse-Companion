using Hearthpulse.Core.Data;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// A start joins the client's log at its last game. When that game is over and already in History with its replay, its
/// lines say nothing new: they are passed over up to the game's end instead of building the game, its replay and its
/// history row again (over a second of the log thread and tens of megabytes after a Battlegrounds game). A game still
/// being played, left, or not saved yet is read from its start as before.
/// </summary>
public sealed partial class GameSession
{
    /// <summary>The saved game whose lines are being passed over; null when lines go to the parser.</summary>
    private GameRecord? _passingOver;

    /// <summary>
    /// The saved row of the last game of the session's log, when that game needs no replaying. The log writes only the
    /// time of day: a start equal to the tick, within the session, is the same game.
    /// </summary>
    private GameRecord? SavedLastGame(string sessionDir, DateTime sessionStart)
    {
        if (PowerLogLastGame.FinishedStart(Path.Combine(sessionDir, "Power.log")) is not { } started)
        {
            return null;
        }

        try
        {
            return _history.Since(sessionStart).LastOrDefault() is { IsAbandoned: false, FromOtherTracker: false } saved
                   && saved.StartedAt.TimeOfDay == started && Replays.Contains(saved.Replay)
                ? saved
                : null;
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or FormatException)
        {
            Diag.Error("Looking up the log's last game failed", ex);
            return null;
        }
    }

    /// <summary>Whether the line belongs to the saved game being passed over; its last line ends the passing over.</summary>
    private bool PassOver(string line)
    {
        if (_passingOver is not { } saved)
        {
            return false;
        }

        if (PowerLogLastGame.IsEnd(line))
        {
            _passingOver = null;
            _decks.Played(saved.StartedAt);
            Diag.Info($"The log's last game is over and saved ({saved.Mode}, {saved.Result}): not replayed");
        }

        return true;
    }
}

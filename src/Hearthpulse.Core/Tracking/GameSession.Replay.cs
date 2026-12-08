using Hearthpulse.Core.Data;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Replay;

namespace Hearthpulse.Core.Tracking;

/// <summary>The match replay of each finished game (<c>docs/match-replay.md</c>).</summary>
public sealed partial class GameSession
{
    /// <summary>Where replays are saved: History's store (<see cref="HistoryStore.Replays"/>); tests point it at a scratch folder.</summary>
    internal ReplayStore Replays { get; set; }

    private GameRecord SaveReplay(GameRecord record, GameState game)
    {
        record = WithStoredClientValues(record);
        try
        {
            // Live recordings replace an earlier file of the same game key: the part kept when the client left a game that
            // then went on in the same log. A reconnect has another key; HistoryStore hands the left part's file over.
            return ReplayCapture.Attach(record, game, _replay, _battlegrounds, Replays,
                _constructed.LocalRank?.Text, _constructed.OpponentRank?.Text, overwrite: true);
        }
        catch (Exception ex)
        {
            Diag.Error("Saving the match replay failed", ex);
            return record;
        }
    }

    /// <summary>
    /// A Battlegrounds game replayed from the log (the app restarted or resynced) is built without what only the client
    /// gave while it was played: the lobby's minion types and the rating. Its saved row keeps them, and so must the replay
    /// file written again over the live one.
    /// </summary>
    private GameRecord WithStoredClientValues(GameRecord record)
    {
        if (!record.IsBattlegrounds || (record.Races is { Length: > 0 } && record.RatingBefore is not null && record.RatingAfter is not null))
        {
            return record;
        }

        GameRecord? stored;
        try
        {
            stored = _history.Game(record.Key);
        }
        catch (Exception ex)
        {
            Diag.Error("Reading the saved game failed", ex);
            return record;
        }

        return stored is null ? record : record with
        {
            Races = record.Races is { Length: > 0 } ? record.Races : stored.Races,
            RatingBefore = record.RatingBefore ?? stored.RatingBefore,
            RatingAfter = record.RatingAfter ?? stored.RatingAfter,
        };
    }
}

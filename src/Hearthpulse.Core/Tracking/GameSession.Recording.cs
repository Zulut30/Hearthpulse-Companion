using System.Globalization;
using System.Text.RegularExpressions;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hearthstone;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Logs;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Replay;

namespace Hearthpulse.Core.Tracking;

public sealed partial class GameSession
{
    /// <summary>
    /// The Battlegrounds game was over for us in lines read while catching up with the log (it ended before the app
    /// started). Set with <see cref="_localFinishedAt"/>, so it holds for that game only: when the place wait saves it
    /// later, on a tick, it is still a recovered game.
    /// </summary>
    private bool _finishedWhileCatchingUp;

    /// <summary>
    /// Saves a Battlegrounds game that is over for us. The client writes our final place a few milliseconds after our
    /// PLAYSTATE, so a log poll can fall between them: the game waits for the place, at most <see cref="FinalPlaceWait"/>.
    /// </summary>
    private void RecordWhenPlaceKnown(GameState game)
    {
        if (_localFinishedAt is null)
        {
            _localFinishedAt = Clock();
            _finishedWhileCatchingUp = _catchingUp;
        }

        if (_battlegrounds.FinalPlaceKnown || Clock() - _localFinishedAt >= FinalPlaceWait)
        {
            RecordIfFinished(game, force: false);
        }
    }

    /// <summary>
    /// The client has been closed for <see cref="AbandonAfter"/> without finishing the game: save it as abandoned instead
    /// of keeping it "live" until the next client start (or forever, when the app closes first).
    /// </summary>
    private void AbandonIfClientGone(DateTime now)
    {
        if (_hearthstoneRunning || _recorded || _recordedAbandoned || _parser?.Game is not { IsComplete: false } game
            || game.GameType.Length == 0)
        {
            return;
        }

        var quietSince = _hearthstoneStoppedAt > _lastPowerLinesAt ? _hearthstoneStoppedAt : _lastPowerLinesAt;
        if (now - quietSince < AbandonAfter)
        {
            return;
        }

        Diag.Info($"Hearthstone closed during a game ({game.GameType}, turn {game.Turn}) and did not come back: saving it as abandoned.");
        RecordIfFinished(game, force: true);
    }

    private void RecordIfFinished(GameState game, bool force)
    {
        if (_recorded || (!force && !_battlegrounds.LocalFinished))
        {
            return;
        }

        // A game that never reached its end is kept as abandoned (no result) when the local player had none yet; if it
        // ends after all (the client came back to the same log), the real result replaces that row.
        var abandoned = !game.IsComplete || _endingLeftGame;

        // A game watched in spectator mode is somebody else's: no row, replay, fight capture or event. Left mid-way it is
        // done with as an abandoned game, so its end, if it comes, is passed over the same way.
        if (game.IsSpectated)
        {
            if (!_recordedAbandoned)
            {
                Diag.Info($"Game watched in spectator mode ({game.GameType}): not recorded{(_catchingUp ? " (replayed)" : string.Empty)}");
            }

            if (force && abandoned) _recordedAbandoned = true;
            else _recorded = true;
            return;
        }

        var duos = game.IsDuos;
        int? before = _ratingAtGameStart is { } r ? (duos ? r.Duos : r.Solo) : null;
        var rank = _constructed.LocalRank?.Text;
        var races = _battlegrounds.MemoryRaces is { Count: > 0 } list ? string.Join(',', list) : null;
        var record = GameRecords.Build(game, _battlegrounds, _cards, _constructed.Deck, "live", before is > 0 ? before : null, null, rank, races,
            _facts, _constructed.LocalRank, abandoned, _constructed.MetaFor(game.FormatType));
        if (record is null)
        {
            if (abandoned) _recordedAbandoned = true;
            else _recorded = true;
            return;
        }

        if (record.IsAbandoned)
        {
            if (_recordedAbandoned)
            {
                return;
            }

            _recordedAbandoned = true;
        }
        else
        {
            _recorded = true;
        }

        record = SaveReplay(record, game);
        SaveCombatCaptures(record, game);
        Diag.Info($"Game {(record.IsAbandoned ? "abandoned" : "finished")}: {record.Mode}, {record.Result}, place {record.Placement}, {record.Turns} turns{(_catchingUp ? " (replayed)" : string.Empty)}");
        var saved = false;
        try
        {
            saved = _history.Add(record);
        }
        catch (Exception ex)
        {
            Diag.Error("Saving game failed", ex);
        }

        // An abandoned game has no outcome: it does not count in this session's results and is not announced.
        if (record.IsAbandoned)
        {
            _dirty = true;
            return;
        }

        // A game that ended before the app started, found while catching up with the log: announced once, when it is first
        // saved, so the uploads send it. A game saved before (a restart or a resync replaying it) is not announced again,
        // and nothing of this session (results, rating wait, last outcome) counts it.
        if (_catchingUp || (_localFinishedAt is not null && _finishedWhileCatchingUp))
        {
            if (saved)
            {
                Diag.Info($"Recovered game (ended before the app started): {record.Mode}, passed on for the uploads");
                GameFinished?.Invoke(OutcomeOf(record, recovered: true));
            }

            _dirty = true;
            return;
        }

        if (record.IsBattlegrounds)
        {
            _sessionPlacements.Add(record.Placement);
            if (before is > 0)
            {
                _awaitingRatingKey = record.Key;
                _awaitingDuos = duos;
                _awaitingRatingUntil = Clock().AddSeconds(120);
                if (_hearthstoneRunning && MemoryOn)
                {
                    _memoryPoller.Post(BuildMemoryRequest());
                    _memoryPoller.Wake();
                }
            }
        }

        if (record.Result == "Win") _sessionWins++;
        else if (record.Result == "Loss") _sessionLosses++;

        _lastOutcome = OutcomeOf(record, recovered: false);
        GameFinished?.Invoke(_lastOutcome);
        _dirty = true;
    }

    /// <summary>
    /// The log watcher found the game's logs: the games of earlier client sessions the app did not watch are imported
    /// (<see cref="LogBackfill.ImportMissed"/>) off the log thread and announced as recovered games, so the uploads send
    /// them as they send a game the catch-up finds. Once per app run.
    /// </summary>
    public void OnLogsFound(string installDir)
    {
        if (Interlocked.Exchange(ref _missedGamesLooked, 1) == 0)
        {
            ImportOffload(() => ImportMissedGames(installDir));
        }
    }

    /// <summary>Runs the import of missed games off the log thread; tests run it themselves.</summary>
    internal Action<Action> ImportOffload { get; init; } = work => Task.Run(work).Forget("Games played while the app was closed");

    private int _missedGamesLooked;

    /// <summary>Imports the missed games and announces each one saved now; what it found, for tests.</summary>
    internal IReadOnlyList<GameRecord> ImportMissedGames(string installDir)
    {
        try
        {
            var added = LogBackfill.ImportMissed(installDir, _history, _cards);
            foreach (var record in added)
            {
                Diag.Info($"Recovered game (played while the app was closed): {record.Mode}, passed on for the uploads");
                GameFinished?.Invoke(OutcomeOf(record, recovered: true));
            }

            return added;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Diag.Error("Importing games played while the app was closed failed", ex);
            return [];
        }
    }

    /// <summary>
    /// What <see cref="GameFinished"/> carries for a saved game. The hero offer and the Battlegrounds details come from the
    /// views published while the game was played: a recovered game (<see cref="GameOutcome.Recovered"/>) has neither.
    /// </summary>
    private GameOutcome OutcomeOf(GameRecord record, bool recovered)
    {
        var offered = !recovered && _offeredGeneration == _gameGeneration ? _offeredHeroes : null;
        var details = !recovered && record.IsBattlegrounds && _bgSeen is { } seen && seen.Generation == _gameGeneration
            ? new BgGameDetails(
                record.Turns > 0 ? record.Turns : seen.Last.Turn,
                record.TavernTier > 0 ? record.TavernTier : seen.Last.TechLevel,
                seen.Last.Triples,
                seen.Last.AnomalyCardId,
                // The history row's tribes, read from the client: the view's shop guess (no memory read, as on macOS)
                // is a partial list that would pass for the lobby's.
                record.Races is { Length: > 0 } races ? races.Split(',', StringSplitOptions.RemoveEmptyEntries) : [],
                seen.Board,
                seen.TrinketOffers,
                seen.Last.Trinkets,
                seen.Last.TierHistory,
                seen.Last.Combats)
            {
                Choices = seen.Last.Choices,
                Plays = seen.Last.Plays,
                // Every press only in a game seen from the hero pick: after a reconnect the presses before it are gone.
                HeroPowers = _offeredGeneration == _gameGeneration ? seen.Last.HeroPowers : null,
            }
            : null;
        return new GameOutcome(record.Mode, record.Result, record.Placement, record.RatingBefore, null, record.HeroCardId, offered)
        {
            Details = details,
            Key = record.Key,
            StartedAt = record.StartedAt,
            GameType = record.GameType,
            Format = record.Format,
            Recovered = recovered,
        };
    }
}

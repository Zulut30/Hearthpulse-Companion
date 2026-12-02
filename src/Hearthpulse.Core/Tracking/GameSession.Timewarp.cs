using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// The Timewarped tavern in the live Battlegrounds view (TASK-2026-12-02-bg-overlay-redesign K1), once the log reveals its
/// system entity: the player's own board tribe, the open offer and the pool, with the pool's numbers only.
/// </summary>
public sealed partial class GameSession
{
    private TimewarpStatsSource? _timewarpStats;

    /// <summary>The game (<see cref="_gameGeneration"/>) whose log revealed the tavern's system entity; -1 before any.</summary>
    private int _timewarpGame = -1;

    /// <summary>
    /// The board tribe of the game's last snapshot outside combat: a combat keeps it (review C1 m2), as the record of a
    /// choice keeps the board the combat started with, so tokens of the fight do not switch the panel's tribe.
    /// </summary>
    private (int Game, BgTableTribe? Table)? _timewarpTable;

    /// <summary>The own numbers behind the letters of the Timewarped tavern; the host passes it once at start-up.</summary>
    public void SetTimewarpStats(TimewarpStatsSource? source)
    {
        lock (_pipelineGate)
        {
            if (_timewarpStats is { } previous)
            {
                previous.Changed -= MarkDirty;
            }

            _timewarpStats = source;
            if (source is not null)
            {
                source.Changed += MarkDirty;
            }

            _dirty = true;
        }
    }

    // The system entity is created without a card id and shown at once (SHOW_ENTITY ... CardID=BG34_BlackMarket, real log
    // of 2026-12-02); both hooks look, so a log that names it at creation is seen too.
    public void OnEntityCreated(GameState game, Entity entity) => NoteTimewarp(entity);

    public void OnEntityRevealed(GameState game, Entity entity) => NoteTimewarp(entity);

    private void NoteTimewarp(Entity entity)
    {
        if (_timewarpGame != _gameGeneration && string.Equals(entity.CardId, BgTimewarp.TavernSource, StringComparison.Ordinal))
        {
            _timewarpGame = _gameGeneration;
        }
    }

    /// <summary>
    /// The view with its Timewarped tavern in a game that has one: the board tribe now, the open offer when the tavern
    /// offers it (in on-screen order), and the pool list, made again only for another answer or board key.
    /// </summary>
    private BattlegroundsView WithTimewarp(BattlegroundsView view, GameState game)
    {
        if (_timewarpGame != _gameGeneration)
        {
            return view;
        }

        var cards = _cards;
        var source = _timewarpStats;
        var stats = source?.Get(_gameGeneration, game.IsDuos) ?? TimewarpStats.Unanswered(OwnStatsState.NotConfigured, game.IsDuos);
        var table = view.InCombat && _timewarpTable is { } held && held.Game == _gameGeneration
            ? held.Table
            : BgTableTribe.Of(view.Board.Select(m => cards.Get(m.CardId)?.Races ?? Array.Empty<string>()).ToList());
        if (!view.InCombat)
        {
            _timewarpTable = (_gameGeneration, table);
        }

        var offer = BgTimewarp.IsTavern(view.DiscoverSourceCardId)
            ? view.DiscoverOptions.Select((o, slot) => stats.Card(o.CardId, o.Name, o.TechLevel > 0 ? o.TechLevel : cards.Get(o.CardId)?.TechLevel ?? 0, slot, table)).ToList()
            : [];
        var pool = source?.PoolOf(stats, cards, table) ?? [];
        return view with { Timewarp = new BgTimewarpView(table, offer, pool) { State = stats.State } };
    }
}

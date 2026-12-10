using System.Text.Json.Nodes;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Pool;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.GameStats;

/// <summary>
/// One finished game as a game record for Hearthpulse's own statistics (docs/game-stats.md, ADR 0011): mode, format,
/// client build, rank tier (and the Diamond 4-1 band), classes, deck code, result, the mulligan, every card played with
/// its turn and mana, every Discover-style choice, the cards that came into hand and the Excavate treasures; for
/// Battlegrounds the hero pick, lobby, tier-ups, buys, sells, picks, trinkets, quests, final board, its main tribe and
/// placement.
/// </summary>
/// <remarks>
/// Only what the local player saw during the game (ADR 0005): a Constructed replay is read without its post-game part
/// (<see cref="MatchReplay.ParseSeen"/>), so an opponent card is in the record only once the game showed it; a card back
/// it played takes the card the history row counts for it (<c>opponent_cards</c>) once an event showed that card, a shown
/// copy for each card back; one still in the secret zone at the end takes none. No name, BattleTag, account, deck name
/// or legend number: the rank is its league (plus one band inside Diamond), the rating is rounded down to 500.
/// </remarks>
public static class GameStatsRecord
{
    /// <summary>The record's version (the server's <c>v</c>).</summary>
    public const int Version = 1;

    /// <summary>Lists are cut at the server's limits (server/pool/src/events.js).</summary>
    internal const int MaxPlays = 400;

    internal const int MaxOpponentPlays = 200;

    internal const int MaxChoices = 120;

    internal const int MaxDraws = 300;

    internal const int MaxTurn = 200;

    /// <summary>
    /// Ratings at or above this are all sent as this ("10000+"): the few players up there are on Blizzard's public
    /// leaderboard (LEGAL-game-stats L-M4).
    /// </summary>
    internal const int MaxMmr = 10_000;

    /// <summary>The largest client build the server takes (<c>build</c>: an integer 1 to 99,999,999).</summary>
    internal const int MaxBuild = 99_999_999;

    /// <summary>The star level of Diamond 4 (Bronze 10 = 1, Diamond 10 = 41, Diamond 1 = 50).</summary>
    internal const int DiamondFourStarLevel = 47;

    /// <summary>The rank band of Diamond 4 to Diamond 1, HSReplay's high bucket below Legend.</summary>
    internal const string DiamondFourToOne = "d4-1";

    private static readonly HashSet<string> Treasures = Excavate.Treasures.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>The server's mode for a history mode; null for a mode that is not sent (Friendly, Practice, Mercenaries...).</summary>
    public static string? ModeOf(string mode) => mode switch
    {
        "Ranked" => "ranked",
        "Casual" => "casual",
        "Arena" => "arena",
        "Brawl" => "brawl",
        "Battlegrounds" => "bg",
        "Duos" => "duos",
        _ => null,
    };

    internal static string? FormatOf(string format) => format switch
    {
        "FT_STANDARD" => "standard",
        "FT_WILD" => "wild",
        "FT_CLASSIC" => "classic",
        "FT_TWIST" => "twist",
        _ => null,
    };

    private static string? ResultOf(string result) => result switch
    {
        "Win" => "W",
        "Loss" => "L",
        "Tie" => "T",
        _ => null,
    };

    /// <summary>The league of a stored rank ("Diamond 4" → diamond, "Legend 1,204" → legend); null without one.</summary>
    internal static string? RankTier(string? rank)
    {
        var league = rank?.Split(' ', 2)[0].ToLowerInvariant();
        return league is "bronze" or "silver" or "gold" or "platinum" or "diamond" or "legend" ? league : null;
    }

    /// <summary>
    /// The band of a Diamond rank: <see cref="DiamondFourToOne"/> for star levels 47-50 (Diamond 4 to 1), else null. Read
    /// only from the star level the client gave (none with memory reading off): the rank text is not parsed for it.
    /// </summary>
    internal static string? Band(string league, int? starLevel) =>
        league == "diamond" && starLevel is >= DiamondFourStarLevel and < RankInfo.LegendStarLevel ? DiamondFourToOne : null;

    /// <summary>The kind of a Constructed choice from its source card's mechanics.</summary>
    internal static string KindOf(IReadOnlyList<string> mechanics) =>
        mechanics.Contains("DISCOVER") ? "discover"
        : mechanics.Contains("ADAPT") ? "adapt"
        : mechanics.Contains("CHOOSE_ONE") ? "chooseone"
        : mechanics.Contains("DREDGE") ? "dredge"
        : mechanics.Contains(Excavate.Mechanic) ? "excavate"
        : "choice";

    /// <summary>
    /// The record of a finished game, or null for a game that is not sent: another mode, no result (abandoned), a
    /// Battlegrounds game outside public matchmaking (<see cref="GameRecords.IsPrivateBattlegrounds"/>), or one without
    /// its placement.
    /// </summary>
    /// <param name="game">The game's history row.</param>
    /// <param name="id">The record id (<see cref="GameStatsClient.RecordId"/>).</param>
    /// <param name="replayText">The game's replay file (constructed or battlegrounds), when it was saved.</param>
    /// <param name="pool">For Battlegrounds: the game as the stats pool gets it (hero pick, lobby, picks, fights).</param>
    /// <param name="cards">Card data: hero skins to base heroes, choice kinds, deck cards (none: left out).</param>
    /// <param name="appVersion">The app's version, x.y.z.</param>
    public static JsonObject? Build(GameRecord game, string id, string? replayText, PoolGame? pool, CardDb? cards, string? appVersion)
    {
        if (ModeOf(game.Mode) is not { } mode || ResultOf(game.Result) is not { } result || GameRecords.IsPrivateBattlegrounds(game.GameType))
        {
            return null;
        }

        var record = new JsonObject
        {
            ["id"] = id,
            ["day"] = Day(game.StartedAt),
            ["mode"] = mode,
            ["res"] = result,
            ["turns"] = Math.Clamp(game.Turns, 0, MaxTurn),
            ["secs"] = Math.Clamp((int)(game.EndedAt - game.StartedAt).TotalSeconds, 0, 6 * 3600),
        };
        if (appVersion is { Length: > 0 })
        {
            record["app"] = appVersion;
        }

        // The client build tells the server which balance patch the game belongs to; a game whose log gave none goes
        // without it.
        if (game.Build is { } build and >= 1 and <= MaxBuild)
        {
            record["build"] = build;
        }

        if (mode is "bg" or "duos")
        {
            return Battlegrounds(game, pool, replayText, cards) is { } bg ? With(record, "bg", bg) : null;
        }

        if (FormatOf(game.Format) is { } format)
        {
            record["fmt"] = format;
        }

        if (RankTier(game.Rank) is { } rank && mode == "ranked")
        {
            record["rank"] = rank;
            if (Band(rank, game.RankStarLevel) is { } band)
            {
                record["band"] = band;
            }
        }

        Put(record, "cls", game.PlayerClass);
        Put(record, "ocls", game.OpponentClass);
        Put(record, "hero", cards?.BaseHeroId(game.HeroCardId) ?? game.HeroCardId);
        Put(record, "deck", game.DeckCode);
        // The English key whatever the interface language; an old Russian label that maps to no single key goes without.
        Put(record, "oarch", ArchetypeNames.KeyOf(game.OpponentArchetype));
        if (game.WentFirst is { } first)
        {
            record["first"] = first;
        }

        if (replayText is not null && MatchReplay.ParseSeen(replayText) is { } replay)
        {
            Constructed(record, replay, DeckCards(game.DeckCode, cards), OpponentDeckPlays(game), cards);
        }

        return record;
    }

    private static JsonObject With(JsonObject record, string key, JsonNode value)
    {
        record[key] = value;
        return record;
    }

    private static void Put(JsonObject record, string key, string? value)
    {
        if (value is { Length: > 0 })
        {
            record[key] = value;
        }
    }

    /// <summary>The card ids of the deck the game was played with, or null when it is not known.</summary>
    private static HashSet<string>? DeckCards(string? code, CardDb? cards)
    {
        if (code is not { Length: > 0 } || cards is null || DeckString.TryDecode(code) is not { } deck)
        {
            return null;
        }

        return deck.Cards.Keys.Select(dbf => cards.Get(dbf)?.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The opponent's starting-deck cards it played (the row's <c>opponent_cards</c>, what
    /// <see cref="Stats.ArchetypeGuess"/> reads); null when the row has no card facts of the game, neither a mulligan nor
    /// opponent cards (Arena, Brawl, a game picked up after its mulligan with none of them).
    /// </summary>
    private static List<CardTurn>? OpponentDeckPlays(GameRecord game) =>
        game.Mulligan is null && game.OpponentCards is null ? null : [.. GameCards.Turns(game.OpponentCards)];

    /// <summary>
    /// <c>[turn, card, created]</c>: 0 for one of <paramref name="deckPlays"/> on that turn (crossed off, so a second
    /// copy needs a second one), 1 for any other card; <c>[turn, card]</c> without the deck plays.
    /// </summary>
    private static JsonArray OpponentPlay(int turn, string card, List<CardTurn>? deckPlays)
    {
        if (deckPlays is null)
        {
            return new JsonArray(Turn(turn), card);
        }

        var at = deckPlays.FindIndex(p => p.Turn == turn && p.CardId == card);
        if (at >= 0)
        {
            deckPlays.RemoveAt(at);
        }

        return new JsonArray(Turn(turn), card, at >= 0 ? 0 : 1);
    }

    /// <summary>
    /// Each card back the opponent played (a Secret, an objective) takes, at its place and turn, a history-row deck play of
    /// that turn the face-up plays left and an event line showed face up later (a Secret gone off, an objective ended): a
    /// card goes to no more card backs than the copies of it the event lines showed, and to none still in the secret
    /// zone at the end.
    /// </summary>
    private static void NameCardBacks(JsonArray opponent, List<(int At, int Turn, int Ref)> backs, List<CardTurn>? deckPlays, MatchReplay replay)
    {
        if (deckPlays is null || backs.Count == 0)
        {
            return;
        }

        // The row counts a card's use on the table (a location, a minion's ability) as a play too: a card played or used
        // face up, one put on the table from the deck too, is never a card back.
        var used = replay.Frames.Select(f => f.Action).Where(a => a is { Kind: ReplayActionKind.Use, Player: ReplayPlayer.Opponent }).Select(a => a.CardId).OfType<string>();
        var faceUp = opponent.Select(row => row!.AsArray()[1]!.GetValue<string>()).Concat(used).ToHashSet(StringComparer.Ordinal);
        var copies = new Dictionary<string, int>(replay.OpponentShown, StringComparer.Ordinal);
        // A card back still in the secret zone at the end was never shown, whatever the log named where it stands.
        var inZoneAtEnd = replay.Frames[^1].Opponent.Secrets.Select(s => s.Id).ToHashSet();
        var named = new List<(int At, JsonArray Row)>();
        foreach (var (at, turn, _) in backs.Where(b => !inZoneAtEnd.Contains(b.Ref)))
        {
            var left = deckPlays.FindIndex(p => p.Turn == turn && copies.GetValueOrDefault(p.CardId) > 0 && !faceUp.Contains(p.CardId));
            if (left >= 0)
            {
                var card = deckPlays[left].CardId;
                copies[card]--;
                named.Add((at, new JsonArray(Turn(turn), card, 0)));
                deckPlays.RemoveAt(left);
            }
        }

        // From the last, so the places of the earlier ones hold.
        for (var i = named.Count - 1; i >= 0; i--)
        {
            opponent.Insert(named[i].At, named[i].Row);
        }

        while (opponent.Count > MaxOpponentPlays)
        {
            opponent.RemoveAt(opponent.Count - 1);
        }
    }

    private static void Constructed(JsonObject record, MatchReplay replay, HashSet<string>? deck, List<CardTurn>? opponentDeck, CardDb? cards)
    {
        if (replay.Mulligan is { Offered.Count: > 0 } m)
        {
            record["mull"] = new JsonObject
            {
                ["o"] = Cards(m.Offered.Where(NotCoin)),
                ["k"] = Cards(m.Kept.Where(NotCoin)),
                ["r"] = Cards(m.Replaced.Where(NotCoin)),
                ["n"] = Cards(m.Received.Where(NotCoin)),
            };
        }

        // 1 = not in the deck list (created during the game); 0 = a deck card, or the deck is not known.
        int Generated(string card) => deck is not null && !deck.Contains(card) ? 1 : 0;

        var plays = new JsonArray();
        var opponent = new JsonArray();
        var backs = new List<(int At, int Turn, int Ref)>();
        for (var i = 1; i < replay.Frames.Count && plays.Count < MaxPlays; i++)
        {
            var frame = replay.Frames[i];
            if (frame.Action is { Kind: ReplayActionKind.Play, CardId: null, Player: ReplayPlayer.Opponent, ActorRef: { } back } && !frame.Mulligan)
            {
                backs.Add((opponent.Count, frame.PlayerTurn, back));
                continue;
            }

            if (frame.Action is not { Kind: ReplayActionKind.Play, CardId: { } card } action || frame.Mulligan)
            {
                continue;
            }

            if (action.Player == ReplayPlayer.Local)
            {
                var mana = Math.Clamp(frame.Local.ManaUsed - replay.Frames[i - 1].Local.ManaUsed, 0, 30);
                plays.Add(new JsonArray(Turn(frame.PlayerTurn), card, mana, Generated(card)));
            }
            else if (action.Player == ReplayPlayer.Opponent && opponent.Count < MaxOpponentPlays)
            {
                opponent.Add(OpponentPlay(frame.PlayerTurn, card, opponentDeck));
            }
        }

        NameCardBacks(opponent, backs, opponentDeck, replay);
        record["plays"] = plays;
        record["oplays"] = opponent;

        var choices = new JsonArray();
        foreach (var frame in replay.Frames)
        {
            var choice = frame.Action;
            if (choices.Count >= MaxChoices || choice.Kind != ReplayActionKind.Choice || choice.Player != ReplayPlayer.Local
                || choice.Options.Count < 2 || choice.Picked.Count == 0 || !choice.Picked.All(choice.Options.Contains))
            {
                continue;
            }

            var turn = frame.PlayerTurn;
            var kind = choice.CardId is { } source && cards?.Get(source) is { } sourceCard ? KindOf(sourceCard.Mechanics) : "choice";
            choices.Add(new JsonArray(Turn(turn), kind, choice.CardId, Cards(choice.Options.Take(8)), Cards(choice.Picked.Take(4))));
        }

        record["choices"] = choices;

        var draws = new JsonArray();
        var excavated = new JsonArray();
        foreach (var (card, turn) in replay.LocalHandEntries.Take(MaxDraws))
        {
            draws.Add(new JsonArray(Turn(turn), card, Generated(card)));
            if (Treasures.Contains(card))
            {
                excavated.Add(new JsonArray(Turn(turn), card));
            }
        }

        record["draws"] = draws;
        record["exc"] = excavated;
    }

    private static int Turn(int turn) => Math.Clamp(turn, 0, MaxTurn);

    /// <summary>The Coin is in the second player's opening hand but is not a mulligan card.</summary>
    private static bool NotCoin(string card) => card != "GAME_005" && !card.Contains("_COIN", StringComparison.Ordinal);

    private static JsonArray Cards(IEnumerable<string> cards) => new(cards.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray());

    /// <summary>
    /// A Battlegrounds game's choices as the record keeps them: [turn, kind, source, offered, picked] as the shared game
    /// has them, then the main tribe of the player's board when the choice opened, [tribe, n, size], when the board had
    /// minions (TASK-2026-12-02-bg-overlay-redesign K2). Only the record carries it: /v1/games keeps five elements.
    /// </summary>
    private static JsonArray Choices(IEnumerable<BgChoice> choices) => new(choices.Select(c =>
    {
        var row = new JsonArray(c.Turn, c.Kind, c.Source, Cards(c.Offered), Cards(c.Picked));
        if (c.Table is { } table)
        {
            row.Add(new JsonArray(table.Tribe, table.Count, table.Size));
        }

        return (JsonNode?)row;
    }).ToArray());

    private static JsonObject? Battlegrounds(GameRecord game, PoolGame? pool, string? replayText, CardDb? cards)
    {
        if (game.Placement is < 1 or > 8)
        {
            return null;
        }

        var bg = new JsonObject { ["placement"] = game.Placement };
        if (game.RatingBefore is { } rating and > 0)
        {
            bg["mmr"] = Math.Min(rating, MaxMmr) / 500 * 500;
        }

        if (pool is not null)
        {
            var row = PoolClient.Row(pool);
            bg["picked"] = pool.Picked;
            bg["offered"] = Cards(pool.Offered);
            // comp: the main tribe of the final board (PoolDetails.MainTribe) or MIXED; only for a game watched live,
            // since a recovered one has no pool view.
            foreach (var key in new[] { "anomaly", "tier", "triples", "comp", "board", "trinkets", "tierups", "combats", "choices", "plays" })
            {
                if (row.TryGetValue(key, out var value) && value is not null)
                {
                    bg[key] = System.Text.Json.JsonSerializer.SerializeToNode(value);
                }
            }

            if (pool.Details is { } d)
            {
                bg["choices"] = Choices(d.Choices);
                // Only the lobby's tribes read from the client; none read leaves the field out (unknown, not "no tribes").
                if (d.Tribes.Count > 0)
                {
                    bg["tribes"] = Cards(d.Tribes);
                }

                bg["quests"] = Cards(d.Choices.Where(c => c.Kind == "quest").SelectMany(c => c.Picked).Distinct(StringComparer.Ordinal).Take(8));
                // hp: the hero power presses of a game seen from the hero pick ([] without one); none for any other.
                if (d.HeroPowers is { } presses)
                {
                    bg["hp"] = new JsonArray(presses.Take(PoolDetails.MaxHeroPowers).Select(p => (JsonNode?)new JsonArray(Turn(p.Turn), p.CardId)).ToArray());
                }
            }
        }
        else
        {
            // Without the live game (no pool view): what the history row has.
            if (game.HeroCardId is { Length: > 0 } hero)
            {
                bg["picked"] = cards?.BaseHeroId(hero) ?? hero;
            }

            if (game.AnomalyCardId is { Length: > 0 } anomaly)
            {
                bg["anomaly"] = anomaly;
            }

            if (game.Races is { Length: > 0 } races)
            {
                bg["tribes"] = Cards(races.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(8));
            }

            if (game.TavernTier is >= 1 and <= 7)
            {
                bg["tier"] = game.TavernTier;
            }
        }

        if (replayText is not null && BattlegroundsMatchReplay.Parse(replayText) is { } replay)
        {
            var buys = new JsonArray();
            var sells = new JsonArray();
            foreach (var frame in replay.Frames)
            {
                if (frame.Actor?.CardId is not { Length: > 0 } card)
                {
                    continue;
                }

                if (frame.Kind == MatchStepKind.Buy && buys.Count < 300)
                {
                    buys.Add(new JsonArray(Turn(frame.Turn), card));
                }
                else if (frame.Kind == MatchStepKind.Sell && sells.Count < 300)
                {
                    sells.Add(new JsonArray(Turn(frame.Turn), card));
                }
            }

            bg["buys"] = buys;
            bg["sells"] = sells;
        }

        return bg;
    }

    /// <summary>The day number the server stores (days since 1970-01-01, UTC).</summary>
    internal static int Day(DateTime startedAt) => (int)(startedAt.ToUniversalTime().Date - DateTime.UnixEpoch).TotalDays;
}

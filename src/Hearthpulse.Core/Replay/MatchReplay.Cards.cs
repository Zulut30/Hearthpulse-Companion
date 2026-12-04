using System.Globalization;

namespace Hearthpulse.Core.Replay;

public sealed partial class MatchReplay
{
    /// <summary>Builds the cards and boards a frame shows from the tracked card states.</summary>
    private sealed partial class Folder
    {
        private ReplayBoard Board(ReplayPlayer player)
        {
            // In the order the cards were first seen: the order of the whole list walked before, except that a slot an
            // X line freed was reused by the next new card (it came early, now it comes last).
            var mine = reference
                ? _cards.Values.Where(c => c.Player == player).ToList()
                : _shown.Values.Where(c => c.Player == player).OrderBy(c => c.Order).ToList();
            var tags = _players[player == ReplayPlayer.Local ? 0 : 1];
            return new ReplayBoard
            {
                Hero = mine.Where(c => c is { Zone: "PLAY", Type: "HERO" }).Select(ToCard).LastOrDefault(),
                HeroPower = mine.Where(c => c is { Zone: "PLAY", Type: "HERO_POWER" }).Select(ToCard).LastOrDefault(),
                Weapon = mine.Where(c => c is { Zone: "PLAY", Type: "WEAPON" }).Select(ToCard).LastOrDefault(),
                Minions = mine.Where(c => c is { Zone: "PLAY", Type: "MINION" or "LOCATION" }).OrderBy(c => c.Position).ThenBy(c => c.Id).Select(ToCard).ToList(),
                Hand = mine.Where(c => c.Zone == "HAND").OrderBy(c => c.Position).ThenBy(c => c.Id).Select(ToCard).ToList(),
                Secrets = mine.Where(c => c.Zone == "SECRET").OrderBy(c => c.Id).Select(ToCard).ToList(),
                DeckCount = _decks[player == ReplayPlayer.Local ? 0 : 1],
                Mana = Tag(tags, "RESOURCES") + Tag(tags, "TEMP_RESOURCES"),
                ManaUsed = Tag(tags, "RESOURCES_USED"),
                OverloadLocked = Tag(tags, "OVERLOAD_LOCKED"),
            };
        }

        /// <summary>A card's id: face up, else what the log revealed by the end of the game, else null.</summary>
        private string? IdOf(CardState? card) => card is null ? null : card.CardId ?? RevealOf(card)?.CardId;

        private ReplayReveal? RevealOf(CardState card) =>
            card.CardId is null && _entities.TryGetValue(card.Id, out var entity) ? _reveals.GetValueOrDefault(entity) : null;

        /// <summary>The card as a frame shows it, made again only after the card changed: frames share it (memory of a long game).</summary>
        private ReplayCard ToCard(CardState c) => reference ? NewCard(c) : c.View ??= NewCard(c);

        private ReplayCard NewCard(CardState c)
        {
            var health = Tag(c.Tags, "HEALTH");
            if (c.Type == "WEAPON" && health == 0)
            {
                health = Tag(c.Tags, "DURABILITY");
            }

            var damage = Tag(c.Tags, "DAMAGE");
            return new ReplayCard(c.Id, c.Player, c.Zone, c.Position, c.CardId, c.Type)
            {
                Attack = Tag(c.Tags, "ATK"),
                Health = health - damage,
                Damaged = damage > 0,
                Armor = Tag(c.Tags, "ARMOR"),
                Cost = Tag(c.Tags, "COST"),
                Golden = Tag(c.Tags, "PREMIUM") > 0,
                Keywords = KeywordTags.Where(k => Tag(c.Tags, k) > 0).ToList(),
                Origin = c.Tags.GetValueOrDefault("ORIGIN"),
                EnteredTurn = Math.Max(0, c.EnteredTurn),
                Reveal = RevealOf(c),
            };
        }

        private CardState? Card(string token) =>
            token != "-" && int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? _cards.GetValueOrDefault(id) : null;

        private static IReadOnlyList<ShownCard> Shown(List<(string Card, int Turn)> cards) =>
            cards.GroupBy(c => c.Card, StringComparer.Ordinal)
                .Select(g => new ShownCard(g.Key, g.Min(c => c.Turn), g.Count()))
                .OrderBy(c => c.Turn).ThenBy(c => c.CardId, StringComparer.Ordinal)
                .ToList();

        private static IReadOnlyList<string> Ids(string token) =>
            token == "-" ? [] : token.Split(',', StringSplitOptions.RemoveEmptyEntries);

        private static ReplayPlayer? Side(string token) => token switch
        {
            "L" => ReplayPlayer.Local,
            "O" => ReplayPlayer.Opponent,
            _ => null,
        };

        private static int Int(string token) => int.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static int Tag(Dictionary<string, string> tags, string tag) =>
            tags.TryGetValue(tag, out var value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }

    private sealed class CardState(int id)
    {
        public int Id { get; } = id;

        public ReplayPlayer Player { get; set; }

        public string Zone { get; set; } = string.Empty;

        public int Position { get; set; }

        public string? CardId { get; set; }

        public string Type { get; set; } = "-";

        public int EnteredTurn { get; set; } = -1;

        public Dictionary<string, string> Tags { get; } = new(StringComparer.Ordinal);

        /// <summary>When the card was first seen: the order the frame's lists had.</summary>
        public int Order { get; init; }

        /// <summary>The card's last <see cref="ReplayCard"/>, until the card changes.</summary>
        public ReplayCard? View { get; set; }
    }
}

using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Stats;

/// <summary>
/// The deck played most in a period: an archetype (its English HSGuru key, as games save it) or a deck name the player
/// gave. <paramref name="Name"/> is the shown deck name (<see cref="DeckName.Display"/>) for a named deck, null for an
/// archetype.
/// </summary>
public sealed record FavouriteDeck(string? Name, string? Archetype, string PlayerClass, int Games);

/// <summary>Picks <see cref="FavouriteDeck"/> for the year in review and the Wrapped page.</summary>
public static class FavouriteDecks
{
    // Class names in every interface language: the client names a new deck in its own.
    private static readonly Lazy<HashSet<string>> ClassNames = new(() =>
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var language in Loc.Languages)
        {
            foreach (var (key, value) in Loc.Table(language))
            {
                if (key.StartsWith("Core.Class.", StringComparison.Ordinal) && key != "Core.Class.NEUTRAL")
                {
                    names.Add(value);
                }
            }
        }

        return names;
    });

    /// <param name="games">Games with a deck (outside Battlegrounds and Mercenaries).</param>
    /// <param name="archetypeOf">The archetype key of a game that saved none (an older row), or null for none.</param>
    /// <param name="byArchetype">False counts by deck name only, as the Wrapped page shows a deck.</param>
    public static FavouriteDeck? Of(IEnumerable<GameRecord> games, Func<GameRecord, string?>? archetypeOf = null, bool byArchetype = true)
    {
        ArgumentNullException.ThrowIfNull(games);

        // A game counts toward its archetype when it is known: versions of one deck ("Квест2", "Квест3") are one deck
        // there. Without one it counts toward its name, unless Hearthstone named the deck after its class ("Воин",
        // "Mage2"): that only repeats the favourite class.
        return games
            .Select(g => (Game: g, Archetype: byArchetype ? ArchetypeOf(g, archetypeOf) : null))
            .Where(x => x.Archetype is not null || (!string.IsNullOrWhiteSpace(x.Game.DeckName) && !IsClassDefault(x.Game.DeckName)))
            .GroupBy(x => (Archetype: x.Archetype, Name: x.Archetype is null ? x.Game.DeckName!.Trim() : null, x.Game.PlayerClass))
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.Archetype is null ? 1 : 0)
            .ThenBy(g => g.Key.Archetype ?? g.Key.Name, StringComparer.Ordinal)
            .Select(g => new FavouriteDeck(g.Key.Name is { } name ? DeckName.Display(name) : null, g.Key.Archetype, g.Key.PlayerClass, g.Count()))
            .FirstOrDefault();
    }

    /// <summary>
    /// True for a name Hearthstone gives a new deck: the class name in English or Russian, numbered from the second deck
    /// of a class ("Mage2", "Рыцарь смерти3"), and the English client's "Custom Mage".
    /// </summary>
    public static bool IsClassDefault(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var bare = name.Trim().TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd();
        if (bare.StartsWith("Custom ", StringComparison.OrdinalIgnoreCase))
        {
            bare = bare["Custom ".Length..].Trim();
        }

        return bare.Length > 0 && ClassNames.Value.Contains(bare);
    }

    private static string? ArchetypeOf(GameRecord game, Func<GameRecord, string?>? archetypeOf) =>
        game.DeckArchetype is { Length: > 0 } saved ? saved.Trim()
        : archetypeOf?.Invoke(game) is { Length: > 0 } found ? found
        : null;
}

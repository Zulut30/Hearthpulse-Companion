using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>
/// The words of a strategy's title (docs/bg-meta-sources.md section 4). The source writes its titles in Russian but names
/// cards in English ("Драконы - Nether Drake", "Мурлоки - Tidecaller"): those become the card's name in the card data's
/// language, and the abbreviations a title uses ("APM") are named for their explanation.
/// </summary>
public static partial class BgStrategyNames
{
    /// <summary>The abbreviations a title may use; each has the interface text <c>Overlay.Strategies.Term.&lt;key&gt;</c>.</summary>
    public static readonly IReadOnlyList<string> Terms = ["APM"];

    private static readonly ConditionalWeakTable<CardDb, Index> Indexes = new();

    /// <summary>
    /// <paramref name="title"/> with every English card name in it in the language of <paramref name="cards"/>: a whole
    /// name of a Battlegrounds card (hsbg.cards), or a part of the name of exactly one of the strategy's own cards
    /// ("Tidecaller" of Shamanic Tidecaller). Abbreviations stay. As it is in English card data or without the supplement.
    /// </summary>
    public static string Localize(string title, IEnumerable<string> cardIds, CardDb cards)
    {
        if (cards.Locale.StartsWith("en", StringComparison.OrdinalIgnoreCase) || cards.BgCards.Count == 0 || !LatinRun().IsMatch(title))
        {
            return title;
        }

        var ids = cardIds.Distinct(StringComparer.Ordinal).ToList();
        var index = Indexes.GetValue(cards, Build);
        var key = title + "\n" + string.Join(',', ids);
        if (!index.Titles.TryGetValue(key, out var local))
        {
            local = LatinRun().Replace(title, m => Translate(m.Value, ids, index, cards));
            index.Titles.TryAdd(key, local);
        }

        return local;
    }

    /// <summary>The abbreviations of <see cref="Terms"/> that <paramref name="title"/> uses, in that order.</summary>
    public static IReadOnlyList<string> TermsIn(string title) =>
        [.. Terms.Where(t => ContainsWords(title, t))];

    private static string Translate(string run, IReadOnlyList<string> ids, Index index, CardDb cards)
    {
        if (index.Names.TryGetValue(run, out var whole))
        {
            return whole;
        }

        var owners = ids
            .Where(id => cards.BgCards.Get(id)?.Name is { Length: > 0 } english && ContainsWords(english, run))
            .ToList();
        return owners.Count == 1 && cards.Get(owners[0])?.Name is { Length: > 0 } local && !ContainsWords(local, run) ? local : run;
    }

    /// <summary>True when <paramref name="part"/> is whole words of <paramref name="name"/>.</summary>
    private static bool ContainsWords(string name, string part)
    {
        for (var at = name.IndexOf(part, StringComparison.OrdinalIgnoreCase); at >= 0; at = name.IndexOf(part, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + part.Length;
            if ((at == 0 || !char.IsLetterOrDigit(name[at - 1])) && (end == name.Length || !char.IsLetterOrDigit(name[end])))
            {
                return true;
            }
        }

        return false;
    }

    private static Index Build(CardDb cards)
    {
        // A pool card's name wins over a token's of the same name.
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards.BgCards.Cards.Where(c => (c.IsMinion || c.IsSpell) && !c.IsHero && !c.IsHeroSkin).OrderByDescending(c => c.IsPoolCard))
        {
            if (card.Name.Length > 0 && cards.Get(card.ExternalId)?.Name is { Length: > 0 } local && !string.Equals(local, card.Name, StringComparison.Ordinal))
            {
                names.TryAdd(card.Name, local);
            }
        }

        return new Index(names);
    }

    // Latin words joined by spaces or hyphens ("Nether Drake", "Murk-Eye"); an abbreviation of two to four capitals
    // ("APM") starts no run, so "APM Evoker" leaves "APM" and looks up "Evoker".
    [GeneratedRegex(@"(?<![\p{L}\d])(?![A-Z]{2,4}(?![\p{L}\d]))[A-Za-z][A-Za-z']*(?:[ -](?![A-Z]{2,4}(?![\p{L}\d]))[A-Za-z][A-Za-z']*)*(?![\p{L}\d])", RegexOptions.CultureInvariant)]
    private static partial Regex LatinRun();

    private sealed class Index(Dictionary<string, string> names)
    {
        public Dictionary<string, string> Names { get; } = names;

        public ConcurrentDictionary<string, string> Titles { get; } = new(StringComparer.Ordinal);
    }
}

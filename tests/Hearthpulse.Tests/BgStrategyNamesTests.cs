using System.Text;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests;

/// <summary>
/// The words of a strategy's title (<see cref="BgStrategyNames"/>): the English card names the source writes become the
/// card data's names, a part of one of the strategy's own cards too, and the abbreviations stay and are found.
/// </summary>
public sealed class BgStrategyNamesTests
{
    private static readonly (string Id, string English, string Russian, string Type)[] Known =
    [
        ("BG24_003", "Nether Drake", "Дракон Пустоты", "minion"),
        ("BG37_311", "Dragonstorm", "Драконья буря", "spell"),
        ("BG99_TIDE", "Shamanic Tidecaller", "Шаманка прилива", "minion"),
        ("BG99_MAGE", "Magicfin Apprentice", "Ученик чародеплава", "minion"),
        ("BG99_MYCO", "Magicfin Mycologist", "Миколог чародеплав", "minion"),
        ("BG99_EVOK", "Twilight Evoker", "Сумеречный призыватель", "minion"),
    ];

    private static CardDb Cards(string locale)
    {
        var cards = "[" + string.Join(',', Known.Select((c, i) =>
            $$"""{ "id": "{{c.Id}}", "dbfId": {{i + 1}}, "name": "{{(locale == "ruRU" ? c.Russian : c.English)}}", "type": "{{c.Type.ToUpperInvariant()}}", "techLevel": 3, "isBattlegroundsPoolMinion": {{(c.Type == "minion" ? "true" : "false")}} }""")) + "]";
        var supplement = "[" + string.Join(',', Known.Select((c, i) =>
            $$"""{ "id": {{i + 1}}, "externalId": "{{c.Id}}", "name": "{{c.English}}", "cardType": "{{c.Type}}", "tier": 3, "categories": ["tavern"] }""")) + "]";
        return CardDb.Parse(locale, new MemoryStream(Encoding.UTF8.GetBytes(cards)), BgCardDb.Parse(new MemoryStream(Encoding.UTF8.GetBytes(supplement))));
    }

    [Theory]
    [InlineData("Драконы - Nether Drake", new string[0], "Драконы - Дракон Пустоты")]
    [InlineData("Драконы - Dragonstorm", new string[0], "Драконы - Драконья буря")]
    // A part of the name of exactly one of its own cards: the whole card.
    [InlineData("Мурлоки - Tidecaller", new[] { "BG99_TIDE", "BG99_MAGE" }, "Мурлоки - Шаманка прилива")]
    [InlineData("Драконы - APM Evoker", new[] { "BG99_EVOK" }, "Драконы - APM Сумеречный призыватель")]
    // Two of its cards share the part, or no card of its own has it: as written.
    [InlineData("Мурлоки - Magicfin", new[] { "BG99_MAGE", "BG99_MYCO" }, "Мурлоки - Magicfin")]
    [InlineData("Мурлоки - Tidecaller", new string[0], "Мурлоки - Tidecaller")]
    [InlineData("Пираты - APM-вознаграждения", new string[0], "Пираты - APM-вознаграждения")]
    [InlineData("Механизмы - Божественный щит", new string[0], "Механизмы - Божественный щит")]
    public void English_card_names_in_a_title_become_the_card_datas_names(string title, string[] cardIds, string expected) =>
        Assert.Equal(expected, BgStrategyNames.Localize(title, cardIds, Cards("ruRU")));

    [Fact]
    public void English_card_data_and_card_data_without_the_supplement_leave_the_title_as_it_is()
    {
        Assert.Equal("Драконы - Nether Drake", BgStrategyNames.Localize("Драконы - Nether Drake", [], Cards("enUS")));
        Assert.Equal("Драконы - Nether Drake", BgStrategyNames.Localize("Драконы - Nether Drake", [], CardDb.Empty));
    }

    [Theory]
    [InlineData("Пираты - APM-вознаграждения", true)]
    [InlineData("Драконы - APM Evoker", true)]
    [InlineData("Механизмы - Божественный щит", false)]
    [InlineData("Grapmonk", false)]
    public void A_title_names_the_abbreviations_it_uses(string title, bool apm) =>
        Assert.Equal(apm ? new[] { "APM" } : [], BgStrategyNames.TermsIn(title));
}

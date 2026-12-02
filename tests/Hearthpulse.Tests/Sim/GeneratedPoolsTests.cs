using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Secrets;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// The generated minion pools against the card data of the patch they name (Fixtures/BgPools: cards of HearthstoneJSON
/// 258741, patch 37.2). Battlegrounds stats change server-side without a client build: the pools were once left at
/// 37.0.0.255130 stats (Eudora 8/3, The Last One Standing 15/15) and without Rot Hide Gnoll. HearthstoneJSON 258741 gives
/// the season's Resilient minions no RESILIENT mechanic, so the generators read it from the text (bgdata.printed_resilient).
/// </summary>
public sealed class GeneratedPoolsTests
{
    private static readonly Lazy<CardDb> Cards = new(() =>
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "BgPools", "cards-258741.json"));
        return CardDb.Parse("enUS", stream);
    });

    private static readonly Dictionary<string, Tribe> Tribes = new(StringComparer.Ordinal)
    {
        ["BEAST"] = Tribe.Beast, ["DEMON"] = Tribe.Demon, ["DRAGON"] = Tribe.Dragon, ["ELEMENTAL"] = Tribe.Elemental,
        ["MECHANICAL"] = Tribe.Mech, ["MURLOC"] = Tribe.Murloc, ["NAGA"] = Tribe.Naga, ["PIRATE"] = Tribe.Pirate,
        ["QUILBOAR"] = Tribe.Quilboar, ["UNDEAD"] = Tribe.Undead, ["ABERRATION"] = Tribe.Aberration, ["ALL"] = Tribe.All,
    };

    [Fact]
    public void Every_pool_names_the_patch_of_the_relevance_table()
    {
        Assert.Equal("37.2.0.258741", CombatRelevance.Patch);
        Assert.Equal(GhastcoilerPool.Patch, CombatRelevance.Patch);
        Assert.Equal(UndeadPool.Patch, CombatRelevance.Patch);
        Assert.Equal(PiratePool.Patch, CombatRelevance.Patch);
        Assert.Equal(BattlecryPool.Patch, CombatRelevance.Patch);
        Assert.Equal(MinionPool.Patch, CombatRelevance.Patch);
    }

    [Theory]
    [InlineData("BG27_016")] // Champion of Sargeras: 12/12 (8/8 in 37.0.0.255130)
    [InlineData("BG28_300")] // Harmless Bonehead
    [InlineData("BG25_022")] // Scarlet Skull
    [InlineData("BG26_800")] // Manasaber: back in the pool at 37.2
    [InlineData("BG37_051")] // Underrot Infestor: new at 37.2
    public void Ghastcoiler_pool_prints_the_card_data(string cardId) =>
        AssertPrinted(GhastcoilerPool.Minions, cardId);

    [Theory]
    [InlineData("BG34_320")] // The Last One Standing: 10/10 (15/15)
    [InlineData("BG25_013")] // Rot Hide Gnoll
    [InlineData("BG28_300")] // Harmless Bonehead
    [InlineData("BG25_022")] // Scarlet Skull
    [InlineData("BG37_042")] // Crypt Crawler: new at 37.2
    [InlineData("BG30_124")] // Thundering Abomination: back in the pool at 37.2
    public void Undead_pool_prints_the_card_data(string cardId) =>
        AssertPrinted(UndeadPool.Minions, cardId);

    [Theory]
    [InlineData("BG37_238")] // Cut-rate Crewman: new at 37.2, Taunt
    [InlineData("BG34_320")] // The Last One Standing: all types
    public void Pirate_pool_prints_the_card_data(string cardId) =>
        AssertPrinted(PiratePool.Minions, cardId);

    [Theory]
    [InlineData("BG37_005")] // Hardy Felhound: "Resilient"
    [InlineData("BG37_006")] // Nonchalant Napper: "Resilient / Whenever this is attacked..."
    [InlineData("BG37_008")] // Imp-erial: "Taunt, Resilient / Mission: ..."
    public void Printed_Resilient_reaches_the_pool_as_a_keyword(string cardId)
    {
        var card = Cards.Value.Get(cardId);
        Assert.NotNull(card);
        Assert.DoesNotContain("RESILIENT", card.Mechanics);
        Assert.True(Traits.PrintsResilient(cardId));
        var entry = AssertPrinted(MinionPool.Minions, cardId);
        Assert.True(entry.Resilient);
    }

    [Fact]
    public void A_pool_minion_without_a_deathrattle_or_undead_type_is_in_neither_pool()
    {
        // Hardy Felhound: a Demon with Resilient only.
        Assert.True(Cards.Value.Get("BG37_005") is { IsBattlegroundsPoolMinion: true });
        Assert.Equal(-1, GhastcoilerPool.IndexOf("BG37_005"));
        Assert.Equal(-1, UndeadPool.IndexOf("BG37_005"));
    }

    [Fact]
    public void A_minion_that_left_the_pool_is_in_no_pool()
    {
        // Sacrificial Wrathguard: a Deathrattle Demon of 37.0, out of the pool at 37.2.
        Assert.True(Cards.Value.Get("BG36_362") is { IsBattlegroundsPoolMinion: false });
        Assert.Equal(-1, GhastcoilerPool.IndexOf("BG36_362"));
        Assert.DoesNotContain(MinionPool.Minions, m => m.CardId == "BG36_362");
    }

    private static SimMinion AssertPrinted(IReadOnlyList<SimMinion> pool, string cardId)
    {
        var card = Cards.Value.Get(cardId);
        Assert.NotNull(card);
        Assert.True(card.IsBattlegroundsPoolMinion, cardId);
        var entry = Assert.Single(pool, m => m.CardId == cardId);
        var tribes = card.Races.Aggregate(Tribe.None, (all, race) => all | Tribes[race]);
        var keywords = Traits.KeywordsFromMechanics(card.Mechanics) | (Traits.PrintsResilient(cardId) ? Keyword.Resilient : Keyword.None);
        Assert.Equal((card.Attack, card.Health, card.TechLevel, tribes, keywords),
            (entry.Attack, entry.Health, entry.TechLevel, entry.Tribes, entry.Keywords));
        Assert.False(entry.Golden);
        return entry;
    }
}

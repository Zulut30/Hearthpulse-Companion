using System.Text.Json;
using Hearthpulse.Core.Constructed;

namespace Hearthpulse.Tests;

/// <summary>
/// Constructed archetypes take hearthpulse.net's tiers by the Wilson bound, pinned on what the site showed on
/// 2026-12-04 (<c>Fixtures/Meta/site-meta-tiers.json</c>); the card and deck pages show those tiers.
/// </summary>
public sealed class SiteTierParityTests
{
    [Fact]
    public void Constructed_archetypes_take_the_sites_tiers_by_the_wilson_bound()
    {
        var (items, tiers) = MetaFixture();

        var mine = MetaTiers.Letters.ToDictionary(t => t, t => items
            .Where(i => MetaTiers.Of(i.WinRate, i.Games) == t)
            .OrderByDescending(i => MetaTiers.Bound(i.WinRate, i.Games))
            .Select(i => i.Name)
            .ToList());

        foreach (var letter in MetaTiers.Letters)
        {
            Assert.Equal(tiers[letter], mine[letter]);
        }

        // The raw win rate would put eight more archetypes into S: the bound is what differs from the old tiers.
        Assert.Equal(19, items.Count(i => MetaTiers.Of(i.WinRate) == "S"));
        Assert.Equal(11, tiers["S"].Count);
        Assert.Null(MetaTiers.Of(0.6, 0));
    }

    [Fact]
    public void Every_archetype_of_the_sites_slice_has_a_class_even_without_lists()
    {
        // An archetype without a class is left out of the tier list (ApiConstructedMeta): the name alone must give one,
        // so the app shows all 67 archetypes the site shows even when the lists' catalogue misses some.
        var (items, _) = MetaFixture();
        Assert.Empty(items.Where(i => ArchetypeNames.ClassOf(i.Name) is null).Select(i => i.Name));
    }

    private static (List<(string Name, double WinRate, double Share, int Games)> Items, Dictionary<string, List<string>> Tiers) MetaFixture()
    {
        using var doc = Fixture("Meta", "site-meta-tiers.json");
        var items = doc.RootElement.GetProperty("items").EnumerateArray().Select(e => (
            e.GetProperty("archetype").GetString()!,
            e.GetProperty("winrate").GetDouble() / 100,
            e.GetProperty("popularity").GetDouble() / 100,
            e.GetProperty("games").GetInt32())).ToList();
        var tiers = doc.RootElement.GetProperty("tiers").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(a => a.GetString()!).ToList());
        return (items, tiers);
    }

    private static JsonDocument Fixture(string folder, string name) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", folder, name)));
}

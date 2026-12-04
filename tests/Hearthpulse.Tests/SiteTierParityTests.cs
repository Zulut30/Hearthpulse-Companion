using System.Text.Json;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds.Site;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The tier lists put their entries where hearthpulse.net does, pinned on what the site showed on 2026-12-04
/// (<c>Fixtures/BgSite/site-heroes-order.json</c>, <c>Fixtures/Meta/site-meta-tiers.json</c>): Battlegrounds heroes and
/// trinkets in the site's order inside the service's tiers, Constructed archetypes in the site's tiers by the Wilson
/// bound, and comp titles as the site writes them.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class SiteTierParityTests : IDisposable
{
    private readonly string _db = TestDataFolder.Scratch("hp-site-tiers") + ".db";
    private readonly HistoryStore _history;

    public SiteTierParityTests()
    {
        _history = new HistoryStore(_db);
        Loc.Instance.SetLanguage(Loc.English);
    }

    public void Dispose() => TestDataFolder.TryDelete(_db);

    [Fact]
    public void Heroes_run_as_on_the_sites_heroes_page()
    {
        using var doc = Fixture("BgSite", "site-heroes-order.json");
        var root = doc.RootElement;
        var service = root.GetProperty("service").EnumerateArray().Select(e => new BgSiteTierEntry(
            "HERO_" + e.GetProperty("dbfId").GetInt32(),
            e.GetProperty("dbfId").GetInt32(),
            e.GetProperty("tier").GetString()!,
            string.Empty,
            string.Empty,
            0,
            e.GetProperty("avgPlacement").GetDouble(),
            null,
            null,
            null,
            null)).ToList();
        var list = new BgSiteTierList(BgSiteList.Heroes, service,
            root.GetProperty("availableTiers").EnumerateArray().Select(t => t.GetString()!).ToList(), default, "hsreplay", null, null, null);

        var site = root.GetProperty("site").EnumerateArray().Select(e => e.GetInt32()).ToList();
        Assert.NotEqual(site, service.Select(e => e.DbfId));
        Assert.Equal(site, BgSiteOrder.Heroes(list).Select(e => e.DbfId));
    }

    [Fact]
    public void Heroes_tie_on_the_shown_place_then_the_dbf_id_and_a_hero_without_a_place_goes_last()
    {
        // The site compares the two decimals it shows: 3.951 and 3.948 are both "3.95", and the lower dbfId wins.
        var list = Heroes(
            Hero(132608, "A", 3.951),
            Hero(57944, "A", 3.948),
            Hero(1, "A", null),
            Hero(500, "A", 3.72),
            Hero(2, "S", 3.9));

        Assert.Equal([2, 500, 57944, 132608, 1], BgSiteOrder.Heroes(list).Select(e => e.DbfId));
    }

    [Fact]
    public void Trinkets_run_by_place_then_pick_rate_then_name()
    {
        var list = new BgSiteTierList(BgSiteList.Trinkets,
            [
                Trinket("T_B", "A", 3.1, 0.20),
                Trinket("T_A", "A", 3.1, 0.20),
                Trinket("T_C", "A", 3.1, 0.40),
                Trinket("T_D", "A", null, 0.90),
                Trinket("T_E", "A", 2.9, null),
                Trinket("T_F", "S", 3.5, 0.10),
            ],
            ["S", "A", "B", "C", "D"], default, "hsreplay", "TOP_1_PERCENT", "LAST_7_DAYS", null);

        Assert.Equal(["T_F", "T_E", "T_C", "T_A", "T_B", "T_D"],
            BgSiteOrder.Trinkets(list, e => e.CardId, StringComparer.Ordinal).Select(e => e.CardId));
    }

    [Theory]
    [InlineData("Нежить - Переполнение", "Нежить: Переполнение")]
    [InlineData("Нежить - APM: Нежить на заклинаниях", "Нежить: APM: Нежить на заклинаниях")]
    [InlineData("Eclectic Lightfang", "Eclectic Lightfang")]
    [InlineData("APM-усиление - таверны - два", "APM-усиление: таверны - два")]
    public void Comp_titles_read_as_the_site_writes_them(string service, string site) =>
        Assert.Equal(site, new BgSiteComp("hsreplay-1", service, string.Empty, "S", [], [], null, null, null, null).SiteName);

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

    [Fact]
    public void The_tier_list_view_shows_the_sites_tiers_and_order_and_ties_keep_the_api_order()
    {
        var (items, tiers) = MetaFixture();
        var archetypes = items.Select((i, n) => new MetaArchetype(n + 1, i.Name, i.Name, "WARRIOR", i.Games, (int)Math.Round(i.Games * i.WinRate),
            i.WinRate, i.Share, 0, 0, 0, 0, [], []) { SourceOrder = n }).ToList();
        var meta = new ConstructedMeta("standard", "diamond_to_legend", "patch", new DateTime(2026, 12, 4, 11, 0, 1, DateTimeKind.Utc), archetypes.Sum(a => a.Games),
            archetypes.OrderByDescending(a => a.Games).ToList(), []);
        var vm = new MainViewModel(_history, new AppSettings(), TestDataFolder.App);
        vm.ShowConstructedFormat("FT_STANDARD");
        vm.SetConstructedMeta(meta);

        var expected = MetaTiers.Letters.Where(t => tiers[t].Count > 0).SelectMany(t => tiers[t].Select(n => t + " " + n).Prepend("head " + t));
        Assert.Equal(expected, vm.MetaTierRows.Select(r => r switch { TierHeadRow h => "head " + h.Tier, MetaArchetypeRow a => a.Tier + " " + a.Name, _ => r.ToString() }));

        // The table runs by win rate as the site's list does, a tie in the API's order (N'Zoth Warrior before Quest
        // Priest at 54.1 %, though Quest Priest has more games).
        Assert.Equal(items.Select(i => i.Name), vm.MetaArchetypes.Select(r => r.Name));
        Assert.Equal("<" + 0.001.ToString("P1", System.Globalization.CultureInfo.CurrentCulture), vm.MetaArchetypes.Single(r => r.Name == "Quest DH").Popularity);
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

    private static BgSiteTierList Heroes(params BgSiteTierEntry[] entries) =>
        new(BgSiteList.Heroes, entries, ["S", "A", "B", "C", "D"], default, "hsreplay", null, null, null);

    private static BgSiteTierEntry Hero(int dbf, string tier, double? place) =>
        new("HERO_" + dbf, dbf, tier, string.Empty, string.Empty, 0, place, null, null, null, null);

    private static BgSiteTierEntry Trinket(string id, string tier, double? place, double? pick) =>
        new(id, 0, tier, id, id, 0, place, pick, null, null, null, "SMALL");
}

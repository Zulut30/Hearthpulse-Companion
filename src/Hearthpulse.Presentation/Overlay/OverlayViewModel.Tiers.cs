using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>The minion pool's tier tabs and its list: the lobby's minions of the tier on show, one group per tribe.</summary>
public sealed partial class OverlayViewModel
{
    private void RebuildTiers()
    {
        if (_bg is not { } bg)
        {
            return;
        }

        var max = Math.Max(6, bg.MaxTechLevel);
        // Runs on every Battlegrounds snapshot: only a tab whose state moved is replaced.
        Sync(ref _tiers, nameof(Tiers), Enumerable.Range(1, max)
            .Select(t => Tab(t, current: t == bg.TechLevel, selected: t == SelectedTier, locked: t > 6 && bg.MaxTechLevel < 7))
            .ToList());

        static TierButton Tab(int tier, bool current, bool selected, bool locked) => new(tier, current, selected, locked)
        {
            Name = Loc.F("Overlay.Browser.Title", tier),
            Tip = locked ? Loc.F("Overlay.BgPool.LockedTier", tier) : current && !selected ? Loc.F("Overlay.BgPool.YourTier", tier) : string.Empty,
        };
    }

    private void RebuildBrowser()
    {
        UpdateBrowserHeading();
        if (_bg is not { } bg || SelectedTier == 0)
        {
            Browser = Array.Empty<BrowserGroup>();
            PoolEmptyText = string.Empty;
            return;
        }

        _fingerprints["BrowserRaces"] = string.Join(',', bg.Races);
        var lobby = bg.Races.ToHashSet(StringComparer.Ordinal);

        var minions = _cards.BattlegroundsMinions
            .Where(c => c.TechLevel == SelectedTier && (bg.IsDuos || !c.IsBattlegroundsDuosExclusive))
            .Where(c => lobby.Count == 0 || c.Races.Count == 0 || c.Races.Any(r => r == "ALL" || lobby.Contains(r)))
            .Where(c => InChosenTribe(c.Races))
            .ToList();

        // Before the lobby is known, show every tribe in the pool.
        var order = lobby.Count > 0
            ? bg.Races.ToList()
            : minions.SelectMany(c => c.Races).Where(r => r != "ALL").Distinct().Order(StringComparer.Ordinal).ToList();
        var known = order.ToHashSet(StringComparer.Ordinal);
        var groups = new List<BrowserGroup>();
        foreach (var race in order.Append("ALL").Append(string.Empty))
        {
            var cards = minions
                .Where(c => race.Length == 0 ? c.Races.Count == 0 : race == "ALL" ? c.Races.Contains("ALL") : c.Races.Contains(race) && !c.Races.Contains("ALL"))
                .Where(c => race.Length == 0 || race == "ALL" || c.Races.First(known.Contains) == race)
                .OrderBy(c => c.Name, StringComparer.CurrentCulture)
                .Select(c => new BrowserCard(c.Id, c.Name) { HasStats = true, Attack = c.Attack, Health = c.Health })
                .ToList();
            if (cards.Count > 0)
            {
                var title = race.Length == 0 ? Loc.T("Overlay.Browser.Neutral") : race == "ALL" ? Loc.T("Overlay.Browser.AllTribes") : ToTribeIcon(race).Plural;
                groups.Add(new BrowserGroup(title, cards) { Tribe = race });
            }
        }

        // A tribe chosen in the pool's head shows its minions only; tavern spells belong to no tribe.
        var spells = _cards.BattlegroundsSpells.Where(c => c.TechLevel == SelectedTier && _selectedTribe.Length == 0).OrderBy(c => c.Name, StringComparer.CurrentCulture)
            .Select(c => new BrowserCard(c.Id, c.Name)).ToList();
        if (spells.Count > 0)
        {
            groups.Add(new BrowserGroup(Loc.T("Overlay.Browser.TavernSpells"), spells));
        }

        Browser = groups;
        PoolEmptyText = groups.Count == 0 && _selectedTribe.Length > 0 ? Loc.F("Overlay.BgPool.EmptyFilter", SelectedTier) : string.Empty;
    }
}

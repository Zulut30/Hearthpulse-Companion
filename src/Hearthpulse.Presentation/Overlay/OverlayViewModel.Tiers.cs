using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The minion pool's tier tabs and its list: the player's pinned minions first, then the lobby's minions of the tier on
/// show, one group per tribe.
/// </summary>
public sealed partial class OverlayViewModel
{
    private void RebuildTiers()
    {
        if (_bg is not { } bg)
        {
            return;
        }

        // Tier 7 stays in the row while the pool has its minions; a lobby that does not reach it shows it faded.
        var max = BgMinionPins.LibraryTiers(bg.MaxTechLevel, _cards.BattlegroundsMinions);
        // Runs on every Battlegrounds snapshot: only a tab whose state moved is replaced.
        Sync(ref _tiers, nameof(Tiers), Enumerable.Range(1, max)
            .Select(t => Tab(t, current: t == bg.TechLevel, selected: t == SelectedTier, locked: t > Math.Max(6, bg.MaxTechLevel)))
            .ToList());

        static TierButton Tab(int tier, bool current, bool selected, bool locked) => new(tier, current, selected, locked)
        {
            Name = Loc.F("Overlay.Browser.Title", tier),
            Tip = locked ? Loc.F("Overlay.BgPool.LockedTier", tier) : current && !selected ? Loc.F("Overlay.BgPool.YourTier", tier) : string.Empty,
        };
    }

    private void RebuildBrowser()
    {
        if (_bg is not { } bg || SelectedTier == 0)
        {
            Browser = Array.Empty<BrowserGroup>();
            PoolEmptyText = string.Empty;
            return;
        }

        _fingerprints["BrowserRaces"] = string.Join(',', bg.Races);
        var lobby = bg.Races.ToHashSet(StringComparer.Ordinal);
        var inLobby = _cards.BattlegroundsMinions
            .Where(c => (bg.IsDuos || !c.IsBattlegroundsDuosExclusive))
            .Where(c => lobby.Count == 0 || c.Races.Count == 0 || c.Races.Any(r => r == "ALL" || lobby.Contains(r)))
            .ToList();
        var minions = inLobby
            .Where(c => c.TechLevel == SelectedTier)
            .Where(c => InChosenTribe(c.Races))
            .ToList();

        var groups = new List<BrowserGroup>();
        // The pinned minions this lobby can offer, whatever the tier and tribe on show, in the order they were pinned.
        var pinned = _pinnedMinions
            .Select(id => inLobby.Find(c => c.Id == id))
            .OfType<Card>()
            .Select(c => Minion(c, showTier: true))
            .ToList();
        if (pinned.Count > 0)
        {
            groups.Add(new BrowserGroup(Loc.T("Overlay.BgPool.Pinned"), pinned) { Pinned = true });
        }

        // Before the lobby is known, show every tribe in the pool.
        var order = lobby.Count > 0
            ? bg.Races.ToList()
            : minions.SelectMany(c => c.Races).Where(r => r != "ALL").Distinct().Order(StringComparer.Ordinal).ToList();
        var known = order.ToHashSet(StringComparer.Ordinal);
        var tierGroups = 0;
        foreach (var race in order.Append("ALL").Append(string.Empty))
        {
            var cards = minions
                .Where(c => race.Length == 0 ? c.Races.Count == 0 : race == "ALL" ? c.Races.Contains("ALL") : c.Races.Contains(race) && !c.Races.Contains("ALL"))
                .Where(c => race.Length == 0 || race == "ALL" || c.Races.First(known.Contains) == race)
                .OrderBy(c => c.Name, StringComparer.CurrentCulture)
                .Select(c => Minion(c, showTier: false))
                .ToList();
            if (cards.Count > 0)
            {
                var title = race.Length == 0 ? Loc.T("Overlay.Browser.Neutral") : race == "ALL" ? Loc.T("Overlay.Browser.AllTribes") : ToTribeIcon(race).Plural;
                groups.Add(new BrowserGroup(title, cards) { Tribe = race });
                tierGroups++;
            }
        }

        // A tribe chosen in the pool's head shows its minions only; tavern spells belong to no tribe.
        var spells = _cards.BattlegroundsSpells.Where(c => c.TechLevel == SelectedTier && _selectedTribe.Length == 0).OrderBy(c => c.Name, StringComparer.CurrentCulture)
            .Select(c => new BrowserCard(c.Id, c.Name)).ToList();
        if (spells.Count > 0)
        {
            groups.Add(new BrowserGroup(Loc.T("Overlay.Browser.TavernSpells"), spells));
            tierGroups++;
        }

        Browser = groups;
        PoolEmptyText = tierGroups == 0 && _selectedTribe.Length > 0 ? Loc.F("Overlay.BgPool.EmptyFilter", SelectedTier) : string.Empty;
    }

    private BrowserCard Minion(Card card, bool showTier)
    {
        var pinned = _pinnedMinions.Contains(card.Id, StringComparer.Ordinal);
        return new BrowserCard(card.Id, card.Name)
        {
            CanPin = true,
            Pinned = pinned,
            Tier = showTier ? card.TechLevel : 0,
            PinTip = Loc.F(pinned ? "Overlay.BgPool.Unpin" : "Overlay.BgPool.Pin", card.Name),
        };
    }
}

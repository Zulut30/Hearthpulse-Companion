using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The minion pool's tier shields and its list: the player's pinned minions first, then the lobby's minions of the tiers
/// on show, one group per tribe, by tier and then by name within a group.
/// </summary>
public sealed partial class OverlayViewModel
{
    private SyncList<object> _browserLines = new();

    /// <summary>
    /// <see cref="Browser"/> as one flat list of heads and lines, which the view virtualizes and which changes in place:
    /// all seven tiers of a lobby are some 230 lines, and building them all on each click took about half a second
    /// (review of P2, m1).
    /// </summary>
    public IReadOnlyList<object> BrowserLines => _browserLines;

    /// <summary>Shows <paramref name="groups"/> in the Library, as groups and as the flat list the view draws.</summary>
    private void ShowBrowser(IReadOnlyList<BrowserGroup> groups)
    {
        Browser = groups;
        var lines = new List<object>(groups.Sum(g => g.Cards.Count + 1));
        for (var i = 0; i < groups.Count; i++)
        {
            var index = i;
            var group = groups[i];
            lines.Add(new BrowserHead(group.Title, group.Tribe, group.Pinned, group.Cards.Count, First: i == 0));
            lines.AddRange(group.Cards.Select(c => new BrowserLine(c, index)));
        }

        Sync(ref _browserLines, nameof(BrowserLines), lines);
    }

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
            .Select(t => Tab(t, current: t == bg.TechLevel, selected: SelectedTiers.Contains(t), locked: t > Math.Max(6, bg.MaxTechLevel)))
            .ToList());

        static TierButton Tab(int tier, bool current, bool selected, bool locked) => new(tier, current, selected, locked)
        {
            Name = Loc.F("Overlay.Browser.Title", tier),
            Tip = locked ? Loc.F("Overlay.BgPool.LockedTier", tier) : current && !selected ? Loc.F("Overlay.BgPool.YourTier", tier) : string.Empty,
        };
    }

    private void RebuildBrowser()
    {
        if (_bg is not { } bg || SelectedTiers.Count == 0)
        {
            ShowBrowser([]);
            PoolEmptyText = string.Empty;
            return;
        }

        _fingerprints["BrowserRaces"] = string.Join(',', bg.Races);
        var lobby = bg.Races.ToHashSet(StringComparer.Ordinal);
        var inLobby = _cards.BattlegroundsMinions
            .Where(c => (bg.IsDuos || !c.IsBattlegroundsDuosExclusive))
            .Where(c => lobby.Count == 0 || c.Races.Count == 0 || c.Races.Any(r => r == "ALL" || lobby.Contains(r)))
            .ToList();
        var tiers = SelectedTiers;
        var minions = inLobby
            .Where(c => tiers.Contains(c.TechLevel))
            .Where(c => InChosenTribe(c.Races))
            .ToList();
        // Several tiers in one list: each row carries its tier's shield.
        var mixed = tiers.Count > 1;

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

        // Before the lobby is known, show every tribe in the pool; with tribes chosen, their groups only, and a minion of
        // two tribes goes under the first chosen one.
        var order = lobby.Count > 0
            ? bg.Races.Where(r => SelectedTribes.Count == 0 || SelectedTribes.Contains(r)).ToList()
            : minions.SelectMany(c => c.Races).Where(r => r != "ALL").Distinct().Order(StringComparer.Ordinal).ToList();
        var known = order.ToHashSet(StringComparer.Ordinal);
        var tierGroups = 0;
        foreach (var race in order.Append("ALL").Append(string.Empty))
        {
            var cards = minions
                .Where(c => race.Length == 0 ? c.Races.Count == 0 : race == "ALL" ? c.Races.Contains("ALL") : c.Races.Contains(race) && !c.Races.Contains("ALL"))
                .Where(c => race.Length == 0 || race == "ALL" || c.Races.First(known.Contains) == race)
                .OrderBy(c => c.TechLevel)
                .ThenBy(c => c.Name, StringComparer.CurrentCulture)
                .Select(c => Minion(c, showTier: mixed))
                .ToList();
            if (cards.Count > 0)
            {
                var title = race.Length == 0 ? Loc.T("Overlay.Browser.Neutral") : race == "ALL" ? Loc.T("Overlay.Browser.AllTribes") : ToTribeIcon(race).Plural;
                groups.Add(new BrowserGroup(title, cards) { Tribe = race });
                tierGroups++;
            }
        }

        // Tribes chosen in the pool's head show their minions only; tavern spells belong to no tribe.
        var spells = _cards.BattlegroundsSpells.Where(c => tiers.Contains(c.TechLevel) && SelectedTribes.Count == 0)
            .OrderBy(c => c.TechLevel).ThenBy(c => c.Name, StringComparer.CurrentCulture)
            .Select(c => new BrowserCard(c.Id, c.Name) { Tier = mixed ? c.TechLevel : 0 }).ToList();
        if (spells.Count > 0)
        {
            groups.Add(new BrowserGroup(Loc.T("Overlay.Browser.TavernSpells"), spells));
            tierGroups++;
        }

        ShowBrowser(groups);
        PoolEmptyText = tierGroups == 0 && SelectedTribes.Count > 0 ? Loc.T("Overlay.BgPool.EmptyChoice") : string.Empty;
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

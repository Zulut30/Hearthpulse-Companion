# Constructed stats from the Hearthpulse API

Since this change every Constructed number in the app comes from our API (`api.kolodahearthstone.com`). Firestone is
not called at all (its loaders were removed); Battlegrounds moved to the API too, see `docs/bg-meta-sources.md`.
Checked against the live API on 2026-10-23.

## 1. Sources

| What the app shows | Endpoint | Notes |
|---|---|---|
| Archetypes: win rate, popularity, games (the deck page's comparison, My stats, the card page, the overlay) | `GET /v1/hsguru/meta?format=&rank=&period=&min_games=100` | Follows the format, and the saved `MetaRank` / `MetaPeriod` (no filter on screen since 2026-12-06). `coin` is `any_player` only, so the 1st / Coin columns show "—". |
| Class of each archetype | the HSGuru lists' `class` (`/v1/hsguru/archetypes`), else the name (`ArchetypeNames.ClassOf`: "DH", "DK", "-lock", class words) | Archetypes with no class from either are skipped. |
| An archetype's lists (core cards, the card page) | `GET /v1/hsguru/archetypes?format=&min_games=50&limit=500`, then `&offset=` at the archetypes held until `meta.count` (up to 30 lists per archetype) | Always the **current expansion, all ranks**: the API publishes lists for no other rank or period. One page held 500 of Wild's 688 archetypes (2026-11-26). A catalogue whose pages do not join up (a failed or short page; an offset, count or `meta.fetched_at` that does not match; an archetype listed twice) is not cached; the older copy stays. |
| Core cards (`ConstructedMeta.Match`: your decks → archetype, overlay fallback) | the same lists: cards in ≥ 60% of an archetype's lists, weighted by games | |
| Mulligan numbers: the card page, overlay fallback | `/api/db/archetypes` + `/{id}/decks` + `/{id}/mulligan` (HSReplay, Standard, Legend, EU) | Per HSGuru archetype, matched as described in section 2. |
| Mulligan for Wild and for archetypes HSReplay lacks | `GET /v1/hsguru/archetypes/analysis?archetype=&format=` (HSGuru, Legend, past week): per card `mulligan_count`, `kept_count`, `kept_impact`; `class_matchups` | Loaded for the 30 most played such archetypes per meta load. Keep rate = kept / in mulligan, win rate when kept = the archetype's (class results weighted by games) + `kept_impact`. HSGuru names cards by their original id (`CS1_130`), so a row goes to the list's card of the same name (`CORE_CS1_130`). |
| Russian archetype names | `ArchetypeNames.RussianLabel`, a port of the HeartPulse site's `fallbackTranslations.ts` and `archetypeLabel.ts` | Used when the card language is ruRU: the exact label, else the longest contained label with the other words in brackets, else the English name. Two archetypes sharing a label get the English name in brackets. A game keeps the English name; the match page, the History card and the deck page show it, and an older game's Russian label of one archetype, in the interface language (`ArchetypeTranslations.DisplaySaved`) and count matchups by it, every archetype of a shared label with the English name in brackets, since a game saved before 2026-11-30 may hold the bare label of any of them. |

Loading: the archetypes, lists and core cards come first (`IProgress`), then the mulligan numbers follow; a newer
load cancels the older one. The main window shows no tier list, top decks or matchups since 2026-12-06 (owner's
decision: they are on hearthpulse.net). An empty slice (no archetype with 100 games) shows as "No meta stats", not as a
failure. HSGuru lists marked "Neutral" do not count as a class.

Filters: the API's own keys. Ranks: `all`, `diamond`, `diamond_to_legend`, `legend`, `top_legend`, `top_5k`, `top_500`,
`top_100` (the row wraps; `diamond` and `top_legend` since plan 2.4). The API also has `diamond_4to1` and `bronze_plat`.
A saved `diamond` (Firestone's key, which used to become Diamond+) now means Diamond. The API serves no Diamond
matchups (422): the heat map reads `diamond_4to1` there and says so under it (`HearthpulseData.MatchupRank`); a 422 is
cached like a 404, as "no data". Periods: `past_day`, `past_3_days`,
`past_week`, `past_30_days`, plus `patch` and `expansion`. The API names the current patch and expansion in every
answer (`patch_36.6.3`, `black_empire`), so a `past_day` slice is read first to resolve them. Keys saved by earlier
versions map onto the new ones, for example `past-7` → `past_week` and `top-2000-legend` → `top_5k`
(`ConstructedMeta.Key`). The page caption and the status line name the source "Hearthpulse data" (`HearthpulseData.Attribution`), in both
interface languages; the player never reads HSReplay or HSGuru.

The page opens on hearthpulse.net's slice (checked on 2026-12-04): Standard, Diamond to Legend, the current patch,
100 games (`AppSettings.DefaultMetaRank` / `DefaultMetaPeriod`). A settings file still on the old pair (all ranks,
7 days) moves to it once (`MetaDefaultsVersion` 1); a slice the player picked stays.

Tiers as on the site's "Тиры" view (its code, chunk 5493 / module 97437): the tier is read from the lower end of the
Wilson interval of the win rate, z = 1.2816 (`MetaTiers.Bound`), S from 53 %, A from 51 %, B from 49 %, C from 47 %,
else D (`MetaTiers.Of(winRate, games)`); inside a tier the higher bound comes first. The table sorts like the site's
list: a tie keeps the API's order (`MetaArchetype.SourceOrder`). A share the API gives as 0.0 % reads "<0,1 %". The
overlay's archetype tier uses the same function. Pinned by `SiteTierParityTests` on `Fixtures/Meta/site-meta-tiers.json`.

### Mulligan rank (plan 2.4)

The mulligan has its own rank filter on the meta page: All / Diamond / Legend / Top Legend, **Legend by default**
(`AppSettings.MulliganRank`); the overlay's guide follows it (`MulliganGuideSource.Rank`). At Legend nothing changes:
HSReplay's numbers (Legend EU, the only rank collected) or HSGuru's Legend analysis, with HSGuru's Legend and all-ranks
slices. At another rank HSReplay is left out and the numbers are HSGuru's mulligan slice of that rank
(`MulliganGuide.SourceRank`): Diamond = HSGuru's Diamond 4-1, **Top Legend = HSGuru's top 5,000** (the API does not
collect HSGuru's top-Legend mulligan; the label says "top 5,000"), All = all ranks. A slice under 2,000 games gives way
to all ranks, and the source line says so. Win rate when kept = the archetype's win rate at that rank (HSGuru's meta,
7 days; else its Legend analysis) + the kept impact.

## 2. HSGuru ↔ HSReplay archetypes

The two sites split the meta differently: HSGuru has "C'Thun Warlock", "Zoolock", "Void C'Thun DH"; HSReplay has
"Hand Warlock", "Void Demon Hunter". On 2026-10-23 only 27 of 173 HSGuru names matched an HSReplay name by
normalisation alone. `ApiConstructedMeta.Match` therefore works in two steps, always within one class:

1. **Name.** Both names are normalised: DH/DK spelled out, "-lock" → "warlock", Harold = Herald, no punctuation.
   The word sets must be equal.
2. **Cards.** The HSGuru archetype's most played list goes through the mulligan guide's matcher
   (`MulliganGuide.MatchArchetype`). It needs ≥ 50% of the cards in an HSReplay list, or ≥ 40% presence in the
   archetype's mulligan rows.

When neither step matches, the archetype gets HSGuru's own analysis instead (section 1), if it is among the 30 most
played such archetypes and HSGuru has one. Otherwise it has no mulligan data, and the page says so. Live result
(Standard, Legend, 7 days): 72 of 96 archetypes got HSReplay numbers and 20 got HSGuru's. Zoolock and Shredslock, which
HSReplay does not have, are among the 20. In Wild, the 30 most played archetypes got HSGuru numbers.

Mulligan deltas compare against the HSReplay sample's own baseline (`MetaArchetype.MulliganBaseline`), not against
HSGuru's win rate, which comes from other games.

## 3. What is lost compared with Firestone

- **Win rate going first / on the coin.** HSGuru's coin filter is scraped as `any_player` only.
- **Decklists per rank and period.** The lists are current expansion, all ranks, whatever the filters say.
- **Bronze–Gold and Platinum brackets.** HSGuru's lowest bracket is "all".
- **HSReplay mulligan for Wild.** HSReplay data on the server is Standard only. Wild uses HSGuru's analysis, which
  has fewer games per card and no average turn, and counts kept cards rather than the opening hand.
- **Mulligan for archetypes HSReplay does not have** (section 2).

Gained:
- **HSGuru brackets:** Top 5K/500/100 and Diamond+.
- **Periods:** 1 day, 30 days, the current expansion.
- **Russian names**, matching the site.
- **Mulligan numbers from HSReplay.**

## 4. Battlegrounds

Done since: see `docs/bg-meta-sources.md` (what each number comes from, what stays empty until the stats pool runs,
and what the server could add).

## 5. Freshness

`Core/Api/DataHealth.cs` reads the server's summary (`v1/system/sources`, the failed list of `v1/system/health`;
30-minute disk cache `cache/api/data-health.json`) and maps source ids to the app's sections (`DataSections`, one
table). Settings, Data shows each section's date and state ("Data status", "Check now"); a page whose section is
stale or failed adds "Data from <date>: the update is delayed." under its source line (the meta page, the
Battlegrounds tabs, Arena, the Brawl). In the overlay a date shows only while its collector is late, one per element
in one wording, "data from 15 Nov · update delayed" (`DataHealthText.Overlay`): a line under the hero pick badges, each
trinket badge's own date and delay line (only when its numbers are the data API's), the bottom of the Arena draft
panel. Fresh numbers carry no date on the overlay (a trinket's is in its tooltip).
A source waiting for its origin is not a delay; offline nothing is called stale. Numbers are never hidden.

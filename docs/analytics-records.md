# Own numbers from game records: the record pass and its views

Hearthpulse's own Constructed, Battlegrounds and Arena numbers are computed by the pool's Node service from the game
records of `/v1/events` ([game-stats.md](game-stats.md)), by HSReplay's rules: a balance patch and the last 7 and 30
days inside it, rank buckets and MMR ranges, five installations behind every number and an interval with every
value. This page is the framework (TASK-2026-11-26-pro-collection, package A0, contracts K0–K4): what a view or a
deriver must provide, what the pass does, what the route answers, and how deletion withdraws the numbers. The metric
definitions themselves live in the catalogue ([analytics-metrics.md](analytics-metrics.md), `analytics-metrics.json`);
the source-capture snapshot (`/v2/analytics/bg/heroes`) is a different pipeline ([analytics-api.md](analytics-api.md)).

Only the Node service computes these views; the Cloudflare Worker serves none of them.

## Layout

```
server/pool/
  src/events.js              intake of records (K1 fields), forget and clean-up: they withdraw the views
  node/server.mjs            route GET /v2/analytics/records/<view>, the pass timer, /healthz `records`
  node/records/
    index.mjs                refresh(db, opts) · answer(db, view, params, opts) · withdraw(db) · status(db)
    scan.mjs                 one pass over `e`: the last 90 days → Rec
    periods.mjs              balance patches, lines, windows patch / 7d / 30d
    buckets.mjs              rank buckets, MMR ranges, coin; query validators
    stats.mjs                RATE, MEAN, PLACEMENT, thresholds, rankable, rows / suppressed, Group, nested groups
    loader.mjs               finds derive/*.mjs and views/*.mjs, checks the contract and the catalogue
    derive/<name>.mjs        derivers (deck: B2, archetypes: B1)
    views/<key>.mjs          one view per file (wave 2)
    battlegrounds.mjs        what the four Battlegrounds views share (D1): query, counted place, slices, order
  data/balance-patches.json  kept by hand (data/README.md)
  test/records-kit.mjs       the test kit for views and derivers
```

## The pass

`refresh()` runs in the service's queue (nothing else writes meanwhile), in one transaction, every 60 seconds when it
is due, never in a request:

- due when nothing was built yet; a view row is missing (not the row of a view that failed in the last pass); the day
  changed; the signature changed (a view's key, metric, rules, line, modes or nesting, a deriver's name, order or
  version, the patches file, the thresholds, the noise's version); a view row was withdrawn by a deletion and the last
  build is 10 minutes old or more (`REBUILD_AFTER_DELETION`: a forget a minute is not a pass a minute, and the app
  asks a withdrawn view again after as long); or the number of records changed and the last build is 30 minutes old or
  more;
- reads the records of the last 90 days up to today (`day` in [T − 89, T]; a record dated tomorrow waits), of the
  modes the loaded views count, once, in (day, mode, id) order;
- runs every deriver on each record in `order`, then hands the record to every view of its line and mode, in every
  window it belongs to (`add`); then takes each view's `groups` of every window to the nesting check ("Nested
  groups"), and finally `finish`es each view in each window;
- publishes every view in the same transaction: `snap` row `records:<view>` (`last_row` = records counted,
  `built` = publication time, `body` = the snapshot) and the state row `records` (count, time, signature, failed
  views, `passMs`). Rows of views that no longer load are deleted. The first pass also makes the pool's noise key,
  `snap` row `records-key` ("Noise").

The whole service waits while a pass runs (`node:sqlite` is synchronous). `passMs` is how long the last pass that built
took, from its first read to its last write, in `/healthz`; a pass over 5 seconds also logs one line
`{"ok":true,"status":"records_pass_slow","passMs":…,"records":…,"views":…}` (counts only, not a failure).

A view that throws in `start`, `add`, `groups` or `finish`, whose groups break their nesting (stage `groups`), or
whose snapshot would hold an install id or a record id of the
pass, is not published: one line `records_view_failed` with its key and the stage, its previous row stays (served with
`stale: true` when records changed since), the other views publish. A failed view never makes a pass due by being
missing: it is retried by the next pass due for another reason (new records 30 minutes after the last pass, a new day,
a new version), so a broken view costs one pass in 30 minutes, not one a minute. A deriver that throws leaves its fields of that record unset and is reported once a pass
(`records_derive_failed` with the count). A failure of the pass itself rolls everything back (`records_refresh_failed`).

## A record as views see it (K2)

```js
/** @typedef {{ iid: string,          // only to count installations; never published
 *   day: number, mode: string, fmt: string|null, build: number|null,
 *   line: 'constructed'|'battlegrounds'|'arena', patch: string|null,   // null: build unknown or below the file
 *   ranks: string[], mmr: string[], coin: string[],                    // the buckets the record falls into
 *   body: object,                       // the record as validateEvent stored it
 *   d: { cards?, deckKey?, arch?, oarch? } }} Rec                      // filled by the derivers
 */
```

Lines: `constructed` counts `ranked`; `battlegrounds` counts `bg` and `duos`; `arena` counts `arena` and
`arena_run`. Casual and Brawl are never read. Views treat a Rec as read-only: the same object goes to every view.

| Slice | Values | A record without the field |
|---|---|---|
| rank bucket (Ranked only) | `all` `bronze` `silver` `gold` `platinum` `diamond` `d4-1` `legend` `d4-legend` | `all` only |
| MMR range (`bg`, `duos`) | `all` `0-3999` `4000-5999` `6000-7999` `8000+` | `all` only |
| coin | `any` `first` (`first: true`) `coin` (`first: false`) | `any` only |

`d4-1` is diamond with the record's `band: "d4-1"` (star level 47–50); `d4-legend` joins `d4-1` and `legend`.

## Windows and patches (K3)

`server/pool/data/balance-patches.json` holds the balance patches of each line ([data/README.md](../server/pool/data/README.md)).
The patch of a build is the entry with the highest `fromBuild` not above it; a build below the first entry, or no
build, is unknown. Windows of a line on day T:

| Window | Records | Days of `period` |
|---|---|---|
| newest patch, `patch` | the patch's builds, all 90 days read | `max(fromDay, T−89)` … T |
| newest patch, `7d` | the patch's builds, day ≥ T − 6 | `max(that, T−6)` … T |
| newest patch, `30d` | the patch's builds, day ≥ T − 29 | `max(that, T−29)` … T |
| previous patch, `patch` | the previous patch's builds | `max(fromDay, T−89)` … the day before the newest starts |
| `unknown`, `30d` | unknown build, day ≥ T − 29 | T − 29 … T |

Patches older than the previous one are not shown. `period.builds` is `[lowest, highest]` build among the records the
view received in that window, or `null`.

## Numbers (`ctx.stats`)

The thresholds of K3 are the foundation's (`stats.mjs`, `THRESHOLDS`): 5 installations behind every number
(`minInstalls`), 10 games behind a value (`minGames`) and 50 games behind a deck row (`minDeckGames`). They are floors
in the code (LEGAL L-m2): the first two follow the analytics settings (`ANALYTICS_MIN_SOURCES`, `ANALYTICS_MIN_CELL`)
only upwards, so a host may raise them and no setting lowers them under 5 and 10 (`recordThresholds`); 50 has no
setting. They travel in every envelope as `thresholds: {minInstalls, minGames}`. A view writes no threshold of its
own: it uses the helpers below, and where its `data` names a threshold it reads `ctx.stats.minInstalls`, `minGames` or
`minDeckGames` (`constructed-decks` has `minGames: ctx.stats.minDeckGames`). The catalogue's `records.thresholds`
equals `THRESHOLDS` (`records-framework.test.mjs`).

- `Group` (`ctx.stats.Group`, or imported from `stats.mjs`): `new Group(coords, floor = 0)`, `add(iid)` once per
  record; `games` and `installs` (records per installation, a Map). A view keeps every slice and row it may publish as
  one, with fields of its own beside them; the helpers below take a Group wherever they take `installs`, and treat one
  the nesting check hid as under the thresholds. `shown(group)` says whether it is still published. Once the check
  has run (in `finish`), a number stands only on a group the view handed to it, or on that group's own `installs`:
  anything else throws `nesting_undeclared` ("Nested groups"). So each group keeps a map of its own: two groups of a
  pass with one `installs` map are refused (`nesting_group`, review m5), since a number on that map could take the
  fate of either. A group of the same records as another is filled with `add`, never given the other's map.
- `rate(num, den, installs)` → `RATE {num, den, value, low, high, rankable}`: Wilson interval, z = 1.96. `num` and
  `den` count things of the group `installs` (its records, or their wins, choices, copies), or are a Group whose own
  records they count: a row's share of its slice is `rate(row, slice, slice)`, so its `num` is the row's published
  games ("Noise").
- `mean(values | Moments, installs, kind)` → `MEAN {n, mean, low, high, rankable}`: mean ± 1.96·s/√n; `kind`
  `'place'` or `'wins'` sets the ranking limit; a mean without a kind (turns, seconds) is never rankable.
- `placement(places, installs, max = 8)` → `PLACEMENT {n, mean, low, high, dist, rankable}`; places outside 1..max
  are not counted (a duos record placed 5 or worse is not a duos place).
- Each returns `null` under `minInstalls` distinct installations among its own observations (`installs` is a Group;
  a Set or Map of `rec.iid`, or a count, only outside a pass, as unit tests use them) or for a Group the nesting
  check hid; with the installations but a
  denominator under `minGames` it keeps its counts and the value, interval and distribution are `null`. Values are
  rounded to 3 decimals.
- `totals(group)` or `totals(games, installs)` → `{games, installs, quality}`: the totals of a slice are numbers too.
  Under `minInstalls`, or hidden by the nesting check, both are `null` and `quality` is `'small_sample'`; under
  `minGames` games `quality` is `'small_sample'`; else `'ok'`. A slice whose totals are hidden publishes no other
  number either (`suppressed: null`, no rows): the view leaves it out of the snapshot and its `slice` answers it as a
  slice nobody played, so the two cannot be told apart (`winrateView` in the kit is the pattern).
- `count(group)` or `count(n, group)` → a count a view publishes by itself: a row's `games`, a hero's `offered`, a
  list's `offers` (the group's records, or n things of them); `null` as `totals` would be. A view writes no count as
  it is (`games: row.games`): the noise reaches only what the helpers publish ("Noise").
- `rankable`: the interval's half-width is at most 5 points for a share, 0.3 for a place, 0.3 for wins.
- `rows(cells, makeRow)` → `{rows, suppressed}`: cells under `minInstalls`, or hidden by the nesting check, are not
  rows, only counted.
- `deckRows(cells, makeRow)`: as `rows`, and each cell also needs `cell.games` ≥ `minDeckGames`. A deck code is
  published only from 50 games of 5 installations (AC14); a cell without `games` is no row.
- `quality(...numbers)` → `'ok'` when every number has a value, else `'small_sample'`.
- `rankFirst(rows, isRankable, compare)`: rankable rows first, so an unrankable row never sorts above a rankable one.

## Nested groups (A6)

Each published group passes the thresholds by itself, but groups nest, and a combination of published groups gives
the numbers of the records in one and not in the others. Without a check, `d4-legend` minus `d4-1` is `legend`: with
five installations at diamond 4–1 and one at legend, that one installation's 3 games and 3 wins (review m6, LEGAL
L-m1). So the pass hands every group of every view, in every window, to one check (`stats.nestViews`) before any view
finishes; what it hides is hidden for every view.

| Coordinate | How groups nest |
|---|---|
| `rank` | `all` holds every bucket and splits two ways: into the six leagues, and into bronze to platinum with `d4-legend`; `diamond` holds `d4-1`; `d4-legend` is `d4-1` and `legend`. What a split leaves (records without a rank, diamond without the band) is its remainder |
| `coin` | `any` splits into `first`, `coin` and the records without the field |
| `mmr` | `all` splits into the four ranges and the records without a rating |
| window | of one patch: `patch` holds `30d`, which holds `7d` |
| a row coordinate the view declares `split` | the group without it (a slice's totals, a class) splits into the groups with it, one value a record (classes, archetypes) |
| a row coordinate declared `overlap` | the group without it holds each group with it, a record in several (cards) |
| any other coordinate (`fmt`, `mode`, `kind`, ...) | none: groups with other values are never compared |

A group without `rank`, `coin` or `mmr` is in the first bucket of each (`all`, `any`, `all`): that coordinate does not
limit it (review M2). So a class row `{fmt, rank, cls}` holds the same row going first, `{fmt, rank, cls, coin:
'first'}`; and a group with `coin: 'any'` beside the same group without `coin` is one group declared twice
(`nesting_repeated`).

A group takes part when it is published by itself (`minInstalls` installations, and its `floor` of games: a deck row's
`minDeckGames`). The check runs until nothing changes:

- **Twins.** A group with the same records as another shares its fate: hiding one hides the other, which would give
  it back under its own name. Inside it (`7d` and `30d` in a patch's first week, a `diamond` that is all `d4-1`, a
  class with one archetype) or under other coordinates, in the same view or another (`{cls: 'MAGE'}` and `{arch:
  'Spell Mage'}` when every MAGE game is Spell Mage; review C3 r.2). The same records: the same records per
  installation, and the same records' hashes where both groups were filled record by record in the pass; two groups
  filled after the scan with the same counts in every installation are tied even if their records differ, which
  costs rows, not a leak.
- **Pairs.** For every published group inside another published group, in any number of coordinates at once (`7d` of
  `d4-1` inside `patch` of `all`), the difference must be empty or come from at least `minInstalls` installations and
  `minGames` games; else the inner group is hidden. The nearest holder along each coordinate answers for the wider
  ones, whose differences contain its own (review m2): the check goes past a holder only when that holder is hidden.
  Two groups of one fate are checked as well: only twins leave nothing, and a tie across views joins groups whose
  records may differ (review C3 r.2: a view counting only the games going first tied the slice of another view to its
  `MAGE` row, 13 and 10 games, and the pair went unchecked).
- **Lines.** Every way a published group splits into two or more published parts (a cover of its bucket, its values
  of a `split` coordinate) is a line: whole = parts + remainder (a group with a single part is a pair). The rest of a
  line is the whole without its published parts: its hidden parts and its remainder.
  - A published whole: the rest is empty or passes the same thresholds, else its smallest published part (fewest
    games, then installations) is hidden too, and again until it passes. And the rest is never exactly one hidden
    part: then one more part goes, the smallest published one, or the whole when none is left. A line keeps either
    nothing hidden or two unknowns at least (QA Q1, review M1).
  - A hidden whole: its published parts never make all of it, which would give the whole back: else its smallest
    published part goes.
  - Stand-ins, one level (review M3). A hidden group can still be subtracted through the published groups inside
    it, its stand-ins: a line of its own whose parts are all published, or a published group checked past it (one
    whose difference to it was under the thresholds). In a published whole's line, the whole without its published
    parts and one hidden part's stand-ins passes, else the smallest of those groups goes: slice − MAGE − (PRIEST,
    first) − (PRIEST, coin) would be the small classes and PRIEST's games with the coin unknown (the coin line's
    remainder). A hidden whole whose parts are all published and leave a remainder: each nearest published group
    holding it, without those parts, passes, else the smallest part goes: slice − (PRIEST, first) − (PRIEST, coin).
    A stand-in is not stood in for in turn, and two hidden parts of a line are not replaced at once.
  - Hiding a group reopens every line it is a part or the whole of.
- **Tables** (owner, 2026-12-01). For every published group g, take the nearest published group wider than g along
  one coordinate (pa), the nearest along another (pb), each passing hidden groups and keys no group has along its own
  coordinate, and q, wider along both: when q is published too, the corner q − pa − pb + g, the records of q in
  neither pa nor pb, is empty or passes the thresholds, else g is hidden. `(30d, all) − (7d, all) − (30d, diamond) +
  (7d, diamond)` is the older games without a rank; `all − (all, ROGUE) − diamond + (diamond, ROGUE)` the games
  outside diamond and outside ROGUE. A hidden group gives the groups under it wider neighbours, so the tables are read
  again, the lines settled in between, until nothing changes.
- **Across views.** Groups of different views with the same window and coordinates are hidden together, whatever
  records each counts (QA Q3): the `MAGE` row of a class table and the `MAGE` slice of another view share one fate.
  Coordinates are compared by name and value, so views use the same names: `fmt`, `rank`, `coin`, `cls`, `arch`,
  `mode`, `mmr`, `kind`, and for rows the record's own (`card`, `hero`, ...). Two views that use one name and value for
  different records are tied all the same, and each pair in the fate is still checked on its own records: that costs
  rows, not a leak.

A hidden group is under the thresholds for the helpers: its row is not listed and counts in `suppressed`, its totals
are `null`, so its slice answers as a slice nobody played. The installations of a difference are exact when a group
keeps records per installation (a `Group`'s Map); with a Set the check counts only the installations missing from the
inner groups, so it may hide more, never less. A view whose groups break their declaration (anything but a `Group`, a
group with more games or installations than the group its coordinates say holds it, an installation with more
records in the parts than in the whole, two groups of one window and coordinates, two groups with one `installs`
map) is not published (`records_view_failed`, stage `groups`); the other views are.

**What a view declares.** `groups(acc, ctx)` returns every group the window may publish: each slice whose totals it
shows and each row, as the `Group`s it later gives to `totals`, `rows`, `deckRows`, `rate`, `mean` and `placement`
(a cell whose `installs` are a group's own stands for that group). Once the check has run, a number on anything else
(a group left out of `groups`, a Group rebuilt for it, a Set or a count) throws `nesting_undeclared` and the view is
not published (stage `finish`, review m1). `coords` are the slice's query values that select records and the row's
own values: `{fmt, rank}` for a slice, `{fmt, rank, cls}` for its class row. A query parameter that changes which
rows are shown, not which records (`by` of `constructed-matchups`), is no coordinate: the view gives each kind of row
the coordinates of its records, `{cls, ocls}` for a class cell and `{cls, arch, ocls, oarch}` for an archetype cell,
each value its own `split` coordinate. Two values are never one coordinate: another view's row of one of them (the
tier list's `{cls, arch}`) would hold no line down to the cells. Lines are checked one coordinate at a time, so a view
also declares the groups one coordinate apart between a published row and its cells (the matchups: `{cls}`, `{cls,
arch}` with `arch: null`, `{cls, arch, ocls}`, `{cls, ocls, oarch}`, `{cls, arch, oarch}`), and views that publish the
same records at other levels declare the same coordinates alike (`constructed-*.mjs`), so ties join them (review C2
r.2, m6). `rank`, `coin` and `mmr` are always those buckets. `export const nesting = {cls: 'split'}` declares the row
coordinates. An archetype row carries its class (`{fmt, rank, cls, arch}`, `arch: 'split'`), so the class holds it.
`games` counts records, each once in a group. A subset of a row that the view publishes as its own number (the win
rate going first) is a group too (`{..., coin: 'first'}`).

**A subset as a denominator** (review m7). A win rate counts the games won or lost; a tie counts in the row's `games`
and not in the rate (`constructed-archetypes`, the `base` of `mulligan.card`). The rate's denominator, the decided
games, is then a subset of its row, and the rate needs a group under it: the view declares the decided games as a
group of their own, under a coordinate named for them (`{fmt, rank, cls, res: 'decided'}`; C1's `{..., n: 'base'}` is
the same case), with the row's coordinates besides. How that coordinate nests decides what happens to the ties:

- Not in `nesting`: the decided groups are checked against each other (slices, ranks, windows, classes), never
  against their rows. So every game and the decided games are two families of groups checked apart, and with ties
  they are decided differently: a row may be published while its decided games, or one of its decided parts, are
  hidden. The row's `games` minus a published decided group is then more than the ties: in the C2 review (classes,
  ties in 1 % of games, seed 154) PRIEST's 25 games minus its decided games with the Coin, 21, left 4 games of 3
  installations, 3 decided games going first and a tie with the Coin. With the noise each such difference is two
  published counts and moves by both shifts ("Noise"), so it is no exact count; with `overlap` below it is a pair or
  a table of the check.
- `overlap` in `nesting`: each decided group is checked against its row as a pair. The row's ties must be none, or
  10 games of 5 installations at least; else the decided group is hidden and the rate with it (`null`, the row keeps
  its other numbers). A row with 1 to 9 ties, or with the ties of 1 to 4 installations, has no rate. With no tie the
  two groups are the same records and share one fate. (`split` behaves the same while `decided` is the coordinate's
  only value; it says the values never share a record, so a second value must not overlap the first.)

Example, a class row of 40 games of 8 installations, 2 of them ties of one installation, 19 won of 38 decided: not
nested, the row shows its games and a rate of its decided games, so anyone reads about 2 ties (each count moved by its
shift: 2 give or take 3); `overlap`, the row shows its games and no rate while those ties are in the window. The
choice is the view's: it goes into the view's handover, and a view that does not nest its subset names that difference
in its own document as a known limit.

**Known limits.** The rules above stop the exact combinations of published groups they can see; the noise ("Noise")
makes every combination of published counts inexact, the unseen ones included. The tests audit both:
`records-audit.mjs` finds the combinations of published groups that are the records of fewer than 5 installations
(exactly, without noise), and `records-noise.test.mjs` checks the noise.

- **Combinations the rules do not see.** The review's random pools (each installation one or two runs of 1 to 4 games
  in random cells; exact audit, the reader not told which cells are empty) after round 4: with 6 to 14 installations
  none in 1,500 pools of 15 shapes and none in 2,400 where the coin is often unknown (5 and 20 before the table rule);
  with 20 to 40 installations 11 in 1,500 (42 before), and in 300 pools each rank × window 12 (39), rank × class ×
  window 18 (66), rank × coin × window with the coin unknown in a third 54 (92), coin × window 28 (40), rank × coin 6
  (7), rank × class with coin rows 6 (15). What is left lies past one table: a cover of rank buckets in place of one
  bucket (eight groups), a line's remainder crossed with a second coordinate, three groups through the overlapping
  rank buckets (`(diamond, MAGE) + legend − (d4-legend, MAGE)`), stand-ins of stand-ins, combinations of seven groups
  or more.
  - With the noise none of them is exact: each is a sum of published counts with their own shifts, so the plain
    reading is the truth give or take about √(4k/3) for k counts (k = 4: 2.3). In the 148 sets the audit found in the
    pools above, no reading was exact; it was off by 0.8 to 2.8 games on average by shape and by 8 at most, and right
    18 times without the reader being able to tell which. The round-3 corner of 12 games of 4 installations reads as
    12 give or take 4.
  - Several combinations of the same corner (other groups, other windows) are independent readings, and averaging
    them narrows the noise; a corner reachable many ways is read better than by one.
- **What stays exact.** The installations of every published group (see "Noise"); which slices and rows are
  published, `suppressed`, and whether a value is shown (its denominator is 10 or more in truth); two groups of the
  same records publish the same count. All of it is decided on the true counts, and no published count contradicts
  it: each stays on its side of 10 games and of a deck row's 50, and the games never go under the installations.
- **Feeding the pool.** The noise stops reading exact counts off the published numbers; it does not stop someone who
  sends records to change a group. Every change of a group's records gives it a new shift, so whoever adds a record of
  their own to a group before each pass, knowing what they added, gets a new reading of the group each time and can
  average its noise away in a few dozen passes (a pass 30 minutes after new records, or 10 after a deletion; a record
  is in many groups, so one record changes all four groups of a table at once). That takes records sent for the
  purpose, as passing the thresholds with installations of one's own always did, which the thresholds never stopped
  either. Bounded by: the pace of the passes, the intake quota, and the rules, which leave such a reader the counts of
  published groups, from 5 installations each, to start from.
- **Approximate disclosure through overlapping buckets.** The check stops exact differences, not near ones: when
  diamond holds one game outside `d4-1`, `d4-legend − diamond` is `legend` minus that game, and with the noise give or
  take two shifts. A published value that is `null` says its denominator is under 10, and its `den` says how far (on
  the same side of 10, give or take a shift). Bounded by: the slack is the remainder the other bucket keeps.
- **Overlapping rows in the data.** Cards (`overlap`) make no line, and two card rows are never compared: when card B
  is only ever in decks with card A, row A − row B is the games of A without B, unchecked by the rules and moved by
  two shifts. Bounded by: each card row passes against its slice and the wider ones; the difference of two cards is
  no declared group. Trinket picks (`overlap`) make no line either, and every game that reaches a trinket offer picks
  one of it: the heroes' picks minus the published trinkets' picks are the places of a trinket hidden for its few
  installations (`bg.trinket.records`, D1 review round 2, m5). With the noise two games of one installation read off by
  1.3 games and 5 in the place sum on average, 6 and 19 at most (2,000 keys, `view-bg-trinkets.test.mjs`).
- **A parameter in the coordinates.** A query parameter that only changes the kind of row (`by`) put into `coords`
  makes groups of an unknown coordinate, which are never compared. Bounded by: the rule above and the view's review;
  the foundation cannot tell.
- **Different bases across views.** Views that count different records under the same coordinates are tied, and each
  pair in the fate is checked; but a group of one view is never subtracted from the group of another: classes `MAGE` of
  `constructed-classes` minus mulligan `MAGE` of `constructed-mulligan` is the `MAGE` games without a mulligan record,
  perhaps one old client's, unchecked by the rules and moved by two shifts. Not closed: it needs each view's base as a
  group of the other. The Battlegrounds views share one slice, and each one's own base (the games with a comp, the tier
  rows) is checked against it, not against another's: the comps and the tier-2 row differ by the games either leaves
  out, an older app's without a comp or, for as long as reconnects happen, the games back from one (a comp, no whole
  list of tier-ups; D1 review round 2, M2). With the noise two or three games of one installation read off by about 2
  games and 8 in the place sum on average, 6 and 32 at most (2,000 keys, `view-bg-comps.test.mjs`).
- **A line across views.** A view that publishes a slice's totals without its rows, beside one that publishes the rows
  as slices of their own, makes a line no view holds; its rest is not checked by the rules. Bounded by: where one view
  holds the whole table (the classes of `constructed-classes`), ties give the other views' slices its rows' fate; the
  rest is a sum of shifted counts.
- **Differences in time.** Two snapshots of a view differ by the records that arrived or were deleted between their
  passes. A group whose records changed takes a new shift, so the difference of its published counts is the true
  difference give or take two shifts (σ ≈ 1.6); a group whose records did not change keeps its numbers, so reading it
  again averages nothing. What bounds it besides: a pass for new records runs at most every 30 minutes (a new day
  rebuilds at once), so the difference is every installation's records of that time; the route serves the current
  snapshot only; the records carry no name or id. A deletion lets the views rebuild 10 minutes after the last pass
  (review m4): whoever holds an installation id can make a pass every 10 minutes, and deleting and sending records to
  read a group again is "Feeding the pool" above.
- A slice whose rest is a rare trait (a region, a legend place, a single player) is added only after hearthpulse-legal
  (LEGAL L-m1).

## Noise (A6 round 4)

The owner's decision of 2026-12-01 ("правило 2×2 + шум"): besides the rules of "Nested groups", every count a view
publishes moves by a few, so that no subtraction of published numbers is exact while the shares of large slices barely
move. The method is the cell key of ABS TableBuilder, keyed by what every view has: a group's records per installation.

- **The cell key.** Every installation id gets a secret word (SHA-256 of the noise secret and the id). A group's cell
  key is the sum, over its installations, of a mix of that word and the installation's number of records in the group,
  modulo 2^32. The same records per installation give the same key in every view, window and pass; one record more or
  less changes it. Records per installation, not record ids: three views (C1, C3) fill their groups after the scan
  from counters per installation, where no record id is left. Two groups with the same counts in every installation
  therefore move alike, which says only that their counts are equal.
- **The shift.** A count v of a group (its games, or a count of things of its records: wins, choices, copies, a place)
  moves by −2, −1, 0, +1 or +2 with weights 1, 2, 3, 2, 1 out of 9, picked by mixing the cell key, v and the secret.
  Mean 0 and variance 4/3: totals are not biased, a slice of 1,000 games moves by 2 games at most, the four counts of
  a table's corner add up to a noise of σ ≈ 2.3, and a third of the counts keep their value, so a reader never knows
  which. A win rate of 50 % moves by 0.1 points on average at 1,000 games (0.3 at most), 0.5 at 200 (1.5), 2 at 50
  (6) and 9 at 10 (25): at 10 games about a third of its interval's half-width, and no such value is rankable (A6
  round 4, 20,000 groups a size). The same group and value give the same shift, so a rebuild publishes the same
  numbers and reading again averages nothing; other records give another shift, so the difference of two snapshots is
  noisy too.
- **What moves.** Everything the helpers publish: `totals(...).games`, `count(...)`, a RATE's `num` and `den` (its
  value and interval come from the moved counts), a MEAN's `n` and its mean and interval (from the moved `n` and from
  the sum and the sum of squares, each moved by a count's shift plus a fraction, times the values' root mean square: a
  few values' worth, never a whole number of them), a PLACEMENT's `n`, mean and interval and each place of `dist`. A
  count equal to its group's games is that group's own count, so a slice's `games`, its RATE's `den` and the `num` of
  a row's share agree. A row's share of its slice is `rate(row, slice, slice)`: with `rate(row.games, slice.games,
  slice)` the `num` is a count of the slice, moved by the slice's shift, and differs from the row's own `games`.
- **Bounds.** No count goes under 0, `num` never over `den`, a group's games never under its installations, and
  every count stays on its true value's side of `minGames` and, for a deck row, of `minDeckGames`. So no published
  count contradicts what the true counts decided, and a count at a bound may have come from up to three true values.
- **Exact.** The installations: an installation is in many groups, so the difference of two installation counts is
  no group's, and the games never go under them, so they pin no shift. The thresholds and the nesting check read the
  true counts: which slices and rows are published, `suppressed`, and whether a value is shown.
- **The secret.** The pool makes 32 random bytes the first time a pass needs them and keeps them in `snap` row
  `records-key`, in the pass's transaction; no route reads the row and no deletion withdraws it. The noise secret is
  HMAC(that key, "records-noise"). It is no host setting and never served, logged or sent; whoever can read it can read
  the records too. It goes with the database in a backup. A lost row makes a new key, and every count takes a new
  shift once: never delete it ([LINUX-RUNBOOK](../server/pool/deploy/LINUX-RUNBOOK.md), "Record views").
- **Tests.** `recordsKit` publishes without noise unless given a key (`recordsKit({noise: NOISE_KEY})`), so numbers a
  view's test works out by hand stay exact; `refresh(db, {noise: null})` is the same switch, and without the option the
  pass uses the pool's key. `steadyNumbers(build, ask)` (`records-audit.mjs`) runs a view under eight keys and lists
  the whole numbers no key moved: a view's test expects only installations, `suppressed` and its coordinates there.

## A deriver (`derive/<name>.mjs`)

```js
export const name = 'deck';        // [a-z][a-z0-9-]*, unique
export const order = 10;           // derivers run in this order (deck 10, archetypes 20)
export const version = 'deck-1';   // part of the signature and of every envelope's `derivers`
export function derive(rec, ctx) {} // fills rec.d.*; must not throw: unknown is null. ctx = {today, now}
```

**`deck` (B2).** It fills `rec.d.cards` (dbf → copies) and `rec.d.deckKey` (the client's `DeckRecords.CardListKey`)
from the record's deck code, both or neither: a code it cannot read whole gives `cards: null, deckKey: null`. Copies of
one card past a C# int are a broken code in every mode. In `ranked` and `casual` of Standard and Wild (`rec.fmt`) a
list is kept only within the deck rules: each card at most 2 copies, 30 cards, or 40 with Prince Renathal; anything
else gives both null. Other modes and formats have no deck rules here (arena may hold many copies: a view never loops
over copies). The pool knows no rarity, so two copies of a legendary pass, and a Splendiferous Whizbang deck that
Decks.log writes as the one card gives null. The sideboard (E.T.C., Zilliax) is read but is no part of the key.
A code is read once a pass (the pass gives every record the same `ctx`, which keys a cache of at most 10,000 codes that
starts over when full; review m2 of B2); each record still gets a Map of its own.

**`archetypes` (B1).** It fills `rec.d.arch` and `rec.d.oarch` by the app's rules from `data/archetypes.json`, null
when unclear; the version is the dictionary's (`arch-YYYYMMDD-<hash>`), `arch-none` without one.

## A view (`views/<key>.mjs`)

```js
export const key = 'constructed-mulligan';  // the file name and the route segment
export const metric = 'mulligan.card';      // a catalogue id, status implemented, rulesVersion = rules
export const rules = 'mull-card-1';
export const line = 'constructed';
export const modes = ['ranked'];            // modes of that line
export const query = { fmt: v => …, rank: param.rank };   // value | default when absent | undefined → 400
export const nesting = { arch: 'split' };                  // optional: row coordinates, 'split' or 'overlap'
export function start(ctx) { return acc; }                // once per window
export function add(acc, rec, ctx) {}
export function groups(acc, ctx) { return [group, …]; }   // every group the window may publish ("Nested groups")
export function finish(acc, ctx) { return body; }         // the whole window, every slice; thresholds applied
export function slice(body, params) { return data; }      // one slice for the envelope, from the parsed body
export function unsupported(params) { return false; }     // optional: true answers unsupported_mode
```

`ctx = {today, now, window: {line, patch, window, fromDay, toDay}, thresholds, stats}`. `window` and `patch` are the
route's own parameters; a view's `query` may not use them. Query validators for the shared slices are in
`buckets.mjs` (`param.rank`, `param.mmr`, `param.coin`, `oneOf(values, fallback)`). `groups` runs after every `add`
of the pass and before `finish`, in every window.

The loader rejects (log line `records_module_rejected` with the file and the reason, the others load) a module that
does not import, a key that is not the file name, a line or modes outside the contract, a reserved or malformed query
parameter, a missing function (`groups` included), a `nesting` with another kind or a bucket's name (`rank`, `coin`,
`mmr`), a repeated deriver name, and, when the catalogue is in the checkout, a metric that is
not `implemented` with the same `rulesVersion`. A wave 2 package switches its catalogue block to `implemented` with
its `rulesVersion` and an `api` that names `/v2/analytics/records/<key>`: `catalogProblems` then requires the view.

## Route and envelope (K4)

`GET /v2/analytics/records/<key>?window=patch|7d|30d&patch=<id>|unknown&<view parameters>`. Without `patch` the newest
patch of the line (none in the file: `unknown`); without `window`, `patch` (`30d` for `unknown`). The answer is read
from the published row, parsed once per build and kept in memory; `cache-control: no-store`.

```json
{ "v": 2, "source": "game_records", "view": "constructed-mulligan", "metric": "mulligan.card", "rulesVersion": "mull-card-1",
  "derivers": { "deck": "deck-1", "archetypes": "arch-20261126" },
  "available": true, "reason": null, "published": 1764150000000, "stale": false,
  "thresholds": { "minInstalls": 5, "minGames": 10 },
  "period": { "line": "constructed", "patch": "b255790", "builds": [255790, 255790], "window": "patch", "fromDay": 20773, "toDay": 20783 },
  "windows": [ { "patch": "b255790", "window": "patch" }, { "patch": "b255790", "window": "7d" }, { "patch": "b255790", "window": "30d" }, { "patch": "unknown", "window": "30d" } ],
  "data": { } }
```

| Answer | When |
|---|---|
| `available: true` | published; `stale: true` when records arrived since the build or this view failed in the last pass |
| `not_published` | the view was never published |
| `rebuilding` | withdrawn after a deletion, or published under other rules (the next pass rebuilds it) |
| `no_window` | the requested window is not in the snapshot; `windows` lists those that are |
| `unsupported_mode` | the view's `unsupported(params)` said so |
| 400 `invalid_query` | an unknown or repeated parameter, a value a validator refuses, a malformed `window` or `patch` |
| 404 `unknown_view` | no loaded view has that key |
| 503 `records_off` (`retry-after: 60`) | every view is off: `data/balance-patches.json` is missing or malformed; the app shows "offline" and asks again |
| 404 `not_found` | any other path under `/v2` (nginx passes the whole `/stats/v2/analytics/` prefix) |
| 405 | not GET (behind nginx: 403) |

`published` is the build time (ms since 1970, UTC) of the snapshot an answer serves. An answer that serves none
(`not_published`, `rebuilding`, `unsupported_mode`) has `published: null`, `data: null`, `period: null` and
`windows: []`; `no_window` serves the snapshot's `published`, `stale` and `windows` with `data: null` and
`period: null`. A reader (A5, K6) takes `published: null` as "not published": not an error, not a time 0.

No answer holds an install id or a record id: the pass refuses to publish a snapshot in which an install id or a
record id of the pass appears (`records_view_failed`, `stage: install_id` or `record_id`). A deck code of a single
game is the view's rule, not the pass's: deck rows come from `ctx.stats.deckRows` (50 games, 5 installations).

## Deletion

`POST /v1/events/forget` and the clean-up of records older than 180 days withdraw every view (`body = ''`) in the
batch that deletes the records, and only when the batch deletes one: the minute's clean-up that finds nothing old
leaves them published. The condition is read in the same batch before the delete. A withdrawn view answers
`rebuilding`; the next pass is due once the last one is 10 minutes old (within a minute when it already is) and counts
without the deleted records. So deletions can make a pass every 10 minutes, a known limit ("Nested groups",
differences in time). `withdraw(db)` does the same for a caller in the service. Neither touches the noise key
(`records-key`): it belongs to no record.

## Fields the pool accepts for these views (K1)

| Key | Where | Rule |
|---|---|---|
| `build` | every record, also `arena_run` | integer 1 … 99,999,999, else the field is dropped and the record kept |
| `band` | `mode: ranked` with `rank: diamond` | only `"d4-1"`; anything else, or another rank, drops the field |
| `bg.comp` | `bg`, `duos` | a tribe (`[A-Z0-9_]{2,24}`) or `MIXED`, else dropped |
| `arena_run` | a record of its own | `{id, day, mode: "arena_run", app?, build?, run: {kind, cls, wins, losses, deck?}}`: `kind` `arena` (loss limit 3) or `underground` (5); `cls` a class; `wins` 0–12; the run is over (12 wins or the loss limit, not both), else the record is refused; `deck` optional; no `res`, stored with `fmt = null` |

The batch envelope stays `{v: 1, iid, games}`; old apps keep working, an old pool drops the unknown fields (and
refuses an `arena_run`, so the pool ships before an app that sends one).

## Deployment

- The deploy ships `server/pool` alone, so the catalogue (`docs/`) is not on the host: the service loads views without
  the catalogue check there. The check runs in CI (`records-framework.test.mjs`, "the views in this checkout agree").
  In a full checkout an unreadable catalogue is one line `records_catalog_unreadable` and the views load unchecked:
  a docs file never stops the service.
- A missing or malformed `data/balance-patches.json` switches every view off (one line `records_patches_invalid` at
  start; the route answers 503 `records_off` with `retry-after: 60` for every view, and the pass removes the published
  rows); the service and the intake of records run on. Not a 404: the app keeps a 404 an hour as "not counted for
  this mode", and an outage a deploy fixes is not that.
- nginx: one prefix `location ^~ /stats/v2/analytics/` (GET only, zone `hearthpulse_stats_read`) serves every view
  ([LINUX-RUNBOOK](../server/pool/deploy/LINUX-RUNBOOK.md), "Record views"). Until the first view is merged the route
  has no view: `GET /stats/v2/analytics/records/<anything>` answers the service's 404 `{"ok":false,"error":"unknown_view"}`.
- `/healthz` → `records: {built, views, published, withdrawn, failed, passMs}`.

## Tests

`server/pool/test/records-kit.mjs` gives a view test a pool in memory with the real schema, a frozen clock
(2026-11-26 12:00 UTC), `add(install, ...records)` through `validateEvent`, `refresh()`, `answer(view, query)` (the K4
envelope), `request()` (status and body), `forget(install)`, `prune(today)` and the views, derivers and patches the
test gives (each checked against the loader's contract); its stopwatch stands still (`passMs` 0) unless a test gives
its own `timer`. `records-periods.test.mjs` (windows, AC4), `records-framework.test.mjs` (thresholds AC5 and their
floors, deletion AC6 and the pause after it, `passMs`, loader and catalogue AC8, failures), `records-nesting.test.mjs`
(nested groups, worked out by hand), `records-http.test.mjs` (route AC7, nginx include), `record-fields.test.mjs`
(fields AC3), `derive-deck.test.mjs` (the deck deriver, its cache, the 2^31 − 1 boundary), `records-disclosure.test.mjs`
(the witnesses of QA and review, the table rule, ties across views and the same records under other coordinates,
through the pass and random small pools, each snapshot audited exactly by `records-audit.mjs`), `records-noise.test.mjs`
(the noise: its shifts, the same records, the bounds, the key, `steadyNumbers`). The kit publishes without noise
unless a test gives it a key (`NOISE_KEY`). Run with `node --test server/pool/test/*.test.mjs`.

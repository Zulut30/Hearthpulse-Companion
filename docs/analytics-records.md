# Own numbers from game records: the record pass and its views

Hearthpulse's own Constructed, Battlegrounds and Arena numbers are computed by the pool's Node service from the game
records of `/v1/events` ([game-stats.md](game-stats.md)), by HSReplay's rules: a balance patch and the last 7 and 30
days inside it, rank buckets and MMR ranges, five installations behind every number and an interval with every
value, published once a day at 04:00 UTC. This page is the framework (TASK-2026-11-26-pro-collection, package A0,
contracts K0–K4): what a view or a deriver must provide, what the pass does, what the route answers, and how deletion
withdraws the numbers. The metric
definitions themselves live in the catalogue ([analytics-metrics.md](analytics-metrics.md), `analytics-metrics.json`);
the source-capture snapshot (`/v2/analytics/bg/heroes`) is a different pipeline ([analytics-api.md](analytics-api.md)).

Only the Node service computes these views; the Cloudflare Worker serves none of them.

## Layout

```
server/pool/
  src/events.js              intake of records (K1 fields), forget and clean-up: a forget withdraws its views (env.RECORDS)
  node/server.mjs            route GET /v2/analytics/records/<view>, the pass timer, the forget hook, /healthz `records`
  node/records/
    index.mjs                refresh(db, opts) · answer(db, view, params, opts) · forget(db, iid, opts) · withdraw(db) · status(db)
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

`refresh()` runs in the service's queue (nothing else writes meanwhile), in one transaction, on a timer of 60 seconds,
never in a request. **It publishes once a day** (owner, 2026-12-01: one snapshot a day at a fixed hour, so a reader gets
one reading a day, not dozens):

- due at the first pass of each publication day, which runs from 04:00 UTC to the next (`PUBLISH_HOUR` in
  `index.mjs`: 07:00 in Moscow, before the evening's games of most of the pool's players, and after midnight UTC, so a
  publication counts up to the day it is made). A pool whose service was down at the hour publishes at its first
  pass; one that starts before 04:00 publishes the day before at once, with windows that end that day, and the day
  at 04:00, so no day's windows are published twice (review m16); a clock set back publishes nothing again until it
  reaches the day of the last publication, which answers `stale: true` meanwhile (review n10). Nothing else makes a
  pass due: records that came in, a deletion ("Deletion"), a new version (of a view, a deriver, the patches file, the
  thresholds, the noise), a new or a failed view, all wait for the next day's publication, so no new number is
  published outside it. A failed pass is tried again the next minute;
- reads the records of the last 90 days up to its publication day T (`day` in [T − 89, T]; the records of the next
  day, which a pass before 04:00 finds, and a record dated tomorrow wait), of the modes the loaded views count, once,
  in (day, mode, id) order;
- runs every deriver on each record in `order`, then hands the record to every view of its line and mode, in every
  window it belongs to (`add`); then takes each view's `groups` of every window to the nesting check ("Nested
  groups"), and finally `finish`es each view in each window;
- publishes every view in the same transaction: `snap` row `records:<view>` (`last_row` = records counted,
  `built` = publication time, `body` = the snapshot), its index ("Deletion") and the state row `records`
  (count, time, publication day, failed views, `passMs`, groups hidden for a corner under 0). Rows of views that no
  longer load are deleted, with their index. The first pass with a key makes the pool's noise key, `snap` row
  `records-key` ("Noise"), and says so in one line `{"ok":true,"status":"records_noise_key","change":"made"}`
  (`"replaced"` when a view row was there before: the key was lost and every count takes a new shift; passes that ran
  with no view, as production's from deploy 1 on, published nothing, so their pool's first key is `made`, review m13).

The same timer job then publishes the summary and the pair table of the records (`/v1/events/summary`,
`/v1/events/mulligan-pairs`, `src/events.js`, which the Cloudflare Worker runs too) by the same rule, with the same
`PUBLISH_HOUR` and `publicationOf` (A12): due once a publication day, built by nothing else, withdrawn by a deletion of
records they read until the next publication ([game-stats.md](game-stats.md), "Server"). Its failure is a line of its
own, `events_publish_failed`, and does not stop the pass.

The whole service waits while a pass runs (`node:sqlite` is synchronous). `passMs` is how long the last pass that built
took, from its first read to its last write, in `/healthz`; a pass over 5 seconds also logs one line
`{"ok":true,"status":"records_pass_slow","passMs":…,"records":…,"views":…}` (counts only, not a failure).

A view that throws in `start`, `add`, `groups` or `finish`, whose groups break their nesting (stage `groups`), or
whose snapshot would hold an install id or a record id of the pass, is not published: one line `records_view_failed`
with its key, the stage and, for a throw, `cause`: our code (`noise_name`, `nesting_outside`, `nesting_undeclared`,
...) or `error`, never the error's text, which could quote a record (review n7). Its previous row stays, with its
index, served with `stale: true`; the other views publish. It is tried again by the next day's publication. A
deriver that throws leaves its fields of that record unset and is reported once a pass (`records_derive_failed` with
the count). A failure of the pass itself rolls everything back (`records_refresh_failed`).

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

- `Group` (`ctx.stats.Group`, or imported from `stats.mjs`): `new Group(coords, floor = 0)`, `add(rec.iid)` once per
  record, in the view's `add` while the pass hands that record over; `games` and `installs` (records per installation, a
  Map keyed by the installation id). A group filled later, from counters per installation, passes its records' hash:
  `add(iid, n, hash)`, `hash` the sum mod 2^32 of `Math.imul(ctx.stats.hashOf(rec), copies)` over the records it adds
  (review m9); without it the check cannot tell its records from others of the same counts ("Twins"). A view keeps every
  slice and row it may publish as one, with fields of its own beside them; the helpers below take a Group wherever they
  take `installs`, and treat one the nesting check hid as under the thresholds. `shown(group)` says whether it is still
  published. Once the check has run (in `finish`), a number stands only on a group the view handed to it, or on that
  group's own `installs`: anything else throws `nesting_undeclared` ("Nested groups"). So each group keeps a map of its
  own: two groups of a pass with one `installs` map are refused (`nesting_group`, review m5), since a number on that map
  could take the fate of either. A group of the same records as another is filled with `add`, never given the other's
  map.
- `rate(num, den, installs, {num, den})` → `RATE {num, den, value, low, high, rankable}`: Wilson interval, z = 1.96.
  `num` and `den` count things of the group `installs` (its records, or their wins, choices, copies), or are a Group
  whose own records they count: a row's share of its slice is `rate(row, slice, slice)`, so its `num` is the row's
  published games ("Noise"). `{num, den}` name the two counts when a group publishes more than one rate (below).
- `mean(values | Moments, installs, kind, {as, within})` → `MEAN {n, mean, low, high, rankable}`: mean ± 1.96·s/√n;
  `kind` `'place'` or `'wins'` sets the ranking limit; a mean without a kind (turns, seconds) is never rankable. `as`
  names its counts and sums (the kind, else `'mean'`); `within: [low, high]` keeps the mean and its interval inside
  the values' range.
- `placement(places, installs, max = 8)` → `PLACEMENT {n, mean, low, high, dist, rankable}`; places outside 1..max
  are not counted (a duos record placed 5 or worse is not a duos place); the mean and its interval stay within 1..max.
- Each returns `null` under `minInstalls` distinct installations among its own observations (`installs` is a Group;
  a Set or Map of `rec.iid`, or a count, only outside a pass, as unit tests use them) or for a Group the nesting check
  hid; with the installations but a denominator under `minGames` it keeps its counts and the value, interval and
  distribution are `null`. Values are rounded to 3 decimals.
- `totals(group)` or `totals(games, installs)` → `{games, installs, quality}`: the totals of a slice are numbers too.
  Under `minInstalls`, or hidden by the nesting check, both are `null` and `quality` is `'small_sample'`; under
  `minGames` games `quality` is `'small_sample'`; else `'ok'`. With noise both move ("Noise"). A slice whose totals are
  hidden publishes no other number either (`suppressed: null`, no rows): the view leaves it out of the snapshot and its
  `slice` answers it as a slice nobody played, so the two cannot be told apart (`winrateView` in the kit is the
  pattern).
- `count(group)` or `count(n, group, {as})` → a count a view publishes by itself: a row's `games`, a hero's
  `offered`, a list's `offers` (the group's records, or n things of them); `null` as `totals` would be. `as` names a
  count of things (`'count'`). Like every count it stays on its true value's side of `minGames` ("Noise", bounds), so
  `count(offered, option)` beside `rate(picked, offered, option)` is that RATE's `den` (reviews m8 and C4 m6). Round
  5's option `sided` is gone; a view that still passes it changes nothing.
- `installs(group)` → the installations of a group to publish, `null` as `count` would be; with noise they move as a
  count does, never under `minInstalls` nor over the group's published games (QA Q13). A view writes no count and no
  installations as they are (`games: row.games`, `installs: row.installs.size`): the noise reaches only what the
  helpers publish ("Noise").
- `rankable`: the interval's half-width is at most 5 points for a share, 0.3 for a place, 0.3 for wins, read on the
  true counts as the thresholds are: the noise never makes a number rankable, nor takes it away (QA Q10).
- **Names.** Every count of things a group publishes has a name: a RATE's `num` and `den` (`'num'`, `'den'`),
  `count`'s `as` (`'count'`), a MEAN's `<as>.n`, `<as>.sum` and `<as>.spread`, a PLACEMENT's `place1` … `place8` and
  `place.n`, a total's `totals`. The noise's steady part is drawn by the name ("Noise"), so one name never stands for
  two values of one group in a pass: a view that publishes two rates of a group names them (`rate(r.top, r.games, r,
  {num: 'top'})`; two means `{as: 'turns'}`), else it throws `noise_name` and is not published (stage `finish`), with
  a key or without, so its own tests meet it. A count whose value the group already published in the pass takes that
  count's name: one count asked twice (`count(offered, option)` and `rate(picked, offered, option).den`, the first
  places as `dist[0]` and as a rate's `num`) is one number. So is one value of groups of the same records ("Twins"),
  in one view or several: the first of them to publish it lends its draw to the others, so a source's `offers` and the
  `offered` of an option offered in every one of its choices are one number, whatever each calls them (round 6, review
  C4 m6), and the wins of a class with one archetype are one number in the classes and in the archetypes (round 7,
  review m14). Other values under one name draw apart ("Noise", the steady part). The group's own games (and a count
  equal to them) and its installations need no name.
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
  installation and the same records' hashes, where every add of both groups came with them (in the pass, or with
  `add(iid, n, hash)` after it, review m9); a group without them is tied to any group of the same counts in every
  installation even if their records differ, which costs rows, not a leak (1.3 % of the published groups of the
  review's mulligan-shaped pool, round 4, all of them groups filled after the scan without hashes). Groups of the
  same records also publish the same numbers ("Noise").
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
    part: then one more part goes, the smallest published one (a line has two parts or more). A line keeps either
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
  - A corner under 0 (round 6, C3). The four counts are the records of q outside pa and pb only when g holds every
    record that pa and pb have in common. A view that picks its rows cell by cell can leave some of them out: C3's
    cards count a list in a window only where the list passes the thresholds, so a list counted in 30 days with a few
    games in the last 7 is in (30d, lists) and in (7d, class), not in (7d, lists). The four counts are then X − Y: X
    the records of q outside pa and pb, Y those that pa and pb have in common and g leaves out (that list's games of
    the last 7 days). Under 0 they are no set of records, yet with g published they would still read Y wherever X is
    empty: in the test's scene Y is 3 games of one installation (`records-disclosure.test.mjs`, "a corner under 0";
    C3's scene: 77 − 77 − 62 + 12 = −50). So g is hidden as for a corner that fails, and the view publishes the rest;
    round 4 refused the whole view (`nesting_outside`), and on the reviewer's bench C3's cards failed in every pass.
    Hiding g leaks nothing: the four counts need g, and without it q − pa − pb leaves the records pa and pb have in
    common, which no view publishes as a group; the groups left are checked like any others, again after the hiding.
    A corner of 0 or more is read the same way: it passes only when X − Y, and so X, has 10 games of 5
    installations, so a corner that g = pa ∩ pb would fail never passes.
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
`games` counts records, each once in a group. A record goes into a group only while the pass hands it over
(`add(rec.iid)` in the view's `add` for that record, review n5): a group given a record at another moment, or of another
installation, has records unknown to the check, and so does one filled after the scan without `hash`. A group's
`installs` are keyed by `rec.iid`, which the noise's cell key reads ("Noise"). A subset of a row that the view publishes
as its own number (the win rate going first) is a group too (`{..., coin: 'first'}`).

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
  published counts, each with a steady and a cell shift ("Noise"): no snapshot gives it exactly, and reading it every
  pass leaves the two steady shifts (σ 1.6); with `overlap` below it is a pair or a table of the check.
- `overlap` in `nesting`: each decided group is checked against its row as a pair. The row's ties must be none, or
  10 games of 5 installations at least; else the decided group is hidden and the rate with it (`null`, the row keeps
  its other numbers). A row with 1 to 9 ties, or with the ties of 1 to 4 installations, has no rate. With no tie the
  two groups are the same records and share one fate. (`split` behaves the same while `decided` is the coordinate's
  only value; it says the values never share a record, so a second value must not overlap the first.)

Example, a class row of 40 games of 8 installations, 2 of them ties of one installation, 19 won of 38 decided: not
nested, the row shows its games and a rate of its decided games, so anyone reads about 2 ties (two published counts: σ
2.3 in one snapshot, 1.6 however often read); `overlap`, the row shows its games and no rate while those ties are in
the window. The
choice is the view's: it goes into the view's handover, and a view that does not nest its subset names that difference
in its own document as a known limit.

**Known limits.** The rules above stop the exact combinations of published groups they can see. The noise ("Noise")
makes every combination of published counts inexact in one snapshot, and its steady part keeps its level inexact
however many daily publications are read, except for counts that sit on a bound and for records sent to move a group
across a decision. Its change between two periods of one patch is not kept inexact: the steady parts cancel in it, and
enough publications read it exactly ("Polling, bounds and feeding", increments). The tests audit both: `records-audit.mjs` finds the combinations of published groups that are the records of fewer
than 5 installations (exactly, without noise; for small fixtures only: `disclosures` refuses more than 22 atoms,
`exactDisclosures` takes exponential time in its atoms and empty cells, and its domain of empty cells is built for
Ranked Standard alone, `rankedCells`; QA Q8), and `records-noise.test.mjs` checks the noise.

- **Combinations the rules do not see.** The review's random pools (each installation one or two runs of 1 to 4 games
  in random cells; exact audit, the reader not told which cells are empty) after round 4: with 6 to 14 installations
  none in 1,500 pools of 15 shapes and none in 2,400 where the coin is often unknown (5 and 20 before the table rule);
  with 20 to 40 installations 11 in 1,500 (42 before), and in 300 pools each rank × window 12 (39), rank × class ×
  window 18 (66), rank × coin × window with the coin unknown in a third 54 (92), coin × window 28 (40), rank × coin 6
  (7), rank × class with coin rows 6 (15). The test's generator (round 5, QA Q9: five days of a patch, three classes,
  the coin unknown in a third of the runs) leaks in 1 pool of 300 a shape at 6 to 14 installations (seed 22, a `todo`)
  and in 2 or 3 of 100 at 12 to 23. What is left lies past one table: a cover of rank buckets in place of one bucket
  (eight groups), a line's remainder crossed with a second coordinate, three groups through the overlapping rank
  buckets (`(diamond, MAGE) + legend − (d4-legend, MAGE)`), stand-ins of stand-ins, combinations of seven groups or
  more, and the two tables below.
  - With the noise none of them is exact in one snapshot: a sum of k published counts is the truth give or take
    √(8k/3) (k = 4: 3.3; k = 8: 4.6), right by chance in 12 % (k = 4). Read in every pass, it is the truth plus the k
    steady shifts, give or take √(4k/3) (k = 4: 2.3; k = 8: 3.3): what one snapshot of round 4 gave. The round-3 corner
    of 12 games of 4 installations reads as 12 with σ 3.3 in a snapshot, 2.3 however often read.
  - Several combinations of the same corner (other groups, other windows) are other readings, each with its own steady
    shifts, and averaging them narrows the noise; a corner reachable many ways is read better than by one.
- **Tables the rule does not read** (QA Q12). The rule reads a table where g's nearest published neighbours meet in a
  published q, in one view.
  - A hidden q. Records (window × rank): diamond in the last 7 days, i1–i5 two games each; diamond 12 days old, i6–i10;
    no rank in the last 7 days, i11–i15; no rank 12 days old, i16; no rank 35 days old, i17 (two each). `(30d, all)`
    goes by its pair with `(patch, all)` (i17's games); published are `(7d, all)` 20/10, `(7d, diamond)` 10/5, `(30d,
    diamond)` 20/10, `(patch, all)` 34/17, `(patch, diamond)` 20/10. The table of `(7d, diamond)` with `(30d,
    diamond)` and `(7d, all)` meets in the hidden `(30d, all)` and is skipped, though `(patch, all)` above it is
    published: `(patch, all) − (patch, diamond) − (7d, all) + (7d, diamond)` is 4 games of 2 installations.
  - A table on two views. One view publishes only `gold` slices, another only `all` ones, both in 7 and 30 days:
    `(30d, all) − (7d, all) − (30d, gold) + (7d, gold)` is the older games outside gold (2 games of one installation
    in QA's data), and no view holds the table; in one view the rule would hide `(7d, gold)`.
  - QA's table audit (any pair of holders, not only the nearest) found neither in 2,600 random pools. With the noise
    each reads as 4 counts, σ 3.3 in one snapshot, 2.3 however often read; their installations are 4 published
    counts too.
- **What the noise does not move.** Which slices and rows are published, `suppressed`, whether a value is shown (its
  denominator is 10 or more in truth) and `rankable`: all of it is decided on the true counts, and no published count
  contradicts it (each stays on its side of 10 games, of a deck row's 50 and of 5 installations, and installations
  never exceed games). Two counts of one group with the same value publish one number, and groups of the same records
  publish the same numbers: a reader sees that they are equal.
- **Polling, bounds and feeding** (review M4). Within a patch a count's steady shift never changes; its cell shift
  changes whenever its group's records do, by others' games or by records sent for the purpose. The route has one new
  snapshot a day ("The pass"; before round 7 a pass ran 30 minutes after new records and 10 after a deletion), so a
  reading is a day.
  - Polling. Reading every publication and averaging takes the cell shifts away and leaves the truth plus the steady
    shifts: the rounded mean of k counts is right by chance in 33, 23, 17 and 12 % of readings for k = 1, 2, 4 and 8,
    after 12 publications as after 300, the reader never knowing which (model of 20,000 trials; round 4: right in 96,
    82, 63 and 46 % after 21 passes and 100 % after 48 to 336). Intersecting the windows of every reading pins the
    truth plus the steady shift, never the truth. The review's probe, two views of other bases with two shared games
    between passes: after 48 passes both the games and the wins of their difference were right in 12 trials of 200
    (round 4: 40 of 40), and the error stays the steady shifts' (σ 1.6).
  - Increments (QA Q15). The steady shifts of a combination are the same in every publication of a patch, so the
    difference of its means over two periods is the change of the hidden number between them, give or take only the
    cell shifts, which more publications narrow without end. QA's probe, the review's two views of other bases in two
    periods of one patch, installation 99 playing two more games with the Coin between them and winning both, shared
    games coming in every day: the change of the games, and of the games and the wins together, is read exactly with
    7 publications a period in 36 and 12 % of 200 trials, 14 in 57 and 31 %, 21 in 74 and 53 %, 30 in 82 and 62 %, 45
    in 82 and 67 %, while the level stays at 19 to 22 and 3 to 6 %. One publication a day makes that two weeks for one
    chance in three and six weeks for three in four, inside one balance patch (a new patch draws the steady shifts
    again); with a pass every 30 minutes it was two days for 98 %. It reads a change of a number that holds still
    inside each period while the groups around it change, not the number itself. Bounded by: one publication a day,
    the length of a balance patch, and the level staying inexact.
  - Bounds. A count that sits on a bound in truth (0 wins, 10 games, 5 installations, a deck row's 50) and whose
    steady shift is −2 into it is published at the bound in every pass: polling reads it exactly, one such count in
    nine, and a published 0 so read says that no record of the group did it. One snapshot reads nothing exactly at a
    bound: the count may have come from the bound and up to four values past it.
  - Feeding. Records sent for the purpose re-draw cell shifts no faster than the publications, one a day, and reach
    the same plateau, no further; deleting them re-draws nothing ("Deletion"). What they do give: a group moved across
    a decision with installations and records of one's own (5 installations and 10 games to be published, a value's
    side of 10, a deck row's 50, `rankable`, the limits of the nesting check) shows its true count where the decision
    flips, exactly, as before the noise: a share of 50 % turning rankable says its denominator is about 385 in truth
    (review n9). That takes installations and records of one's own in the group, which the thresholds never stopped
    either. Bounded by: one publication a day, the intake quota, and the rules, which leave such a reader the counts of
    published groups, from 5 installations each, to start from.
- **Approximate disclosure through overlapping buckets.** The check stops exact differences, not near ones: when
  diamond holds one game outside `d4-1`, `d4-legend − diamond` is `legend` minus that game, and with the noise give or
  take two counts' shifts. A published value that is `null` says its denominator is under 10, and its `den` says how
  far (on the same side of 10, give or take its shift). Bounded by: the slack is the remainder the other bucket keeps.
- **Overlapping rows in the data.** Cards (`overlap`) make no line, and two card rows are never compared: when card B
  is only ever in decks with card A, row A − row B is the games of A without B, unchecked by the rules and moved by
  two counts' shifts. Bounded by: each card row passes against its slice and the wider ones; the difference of two
  cards is no declared group. Two cards of the same games (two groups of the same records) are one number where their
  counts are equal and two shifts where they differ: each count of things draws its steady part by its group's own
  place since round 7 (review m14; round 6 gave both one, and a difference that stayed read exactly: the options of a
  Choose One source, `picked`, in 195 trials of 200 after 48 passes, now 46). Trinket picks (`overlap`) make no line
  either, and every game that reaches a trinket offer picks one of it: the heroes' picks minus the published trinkets'
  picks are the places of a trinket hidden for its few installations (`bg.trinket.records`, D1 review round 2, m5).
  With the noise two games of one installation read off by 1.9 games and 7 in the place sum on average in one
  snapshot, 10 and 32 at most (2,000 keys); read in every pass, by 1.6 and 7.5 on average, 5.2 and 26 at most (400
  keys, 48 passes; `view-bg-trinkets.test.mjs`). Measured again on the final noise (D1 final review, m6): at most 6.0
  games, the place sum off by 5.6 to 7.3 on average; with one publication a day, 48 passes are 48 days, longer than a
  balance patch.
- **Cards across three views (scene R)** (C3, the `todo` in `view-constructed-cards.test.mjs`). A deck list of the
  patch, the counted lists of the patch, a card and the 7-day slice add up to 3 games of one installation without the
  noise; with it one snapshot reads them exactly in 13 % of 300 keys, off by 3.2 games (RMS) and by 10 at most (C3 final
  review, m7).
- **A card's kept and opening** (review C1 m7). `mulligan.card` does not compare them: where no copy of the card came
  in the exchange, `opening` is inside `kept`, and `kept − opening`, the games that offered the card and threw it back
  (and those without a deck code of their class), is a count without wins (`kept` publishes copies) that the review's
  exact audit found under the thresholds in 3 pools of 400.
- **A parameter in the coordinates.** A query parameter that only changes the kind of row (`by`) put into `coords`
  makes groups of an unknown coordinate, which are never compared. Bounded by: the rule above and the view's review;
  the foundation cannot tell.
- **Different bases across views.** Views that count different records under the same coordinates are tied, and each
  pair in the fate is checked; but a group of one view is never subtracted from the group of another. The Constructed
  views count every record of a slice (`constructed-mulligan` since C1 round 2), so their slices are one group; a
  future view that counts a subset under the same coordinates would leave the difference unchecked by the rules. With the noise it is two counts of two places, each with a steady
  shift of its own (the view is part of the place): σ 2.3 in one snapshot, 1.6 however often read. Not closed: it
  needs each view's base as a group of the other. The Battlegrounds views share one slice, and each one's own base (the
  games with a comp, the tier rows) is checked against it, not against another's: the comps and the tier-2 row differ
  by the games either leaves out, an older app's without a comp or, for as long as reconnects happen, the games back
  from one (a comp, no whole list of tier-ups; D1 review round 2, M2). With the noise two or three games of one
  installation read off by about 2.5 games and 12 in the place sum on average in one snapshot, 11 and 55 at most (2,000
  keys); read in every pass, by 1.6 and 8 on average, 5.5 and 31 at most (400 keys, 48 passes; `view-bg-comps.test.mjs`;
  6.3 games at most on the final noise, D1 final review m6).
- **A line or a table across views** (review n6). A view that publishes a slice's totals without its rows, beside one
  that publishes the rows as slices of their own, makes a line no view holds; with windows or buckets beside them, a
  table no view holds (the second case of "Tables the rule does not read"). Their rests are not checked by the rules.
  Bounded by: where one view holds the whole table (the classes of `constructed-classes`), ties give the other views'
  slices its rows' fate; the rest is a sum of published counts with their shifts.
- **Differences in time.** Two snapshots of a view differ by the records that arrived or were deleted between their
  publications. A group's steady shift is the same in both within a patch, so it cancels; its cell shift is drawn again
  when its records changed, so the difference of its published counts is the true difference give or take two cell
  shifts (σ 1.6, right by chance in 23 %); a group whose records did not change keeps its numbers. Read over many
  publications, it is the increment above. What bounds it besides: one publication a day, so the difference is a day of
  every installation's records; the route serves the current snapshot only; the records carry no name or id. A
  deletion makes no snapshot: the views that took its records answer `rebuilding` until the next publication, which
  counts a day of other records as well ("Deletion"), and deleting and sending records to move a group is "Feeding"
  above. A forget still marks the border of two periods to the minute (the views went to `rebuilding` then), so the
  difference of the two periods' averages is the deleted records as an increment (QA N6, `forgetdiff.mjs`, 200 trials:
  an installation of 3 games with the coin, all won, forgets beside one that keeps 2). Its games read exactly in 18 %
  of trials from the pair around the forget, 40 % from 7 publications a side, 58 % from 14; its games and wins in 4,
  16 and 36 %. The group's own count in the first period alone reads exactly in 18, 23.5 and 24.5 %.
- **One count as a count and as a mean's sum** (review m14 (c), E1). `arena-classes` publishes a class's wins as its
  win rate's `num` (named `wins`) and inside its mean of wins (`wins.sum`): two steady parts, the sum's times the values'
  root mean square, since a count and a sum live in other scales. Read together under feeding (a run of known wins
  added before each publication), the review's probe on 300 keys and 96 publications: with runs of 0 to 12 wins the
  error's RMS is 1.19 by `num` alone and 1.15 with the sum (exact under 104 keys, then 101); with runs of 0 to 3 wins,
  1.16 and 0.84 (104, then 141). QA's probe (150 to 300 feedings): by `num` 60 of 200, by the sum 8 to 14, by both 58
  to 61, by a regression on the changing root mean square 1. Bounded by: the sum moves by values' worth, so it adds
  little where the values spread and more where they are narrow.
- **The steady part drawn again with the same records** (review m15). Groups of the same records share the place that
  sorts first, the patch window before its 30 and 7 days since round 7, so the start of a patch leaves the patch
  window's numbers as they were (the review's probe: unchanged under 300 keys of 300, round 6 changed under 292). What
  is left: the unknown build's 30 days draw a new steady part at every new patch (`unknown@<newest patch>`: under 299
  keys of 300 in the probe), and a group whose twins change while its records do not takes another place. That
  happens to its 7 days, once the last older record leaves its 30 days. It happens across views too (review n13):
  when a twin in another view with another base gains or loses a record (the class of `constructed-classes` and the
  same class of `constructed-mulligan` are twins while every game of the class has a mulligan record, and one game
  without it parts them); when a deploy adds or removes a view whose groups are tied to existing ones; and on the day
  a view that sorts first fails. QA Q20: a copy of a view under a key that sorts first moved the other view's numbers
  under 97 keys of 100, under a key that sorts last under none; a view that sorts first failing for a day moved the
  other's numbers under 98 keys of 100 that day, back under 100 of 100 the next. Its published counts then move by the
  difference of two steady parts, exact in that pair of snapshots, and at |d| = 4 both parts are known. Bounded by:
  one draw a patch for the unknown build, whose 30 days roll every day anyway (the difference of two days cancels its
  steady part already); a change of twins needs records to leave or come around the group, a deploy or a failure; the
  views of wave 2 go out in one deploy, so their first publication has nothing before it.
- **What a withdrawal tells.** Which views a forget withdrew, and when, says which views took that installation's
  records: their line and modes, not what it played in them ("Deletion").
- A slice whose rest is a rare trait (a region, a legend place, a single player) is added only after hearthpulse-legal
  (LEGAL L-m1).

## Noise (A6 rounds 4 to 7)

The owner's decision of 2026-12-01 ("правило 2×2 + шум": a steady shift of a few games, so that exact subtraction is
impossible while the shares of large slices barely move): besides the rules of "Nested groups", every count a view
publishes moves by a shift of two parts. Round 4 had only the second, drawn again with every change of a group's
records, and a reader polling the route averaged it away (review M4); the first part is the steady shift.

- **The steady part.** Drawn by where the group is published, its place, and by the count's name: the view, the line,
  the patch (the unknown build with its line's newest patch), the window and the coordinates (a missing bucket as its
  first value), under the noise secret (SHA-256). It holds for a whole patch, whatever the records, and a new patch
  draws it again. Groups of the same records ("Twins") share the place of the one whose place sorts first, the windows
  in the order patch, 30 days, 7 days (round 7, review m15: the patch window outlives the other two when the next
  patch starts), so their games and installations, drawn by their role, are one number, and a reader gets one steady
  draw of their records, not one a window. A count of things is drawn by its group's own place and its name (round 7,
  review m14, QA Q14): groups of the same records with other values under one name draw apart, where round 6 gave
  them one steady part that their difference cancelled. One value of such groups, a count or a mean's sum or squared
  deviations, takes the draw of the first of them to publish it, in any view (round 6 within a view, review C4 m6;
  round 7 across views): a source and an option offered in all its choices publish one number for their offers though
  the view counts them under `count` and `den`, and a class with one archetype one number for its wins in the classes
  and in the archetypes. A group's place is worked out once a pass.
- **The cell part** (round 4). Every installation id gets a secret word (SHA-256 of the noise secret and the id); a
  group's cell key is the sum, over its installations, of a mix of that word and the installation's number of records
  in the group, modulo 2^32; the part is picked by mixing the cell key, the count's value and the secret. The same
  records per installation and the same value give the same part in every view, window and pass; one record more or
  less changes it. The key reads the installation id the group's `installs` are keyed by: a number given to an
  installation for one pass (A11, for speed) is fine only if the cell key is still made from the stable id, else a
  record elsewhere would change the part of an unchanged group and polling would average it away (C2 translation).
- **The shift** is the sum: each part −2, −1, 0, +1 or +2 with weights 1, 2, 3, 2, 1 out of 9 (mean 0, variance 4/3),
  so −4 … +4 in all, σ 1.6, unbiased. Sums of a MEAN move by both parts with a fraction each, times the values' root
  mean square; the squared deviations by both parts times the variance, so an interval never closes while the values
  differ (QA Q10).
- **What one snapshot, polling and feeding give.** One snapshot: a count is the truth give or take σ 1.6, k counts
  √(8k/3); a third of the steady and a third of the cell parts are 0, a count is right by chance in 23 %, and the
  reader never knows which. Polling, one publication a day: the cell parts average away in about a dozen
  publications, the steady parts stay, and the mean of k counts is the truth give or take √(4k/3) for the whole patch;
  a change between two periods of a patch is read by the cell parts alone ("Known limits", polling and increments).
  Feeding: records sent for the purpose reach the same plateau, no faster than the publications, and moving a group
  across a decision with installations of one's own reads its true count where the decision flips.
- **Accuracy** (round 5, 20,000 keys a size, 3 games an installation, 2 at 10 games): a win rate of 50 % moves by 12.9
  points on average at 10 games (99 % within 40, at most 42.9), 3.0 at 50 (9.2, 13), 0.7 at 200 (2.3, 3.1) and 0.15 at
  1,000 (0.5, 0.6); a row's share of 20 % by 0.67 points at 200 games (2.0, 2.4) and 0.13 at 1,000 (0.4, 0.5). Round 4,
  with the cell part alone: 9.1, 2.1, 0.5 and 0.1 points. A value of 10 games has a Wilson half-width of ±28 points and
  is never rankable. Means move more than shares on a screen (round 7, QA N5; 2,000 keys a size, QA's `meanrank6.mjs`):
  the mean place of 10 games (places 1 to 8 alike) by 0.73 of a place on average and by 3.0 at most, of 30 games by
  0.31 and 1.4, of 60 by 0.15 and 0.65, of 160 by 0.06 and 0.26; the mean wins of Arena runs (0 to 12) by 0.56 and
  3.0 at 10 runs, 0.22 and 1.1 at 30, 0.04 and 0.21 at 160; about 40 % more than round 4's cell part alone. A mean of
  10 is never rankable either, and no interval closes or leaves 1..max (QA Q10, Q11).
- **What moves.** Everything the helpers publish: `totals(...).games` and `.installs`, `count(...)`, `installs(...)`,
  a RATE's `num` and `den` (its value and interval come from the moved counts), a MEAN's `n`, mean and interval, a
  PLACEMENT's `n`, mean, interval and each place of `dist`. A count equal to its group's games is that group's own
  count, so a slice's `games`, its RATE's `den` and the `num` of a row's share agree; a row's share of its slice is
  `rate(row, slice, slice)`, since with `rate(row.games, slice.games, slice)` the `num` is a count of the slice under
  its name `num` (and several rows' shares on one slice throw `noise_name`).
- **Bounds.** No count goes under 0, `num` never over `den`, a group's games and installations never under
  `minInstalls` and its installations never over its published games. A count of things more than its group's games
  (a thing every record has: a source's choices, an option's offers) is at least `minInstalls` in truth and is never
  published under it either; one under the games (wins) has no such floor (round 6, review C4 m6). Every count stays on
  its true value's side of `minGames`: games, a RATE's `num` and `den`, a MEAN's `n`, each place of a PLACEMENT, a
  `count` (round 6: in round 5 `num`, the places and a `count` kept no side, so one count published as a `count` and as
  a `den` read as two numbers near 10). A deck row also stays on its side of `minDeckGames`, and a placement's mean
  and interval within 1..max (QA Q11). So no published count contradicts what the true counts decided. A count
  published at a bound may have come from the bound and up to four values past it, fewer where another bound is near
  (review m12): the side tells on which side of 10 a count of wins or places lies, as the shown value already told for
  a denominator, and a count of things under 5 that it is under its group's games.
- **Read on the true counts.** The thresholds, the nesting check, the sides of the bounds and `rankable`.
- **The secret.** The pool makes 32 random bytes the first time a pass needs them and keeps them in `snap` row
  `records-key`, in the pass's transaction, with one line `records_noise_key` (`made`, or `replaced` when a view row
  was there before; review m13); no route reads the row and no deletion withdraws it. The noise secret is HMAC(that key,
  "records-noise"). It is no host setting and never served, logged or sent; whoever can read it can read the records
  too. It goes with the database in a backup. A row that is not a key stops the pass (`records_refresh_failed`, cause
  `records_noise_key_invalid`) and is never overwritten (review m10): the operator puts the key back or deletes the
  row, and a new key moves every count once, which gives anyone who saved the old numbers a second reading
  ([LINUX-RUNBOOK](../server/pool/deploy/LINUX-RUNBOOK.md), "Record views", also on restoring an older copy).
- **Tests.** `recordsKit` publishes without noise unless given a key (`recordsKit({noise: NOISE_KEY})`), so numbers a
  view's test works out by hand stay exact; `refresh(db, {noise: null})` is the same switch, and without the option the
  pass uses the pool's key. Names are checked without a key too. `steadyNumbers(build, ask)` (`records-audit.mjs`) runs
  a view under 32 keys and lists the whole numbers no key moved: a view's test expects only `suppressed` and its
  coordinates there. A list sorted by its published counts keeps a count on a bound in its last place under every
  key: compare such a list by its coordinates, not by its order. A group of 5 games of 5 installations sits on two
  bounds at once (its installations not under 5 nor over its published games): its installations stay at 5 under a key
  with a chance of 0.85, so under 32 keys one such count in 200 is taken for one written as it is (QA Q16; two records
  an installation: 0.61, 10⁻⁷ under 32 keys). A fixture declares its installations through `installations(kit,
  {installs, perInstall = 2, from}, make)` (`records-audit.mjs`), which gives each two records at least; a group of a
  part of them (the games won, going first) needs two of each as well.

## A deriver (`derive/<name>.mjs`)

```js
export const name = 'deck';        // [a-z][a-z0-9-]*, unique
export const order = 10;           // derivers run in this order (deck 10, archetypes 20)
export const version = 'deck-1';   // part of every envelope's `derivers`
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
when unclear; the version is the dictionary's (`arch-YYYYMMDD-<hash>`), `arch-none` without one. The opponent's
archetype reads only the `body.oplays` cards of its starting deck, as the app's `ArchetypeGuess` does: a row
`[turn, card, 1]` (made during the game, taken from the player, the Coin) is left out, a row `[turn, card, 0]` counts,
and `[turn, card]` rows all count, as before. An app before the flag sends only those; the app with it sends them for a
game whose history row has neither a mulligan nor `opponent_cards` (Arena, Brawl, a game picked up after its mulligan
with no opponent deck card in its row). Stored records of an app before the flag answer as they did, so the flag changes
no version; a pool before it keeps the rows and drops the flag.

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
| `available: true` | published; `stale: true` when the numbers are older than the publication they should come from: this view failed in the last publication, or the day's publication is 15 minutes late or more (records that came in since are no reason: they wait for the next day by rule) |
| `not_published` | the view was never published |
| `rebuilding` | the view was withdrawn by a deletion (a forget of an installation whose records it took: every slice of it), or was published under other rules; the next day's publication brings it back |
| `no_window` | the requested window is not in the snapshot; `windows` lists those that are |
| `unsupported_mode` | the view's `unsupported(params)` said so |
| 400 `invalid_query` | an unknown or repeated parameter, a value a validator refuses, a malformed `window` or `patch` |
| 404 `unknown_view` | no loaded view has that key |
| 503 `records_off` (`retry-after: 60`) | every view is off: `data/balance-patches.json` is missing or malformed; the app shows "offline" and asks again |
| 404 `not_found` | any other path under `/v2` (nginx passes the whole `/stats/v2/analytics/` prefix) |
| 405 | not GET (behind nginx: 403) |

`published` is the time (ms since 1970, UTC) of the publication an answer serves: once a day, a minute or so after
04:00 UTC, so every answer of a day carries the same one. An answer that serves none
(`not_published`, `rebuilding`, `unsupported_mode`) has `published: null`, `data: null`, `period: null` and
`windows: []`; `no_window` serves the snapshot's `published`, `stale` and `windows` with `data: null` and
`period: null`. A reader (A5, K6) takes `published: null` as "not published": not an error, not a time 0.

No answer holds an install id or a record id: the pass refuses to publish a snapshot in which an install id or a
record id of the pass appears (`records_view_failed`, `stage: install_id` or `record_id`). A deck code of a single
game is the view's rule, not the pass's: deck rows come from `ctx.stats.deckRows` (50 games, 5 installations).

## Deletion

The owner's decision of 2026-12-01: a deletion takes away the numbers it is in at once, and publishes no new snapshot
until the next day's publication. A new noisy snapshot after each deletion would be one more reading to average, and
one rebuilt with the same noise would differ from the one before by the deleted records alone. The coordinator's of
the same day (A6 round 8): the whole view goes, not the slices the records are in, so a withdrawal does not tell what
the installation played.

- **A forget** (`POST /v1/events/forget`) withdraws, as a whole, every published view whose publication took that
  installation's records, in the forget's own transaction (`forget(db, iid)` of `index.mjs`, called by `src/events.js`
  through `env.RECORDS` before the delete; a forget that fails withdraws nothing). Every slice of such a view answers
  `rebuilding` until the next publication, which counts without the deleted records; the other views keep the numbers
  they had, and nothing is rebuilt. Once the forget commits the service logs a line for each view it withdrew,
  `{"ok":true,"status":"records_withdrawn","view":…,"withdrawals":…}`: the view and how many forgets withdrew it
  since its publication, nothing of the installation; `/healthz` has the same counts by view
  (`records.withdrawals`).
- **Which views.** A publication writes, for each view, its index: the installations whose records it took in any of
  its windows (`snap` row `records-in:<view>`, their keys, 16 hex characters of SHA-256 of the install id each: no
  install id is kept outside the records). Every record the view took counts, not only those a published number stood
  on, so whether a view goes depends on its line, modes and windows alone, never on whether the groups of the
  installation's class or archetype were published. A forget withdraws each view whose index holds its key
  (`body = ''`), takes the key out, and counts the withdrawal (`records-out:<view>`, with the snapshot's `built`); a
  view it finds withdrawn already counts it all the same. Every index is read, also that of a view that no longer
  loads, so no key of the installation is left. An index that cannot be read withdraws its view, with one line
  `records_index_unreadable` once the forget commits, as `records_withdrawn` (a forget that rolls back says nothing,
  review n11). A view that failed in the last publication keeps its index with its snapshot, so a forget withdraws
  what is served. The next publication replaces every index and drops the counts.
- **The clean-up** deletes records older than 180 days, which no view of the last 91 days read (the pass reads 90),
  so it withdraws nothing. Only a publication older than that, of a pool that published nothing for three months, is
  withdrawn as a whole when the clean-up deletes a record it read, and its index and count of withdrawals go with it,
  served or withdrawn by a forget before, so no key of an installation outlives the records the publication read
  (review n12). A publication read from 89 days before its publication day, which for a pass before 04:00 is the day
  before `built`'s, so the clean-up looks from 90 days before `built`'s day (review m16). The minute's clean-up that
  finds nothing old touches nothing.
- **An installation the publication did not count withdraws nothing**: records sent after the publication and
  forgotten before the next are in no published number.
- **Why the whole view.** Withdrawing only the slices a deleting installation's records were in (round 7) told, by
  which slices went to `rebuilding`, the formats, rank buckets, class and archetype it played: someone who used the
  right to deletion is not to be described so. The whole view tells which views took its records, which is their line
  and modes: the views of wave 2 take every mode of their line (Ranked; solo and Duos; Arena games and run summaries,
  of which the Arena one counts only the runs), so a withdrawal tells Constructed, Battlegrounds or Arena, and the
  minute. It names no one: telling whose it was needs knowing who switched off sharing at that minute. A view whose
  modes are fewer than its line's (Duos alone beside solo) tells that mode too, so a new view takes its line's modes
  unless its numbers need fewer. Withdrawing every view at every forget would tell nothing more and blank the lines the
  installation never played.
- **The index is a view's, the ties are a line's** (review n14). The nesting check ties groups across the views of a
  line (a window there is its line, patch and window), while a forget goes by each view's index. A view with fewer
  modes than another view of its line (Duos alone, a view of Arena games beside E1's runs) shares the fate of its
  groups with views whose records it does not take: a forget that withdraws those leaves it served, with a set of
  hidden groups decided with the deleted records. Nothing needs it now: every view of wave 2 takes all the modes of
  its line, but E1 (`arena_run`), which is alone in its line. Before such a view is added, either it takes its line's
  modes, or a view's index holds every installation its line's views took.
- **Misuse** (a known limit). One fake installation with one record can keep the views of that record's line
  withdrawn every day: send the record before 04:00 UTC, let the publication count it, forget it after; each view of
  the line that takes the record's mode is off from that minute to the next publication. One record for each line,
  three records and two requests a day, keeps all three lines off, and the same install id serves every day: the
  forget takes its key out, the next day's record puts it back (QA's probe `abuse.mjs`: each line it sent a record in
  had numbers 1 minute of 1,440 a day; the views of a mode it sent nothing in had them all day). What bounds it: a
  forget withdraws only the views that took its installation's records, once (its key goes with it; one more needs a
  record counted by another publication); nothing it does outlasts the next publication; it reads nothing (no snapshot
  is rebuilt, so no reading comes of it); while own numbers are withdrawn the app shows the data API's, with their
  source (hearthpulse-analytics, "Availability"). The `records_withdrawn` lines and `records.withdrawals` show it
  (LINUX-RUNBOOK, "Record views", says when to tell the owner).
- **What withdrawals cost** (review m19, QA N6; a model, not a measurement). The app sends a forget whenever an
  installation that has sent records switches sending off (`GameStatsQueue.Withdraw`), a switch off and on again in
  Settings included, and each one keeps its line off from that minute to the next 04:00 UTC. Take the forgets of the
  installations a line's publication counted as a Poisson stream of λ a day at random times: λ = installations × the
  share of them that switch off in a month / 30, the shares being assumptions. The line is then off at t hours after
  04:00 UTC with probability 1 − e^(−λt/24), and off for 1 − (1 − e^(−λ))/λ of the day:

  | λ a day | for example | off at 20:00 Moscow | at 23:00 Moscow | share of the day |
  |---|---|---|---|---|
  | 0.1 | 300 installations, 1 % a month | 5 % | 6 % | 5 % |
  | 0.3 | 300 and 3 %, or 1,000 and 1 % | 15 % | 18 % | 14 % |
  | 1 | 1,000 and 3 %, or 3,000 and 1 % | 42 % | 49 % | 37 % |
  | 3 | 3,000 and 3 % | 80 % | 86 % | 68 % |

  So one opt-out a day leaves 42 % of the evenings without the line's own numbers, and 3,000 installations that each
  switch off once in three years (λ ≈ 2.7) leave it off about two thirds of the time. A fake installation needs no
  model: one a day, timed after 04:00, keeps its line off the whole day. Production had one pilot installation on
  2026-12-01 (review), so none of this shows yet. What can change when it grows, for the owner to choose later (none
  is chosen here):
  1. A deletion takes effect at the next publication instead of at once: the numbers stay through the day. This
     changes the owner's rule of 2026-12-01; whether a day still counts as without undue delay is for
     hearthpulse-legal.
  2. A short-lived log of forgets with the client address, to find a fake installation. The pool keeps no access log,
     and this one would be personal data of its own.
  3. A bucket of the deleted records' count in `records_withdrawn` (1, 2–9, 10+). It tells an installation of one
     record from a player, and tells the operator more about the one who deleted.

`withdraw(db)` withdraws every view as a whole (`body = ''`), for an operator or a test: they answer `rebuilding` until
the next publication. None of it touches the noise key (`records-key`): it belongs to no record.

The summary and the pair table of `src/events.js` follow the same rule since A12 (before it, a read built them again
after each forget, and the two readings gave the deleted records exactly). They keep no index: a forget withdraws both
when the installation has a record of the 31 days they read, and the clean-up when it deletes a record their
publication read; they answer `"updated":null,"reason":"rebuilding"` until the next publication. Their numbers have no
noise, so the difference of two days' publications reads more of a deletion than a view's does ([game-stats.md](game-stats.md),
"Known limit: publications in time").

## Fields the pool accepts for these views (K1)

| Key | Where | Rule |
|---|---|---|
| `build` | every record, also `arena_run` | integer 1 … 99,999,999, else the field is dropped and the record kept |
| `band` | `mode: ranked` with `rank: diamond` | only `"d4-1"`; anything else, or another rank, drops the field |
| `bg.comp` | `bg`, `duos` | a tribe (`[A-Z0-9_]{2,24}`) or `MIXED`, else dropped |
| `bg.choices[i][5]` | `bg`, `duos` | the main tribe of the player's own board when the pick opened, `[tribe, n, size]` (TASK-2026-12-02-bg-overlay-redesign K2): a tribe or `MIXED`, n 0–7 minions of it among size 1–7, n ≤ size; an invalid element is dropped alone and the pick stays; a pick of 5 elements is taken as before |
| `bg.hp` | `bg`, `duos` | the player's hero power uses `[turn, card]` (K3): turn 0–200, a card id; at most 200; a bad row is dropped and the rest kept, anything but a list drops the field; `[]` is kept (a game seen from the hero pick without a use) |
| `arena_run` | a record of its own | `{id, day, mode: "arena_run", app?, build?, run: {kind, cls, wins, losses}}`: `kind` `arena` (loss limit 3) or `underground` (5); `cls` a class; `wins` 0–12; the run is over (12 wins or the loss limit, not both), else the record is refused; no deck (no metric reads one: a `run.deck` is dropped); no `res`, stored with `fmt = null` |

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
- `/healthz` → `records: {built, next, views, published, withdrawn, withdrawals, failed, passMs, under0}`: the time of
  the last publication and of the next (in the past when the day's is late), the view rows published and withdrawn,
  the views forgets withdrew since with how many forgets each (`{"<view>": n}`), the views that failed in it, how long
  it took, and the groups it hid for a corner under 0 (review n7: a view whose groups stop nesting would show there).
  Checking the hour after a deploy: LINUX-RUNBOOK, "Record views".
- A deploy publishes nothing new by itself: the views of a new version answer `rebuilding` and new views
  `not_published` until the next publication at 04:00 UTC. Only a pool with no publication in the current publication
  day publishes at its first pass, as production does at its first deploy of the daily rule (the state row of its
  earlier passes holds no publication day, QA Q18); before 04:00 UTC that first publication is the day before, and
  04:00 publishes the day (review m16).

## Tests

`server/pool/test/records-kit.mjs` gives a view test a pool in memory with the real schema, a frozen clock
(2026-11-26 12:00 UTC, after that day's publication hour), `add(install, ...records)` through `validateEvent`,
`refresh()`, `answer(view, query)` (the K4 envelope), `request()` (status and body), `forget(install)` (in one
transaction, as the service runs it), `prune(today)`, `advance(ms)` and `nextPublication()` (the clock to the next
day's 04:00 UTC) and the views, derivers and patches the test gives (each checked against the loader's contract); its
stopwatch stands still (`passMs` 0) unless a test gives its own `timer`. A view's test that publishes again in a day
passes `force: true` or moves the clock to the next publication. A view's test of a forget forgets an installation
the publication counted, and asks a slice without its records as well: it answers `rebuilding` like the others; after
`nextPublication()` and `refresh()` the numbers come back without it. `records-periods.test.mjs` (windows, AC4),
`records-framework.test.mjs` (thresholds AC5 and their floors, deletion AC6 and the clean-up's first day and indexes,
one publication a day, a pass before 04:00, deploy 1's state row, a clock set back, `passMs`, loader and catalogue
AC8, failures), `records-deletion.test.mjs` (which views a forget withdraws and which it leaves, the
index, the count of withdrawals, a view that failed, an index that cannot be read), `records-nesting.test.mjs`
(nested groups, worked out by hand), `records-http.test.mjs` (route AC7, nginx include; its passes run at noon UTC
of the records' day, so the hour of the run does not matter), `record-fields.test.mjs`
(fields AC3), `derive-deck.test.mjs` (the deck deriver, its cache, the 2^31 − 1 boundary), `records-disclosure.test.mjs`
(the witnesses of QA and review, the table rule with its walk past hidden neighbours, its rounds, a Battlegrounds
table and a corner under 0, ties across views and the same records under other coordinates, through the pass and
random small pools with windows, three classes and an unknown coin, each snapshot audited exactly by
`records-audit.mjs`; one known seed is a `todo`), `records-noise.test.mjs` (the noise: its two parts, polling and the
review's probe, places and patches, the start of a patch, groups of the same records in one view and across views,
names, bounds and the side of every count, a source's offers beside its option's, installations, `rankable`,
intervals, the key and its lines, `steadyNumbers` and `installations`). The kit
publishes without noise unless a test gives it a key (`NOISE_KEY`). Run with `node --test server/pool/test/*.test.mjs`.

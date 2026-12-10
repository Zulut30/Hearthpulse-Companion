# Analytics metrics catalog

Every number our statistics will show has one definition here before it is computed: unit, numerator, denominator,
the fields it needs, how missing data is treated, grouping, the small-sample rule and where it is shown. The machine
copy is [analytics-metrics.json](analytics-metrics.json) (catalog `version: 1`); `AnalyticsCatalogTests` keeps the two
in step and checks every field against the field matrix. A changed definition is a new metric `version`; a changed
computation of an implemented metric is a new `rulesVersion`.

## Rules for every metric

- **Unit.** One observation by one participating installation (a game capture, a draft pick, a card instance). Several
  clients' observations of the same lobby are not called unique matches: there is no safe way to join them.
- **Fitness.** A metric names the per-metric eligibility it needs ([ADR 0013](adr/0013-per-metric-eligibility.md));
  `completeForAggregation` is not loosened for it. An observation that is not fit is left out of both numerator and
  denominator.
- **Patch.** A metric over source captures groups by `start.build`; `null` is its own "unknown" group. Builds are never
  mixed to reach a sample. A view over game records groups by balance patch instead: builds that change no card are
  one patch, and two balance patches are never merged ([ADR 0014](adr/0014-record-analytics-and-balance-patches.md),
  [windows](#rules-for-every-record-view)).
- **Small samples.** Shown honestly as missing (`null` with `small_sample`), never padded. Every published number
  covers games of at least 5 installations (`owner`, the hash of the install id), counted among the observations that
  number is made of; below that the number is `null`. Above it, a value with fewer than 10 in its denominator keeps
  its counts but its value, interval and distribution are `null`. Server rules: [analytics-api.md](analytics-api.md).
- **Uncertainty.** Shares carry a Wilson interval (z = 1.96); means carry mean ± 1.96·s/√n and are `null` below n = 2.
- **Hidden information.** Only what the local player saw: their own offers, picks, results and places, the public
  format, Arena kind and build. No names, BattleTag, account, game or deck ids.

## Areas and metrics

| Area | Metric | Status |
|---|---|---|
| Game results | `results.winrate`, `results.ties`, `results.duration` | defined |
| Game results | `results.by_class` | needs fields |
| Battlegrounds places | `bg.placement`, `bg.duos.team_placement` | defined |
| Heroes and trinkets | `bg.hero.offer_pick_placement` (`bg-hero-1`) | **implemented** |
| Heroes and trinkets | `bg.trinket.offer_pick` | needs fields |
| Shop and discovers | `bg.shop.actions`, `bg.discover.offer_pick` | defined |
| Shop and discovers | `bg.shop.offer_pick` | needs fields |
| Economy | `bg.economy.actions` | defined |
| Economy | `bg.economy.gold_left` | needs fields |
| Combats | `bg.combat.round_result`, `bg.combat.sim_vs_actual` | needs fields |
| Builds | `bg.build.final_board` | needs fields |
| Arena | `arena.draft.offer_pick` | defined |
| Arena | `arena.run.wins` | needs fields |
| Mulligan | `mulligan.keep` | needs fields |
| Mulligan | `mulligan.pair_winrate` (`mull-pairs-1`) | **implemented** |
| Constructed meta, and the record views of the other areas | `mulligan.card`, `constructed.archetype`, `constructed.class`, `constructed.matchup`, `constructed.deck`, `constructed.card`, `constructed.choice`, `bg.hero.records`, `bg.trinket.records`, `bg.comp.records`, `bg.tierup.records`, `bg.curve.records`, `bg.heropower.records`, `arena.class.runs` | in each [section below](#metrics-over-game-records) |

Statuses: `implemented` — computed end to end; `defined` — every field exists (`have`/`derived`), no computation yet;
`needs_fields` — a field is `add` (a later F1 round) or `unavailable`, so the number does not exist yet.

## The implemented metric: `bg.hero.offer_pick_placement`, rules `bg-hero-1`

Unit: one Battlegrounds solo game capture. Window: `start.day` in [today − 30, today]. Group: `start.build`.

- `offered(h)` — captures fit for `offers` whose hero offer contains `h` (once per capture).
- `picked(h)` — of those, captures whose pick is `h`; `pickRate = picked / offered`.
- `placement.n(h)` — captures fit for `offers` and `outcome` whose pick is `h`; `mean` place; `dist[0..7]` counts places
  1..8; `top4 = #(place ≤ 4) / n`; `first = #(place = 1) / n`.
- Every number needs 5 distinct installations (`owner`) among its own captures: the hero row — installations it was
  offered to (else it is not listed, only counted in `suppressed`); `picked`/`pickRate` — installations that picked it;
  `placement`/`top4`/`first` — installations that picked it and have a place. Below that the number is `null`.
- Above that, a value with fewer than 10 games in its denominator keeps `num`/`den` (`n`), but `value/low/high`
  (`mean`) and `dist` are `null`; a row is `small_sample` when any of its values is `null`.
- Limit: the offer is the one at the moment of the pick. Heroes rerolled away are not in `offered(h)`, so their offer
  frequency is understated; that is a separate metric later.

Source: result v2 facts `offers[kind = bg_hero]` and `outcome.placement` (see the
[CLI contract](../tools/Hearthpulse.SourceWorker/README.md#source-v2-and-result-v2)); the server re-checks both
against the source rows. API: `GET /stats/v2/analytics/bg/heroes?mode=solo`.

## The implemented metric: `mulligan.pair_winrate`, rules `mull-pairs-1`

Opening-hand card pairs (plan 2.4.2). Unlike the metrics above it is computed from the **compact game records**
(`/v1/events`, table `e`, [game-stats.md](game-stats.md)), not from source captures, so its fields are the
`record.*` rows of the field matrix and it needs no eligibility.

Unit: one game record of one installation. Sample: Ranked, Standard or Wild, with one of the game's classes
(`GAME_CLASSES` in `server/pool/src/events.js`; a record naming any other word is left out), a result `W` or `L`
and a mulligan; `day` in [T − 30, T], T the publication day (from 04:00 UTC to the next), both ends included (a record
dated tomorrow by a clock that runs ahead is stored and waits a day). Group: format × class.

**What it is.** An observed association: how the games went in which players kept both cards, against the games in
which they kept one or neither. It is not a causal effect of keeping them and not a proven gain, and the texts say
"in games where both were kept the win rate was …", never "keeping both wins …".

- For every pair of **different** cards `a < b` offered together in one opening hand, the record falls into one of
  four disjoint cells by what was kept: `both`, `onlyA`, `onlyB`, `none`. Each cell is `[games, wins]`.
- The pair's own number is `both`: numerator wins, denominator **games where both cards were kept**.
- The comparison cells are the pair's own base numbers: every game in them had both cards on offer, so it comes from
  a deck that holds both. The class's totals are deliberately not the base: two cards of one strong archetype both
  win more than the class does, and "pair win rate − (class + card a + card b)" would call that an anti-synergy.
- Pair difference = `p(both) − p(onlyA) − p(onlyB) + p(none)`: how much better the games with both kept went than
  the games with each kept alone add up to.
- **Thresholds.** A pair is listed from 200 games in `both` of at least 5 installations (distinct `iid`), else it is
  absent. A comparison cell under 5 installations or under 10 games is `null`. At most 200 pairs a group, most
  played first. Nothing is padded or borrowed from another group.
- **Uncertainty.** The cells are disjoint, so the nominal 95 % interval of the *difference* is
  `± 1.96 · √(Σ p(1 − p) / n)` over the four cells (each share smoothed by one win and one loss). The app shows a
  pair only with all four cells, 30 games or more in each comparison cell, a nominal interval that excludes zero and
  a difference of at least 1.5 points (`MulliganGuide.PairEffect`). Two separate intervals of two win rates are not
  this test. This is a filter against noise, not a proof.
- **The interval is nominal and too narrow.** It leaves out: repeated games of one installation (counted as
  independent, because only counts are published; `installs` is published beside them); the patches mixed in the
  30-day window (the rules do not read the game build, which older records lack); the selection by the keep decision (who keeps both, and against
  what, is the player's choice); and the many pairs looked at with no correction. The app marks it "approximate".
  A pair everybody keeps has no comparison cells and therefore no value.
- **Deletion and withdrawal.** The table is published once a day at 04:00 UTC with the summary and is never built by
  a read (A12; game-stats.md, "Deletion"). `POST /v1/events/forget` of an installation with a record of the 31 days it
  read, and the clean-up when it deletes a record its publication read, withdraw it in the same batch as the records
  until the next day's publication (the route answers `updated: null`, `reason: "rebuilding"`, no pairs) and raise the
  deletion fence: row `events-rev` of `snap` counts deletions, a build notes it before it reads the records and
  publishes (one batch, summary and pair table together) only if it has not moved; otherwise it publishes nothing and
  counts again from the records that are left, three times at most, then fails until the next run. So a forget that
  lands between a build's reads and its write is never published by that build, on D1 as in the Node service. The
  app reads an answer without a table as no pairs, keeps an answer for 6 hours and keeps **no older copy** for the time
  the pool is down (a known withdrawal cannot be promised and an older answer shown); an expired copy, or one dated in
  the future after a clock change, is deleted before the pool is asked. Pairs in memory are looked up again every
  5 minutes of a mulligan, and dropped when the pool no longer publishes them or its address changes.
- **Display.** The mulligan panel of both apps: the flag on both cards, and in the card tooltip and the summary
  details the observed difference, its approximate interval, the games with both kept and the label "Hearthpulse
  statistics" (our own numbers; never "Hearthpulse data", which names the external ones). The difference is
  **shown only**: it does not enter the keep/replace call or the estimate of the hand, which are what they were
  before this metric existed (docs/mulligan-v2.md).

API: `GET /v1/events/mulligan-pairs?fmt=standard|wild&cls=<CLASS>` (both pool entrypoints; `server/pool/README.md`).
Status on 2026-11-15: computed end to end in code and tests; the production pool holds no records, so the route
answers an empty list and no pair line is on any screen.

## Metrics over game records

Game records are the main path of our own numbers ([ADR 0014](adr/0014-record-analytics-and-balance-patches.md)):
most of their fields are in the record already (this task adds the build, the Diamond 4–1 band, the final comp and
the Arena run summary), each record carries its installation for the five-installation floor, and a forget deletes
them. The Node pool computes one view per metric in `server/pool/node/records/` and answers
`GET /stats/v2/analytics/records/<view>` from the published snapshot, without recounting (route, envelope and answer
states: `docs/analytics-records.md`). Source captures stay the audited path: `bg.hero.offer_pick_placement` stays as
the capture-side check of `bg.hero.records`. `mulligan.pair_winrate` (`mull-pairs-1`, `events.js`) keeps its 30-day
window over all builds until a new rules version moves it into these windows.

Where a metric over source captures and a metric over game records describe one product, the record metric is the
main path and the capture metric names it in `mainPath`:

| Over source captures | Main path, over game records | The capture metric |
|---|---|---|
| `results.by_class` | `constructed.class` (the deck and opponent-class groups: `constructed.deck`, `constructed.matchup`) | needs fields, no screen |
| `bg.hero.offer_pick_placement` | `bg.hero.records` | implemented, the server's cross-check |
| `bg.trinket.offer_pick` | `bg.trinket.records` | needs fields, no screen |
| `bg.build.final_board` | `bg.comp.records` | needs fields, no screen |
| `arena.run.wins` | `arena.class.runs` (the draft helper stays `arena.draft.offer_pick`, over captures) | needs fields, no screen |
| `mulligan.keep` | `mulligan.card` | needs fields, no screen |

### Rules for every record view

The machine copy is `records` in the JSON (task contract K3).

- **Unit and modes.** One record of one installation: a game, or one finished Arena run (an `arena_run` record). The
  Constructed views read Ranked Standard and Wild only: Casual, Brawl, Classic and Twist are not counted (players
  behave differently there). Solo and Duos are never mixed, nor Arena and Underground.
- **Balance patches.** `server/pool/data/balance-patches.json` lists the balance patches of each line by first build:
  `constructed` (`ranked`), `battlegrounds` (`bg`, `duos`), `arena` (`arena`, `arena_run`). A build belongs to the
  entry with the greatest `fromBuild` not above it; a record without `build`, or with a build below the first entry,
  is `unknown`. The builds of one balance patch (hotfixes that change no card) are one group; two balance patches are
  never merged.
- **Windows.** T is the server's day (UTC); a record dated after T waits for its day. Newest patch of the line:
  `patch`, `7d` (day in [T − 6, T]) and `30d` (day in [T − 29, T]), both inside the patch. Previous patch: `patch`.
  Unknown build: `30d`. Only the last 90 days are read ([T − 89, T]): older patches are not published, and a long
  patch is cut at 90 days.
- **Slices.** Rank bucket (Ranked): `all`, `bronze`, `silver`, `gold`, `platinum`, `diamond`, `d4-1` (Diamond 4–1,
  from `band`), `legend`, `d4-legend` (`d4-1` and `legend` together). MMR range (Battlegrounds): `all`, `0-3999`,
  `4000-5999`, `6000-7999`, `8000+`. Coin: `any`, `first`, `coin`. A record without the field is in `all` or `any`
  only. A record counts in every slice it belongs to, so the slices of one dimension overlap and are never added up.
  A Diamond 4–1 game without its star level (game memory reading off, or an app before the `band` field) is in
  `diamond` only.
- **Thresholds.** A slice (one patch, window and query of a view) whose records come from fewer than 5 installations
  (distinct `iid`) publishes nothing: its totals (`games` or `runs`, `installs`) and `suppressed`, where the view's
  data has them, are `null`, it has no rows and its `quality` is `small_sample`, the same answer as a slice nobody
  played. In a published slice a row needs 5 installations among the records it is made of; otherwise it is not
  listed and counts in `suppressed` where the view's data has one (`constructed-classes`, `constructed-cards`,
  `constructed-choices` and `bg-tierups` have none: such a row is just absent). Each number needs 5 installations
  among the records of its own denominator, else it is `null`; with fewer than 10 in its denominator it keeps its
  counts (`num`, `den`, `n`) but its value, interval and distribution are `null`. A deck list needs 50 games
  (`minDeckGames`). A row with a `null` value is `small_sample`, otherwise `ok`. Nothing is padded or borrowed from
  another slice, window or patch. A slice or row that passes all this is hidden as well when a published group holds
  it (a wider bucket or window, the slice's totals, the class of an archetype) and their difference, or the rest of a
  published group after its published parts, would come from fewer than 5 installations or 10 games, or when that
  rest would be exactly one hidden group, or when the corner of a two-by-two table it makes with published groups
  wider along two coordinates would come from too few installations or games, or be under 0; groups with the same
  records, and groups of different views with the same window and coordinates, are hidden together. Every published
  count, the installations included, then moves by a steady shift, drawn by where its group is published and its name
  and the same for a whole patch, plus a shift drawn by its group's records and its value, each −2…+2 (weights 1, 2,
  3, 2, 1); one count of groups of the same records is one number in every view. The views publish once a day, at
  04:00 UTC, and a deletion withdraws the views that took its records until the next publication. One snapshot gives no
  exact count, and reading every publication averages only the second shift away; shares and intervals come from the
  moved counts, every decision (the thresholds, the nesting check, `rankable`) reads the true counts, and no count
  crosses the threshold its true value is on. What the rules do not see, near differences, views with different
  bases, counts that sit on a bound, records sent to move a group across a decision and a hidden number's change
  between two periods of a patch are known limits ([analytics-records.md](analytics-records.md), "Nested groups",
  "Noise" and "Deletion").
- **Uncertainty.** A share carries a Wilson interval (z = 1.96); a mean, mean ± 1.96·s/√n, `null` below n = 2; a
  place, also the count of each place (1–8, Duos 1–4).
- **Order (`rankable`).** A share is rankable when the half-width of its interval is at most 5 points, a mean place at
  most 0.3 places, mean Arena wins at most 0.3 wins; means of turns and seconds never are. Each metric names the
  number its rows are ordered by; rows whose number is not rankable are listed below the ordered ones, by games. At 10
  games a win rate is ±26 points: enough to publish, not to rank. An order is not a test that one row beats the next.
- **Deletion.** A forget (`POST /v1/events/forget`) withdraws, as a whole, every record view whose publication took
  that installation's records, in the same transaction: `available: false`, `reason: "rebuilding"` in every slice
  until the next publication, which no longer holds them; the 180-day clean-up deletes only records no view of the
  last 91 days read, so it withdraws nothing ([analytics-records.md](analytics-records.md), "Deletion"). The app
  keeps an answer at most 6 hours, shows no older copy while the pool is down, and deletes a copy dated in the future.
- **Display.** "Hearthpulse statistics", beside the external "Hearthpulse data", never mixed with them or filled from
  them, always with games, installations, interval, window and patch. Main window: always, with honest empty states.
  Overlay: only where a value exists, and only for the player's own deck, offers and picks. Until about 300
  installations they complement the external numbers, not replace them.
- **Hidden information.** Only record fields, which hold only what the player saw. The opponent's archetype is
  published only as an aggregate on the meta page, never during a game.

Each metric below is **defined** until the package of its view implements it. That package sets `status:
implemented`, `rulesVersion` and `api` in its own JSON block and the status line of its own section, and nothing else.

| Metric | View | Query (besides `window`, `patch`) | Package · planned rules |
|---|---|---|---|
| `mulligan.card` | `constructed-mulligan` | `fmt`, `rank`, `cls`; `arch` within the class, `coin` | C1 · `mull-card-1` |
| `constructed.archetype` | `constructed-archetypes` | `fmt`, `rank` | C2 · `cons-arch-1` |
| `constructed.class` | `constructed-classes` | `fmt`, `rank` | C2 · `cons-class-1` |
| `constructed.matchup` | `constructed-matchups` | `fmt`, `rank`, `by` (`archetype` or `class`) | C2 · `cons-matchup-1` |
| `constructed.deck` | `constructed-decks` | `fmt`, `rank`, `cls` (optional) | C3 · `cons-deck-1` |
| `constructed.card` | `constructed-cards` | `fmt`, `rank`, `cls` | C3 · `cons-card-1` |
| `constructed.choice` | `constructed-choices` | `fmt`, `rank` | C4 · `choice-1` |
| `bg.hero.records` | `bg-heroes` | `mode` (`solo` or `duos`), `mmr` | D1 · `bg-rec-hero-1` |
| `bg.trinket.records` | `bg-trinkets` | `mode`, `mmr` | D1 · `bg-rec-trinket-1` |
| `bg.timewarp.records` | `bg-timewarp` | `mode`, `mmr` | TASK-2026-12-02-bg-overlay-redesign C1 · `bg-rec-timewarp-1` |
| `bg.comp.records` | `bg-comps` | `mode`, `mmr` | D1 · `bg-rec-comp-1` |
| `bg.tierup.records` | `bg-tierups` | `mode`, `mmr` | D1 · `bg-rec-tierup-1` |
| `bg.curve.records` | `bg-curves` | `mode`, `mmr` | 2026-12-03, after review M2 of C2 · `bg-rec-curve-2` |
| `bg.heropower.records` | `bg-heropower` | `mode`, `mmr` | C2 of TASK-2026-12-02-bg-overlay-redesign · `bg-rec-heropower-1` |
| `arena.class.runs` | `arena-classes` | `kind` (`arena` or `underground`) | E1 · `arena-run-1` |

### `mulligan.card`: the mulligan guide per card

Status: implemented.

Ranked game records with a class; slices: format, rank bucket, class or the server's archetype within it, coin. Every
record of a slice counts in its `games` and `base`, a mulligan or not; the card numbers count the records with one.
`kept` and `turnsHeld` count the copies of a card one by one; the win rates and `turnPlayed` count games.

| Number | Counts | Out of |
|---|---|---|
| `kept` | offered copies that were kept | copies offered in the opening hands of games won or lost; a game keeps at most what it offered |
| `opening` | games won with the card in the hand after the mulligan (kept or received) | those games, W or L |
| `drawn` | games won in which a deck copy came into the hand at any time, the opening hand included, or was played | those games, W or L |
| `played` | games won in which a deck copy was played | those games, W or L |
| `turnsHeld` | play turn minus arrival turn over played deck copies (the opening hand is turn 0) | played deck copies with a known arrival |
| `turnPlayed` | the turn of the card's first play | games in which a deck copy was played |
| `base` | games won | the slice's games, W or L |

`delta` is `opening`, `drawn` or `played` minus `base.value` (`null` when either is), with no interval of its own: an
observed difference, not the effect of keeping, drawing or playing the card. Created cards are never deck copies;
`opening`, `drawn`, `played` and the turns need a readable deck code of the game's class (another class's code is an
earlier game's deck); copies match first in, first out; turns are the player's own. A game with a played copy is one the
card was drawn in, so `opening` and `played` sit inside `drawn` by construction, and the nesting check compares them.
They may also nest in the data (every game with the card in the opening hand played it, or the other way round), so the
view declares the games in both and the check compares each of the two with them (review M2).
Each number needs 5 installations among its own records: `base` among the games won or lost, `turnsHeld` among the games
with a played copy of known arrival. A tie counts in `games` only: `games` minus `base.den` is the slice's ties, which
no threshold checks, give or take the two counts' shifts (a known limit, as in `constructed.archetype`). A deck copy is an approximation: a card whose id is in the list, not a tracked card. A copy of a listed card
that an effect generated counts as one, a listed card whose id changed in the hand (Corrupt or Infuse, for example)
is played as created, and a card returned to the hand, or traded into the deck and drawn again, arrives again. So
`drawn`, `played`, `turnsHeld` and `turnPlayed` are approximate; an exact count needs a new record field and a new
rules version. No slice by opponent class (eleven times the volume). Order: `opening`, then the row's published
games (a count the answer does not hold, so the order shows no true count). Display: U1 (the archetype
card of the meta page) and U2 (the overlay's tooltip and summary, only cards with a value); the keep/replace call
and the hand estimate do not use it.

### `constructed.archetype`: the archetype tier list

Status: implemented, rules `cons-arch-1`.

Ranked game records with a class; slices: format, rank bucket. `arch` is the server's archetype of the player's
deck; a deck it does not recognise, or a game without a readable code, is its class's row with `arch: null`.

- `winrate`: games of the archetype won / its games with W or L; `first`, `coin`: the same going first / with the Coin.
- `shareClass`, `shareAll`: games of the archetype / games of its class, all games of the slice.

A tie counts in games and shares, not in win rates. Order: `winrate`. Display: U1, the meta page's tier list.

### `constructed.class`: classes

Status: implemented, rules `cons-class-1`.

Ranked game records with a class; slices: format, rank bucket. `winrate`: games of the class won / its games with W
or L; `first`, `coin`: the same going first / with the Coin; `share`: games of the class / all games of the slice.
Order: `winrate`. Display: U1, the meta page.

### `constructed.matchup`: matchups

Status: implemented, rules `cons-matchup-1`.

Ranked game records with both classes, from the recording player's side; slices: format, rank bucket, `by`.
`winrate`: games of `a` against `b` won / those games with W or L. By class, `a` and `b` are the two classes; by
archetype, the server's archetypes of the player's deck and of the opponent (from the cards the opponent showed and
its class), and a game in which either is unknown is in the class matrix only. `a` against `b` and `b` against `a` are
different cells from different players' records and need not add up to 100 %. A matrix, not a ranking: `rankable`
marks the cells precise enough to compare. Display: U1, the meta page; the opponent's archetype appears nowhere else.

### `constructed.deck`: popular deck lists

Status: implemented, rules `cons-deck-1` (`server/pool/node/records/views/constructed-decks.mjs`).

Ranked game records with a readable deck code; slices: format, rank bucket, class (`cls` optional: every class). A
list is its key (cards and copies; card order, hero skin and format ignored, the sideboard left out). It is published
only from 50 games (`minDeckGames`) of 5 installations (the owner's Q5), with its canonical code: re-encoded with the
class's default hero and the record's format, never a code as a player sent it, never a deck name, and with the
sideboard (E.T.C.'s band, Zilliax's modules) the most installations of the list played, from 5 of them, so that it
imports whole; no sideboard reaches 5, no sideboard. A code whose hero is of another class than the game's is a deck
the client still held from an earlier game: that game counts in its class only. `winrate`: games of the list won / its
games with W or L; `vsClass`: the same against each of the eleven classes, each cell with its own thresholds, `null`
where it is not published; `secs`, `turns`: mean length in seconds and in player turns (never rankable). Every game of
the class holds its lists through the server's archetype of each (every game of it, as `constructed.archetype` counts
them), and a list's won or lost games, which its `winrate` stands on, are split by its `vsClass` cells (nested
groups): a list, its win rate or a cell is hidden when the rest would come from fewer than 5 installations or 10
games; a tie is no part of a difference. Order: `winrate`. Display: U1, the meta page.

### `constructed.card`: cards of a class

Status: implemented, rules `cons-card-1` (`server/pool/node/records/views/constructed-cards.mjs`).

Ranked game records with a class and a readable deck code (without the list a played card cannot be told from a
created one; a code with a hero of another class is left out, as for `constructed.deck`); slices: format, rank
bucket, class (`cls` required: a neutral card is asked for class by class). Only the lists that pass the thresholds by
themselves in the slice and window count: 5 installations and 10 games, and as many won or lost (the coordinator's
decision on M1 of the C3 review). The lists are chosen down the rank buckets and the windows of a patch (review M2 of
C3 round 2): a list counts only when it counts in each bucket and window right around the slice's (`all` around the
leagues and `d4-legend`, `d4-legend` around `legend`, `diamond` and `d4-legend` around `d4-1`; the patch around its 30
days, those around its 7) and its games there beyond the slice's are none or pass the same thresholds, so a list a
wider bucket or window leaves out is in no narrower one. And a list counts only while the other games of its
archetype (the server's, as `constructed.archetype` counts them) are none or pass the same thresholds. The numbers
describe the lists 5 installations played, not every list: a rare list, or one installation's variant of a popular
one, is in no card.
`decks`: games of the counted lists whose list holds the card / the class's games of the counted lists (the slice's
`games` and `installs`); `deckWinrate`: those games won / those with W or L; `played`: games in which a deck copy was
played / games whose list holds the card and whose record lists its plays (a game without a replay counts in `decks`
and `deckWinrate` only); `playedWinrate`: those games won / those with W or L. Shares are of games, not of distinct
lists. A deck copy is a play whose card id is in the list, so a generated copy of a listed card counts as played and a
listed card whose id changed in the hand does not: `played` and `playedWinrate` are approximate. A card the server's
card map does not know has `card: null` and no played numbers. Nested groups: the classes split the slice and every
game of the class holds the counted lists, so a class hidden in `constructed.class`, or whose other games come from
fewer than 5 installations or 10 games, lists no card; the games in which the card was played are a group inside the
card's, so `played` and `playedWinrate` are hidden when the rest would come from fewer than 5 installations or 10
games, and both need 5 installations among the games the card was played in (a share's `num` is its group's own count,
A6 round 4). Each card row is whole counted lists: two cards, a card and a published list of `constructed.deck`, or a
card and an archetype of `constructed.archetype`, of any rank bucket and window, differ by whole lists or games of 5
installations; combinations of more groups across several coordinates are a known limit of the nesting check
([rules for every record view](#rules-for-every-record-view)). The games in which two cards were played may still nest
(a combo played together), and that difference is not compared. Order: `decks`.
Display: U5, the card page, captioned as the lists 5 installations or more played.

### `constructed.choice`: choices from a source card

Status: implemented, rules `choice-1` (`server/pool/node/records/views/constructed-choices.mjs`).

Resolved choices (Discover and the like) in Ranked game records, by source card; slices: format, rank bucket.
`offered`: choices of the source whose options hold the card (once per choice); `picked`: those in which it was picked
/ `offered`; `winrate`: games won in which it was picked from the source / those games with W or L (a game counts
once). A choice without a source card is not counted, whatever its kind. Order: `picked`. Display: U2, the overlay's
choice hint, only options with a value.

### `bg.hero.records`: Battlegrounds heroes from records

Status: implemented (rules `bg-rec-hero-1`).

Battlegrounds game records; slices: mode (solo, Duos), MMR range. The slice is every record of the mode and range, the
same records in all four Battlegrounds views. `pick`: games that picked the hero / `offered`, the games whose offer
holds it (`offered` is `null` with `pick`); `placement` (mean, interval and the count of each place), `top` (top 4,
Duos top 2) and `first` among the games that picked it. The offer is the record's: up to four heroes seen
at the pick, rerolled ones appended and cut at four, always with the pick; a record without one counts only in the
place numbers. Unlike `bg.hero.offer_pick_placement`, a hero rerolled away early is in `offered`. The floor of `pick`
differs too: here 5 installations that were offered the hero, in `bg-hero-1` 5 installations that picked it; a
cross-check of the two paths compares only heroes with a value on both, since a value on one side and `null` on the
other is a difference of floors, not of numbers. A Duos record with a place above 4 is not counted. Order:
`placement`, the rest by `offered` (a `null` last), then by id. Display: U3, the Heroes tab (the own block moves here
from the capture snapshot).

### `bg.trinket.records`: Battlegrounds trinkets from records

Status: implemented (rules `bg-rec-trinket-1`).

Battlegrounds game records; slices: mode, MMR range; a game without trinkets counts in the slice's totals only.
`pick`: games that picked the trinket / games whose offers held it, from 5 installations among both (its `num` is the
picks' own count, A6 round 4: a trinket picked by fewer, or never, has no `pick`); `placement` and `top` among the
games that picked it. A record keeps every trinket offered in the game as one list, so the lesser and the greater offer
cannot be told apart, and a trinket offered twice counts once. Order: `placement`. Display: U3, the Trinkets tab.
Known limit: a trinket's picks overlap and make no line. When every game with trinkets picks as many, all their picks
are published and so are every hero's, the slice minus them can be the games without trinkets of fewer than 5
installations; and as every game that reaches an offer picks one trinket of it, the heroes' picks minus the published
trinkets' picks can be the places of a trinket hidden for its few installations (review round 2, m5). With the noise
neither is exact: in the tests' scenes (two games of one installation) one snapshot reads the count off by 1.5–1.9
games on average (10 at most), the sum of the places by 7 (32 at most) and the hidden trinket's place counts by 14 in
all (2,000 noise keys); read in every pass, the count stays off by 1.3–1.6 games on average (5.2 at most) and the sum
by 7.5–8.4 (32 at most), the steady part of the shifts (400 keys, 48 passes; the `todo` tests of
`view-bg-trinkets.test.mjs`).

### `bg.timewarp.records`: the Timewarped tavern from records

Status: implemented (rules `bg-rec-timewarp-1`).

Battlegrounds game records; slices: mode, MMR range. The slice is the records whose choices hold the Timewarped tavern
(a choice whose source is `BG34_BlackMarket`, `TIMEWARP_SOURCES` of the view); a game without it is not counted. Each
card a tavern offer held is in its `ALL` row, a hero power spell among them. The choice's 6th element
`[tribe, n, size]` is the main tribe of the player's own board when the offer opened; its row is that tribe when `n` is
3 or more (`BgTableTribe.MinCount`), else `MIXED`. A game is in one tribe row of a card: the one of the offer it took the
card from, else of its first offer of the card with the element. A record of an app before the element (0.15.x) is in
the `ALL` rows only. `offered`: the games whose offers of the row held the card, a game once a row; `pick`: the games that
took it there / `offered`, from 5 installations among both (its `num` is the picks' own count, as in
`bg.trinket.records`); `placement` among the games that took it there. A card's tribe rows split its `ALL` row (and
their picks its picks): each pair and the line are checked, and the rest of the line, the games without the element
and any hidden tribe row, passes the thresholds or a tribe row is hidden (`tribe: 'split'`; docs/analytics-records.md,
"Nested groups"). Order: `placement`, the rest by `offered`, then by card and tribe. Display: the letters S–D over the
tavern's offers and the panel of Timewarped cards in the overlay, from the newest patch of `mmr=all`
(`BattlegroundsView.Timewarp`). The slice has a coordinate of its own (the games the tavern opened in), so what it hides
does not hide the other Battlegrounds views. Its difference from their slices is not checked, only the noise covers
it. Known limit (C1 review round 2, m4): when every game with the tavern took exactly one of its cards, the heroes'
placements of `bg-heroes` minus the picks' placements of the `ALL` rows are the places of the games without the tavern,
exact without the noise and not under it; the same class as the limit of `bg.comp.records`.

### `bg.comp.records`: Battlegrounds final comps from records

Status: implemented (rules `bg-rec-comp-1`).

Battlegrounds game records; slices: mode, MMR range; the comp is `bg.comp`, the main tribe of the final board (a tribe
of at least 4 minions, else `MIXED`), and a game without it counts in the slice's totals only. `share`: games with the
comp / the slice's games with a comp; `placement`, `top` and `first` among the games with the comp. An association
between ending with a comp and the place, not the comp's effect. Order: `placement`. Display: U3, the Comps tab. Known
limit: the games with a comp are checked against the slice, not against another view's own games, and the two differ
both ways. While an older app sends no `bg.comp`, the tier-2 row of `bg.tierup.records` minus the comps can be its
games, when every game with a comp also has a whole list of tier-ups and the games with neither come from 5
installations. And for as long as games come back from a reconnect (a comp, but no whole list), the comps minus the
tier-2 row can be those games, when every game with a whole list has a comp (review round 2, M2): a lasting way, not
one that ends once every app sends the comp. With the noise neither is exact: in the tests' scenes (two or three games
of one installation) one snapshot reads the count off by 2.2–2.7 games on average (11 at most) and the sum of the
places by 12 (55 at most; 2,000 noise keys); read in every pass, the count stays off by 1.6 games on average (5.5 at
most) and the sum by 8 (31 at most), the steady part of the shifts (400 keys, 48 passes; the `todo` tests of
`view-bg-comps.test.mjs`).

### `bg.tierup.records`: tavern tier-up timing from records

Status: implemented (rules `bg-rec-tierup-1`).

Battlegrounds game records; slices: mode, MMR range. Row t (2–7) is the games at tier t or higher whose list of
tier-ups is whole: one step a tier, tier 2, 3, ... in that order. A game back from a reconnect lists only what came
after it and a list that skips a tier says nothing sure of the tiers below, so such a game, one whose tavern never
left tier 1 and one without the list count in the slice's totals only. `turn`: the mean turn on which the tavern reached
t, a Battlegrounds round (1 the first shop, 0 before it; never rankable); `placement`: the mean place of those games,
held with its interval within the places (1–8, Duos 1–4). The rows are different sets of games. Rows are the tiers in order. Display: U3, the Battlegrounds page. Known limit:
the tier-2 row and the comps of `bg.comp.records` differ by the games either leaves out, an older app's without a comp
or the games back from a reconnect without a whole list (see there).

### `bg.curve.records`: tavern curves from records

Status: implemented (rules `bg-rec-curve-2`, metric version 2).

Battlegrounds game records; slices: mode, MMR range, every record as in `bg.tierup.records`, and only a whole list of
tier-ups counts, by the same rule. A curve is the turns on which the tavern reached tiers 2, 3 and 4, one key:
`2-5-7` is tier 2 on turn 2, 3 on 5 and 4 on 7 ("3 на 5, 4 на 7"). A turn is a Battlegrounds round and a free tier-up
counts on its turn, as in `bg.tierup.records`; late turns share a curve: tier 2 from turn 4 is `4+`, tier 3 from 7 is
`7+`, tier 4 from 9 is `9+`. A curve's games are the games that reached tier 4 on those turns, whatever came after.
`share`: its games / the games that reached tier 4 (row 4 of `bg.tierup.records`); `placement` (with `dist`), `top`
(top 4 solo, top 2 Duos) and `first` among its games. Rows under the threshold count in `suppressed`. Order: by games
(more first), then by name. Display: none yet; the app reads it with `OwnBattlegrounds.LoadCurvesAsync`. An
association between a curve and the place, not the curve's effect: a strong hero levels on its own schedule.

**Why one key** (review M2 of C2, which withheld `bg-rec-curve-1`). The first rules published rows per tier and turn
("3 on 4", "4 on 6") beside the curves; those rows lay in each other without nesting, so a turn of tier 3 minus a turn
of tier 4 whose games all came through it gave the places of one installation. Now the only rows are the curves, one
`split` value each of the games that reached tier 4, and those games carry the coordinates of row 4 of
`bg.tierup.records` (the same records: one fate). The nesting check then holds every curve against that group: the
rest after the published curves passes the thresholds, or the smallest published curve goes too. Turns of tiers 2-4
together are what a player reads and keep a curve's games enough to publish; tier 5 in the key would split them past the
thresholds in most slices.

**The tier rows across the curves.** Rows 5, 6 and 7 of `bg.tierup.records` are games that went on past tier 4, and
they cut across the curves: when every game that reached tier 5 came through one curve, that curve minus row 5 is its
games that stopped at tier 4, of one installation in the test (`view-bg-curves.test.mjs`, "review M2"). So the view
takes, for each slice and window, the table of the curves over the installation threshold and their rest by the
highest tier their games reached (4 to 7). A reader tells two tiers apart only where `bg.tierup.records` publishes the
row between them: a hidden row joins its column to the one below (row 5 hidden and row 6 shown: the games that stopped
at tier 4 or 5 are one column, and a curve whose games all stopped at 5 would split it again, review M1 of
`bg-rec-curve-2`). A reader has each row's games and each column's, so a set of cells they give is where
`a_row + b_column = 1`, that sum 0 or 1 on every cell with games; the view tries every `b` (0 to 3 per column is
enough) and, for each, the smallest sets, and hides the smallest curve of a set with games that fails the thresholds,
again until none does. A set of whole columns is then a difference of two published rows of `bg.tierup.records`, which
that view's check holds as a pair. The table runs twice. Before the nesting check its columns are the rows that check
will likely leave (5 installations, and their games less those of the row kept above pass the thresholds). Rows are
hidden for other reasons too (a table across MMR ranges, a line), so rows 5-7 are groups of this view as well, under
the coordinates of `bg.tierup.records` (one fate), and after the check the view runs the table again on the curves the
check left, its columns the rows the check left; a curve hidden there only takes numbers away. One thing the table takes
as known is the games that reached tier 4: when the nesting check hides them (row 4 of `bg.tierup.records`, one fate;
for instance tier 3 minus them is a game or two), the slice lists no curve, as the curves and the rows of tiers 5-7
would add up to them again. Tested (`view-bg-curves.test.mjs`, strict audit of `records-audit.mjs`): with the table
check off, the set comes out in both M2 scenes (one curve, two curves); in the M1 scene (row 5 hidden, row 6 shown)
it comes out with the columns of the rows' installations alone (`600f6e29`), not now; in 1,000 random pools (15 to 44
installations, four curves stopping at tiers 4 to 7, three MMR ranges, each range audited apart; a row of tier 5 or 6
hidden under a shown one in about 575 ranges) the columns of `600f6e29` give a set in 7, the view now in none (3,000 pools
in a scratch run: 12 and none); a curve with one game at tier 5 keeps its row when other curves fill both columns.
The audit of all Battlegrounds views together (`view-bg-disclosure.test.mjs`, exact, across the three ranges) with
these two curves to tiers 4-6 finds none in 150 pools. Known limits: the nesting check holds the curves in pairs and in
one table across MMR ranges and windows, as in every view; what it does not see lies past one table: combinations of
more groups across ranges and windows, with the tier rows of other ranges (a limit of `bg.tierup.records` itself), and
with the other views' rows (heroes, comps). The noise covers them ([analytics-records.md](analytics-records.md),
"Combinations the rules do not see").

### `bg.heropower.records`: hero power presses from records

Status: implemented (rules `bg-rec-heropower-1`).

Battlegrounds game records with `bg.hp`, which the app sends for a game it saw from the hero pick; slices: mode, MMR
range, those records only (a record without the field counts nowhere, not even in the totals); a row is the hero
played (`bg.picked`). `used`: the hero's games with a press / its games; `uses`: presses a game, zeros included;
`first`: the turn of the first press among the games with one; `turns[t − 1]` (t = 1–12): the games with a press on
turn t / the hero's games still playing on turn t (their last fight in `bg.combats` on t or later); `placement`: the
places of its games. A press is the PLAY block of a hero power the player controls, in the tavern: a passive power and
one that goes off by itself (start of turn, start of combat) give none, and their `used` is 0. The games with a press
and those still playing on a turn are checked against the hero's games. `quality` reads `used`, `uses` and
`placement`; `first` and each turn are null by their own thresholds. Order: `placement`, the rest by games. Display:
none yet (a later task); the app reads it with `OwnBattlegrounds.LoadHeroPowersAsync`. The slice and a hero's games
with `bg.hp` (coordinate `hp`) are checked against the slice and the hero's picks of every record, the groups of
`bg.hero.records`: while some records come without the field (older apps, reconnects, recovered games), a slice or
hero whose games without it are the games of fewer than 5 installations or 10 games is hidden here, and
`bg.hero.records` keeps its row, so its places minus these are never one installation's (review M1). Known behaviour
(review m5): that rest hides the slice or the hero even when it is one game, so once older apps are gone a single
reconnect or recovered game in a narrow slice (an MMR range, 7 days, one hero) empties it here while
`bg.hero.records` shows it. Kept as is for now. Before the package that shows this view, measure in production the
share of Battlegrounds records without `bg.hp` by slice and hero, and decide from it whether to accept this or change
the view (for example, a hero's places from all its picks and the presses from the records with `bg.hp`).

### `arena.class.runs`: Arena classes by finished runs

Status: implemented, rules `arena-run-1`, `GET /stats/v2/analytics/records/arena-classes?kind=arena|underground`
(`server/pool/node/records/views/arena-classes.mjs`; the app reads it with `OwnArena.LoadClassesAsync`).

Finished Arena runs (`arena_run` records); slices: Arena kind. `share`: runs of the class / runs of the kind; `seven`:
its runs with 7 wins or more / its runs; `winrate`: wins / wins and losses of its runs (the games of one run are not
independent, so the interval is too narrow); `wins`: the mean wins of its runs. A run is sent once, when its last game
ends it (12 wins or the loss limit), with a deck id and no imported game, and only when it began after sending was
last off. Known bias: an app that starts in the middle of a run has only its later games, so that run's wins or losses
are understated (0-2 before the app, then 12-0: sent as 12-0), and a run retired before its end is never sent. The view
also takes the Arena games (`arena`) and counts none of them, so a forget withdraws it whether an installation sent
games or runs, and the withdrawal does not tell which. Order: `wins`. Display: U4, My Stats → Arena.

## Field matrix

`fieldMatrix` in the JSON lists every field a metric names, with its status and source:
`have` (written by the current recorder or compact record), `derived` (computed reliably from `have` fields), `add`
(planned for a later F1 round, absent today), `unavailable` (not visible to the player or never uploaded — the metric
stays unavailable). The `record.*` rows are the compact game record's fields (`mulligan.pair_winrate` and the record
views); `build`, `band` and `bg.comp` come from the app version with TASK-2026-11-26-pro-collection A1, the
`run.*` fields of an `arena_run` record from E1, the created flag of the `oplays` rows from A7 and their opponent's
quest and named card backs from A10, so older records lack them. `rank`, `band`, `bg.mmr` and `bg.tribes` are read
from the game client's memory only: macOS, Linux without ptrace, memory reading off and games imported from the logs
send records without them, and the share of such records is what measures it (no flag of its own is sent). Every
field the client sends has a row, with what it is for. The `derived.*` rows are what the pool
derives from a record: the balance patch, the rank, MMR and coin slices, and the deck list, its key and the two
archetypes (the `deck` and `archetypes` derivers). Source v2 added `start.format`, `start.arena` and `choice.choiceType`; the remaining `add` fields
(game and run keys, class, deck key, coin, lobby tribes, mulligan phases, combat boundary and results) are the next
round's F1 work.

# Game records for Hearthpulse's own statistics

The compact-record contract below remains supported by the isolated Linux service on server 151. The expanded
ordered journal, durable generation deletion and synthetic-pilot activation limits are documented
in [source-capture.md](source-capture.md). The default endpoint is the production pool since 2026-11-16
(`PoolClient.DefaultEndpoint`): the public policy matches the host and the journal, the pool's data is outside the host
backups, and sending is on by default with the Settings → Data opt-out. Older Cloudflare deployment instructions are historical.

Every finished game goes to the stats pool as one compact, versioned **game record**: all
modes we track (Ranked, Casual, Arena, Brawl, Battlegrounds solo and duos), not only Battlegrounds. The records are
the raw material for Hearthpulse's own statistics later (ADR 0009: only our own analytics may be paid). Where they are
stored and why: [ADR 0011](adr/0011-game-records-in-the-stats-pool.md).

Code: `src/Hearthpulse.Core/GameStats/` (record, client, queue, sender), the server in
`server/pool/src/events.js`, the switch in Settings → Data of both apps (`MainViewModel.GameStats.cs`).

## What a record holds (version 1)

Built from the game's history row and its saved replay, after the game, off the log and UI threads.

| Key | What | Source |
|---|---|---|
| `id` | keyed hash of the game's history key (32 hex): a record sent twice is stored once | `GameStatsClient.RecordId` |
| `day`, `secs`, `turns` | day played (days since 1970, UTC), length, turns | history row |
| `mode`, `fmt` | `ranked` `casual` `arena` `brawl` `bg` `duos`; `standard` `wild` `classic` `twist` | history row |
| `build` | the client build the game was played on (1 … 99,999,999), every mode; left out when the log gave none | history row (`build`, the log's `BuildNumber`) |
| `rank` | league only (`bronze` … `diamond`, `legend`), Ranked only; never the legend number | history row |
| `band` | `d4-1` for a Ranked game at Diamond 4 to Diamond 1 (star level 47-50), else left out; without a star level (memory reading off) never, the rank text is not parsed for it | history row (`rank_star_level`) |
| `cls`, `hero`, `deck` | your class, base hero, deck code (no deck name) | history row |
| `ocls`, `oarch` | opponent's class and archetype (the archetype the app named from cards it saw, by its English HSGuru name in every interface language; an older row's Russian label goes as the name it stands for, left out when it stands for several or none; only the site's and the built-in labels are read, so a label the downloaded dictionary `api.blizzcore.ru` gave an archetype of a past meta, the same as a listed archetype's, goes as the listed one: «Фейс Охотник» of No Hand Hunter as Face Hunter) | history row |
| `res`, `first` | `W` `L` `T`; whether you went first | history row |
| `mull` | `{o, k, r, n}`: offered, kept, replaced, received (the Coin left out) | replay |
| `plays` | `[turn, card, mana spent, created]`: every card you played; created = not in the deck list (0 without a deck) | replay frames |
| `oplays` | `[turn, card, created]`: cards the opponent played face up (a quest too), and each card back it played (a Secret, an objective: face down in the replay) once an event line showed that card face up (a Secret going off, an objective ending): the deck card the history row counts on that turn that no face-up play took and that was neither played nor used face up (the row counts a use on the table too: a location, a minion's ability), at the turn it was played, for no more card backs than event lines showed copies of it, the first in play order, and for none still in the secret zone at the end; created = 1 when the history row's `opponent_cards` (the opponent's starting-deck cards it played, which the app's archetype guess reads) has no play of that card on that turn left for the row, each counting for one row, the first in play order: a card made during the game (a copy of a deck card too, or one shuffled into its deck), taken from you, the Coin; a deck card transformed after it was played (a Polymorph, a Hex) counts as the card it was played as, so 0; `[turn, card]` when the history row has neither a mulligan nor `opponent_cards` (Arena, Brawl, a game picked up after the mulligan with no opponent deck card in its row), and then a card back stays out | replay frames + history row (`opponent_cards`) |
| `choices` | `[turn, kind, source, [offered], [picked]]`, kind from the source's mechanics: `discover` `adapt` `chooseone` `dredge` `excavate` `choice` | replay |
| `draws` | `[turn, card, created]`: every card that came into your hand after the mulligan | replay |
| `exc` | `[turn, treasure]`: Excavate treasures that came into your hand | replay + `Excavate.Treasures` |
| `bg` | Battlegrounds: `placement`, `mmr` (rounded down to 500, at most 10,000), `offered`/`picked` heroes, `anomaly`, `tribes`, `tier`, `triples`, `tierups`, `trinkets` `{o, p}`, `quests`, `board`, `combats` (damage clamped to 0-100: a fight deals at most 56), `choices`, `plays`, `buys`, `sells`, `hp` | the pool view of the game (`PoolGame`) + the BG replay's buy/sell steps |
| `bg.tribes` | the lobby's tribes, only as read from the game client's memory (the history row's `races`); left out when they were not read (macOS, Linux without ptrace, memory reading off, an imported game): the tribes seen in the shop are a partial guess and never sent | history row |
| `rank`, `band`, `bg.mmr` (memory) | read from the game client's memory only (`GameSession.Memory`): absent on macOS, on Linux when the system refuses ptrace, with memory reading off, and in games imported from the logs; the share of records without them measures this, so no flag of its own is sent | history row |
| `bg.comp` | the main tribe of the final board: a tribe at least 4 minions have (amalgams count for every tribe), else `MIXED`; left out when the final board is empty; only for a game watched live, not one recovered when the app started | `PoolDetails.MainTribe` of the pool view |
| `bg.choices[i][5]` | the main tribe of your own board when the pick opened, `[tribe, n, size]`: the tribe most of its minions have (amalgams count for every tribe; `MIXED` with n = 0 for a board without tribes), how many of its minions have it and how many it has; left out for an empty board; no card of the board, nothing of other players; in this record only, not in the shared game | `BgChoice.Table` (`BgTableTribe.Of`) |
| `bg.hp` | `[turn, card]`: the turns you used your hero power (a Battlegrounds round, as in `tierups`) and which one, at most 200; a use is the PLAY block of a hero power you control, in the tavern, so a passive one or one that goes off by itself (start of turn, start of combat) has none; `[]` without one; only for a game the app saw from the hero pick, not one picked up after a reconnect or recovered when the app started; in this record only, not in the shared game | `BattlegroundsTracker` (`BgHeroPower`) |
| `app` | app version | |

Not sent: Friendly, Practice, Mercenaries and other modes; abandoned games and games without a result; games brought
over from another tracker. Battlegrounds games outside public matchmaking (a friendly lobby or a game against the AI:
every type with `BATTLEGROUNDS` but `GT_BATTLEGROUNDS`, `_DUO` and `_DUOS`) stay in History and My Stats but are sent
neither as records nor as shared games nor to the profile (`GameRecords.IsPrivateBattlegrounds`, owner 2026-11-26).
Lists are cut at the server's limits (400 plays, 120 choices, 300 draws, 6 mulligan cards, 200 hero power uses).

**Only what the player saw** (ADR 0005). A Constructed replay is read with `MatchReplay.ParseSeen`, which leaves out the
post-game part (`N`/`K` lines: what the log revealed at the end about card backs), so an opponent card that was never
shown (a Secret still in play at the end, a card left in hand) has no name in the record. A card back the opponent
played is named from the history row instead (`opponent_cards`, the cards the app's archetype guess reads), at the turn
it was played, only with what the player saw: the card back played on that turn, and that card shown face up on the
opponent's side by an event line (a Secret going off, an objective ending). A card back still in the secret zone at the
end keeps no name, whatever the log named where it stands and whatever other copy of the card was shown: a Secret that
never went off, an objective still in play (the replay keeps the opponent's objectives face down). Each shown copy (a
replay id) names one card back at most, the first in play order, whatever the history row knows: the count bounds how
many card backs a card names, not which, so a card back that left the secret zone unseen (no card is known to do this)
could take a copy shown another way. Nothing of this is read during the game. No player name, BattleTag,
account id, deck name, legend number or exact rating. `GameStatsRealLogTests` checks this on the kept logs; the
server rebuilds every record from known fields only, so anything else is dropped.

## Arena run summary

The game that ends an Arena run (12 wins or the loss limit: 3 losses in Arena, 5 in Underground) queues one more
record right after its own: the run's summary, `mode: "arena_run"` (contract K1 of TASK-2026-11-26-pro-collection,
`GameStats/ArenaRunRecord.cs`, one call in `GameStatsUploader.Enqueue`). The pool counts Arena classes by finished runs
from it (metric `arena.class.runs`, view `arena-classes`, [analytics-metrics.md](analytics-metrics.md)).

| Key | What | Source |
|---|---|---|
| `id` | keyed hash of `arena_run\|` and the run id the profile upload gives the run (its first game's start in UTC, `arena-20261120T100000Z`): the same run is stored once | `GameStatsClient.RecordId` |
| `day` | the day of the run's last game (days since 1970, UTC) | history row |
| `mode` | `arena_run` | |
| `build` | the build of the run's last game: it places the run in a balance patch; left out when the log gave none | history row |
| `run` | `{kind, cls, wins, losses}`: `arena` or `underground`, your class, 0–12 wins, 0 to the loss limit | the run's games |
| `app` | app version | |

Nothing else: no `res`, format, deck or game of the run. The run's final deck is not sent (LEGAL L-m3 of the task): no
metric reads it, and each Arena game's own record already carries the deck code that game saved. The pool drops a
`run.deck` an app sends.

A run is sent only:

- when its last game ends: a game inside a run sends no summary, and runs that ended before are never sent;
- when one of its games has a deck id: Decks.log named the run's deck. A game without one (played after a reconnect)
  still joins its run, but a run with no deck id at all is a guess from classes and is not sent;
- when none of its games came from another tracker (HDT, Firestone): those stay on this PC;
- when it began after sending was last off; a run begun at that very moment began while it was off. Otherwise some of
  its games were deleted from the pool (turning sending off deletes what this PC sent) or never sent, and the summary
  would send their score (m1 of the task's E1 review, choice (a));
- with a score the pool takes: a class, 0–12 wins and 0 to the loss limit, over at exactly one of the two.

The moment sending was last off is the write time of `game-stats/withdrawn` (`GameStatsQueues.WithdrawnAt`, also
across restarts). It is set when sending is turned off, at every pass of the sender while it stays off, when an Arena
game ends while it is off, and when the switch turns sending on again (review n5). That last one holds where the others
fail: they could not be written, no pass or game end of the app saw the games (played while the app was closed,
imported at start), or a clock that ran ahead put them in the future. A run under way when sending was turned on is not
sent, even when each of its games ended after that and went: the loss is on the safe side. Not closed: the history keeps
a game's start in local time without a zone, and the app compares it in UTC by the PC's zone now; a zone moved west (or
a clock set back) during a run by more than the time from the run's start to the switch can still send it.

Runs are split as My Stats splits them (`ArenaStats.Runs`), over the newest 200 Arena games of the history. Known
bias, named in the catalog: an app installed in the middle of a run has only its later games, so that run's wins or
losses are understated (0–2 before the app, then 12–0 with it: the run is sent as 12–0), and a run retired before its
end is never sent. The summary waits in the same queue as the game records, behind the same switch, and goes with them
when sharing is turned off or the records are deleted.

## On by default, one opt-out switch

- **On by default** (the owner's decision, 2026-11-06: no consent prompt). The legal minimum kept for pseudonymous
  data: one opt-out switch, the notice in the installer (`installer/*/notice.txt`, README: GAME STATISTICS) and section
  9 of the site's privacy policy, and deletion of an install's records (switching off).
- The switch, Settings → Data: «Отправлять мои игры для статистики Hearthpulse» / "Send my games to Hearthpulse
  statistics"; its tooltip lists every field, the line under it says it is on by default, what is never sent, the
  180 days, that the statistics may be used in paid features, how to turn it off and that this deletes the sent games.
  Shown only once the pool is set up (`PoolClient.Available`); nothing is sent before. Stored as
  `AppSettings.GameStatsOff` (false = sending).
- **No in-app notice** (the owner's decision, 2026-11-17). Earlier versions showed a one-time notice above the page
  in the main window («Hearthpulse отправляет ваши игры для своей статистики», «Понятно» / «Выключить») and sent
  nothing before it was answered. It is gone from both UIs, and no flow waits for it: the Settings → Data switches are
  the only control. The installer notice and the privacy policy still describe the flows.
- **Shared games of the stats pool** (`/v1/games`: public Battlegrounds totals) are a separate purpose with a switch
  of their own, and since the owner's decision of 2026-11-15 they are **on by default with an opt-out too, with no
  consent question** ("we do not ask whether to share"). The Discover-style picks of Ranked and Casual games no longer
  go on their own (`/v1/constructed`, until TASK-2026-11-26-pro-collection C4): they are the `choices` of the game
  record, under its switch.
  - `AppSettings.PoolConsent`: `false` is the player's refusal and is always kept (the switch, «Выключить» on the
    notice earlier versions showed, or a "no" to the old question); `true` and `null` share.
  - The switch, Settings → Data: «Делиться играми Полей сражений с пулом статистики» / "Share my Battlegrounds games with
    the stats pool".
    Off stops every later send, including the remaining batches of the one-time 30 days of earlier games
    (`Core/Hosting/PoolSharingHost.cs` asks before each batch), and empties the queue of shared games of every pool
    address ("Shared games: queue and sending"). These routes have **no deletion on request**: what was shared
    expires after 60 days.
- Records are pseudonymous personal data (ADR 0011): only totals over 10 games and 5 installs are ever shown.
- Switching off: the queue is emptied, and when a batch was ever handed to that pool `POST /v1/events/forget`
  deletes every record of this install there; the request waits in the queue (`game-stats/<address>/forget`) until
  the pool it is for answers. A refusal before anything was sent makes no request. Queues kept for other pool
  addresses are emptied too (see "Queue destination").

## Sending rule

On by default, no consent question, no notice, and an explicit refusal is kept for ever. Each flow needs a pool
address (`PoolClient.Available`) and the absence of its refusal:

| Flow | Sent while | Refusal that is always kept |
|---|---|---|
| Shared games (`/v1/games`) `PoolClient.Sharing` | `PoolConsent != false`; a pool address | `PoolConsent == false` |
| Game records (`/v1/events`) `GameStatsClient.Sharing` | `GameStatsOff == false`; a pool address | `GameStatsOff == true` |
| Source journals (`/v1/captures/*`) `SourceCaptureClient.Sharing` | `GameStatsOff == false`; a pool address | `GameStatsOff == true` |

- The fields the notice of earlier versions wrote to settings.json (`GameStatsNoticeShown`, `GameStatsNoticeVersion`,
  `SourceCaptureNoticeVersion`, `PoolConsentVersion`) are ignored when it is read and dropped on the next save. A
  player who answered «Понятно», or never saw the notice, shares; one who pressed «Выключить» keeps both refusals.
- The install secret (`AppSettings.PoolSecret`) is made on first use while sharing is on: the first game record or
  shared game, or the start of source capture; never by a refusal (a refusal reuses a saved one or goes without).
- The game records switch speaks for game records and journals only; it does not touch `PoolConsent`.
- Tests: `GameStatsTests.Sharing_is_on_by_default…`, `…Settings_left_by_the_old_notice_send_to_the_default_pool…`,
  `PoolTests.OldSettingsWithTheNoticeFieldsStillLoadAndKeepTheirRefusals`, `PoolSharingHostTests.Settings_left_by_the_old_notice…`,
  `SourceCaptureRecorderTests.Excluded_modes_and_disabled_capture_emit_nothing`,
  `SourceCaptureHostTests.Capture_starts_by_default…`, `GameStatsSharingTests` (both apps).

## Queue and sending

- `game-stats/<address>/` in the data folder (one folder per pool address, see "Queue destination"), one JSON file
  per record; at most 300 records, 4 MB and 14 days (oldest dropped).
- Batches of up to 20, 12 s apart (the pool takes 6 requests a minute from one address). `2xx` removes the batch (the
  log line names the pool's `stored` count when it differs: the pool drops a record that fails its checks and keeps the
  rest); `400`/`422` drop it for good; `413` (the batch too large together) sends it again one record per request, so
  only a record too large on its own is dropped; anything else (offline, `429`, `503` daily budget, `404` before the
  deploy) waits and retries after 30 s, doubling up to 30 min, and at least the pool's `Retry-After` (at most 6 h; the
  daily budget's `503` asks 3600 s): a game ending meanwhile sends nothing before it. Never on the UI or log thread;
  nothing waits for it.
- A game whose record cannot be queued is logged, not retried: the queue folder not ready (a filesystem failure), or
  no history row (its save failed). A game whose row was saved but whose queue file was not (the app closed in
  between) is not recovered.
- The install id is a keyed hash of the pool secret (`GameStatsClient.InstallId`), never shown and never linked to an
  account. The secret is made by the first record queued while sharing is on and saved before the first batch.

## Queue destination

The install id and the record ids are keyed hashes of the pool secret and are the same for every pool address, so a
queue must not follow the address in the settings: a record or a forget queued for a test pool would otherwise go
to production when `PoolEndpoint` is removed. Each queue therefore belongs to one address
(`Core/GameStats/GameStatsQueues.cs`, `Core/Pool/PoolDestination.cs`).

- **Address.** `PoolDestination.Normalize`: `https://host[:port]/path`, host in lower case, no trailing slash. An
  address that is not https or carries credentials, a query or a fragment is no destination: nothing is queued or
  sent for it. The address is local metadata only; it is never part of a request body, and it is not written to the
  log.
- **Layout.** `game-stats/<16 hex of the address hash>/` holds that pool's records, its `forget` mark and the file
  `destination` (`{"v":1,"endpoint":"https://…"}`), written before the first record. The folder name must be the
  hash of the address in the file.
- **Queueing.** A finished game is queued for the address read when the game ended, also when the address changes
  while its record is built. It also carries the withdrawal count of that moment (`GameStatsQueues.Generation`):
  once sharing was turned off in between, the record is not queued, also when sharing is back on before the build
  ends. What was withdrawn does not come back.
- **Sending.** A pass serves the pool the settings name now and sends to the address stored with the queue. Before
  the forget and before every batch the current address is read again; when it is no longer the queue's, the pass
  stops and the rest waits in its folder. An answer removes records only from the queue the batch was taken from.
- **"Something was sent" mark.** The file `sent` in a queue folder is written before the first batch is handed to
  that pool (before, because an answer that never arrives may still have stored it) and removed when the pool
  confirmed a forget. Only a queue with the mark gets a forget: a first refusal before anything was sent makes no
  request. A forget whose install secret is gone is dropped with a log line instead of being
  sent under a new id. The mark is local metadata, like the address; no payload changes.
  One-time step for the upgrade (`game-stats/layout`): when this layout first runs in a data folder whose settings
  show that an earlier version could already send (a saved secret), the pool named
  then is conservatively marked even if sharing is now off: a previous process may have failed to write its mark.
  The uploader captures that evidence when constructed, before this run changes the settings, and persists the used
  mark before committing the layout. Failed writes are retried, including after restart; refusal before Start does
  not lose the deletion request. A fresh refusal with no secret still makes no request.
- **Durable identity.** A batch is sent only after the install secret was saved successfully with `SaveRequired`.
  A save failure keeps the batch local and retries later, so a restart cannot lose the id needed for deletion.
  Likewise a source generation's `sent` state is published in memory only after its atomic disk write succeeds.
- **Other addresses.** Their queues are kept, not sent, and sent again in the usual way when the settings name that
  address again (also after a restart). They keep the 300 records / 4 MB they were filled under, and the 14 days are
  applied to them on every pass; a folder left with no record, no forget and no `sent` mark is removed. A forget
  waits for its own address with no time limit and is never sent elsewhere.
- **Switching off** empties every queue: the current pool's, the other addresses', what was set aside and anything
  an earlier version left in the root, moved or not. Each queue with the `sent` mark gets a forget, which waits until
  the settings name that address; queues without an address are deleted. While sharing is off this is repeated on
  every pass, so it does not depend on the click or on the move of the earlier queue having worked.
- **Unknown destination.** A queue folder whose `destination` is missing next to data, unreadable, or names another
  address than the folder is renamed to `game-stats/unknown-<8 hex>/` (when the settings name its address, or on the
  next pass otherwise): never sent, never adopted, dropped after 14 days or on switching off; its forget mark cannot
  be delivered, is dropped and does not count as waiting. The pool gets a fresh queue. One log line, nothing throws.
- **Queue of an earlier version** (record files and `forget` directly in `game-stats/`). It names no pool and may
  have been filled for any, so it is **never** given to the pool the settings name now, whether that is the default
  or an explicit `PoolEndpoint`: "filled for A, settings say B by the time of the update" would send A's games to B.
  The records are set aside as an unknown destination (deleted at once when sharing is off). The move is tried on
  every pass until it works; what stays in the root meanwhile is never sent.
  Its `forget` does not know the pool it was meant for either. It is **not delivered**: sending it to whichever pool
  is current would not reach the pool that holds the records. It is dropped with the log line
  `Game stats: earlier deletion request names no pool, cannot be delivered, dropped`. The records it asked to delete
  stay on that pool until they expire there (180 days at most, `e` table retention); the player can still have a pool
  delete them by naming it in `PoolEndpoint`, sending once and turning sharing off.
- **Seen from outside.** Log lines, one per event, with counts and no address:
  `Game stats: queue for another pool kept, N record(s), M deletion request(s)` (when the counts change),
  `Game stats: earlier queue names no pool, set aside, N record(s) not sent`,
  `Game stats: earlier deletion request names no pool, cannot be delivered, dropped`,
  `Game stats: queue with an unreadable destination set aside, …`,
  `Game stats: a record built across a withdrawal was not queued`,
  `Game stats: deletion request without an install id dropped`,
  `Game stats: dropped N expired record(s) kept for another pool`,
  `Game stats: sharing is off, deleted N record(s) kept for other pools, …`.
  `GameStatsUploader.State` (`Pending`, `HeldRecords`, `HeldDeletions`) feeds the status line under the switch in
  Settings → Data of both apps (`MainViewModel.SourceCaptureStatusText`): «Сохранено для другого адреса пула
  статистики…» / "Kept for another stats pool address…" and «Запросы на удаление ждут другого адреса…» are states of
  their own, apart from off, unavailable and an empty queue. Reports are counted and raised under one lock and
  carry a growing `Revision`; the view model drops a report older than the one it shows.
- Tests: `GameStatsTests.Destination.cs` (address change, removed override, held answers both ways, restart, the
  earlier queue never adopted, unreadable destination, forget per address and only after a send, first refusal,
  a record built across a withdrawal, sharing off against leftovers, report order, expiry).

## Shared games: queue and sending

The shared games (`/v1/games`) wait in a queue of their own, as game records do, so a pool that is busy, over its
budget of the day or offline loses none of them (`Core/Pool/PoolOutbox.cs`, sent by `Core/Hosting/PoolSharingHost.cs`).

- **Layout.** `pool-outbox/games/<16 hex of the address hash>/` (Battlegrounds games) in the data folder, in the
  store of game records (`GameStatsQueues`, "Queue destination"): one JSON file per game beside the `destination`
  file, at most 300 games, 4 MB and 14 days per queue, oldest dropped. No `forget` or `sent` mark: the route has no
  deletion call.
- **Constructed picks are not queued** (TASK-2026-11-26-pro-collection C4). Earlier versions queued them in
  `pool-outbox/constructed/` for `POST /v1/constructed`; `PoolOutbox.Start` deletes that folder unsent, again at every
  start until it is gone. The pool keeps the route for those versions.
- **Queueing.** The row is built when the game ends (`PoolClient.RowNode`), so it keeps the day the game was played,
  also when it is sent after a restart on a later day. It is queued off the log thread for the address and the
  withdrawal count read when the game ended (`PoolOutbox.Ticket`): a game built across a refusal is not queued. A game
  is queued also before the live host starts (the log watcher starts first, so a game the catch-up finds at start-up
  ends before it) and sent only after `PoolSharingHost.Start`; an off-screen render sends nothing.
- **Sending.** A pass serves the address the settings name now, in batches of up to 20, 12 s apart. The body is the
  one a direct send of the same games has (`{"v":3,"games":[…]}`). `2xx` removes the batch; `400`/`413`/`422` drop it
  for good; anything else (offline, a timeout, `429`, `503`) keeps it, and the route waits 30 s, doubling up to
  30 min, and at least the pool's `Retry-After` when it sends one (30 s under load, 3600 s once the budget of the day
  is spent; at most 6 h). A pass before then, also one a new game wakes, asks the pool nothing. A queue kept for
  another address waits for it, as game records do.
- **Switching off** (`PoolConsent == false`, Settings → Data) empties the queues of every address at once
  (`PoolSharingHost.SharingChanged`) and again on every pass while it stays off; no pool is asked anything, and what a
  pool already has expires after 60 days. An address that is only unavailable (not https, `off`, an isolated run) is no
  refusal: its queue waits and the 14 days apply.
- **Seen from outside.** One log line per request, with counts and the route, never the address:
  `Pool outbox: sent N game(s) to /v1/games`, `Pool outbox: /v1/games not now (503), N game(s) kept, next try in 3600 s`,
  `Pool outbox: /v1/games refused N game(s) (400), dropped`, `Pool outbox: sharing is off, dropped N waiting game(s)`,
  `Pool outbox: deleted the queue of Constructed picks an earlier version left`; the lines of the queue store start
  with `Pool outbox (games):`.
- The earlier games (30 days, once) are not queued: `PoolSharingHost.ShareHistoryAsync` sends them itself and tries
  again on the next start until `PoolHistoryShared` is set.
- Tests: `PoolOutboxTests` (answers, `Retry-After`, the day, restart, refusal, addresses, before `Start`, the body),
  `PoolSharingHostTests`, `CollectionPrivacyTests`.

## Server (`server/pool`)

- `POST /v1/events` `{"v":1,"iid":"<32 hex>","games":[…]}`, 1-20 records, body up to 512 KB, one record up to 24 KB
  after validation; 8,000 records a day in all (`EVENTS_DAILY`, then `503`), plus the Worker's rate limiter.
- `POST /v1/events/forget` `{"iid":"…"}` → `{"ok":true,"deleted":n}`.
- `GET /v1/events/summary` → `{rules, window, updated, games}`, rules `events-summary-2`: the games of the window,
  `day ≥ T − 30`, T the publication day ("Publication" below), with no upper end: 31 days, and a record dated tomorrow
  (a clock running ahead, which the intake accepts) counts at once. `games` counts every game of every mode (a finished
  Arena run, `arena_run`, is not a game) and is `null` under 5 installs, as in rule K3 of the record views. A body
  without `rules` is the earlier summary, which summed every mode, format and class into one cell a card. With nothing
  to serve, before the first publication or withdrawn by a deletion until the next, the same shape without the number:
  `updated: null`, `games: null`, and `reason` `not_published` or `rebuilding` (the words of the record views'
  envelope, [analytics-records.md](analytics-records.md)).
  - **Nothing else** (A12 rounds 2 and 3). No count of a day and no list: until round 3 the body also had, of the
    Casual, Arena and Brawl games, the most picked Discover options and the mulligan keep rate per card of each mode,
    format and class (`discover`, `mulligan`). Nothing read them, not the app, the site or the Twitch extension, and a
    quiet cell gave a forget's offers and keeps in it exactly ("Known limit: publications in time" below). Ranked's keep
    rates and choices are record views (`constructed-mulligan`, `constructed-choices`,
    [analytics-metrics.md](analytics-metrics.md)), with noise and the nesting check. `rules` stayed `events-summary-2`,
    which no production pool had published (deploy 1 runs the code before A3).
  - **Publication** (TASK-2026-11-26-pro-collection A12). Once a day, with the pair table, at the hour of the record
    views (`PUBLISH_HOUR` in `events.js`, 04:00 UTC; [analytics-records.md](analytics-records.md), "The pass"): the
    Worker's cron run at 04:00 UTC (`wrangler.toml`), the Node service's record-pass timer, which looks every minute
    and builds in its queue; the whole service waits meanwhile (`node:sqlite` is synchronous). The publication day T
    runs from 04:00 UTC to the next (`publicationOf`): a build before 04:00, the first of a pool or after a day without
    one, publishes the day before, and 04:00 publishes the day. Nothing else builds it: not a read, not the records
    that come in (they wait for the next day), not a deletion ("Deletion" below). A failed build publishes nothing and
    is tried again by the next run; the Node service logs `events_publish_failed` and, while it keeps failing, tries
    again after 1, 2, 4 … minutes, at most an hour (a restart tries at once). `updated` is the publication time. Never
    cached (`no-store`): a withdrawal must reach every reader. The Node service's `/healthz` has `events: {built,
    published, ms}`: the last publication, whether it is served now, and how long the last build that published took
    (`null` until one has since the start); a build of 5 s or more logs `events_publish_slow`. The cost, a known limit (A3, QA Q2): measured
    2026-12-01 on a shared Windows 11 machine, Node 24.19, the service's SQLite adapter, 46,500 synthetic records of
    1.6 KB in the window, half of them Ranked: a build took 12.8-13.9 s, the pair table 2.2-2.6 s of it; queries removed
    since took 2.4-2.7 s (the days, round 2) and 3.8-4.2 s each (choices and mulligan, round 3). The build without them
    is not measured.
- `GET /v1/events/mulligan-pairs?fmt=standard|wild&cls=<CLASS>` → `{v, metric, rules, fmt, cls, window, updated,
  minGames, minInstalls, pairs:[{a, b, installs, both:[games, wins], onlyA, onlyB, none}]}`: opening-hand pairs of
  Ranked games over the last 30 days (metric `mulligan.pair_winrate`, [analytics-metrics.md](analytics-metrics.md)).
  The window is `day` in [T − 30, T], T the publication day: a record dated tomorrow (a clock running ahead) waits a day.
  A pair needs 200 games with both cards kept, of 5 installs or more; a comparison cell under 5 installs or 10 games
  is `null`. A group is a format and one of the game's classes: a record naming any other word (a made-up one,
  `NEUTRAL`, a class newer than `GAME_CLASSES`) is left out. So the table holds at most 2 × 11 × 200 pairs, 1.21 MB
  with 64-character ids and eight-digit counts, under the 2,000,000 bytes D1 keeps in a row: it needs no ceiling.
  Published with the summary and withdrawn with it; with nothing to serve the answer has `updated: null`, `reason` and
  no pairs, which the app reads as a group without pairs, not as an error
  (`MulliganPairsTests`, on the server's own answers in `server/pool/test/fixtures/mulligan-pairs-unpublished.json`).
  Answered `no-store`; a missing or malformed `fmt` / `cls` is a `400`. It reads the fields a record already holds:
  nothing new is sent, and the notice does not change. The app reads it in `Core/Pool/MulliganPairs.cs` for the
  mulligan panel's pair lines (an observed association, shown with an approximate interval; the advice does not count
  it).
- **Deletion** (A12, the rule the owner set for the record views on 2026-12-01). Built again right after each forget,
  as before A12, the two views set against the ones before gave exactly the deleted installation's games. Now a
  deletion withdraws both, as a whole (`snap` rows `events` and `mull-pairs` keep their `built` and lose their body),
  until the next day's publication, which counts without the deleted records; nothing is built before it.
  - A forget withdraws them in its batch when the installation has a record of the days they read, taken as from 31
    days before the day of their `built` (30 before the publication day, which for a build before 04:00 is the day
    before). A record of those days sent after the publication withdraws them as well (the row keeps no list of what
    it read); an installation with no record there withdraws nothing. Once such a forget commits, the Node service logs
    `{"ok":true,"status":"events_withdrawn"}` (also when an earlier forget had withdrawn them already) and `/healthz`
    says `events.published: false`.
  - The clean-up deletes records older than 180 days, which no publication of the last five months read: it
    withdraws them only for a publication that read a record it deletes, with no line of its own. Records that come in
    withdraw nothing.
  - An operator's deletion by SQL past `forget` withdraws nothing by itself: the triggers `migrations/0008_captures.sql`
    put on `e` are dropped by `migrations/0011_events_daily.sql`, since they took the summary away at every record and
    the next run built it again. `UPDATE snap SET body = '' WHERE mode IN ('events', 'mull-pairs')` withdraws both
    until the next publication; deleting the rows instead makes the next run publish them again.
  - **Known limit: publications in time.** The rule stops a second reading within a day, not the difference of two
    days' publications, and neither view has noise; the record views add it to every count
    ([analytics-records.md](analytics-records.md), "Noise", "Differences in time").
    - No count of a day (A12 round 2). A past day's count changes between two publications only by records deleted or
      sent late, so one publication against the next gives what a forget deleted of that day. The body had one until
      then, `days` (the games of each Casual, Arena or Brawl day, mode and format), which nothing read.
    - No list (A12 round 3). The cells of `discover` and `mulligan` moved like `games` below, each with its own records,
      far fewer: a quiet group (a Brawl class, a rare card or option) often took in and lost no game in a day, and its
      cells then gave the deleted installation's offers and picks or keeps in them exactly, as a count of a day did.
    - `games` (checked in round 2; `events.test.mjs`, "yesterday's publication minus today's"). From one publication
      to the next it gains the records that came in for the window and loses the day that left it and the records
      deleted; a reader sees only the sum. Nothing published gives either of the first two exactly: no count of a day;
      `/healthz`, with the exact stored and daily counts, answers on the host only (nginx `allow 127.0.0.1`); the
      record views publish Ranked and Battlegrounds by group, with noise, over windows of their own. The records that
      came in are a day of every installation's games of every mode, and a forget's games are read only within them:
      the fewer a day, the closer the difference comes to them. It is exact on a day when no record came in and none
      left, as on a day without a game in a pool's first 31 days.
    - The pair table, not closed (round 3). Each cell of a pair moves the same way with the Ranked games of its format,
      class and pair: it gains the games that came in and loses those of the day that left the window. `both` holds 200
      games or more in its 31 days and takes in new ones almost every day; `onlyA`, `onlyB` and `none` are published
      from 10. On a day a cell takes in and loses no game, yesterday's publication against today's gives the deleted
      installation's games and wins in it exactly (and, for `both`, `installs` one less). The app reads the table:
      noise on it, or another rule, is the owner's decision.
- **Deletion fence.** A forget and the clean-up raise row `events-rev` of `snap` in the batch that deletes records. A
  build reads that row before the records and writes both views in one batch, each on the condition that the row has
  not moved; if it has, nothing is written and the build counts again from the records that are left (three times,
  then it fails and the next run tries again). A forget between a build's reads and its write is therefore never
  published by that build; D1 has no transaction across the reads, the Node service's request queue alone would not
  cover the Worker.
- The app keeps a pair answer 6 hours on disk, an answer without a table as well, and keeps no older copy for the time
  the pool is down: a withdrawn pair is not shown from an old file.
- Table `e` (`WITHOUT ROWID`, indexes by day and install), migration `migrations/0007_events.sql`; kept 180 days.
- Tests: `node --test server/pool/test/events.test.mjs`.

## Checking a build

1. A copy of the data folder (`HEARTHPULSE_DATA`), `"PoolEndpoint": "https://<pool>"` in its `settings.json`
   (game records are on by default).
2. Play or finish a game; the log has `Game stats: sent 1 game(s)`.
3. The Node service's `GET <pool>/healthz` counts it at once (`intake.records`, `stored.records`). `GET
   <pool>/v1/events/summary` counts it in `games` from the next publication (04:00 UTC; a test pool with none
   publishes at its first run, `npx wrangler dev --test-scheduled` on the Worker) once 5 installs have sent records in
   the window; before that `games` is `null`.

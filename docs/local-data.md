# Local data: broken and busy files

What both apps do when a file in the data folder (`AppPaths`, `HEARTHPULSE_DATA`) cannot be read, and what they do not
do yet.

| File | Cannot be read | Code |
|---|---|---|
| `settings.json` | Held by another program (an antivirus scan, a cloud sync): read again for up to a second. Broken JSON: every readable setting is kept, the rest is the default, the original is copied to `settings.json.invalid` first (saving is paused while that copy fails). | `AppSettings.Load`, `ReadWithRetry`, `Salvage`, `PreserveUnreadable` |
| `history.db` | Not a database (SQLite 26, or 11 "corrupt" on open): put aside as `history.db.broken-<UTC time>` with its journals, and a new history starts. | `HistoryStore` constructor |
| `combat-captures/*.hpc` | Damaged, cut short, too large (16 MB unpacked) or of another version: passed over, never deleted or repaired; the measurement says which file it did not read. A save that fails (folder not writable, disk full) is logged and the game is recorded as usual. | `CombatCaptureStore.Read`, `Save` |
| `collection.json` | Missing, cut short, not JSON, of another format version, out of bounds, or with a key that is not a card id or a card that is not three counts: "no collection yet"; the file is left as it is and replaced by the next read of the game client. A save that fails is logged and tried again a minute later; its temp file `collection.json.tmp` is removed after every save and at start-up. | `CollectionStore.Load`, `Save`, `CollectionWatch` |
| `cosmetics.json` | Missing, cut short, not JSON, of another format version, out of bounds (an id below 0, a repeated catalog id, a text over 2 000 characters, an unknown group name): "no card backs or coins yet"; left as it is and replaced by the next read of the game client. Saves as `collection.json` (temp file `cosmetics.json.tmp`, retried a minute later). | `CosmeticsStore.Load`, `Save`, `CosmeticsWatch` |
| `achievements.json` | The same, with texts up to 4 000 characters, and inconsistent (a record pointing at a category, subcategory, section or achievement the file does not hold, a status by another name, a date outside 2000..2100): "no achievements yet"; left as it is and replaced by the next read. Saves as above (`achievements.json.tmp`). | `AchievementsStore.Load`, `Save`, `AchievementsWatch` |
| `cache/api/*.json` | Younger than 6 hours but not JSON: deleted and asked for again once; when offline, an older readable answer stands in. | `HearthpulseData.FetchAsync` |

## What takes space, and what bounds it

Sizes: one real data folder of 22 December 2026 (128 MB), before and after the change of that day. "Dropped" is only
ever something the app downloads again; the player's own data has a bound only where it had one before.

| What | Before | After | Bound, and who applies it |
|---|---:|---:|---|
| `cache/webview2` (browser of the 3D replay) | 61.5 MB | 11 MB | 32 MB, then dropped as a whole (`CacheCleanup`); no page cache, no Edge components (`PlayerWebProfile`) |
| `cache/api`, `cache/pool` (answers) | 22.9 MB | 6.6 MB, 2.3 MB of it renewed that day | 50 MB; not renewed for 30 days while others were: dropped (`CacheCleanup`) |
| `cache/images` | 20 MB | 16.3 MB | 100 MB of browser renders and 100 MB of the rest, least recently used first (`CacheCleanup`); the site's originals are stored 256 or 512 wide (`CardImageFiles`, `ArtShrink`) |
| `cache/cards.*`, `card-names.*`, `bgcards.*` | 13.8 MB | 2.2 MB | One per language; a language not renewed for 30 days is dropped |
| `replay-cache` (models of the 3D replay) | none here | none here | 1 GB, was 2 (`ReplaySitePack`) |
| `updates` (setups, some 100 MB each) | none here | none here | Versions up to the running one and broken downloads go after a start (`UpdateService.CleanUpDownloads`) |
| `hearthpulse.log`, `.old.log` | 5.9 MB | up to 4 MB | 2 MB each, was 4 (`DiagFile`) |
| `achievements.json` | 1.87 MB | 0.17 MB | One file, rewritten after a game |
| `replays` | 1 MB | the same | 300 MB and 3,000 files (`ReplayStore`) |
| `combat-captures` | 0.4 MB | the same | 32 MB and 500 games |
| `history.db` | 0.4 MB | the same | None: the player's history |
| `source-capture`, `game-stats`, `pool-outbox`, profile queue, `crash-reports` | 0 | the same | Unsent data: 2 GB and 14 days; 300 records, 4 MB and 14 days; the queues' own counts; 30 days |
| `collection.json`, `cosmetics.json`, `settings.json`, `usage.json`, `account-activity.json`, `update-state` | 0.3 MB | the same | One file each |

`CacheCleanup` runs once, two minutes after a start: 0.2 s when it dropped 607 files (63 MB), 24 ms with nothing to do.
Offline nothing is renewed, so no answer is dropped for its age.

## How often it writes

| Scenario (`Hearthpulse.Bench`, a copy of the data) | Before | After |
|---|---:|---:|
| Ten minutes at rest, log watcher and tracker (`diskrest`) | 80 writes, 15 KB | 2 writes, under 1 KB |
| A Battlegrounds game, 52 MB of Power.log (`diskgame`) | 13,553 writes, 2.9 MB; the disk took 222-256 MB | 1,562-1,621 writes, 2.9 MB; the disk took 6-54 MB |
| A Standard game, 1.2 MB of Power.log (`diskgame`) | 1,659 writes, 287 KB | 326-336 writes, 287 KB |
| A start with every answer out of date (`diskrefresh`) | 2,028 writes, 32.3 MB | 127 writes, 4.5 MB |
| The same, the servers' answers unchanged | 2,028 writes, 32.3 MB | 3 writes, under 1 KB |

"The disk took" counts the whole volume, so other programs are in it, and the bench replays a game in seconds: in a real
game the 30-second flushes below add up to some 40-60 more.

- **Cache files** are packed (gzip, from 4 KB) and written only when the content changed; the same answer only renews the
  file's time (`PackedCache`). Plain files of earlier versions are read. An earlier version cannot read a packed
  `cache/api` answer: it deletes it and asks again.
- **The journal of a game** (`SourceCaptureQueue`) hands its records to Windows at once, several per write, so a crash of
  the app loses none. The disk itself is told to store them every 30 seconds, at the end of each part and at the
  end of the game: a power cut in a game loses at most the last 30 seconds, and the journal is then sealed incomplete.
- **The log** holds back the state lines of an app at rest (`Diag.State`): the last ones are written every ten minutes and
  right before any other line, so an error keeps the state it happened in. In a game they are written as before.
- **`settings.json`** is written only when it would differ from the file.
- **`achievements.json`** is packed; a plain one is read. An earlier version cannot read a packed one: it shows no
  achievements until the next read of the client, and the saved last gains are lost.

## Which games are recorded

- **Watched in spectator mode: never.** A game the player only watches is somebody else's: no history row, match
  replay, fight capture, game record, profile event, shared game or source capture, live or through the log import.
  Power.log marks spectator mode with lines of their own (`Begin Spectating` / `Start Spectator` ... `End Spectator`;
  the words follow the log format, no kept real log has confirmed them yet). `PowerParser.Spectating` keeps the mark
  across `CREATE_GAME` and gives it to each game (`GameState.IsSpectated`); `GameSession.RecordIfFinished`,
  `LogBackfill` and `SourceCaptureRecorder` pass such a game over. When the app joins a log at its last game, `LogTail`
  reads the nearest earlier marker first (at most 32 MB back). Limit: a source capture begun before a marker written
  in the middle of a game is sealed as incomplete, without the watched player's result and fights, and is still sent;
  only the capture queue could drop it.
- **Ended before the app started: sent like any other.** The app catches up with the log from its last `CREATE_GAME`,
  so it finds at most one game per start. The first time that game is saved, `GameSession.GameFinished` raises it with
  `GameOutcome.Recovered`: the profile event, the game record (built from the history row, without the live parts)
  and the shared game go out as for a game played live. It is not counted in the session's results and shows no toast;
  a game saved before (a restart, a resync) is not raised again. A Battlegrounds game we were out of before the start
  is such a game too, also when the wait for its final place saves it later.
  A last game that is over and already in History with its replay is not built again: its lines are passed over up to
  its end (`GameSession.SavedGame.cs`); a game still being played, left or not saved is read from its start.
- **Played while the app was closed: imported and sent at start.** The watcher reads only the newest log session, so
  when it first finds the logs (`ILogConsumer.OnLogsFound`, once per app run) `GameSession` imports, off the log
  thread, the games of every session folder written to after the newest game in History, and of those only the games
  that started after it (`LogBackfill.ImportMissed`; a game deleted from History long ago does not come back, and
  nothing is read without a History row: the first import reads every session then). Each game saved now is raised as
  `GameOutcome.Recovered`, as above, so it goes through the same uploads, each behind its own switch; a game the
  catch-up saved first is not raised twice. The ids are keyed hashes of the history key and the pool stores each once
  (`INSERT OR IGNORE`). Such a game carries what the log gives: no rating, rank or lobby tribes (game memory), no hero
  offer or live details; the profile event needs the account restored by then (else the Settings backfill sends it).

## Known limits

- **Settings held longer.** The read is retried for one second and only for `IOException`. A file held longer (a cloud
  sync of a large folder) or a lock Windows reports as `UnauthorizedAccessException` still gives defaults that a later
  save writes over the file (the original is kept in `settings.json.invalid`). The full fix: after a read error that is
  not broken JSON, do not save over the file in that session. The retry waits on the UI thread, twice in WPF at start.
- **History put aside without a word.** The player sees an empty history and nothing says why (only a `Diag` line).
  A database SQLite calls corrupt on open is put aside whole even when part of it could still be read. Showing it needs a
  property on `HistoryStore`, a text in both languages and a notice raised after the hosts' start, in both apps.
- **Replaced log watcher.** A watcher replaced by the watchdog checks that it was stopped before it calls
  `OnSessionStarted` or `OnResync`. That narrows the race with the new watcher but does not close it (check, then act);
  closing it needs a generation shared with the consumer or one lock with `Stop`.

## Files that never leave the machine

Besides settings, history, replays, the log and the cache, the data folder holds:

- `combat-captures/` - one gzip JSON file per finished Battlegrounds game (`<game start>-<hash>.hpc`,
  `CombatCaptureStore`): for every fight, exactly what the combat simulator was given at the first attack (both
  boards with stats, keywords, enchantments, script values, the player-level cards, our own hand's minions, the
  damage cap), what the log said about each minion's effect tags, the fight's result and damage, and the odds the
  app showed. Cards are card ids; there is no name, BattleTag, account id or rating in it, and nothing the player
  did not see (the opponent's hand never reaches the simulator). It exists so the simulator can be measured on the
  player's own games after the game client deleted its logs (`Hearthpulse.Bench simcover --captures`,
  [bg-combat-sim.md](bg-combat-sim.md)). No upload, share, profile sync, source capture or crash report reads the
  folder; there is no switch for it because nothing is sent. Since source v3 the game's journal carries its own
  allowlisted copy of the same fights, made in memory without the hand, under the game-records switch
  ([source-capture.md](source-capture.md), "Battlegrounds fights"); the file is still not read. Limits: 500 games and 32 MB, the oldest games go
  first. The most recently saved game is kept even when it alone exceeds the byte limit; a temporary file left after a failed cleanup is not counted. A file is written whole under a temporary name and renamed, on a pool thread after the game is recorded.
  Deleting the folder loses nothing the app shows.
- `collection.json` - the player's card collection as last read from the game client on Windows or Linux (`CollectionStore`,
  [collection.md](collection.md)): copies by card id (plain, golden, other finishes), the arcane dust balance and the
  time of the read. Local, it does not leave the machine: no code sends it (no upload, share, profile sync, game
  record, source capture or crash report reads it), and there is no switch for it. That rests on reading the sources,
  on a static check of names (`CollectionStoreTests`: a source file with a sending call must not name the
  collection), and since 2026-11-16 on a check of what goes over the wire (`CollectionPrivacyTests`: the app's
  services on a recording HTTP handler, a collection with a marker card id and a marker dust balance shown by the
  main view model; the meta downloads, a finished game's record, shared games, a source capture, a profile upload
  with a made-up sign-in and a crash report are sent, and no request carries a marker in its address, headers or
  body). That is proof for those six flows only: the Twitch publisher and the replay upload and share
  are not run by it and rest on the sources and the static check, not on a network check; the full list is
  in [collection.md](collection.md). The log names a read by its number of cards and nothing else; a crash report
  reads no log, so that line does not travel with one. There is no name, BattleTag, account id
  or region in it, so a loaded file is shown as unconfirmed until the running client was read
  ([collection.md](collection.md)). Deleting the file loses nothing: the next start of the game client writes it again.
- `cosmetics.json` - the client's card backs and coins and the ones the player owns and marked as favourite, as last
  read on Windows or Linux (`CosmeticsStore`, [collection-cosmetics.md](collection-cosmetics.md)): ids, the names and
  descriptions in the client's language, the read time. Local in the same way as `collection.json` and checked the
  same way (the static check names its types and file; `CollectionPrivacyTests` holds a card back with a marker name
  in the session); the log names a read by its counts only. No name, BattleTag, account id or region.
- `achievements.json` - the client's achievements (categories, sections, names, descriptions, quotas, points) with
  the player's progress and completion dates and each chain's last gain, as last read on Windows or Linux (`AchievementsStore`,
  [collection-cosmetics.md](collection-cosmetics.md)). The catalog exists nowhere but in the client, so without this
  file the achievements page is empty while the game is closed. Local and checked as `cosmetics.json` (an achievement
  with a marker name); deleting it loses the saved gains and the book they count from: the next read shows the
  achievements again but gains nothing until the read after it.

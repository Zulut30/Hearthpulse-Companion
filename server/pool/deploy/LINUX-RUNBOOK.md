# Isolated Linux staging (P4 operates; P2 does not deploy)

This is a separate single-writer Node API, not an upgrade of the site's runtime, database, nginx server or Docker
volumes. Default bind is `127.0.0.1:3181`. P4 selected `https://api.kolodahearthstone.com/stats` on the existing
TLS/nginx server on 151, stripping `/stats` before forwarding. No new DNS or other edge configuration is needed.
The latest P4 report is 44 GiB free; retain the low pilot cap and do not clean up existing host data.
Start with synthetic data in a separate data directory; no personal Power.log/Net.log is used by this service.

## Prepare a dedicated runtime and account

Example for Linux x64. Choose a reviewed patched Node **24** build, pinned below to the tested runtime `24.19.0`.
Do not change `/usr/bin/node`, apt alternatives, npm global packages or any existing site service. Download/extract
into a new staging directory first, verify the official checksum, then copy only that version into `/opt`:

```sh
node_version=24.19.0
runtime_stage=$(mktemp -d)
cd "$runtime_stage"
curl --fail --location --output node.tar.xz "https://nodejs.org/dist/v${node_version}/node-v${node_version}-linux-x64.tar.xz"
curl --fail --location --output SHASUMS256.txt "https://nodejs.org/dist/v${node_version}/SHASUMS256.txt"
expected=$(awk -v n="node-v${node_version}-linux-x64.tar.xz" '$2 == n {print $1}' SHASUMS256.txt)
test -n "$expected"
printf '%s  node.tar.xz\n' "$expected" | sha256sum --check -
tar -xf node.tar.xz
sudo install -d -m 0755 /opt/hearthpulse-pool/runtime
sudo cp -a "node-v${node_version}-linux-x64" /opt/hearthpulse-pool/runtime/
/opt/hearthpulse-pool/runtime/node-v24.19.0-linux-x64/bin/node --version
```

Prepare the dedicated `hearthpulse-pool` system user/group through the host's normal account-management process.
Copy the reviewed checkout under `/opt/hearthpulse-pool/app` (read-only for that account). There are no npm
dependencies or install step. Set `/var/lib/hearthpulse-pool` to owner `hearthpulse-pool`, mode `0700`; it must be
outside every web root, object-public mount and website backup. Place `pool.env.example` as
`/etc/hearthpulse-pool/pool.env`, mode `0600`, root-owned. Generate the operator token locally, never in a repo,
shell history or a chat. Leave worker variables unset until P3 is published. A missing worker leaves `stored`.

Apply the supplied unit only as a new service after checking its paths. It runs the pinned Node executable with
UMask 0077 and a private data root. `systemctl daemon-reload` / starting it / enabling it are P4 deployment actions.
No command in this document authorizes changing other services. A second process using the same data root fails
closed on an OS SQLite lock held in `instance.lock.sqlite`. Process exit releases it automatically, including
abrupt termination. Keep the data root on a local filesystem with reliable SQLite locking; never delete or
replace the lock database while any service instance runs.

## Real .NET worker

P3 owns `tools/Hearthpulse.SourceWorker/Hearthpulse.SourceWorker.csproj`. Publish that real CLI from the integrated
checkout, using the configured SDK, with warnings treated as errors and build parallelism two:

```sh
dotnet restore tools/Hearthpulse.SourceWorker/Hearthpulse.SourceWorker.csproj --source https://api.nuget.org/v3/index.json --artifacts-path /tmp/hp-worker-build -r linux-x64 -p:SelfContained=true -m:2
dotnet publish tools/Hearthpulse.SourceWorker/Hearthpulse.SourceWorker.csproj --no-restore --artifacts-path /tmp/hp-worker-build -c Release -r linux-x64 --self-contained true -o /tmp/hp-worker-publish -m:2 -p:HEARTHPULSE_STRICT=true -warnaserror
```

Install the whole self-contained publish directory read-only under `/opt/hearthpulse-pool/worker`. P4 fixes the
executable path in the environment; no runtime upgrade or shell command is needed. The API accepts the validated
reported parser version (the integrated decoder is `source-v1.2`), never a hardcoded `source-v1.0`:

```ini
POOL_WORKER_EXECUTABLE=/opt/hearthpulse-pool/worker/Hearthpulse.SourceWorker
POOL_WORKER_ARGS='[]'
```

The Node service appends **only** `--input <generated private path> --output <generated private path>` and uses
`spawn` with `shell:false`. Paths and commands are never accepted in an HTTP body. One worker at a time; 120 s
timeout; stdout/stderr capped at 16 KiB each and never forwarded/logged. Output JSON is capped at 64 MiB, validated
against its source and source hash, then replaces the active SQL result in a transaction. A crash/bad output
becomes `failed`; the archive remains for explicit reprocess. Restart requeues interrupted `processing` jobs.
The test subprocess fixture is not a production parser and must never be configured in deployment.

## Analytics snapshot

Migration `0009_analytics.sql` (facts and `analytics_snap`) is applied automatically at start, additively and
idempotently. The service rebuilds the `bg-heroes-solo` snapshot in its own queue at most once a minute when needed;
`GET /v2/analytics/bg/heroes?mode=solo` only reads the published row (`docs/analytics-api.md`). Forget and retention
withdraw the snapshot in the same transaction, so the route answers `rebuilding` until the next build. Do not set
`ANALYTICS_MIN_CELL` / `ANALYTICS_MIN_SOURCES` in deployment. The record views follow them only upwards: whatever they
say, a record view never publishes from fewer than 5 installations or a value from fewer than 10 games.

## Proxy and synthetic verification

P4 adds the scoped locations from `nginx-source-capture.conf` to the existing `api.kolodahearthstone.com` TLS server,
without replacing other API routes, DNS or TLS settings. They strip `/stats`, turn proxy caching off, and expose
no archive alias/static location. The proxy rejects reprocess, strips Authorization, does not buffer request bodies to its
disk, and disables access logging. Do not configure request-body logging at a WAF/monitoring layer. Decide the
public rate limit before opening it. Install `nginx-source-capture-limits.conf` in nginx's `http{}` context;
the pilot uses 2 requests/second per restored client address with a burst of 12. The smoke retries rate limits and
brief gateway unavailability during startup. Check `nginx -t` before any P4-authorized reload.

```sh
curl --fail http://127.0.0.1:3181/healthz
/opt/hearthpulse-pool/runtime/node-v24.19.0-linux-x64/bin/node server/pool/deploy/synthetic-smoke.mjs http://127.0.0.1:3181
/opt/hearthpulse-pool/runtime/node-v24.19.0-linux-x64/bin/node server/pool/deploy/synthetic-smoke.mjs https://api.kolodahearthstone.com/stats
```

Set the operator token in the command environment through the host's secret mechanism to include loopback
reprocess. The same script over HTTPS tests upload/manifest/worker/status/forget but must run without that token
because the public proxy blocks reprocess. It prints technical counts only. HTTP 202 `deleting` is a pending
deletion, never success. Check status after service restart, repeat smoke, confirm the synthetic archive directory
and SQL facts are gone. Exercise abrupt restart, interrupted processing, quota 503/Retry-After and delayed upload
410 before opening the pilot. The default 256 MiB archive/128 MiB per day are deliberately small staging caps.

## Layout, cleanup, restoration and deletion

- `pool.sqlite` (+ WAL/SHM): legacy tables plus `source_*`; FULL synchronous WAL, foreign keys, secure_delete.
- `private/captures/<SHA256 generation>/<SHA256 capture>/<index>.jsonl.gz`: verified typed source only, fresh
  gzip without client filenames/comments. Input/output work files live inside that private generation.
- `private/revocations.jsonl`: fsynced append-only **independent revocation ledger** with generation hash and time.
  Keep it outside rollback of older SQL/archive backups; retain it indefinitely for the initial pilot. Restore
  the current ledger first, then start the API: it revokes/removes restored old captures before listening.
  Never restore an older ledger over the current one. Copying a stale SQL backup alone is not a correct restore.
- Permanent SQL capture tombstones stop expired capture IDs returning. Finished source TTL is 180 days maximum;
  unfinished uploads default 24 hours. Maintenance runs every minute and at startup, retries pending deletion,
  expires source/derived together, cleans old quotas and checkpoints WAL. No original logs are retained.
- The minute's pass (`maintenanceTick`, `node/server.mjs`) first deletes the expired legacy rows, each delete on its
  own, then maintains the archive last, so its WAL checkpoint frees the pages they released. A failed step does not
  stop the others; it writes one JSON line to the journal (`journalctl -u hearthpulse-pool`): its code and the error
  message cut to 200 characters (`reportFailure`). The pass repeats every minute, so a code that repeats is a stuck
  step:

  | Code | Failed step | What waits |
  |---|---|---|
  | `shared_prune_failed` | `g`, `c` and `quota` older than 60 days, one batch | all three keep their old rows (the batch is atomic) |
  | `records_prune_failed` | `e` older than 180 days, `equota` older than 7, withdrawal of the records' views | the old records and views |
  | `archive_maintain_failed` | capture expiry, pending deletion, old source quotas, WAL checkpoint | expired captures and the WAL; the deletes above already ran |
  | `maintenance_failed` | none of the above: the pass itself broke | everything after the break; a service bug, not data |

  `analytics_refresh_failed` is the snapshot build's own line ("Analytics snapshot"). Before 2026-11-26 every failure
  here was silent and a failed archive step also skipped both deletes, so a first `archive_maintain_failed` after an
  upgrade can be an old fault becoming visible.

Forget fsyncs the independent tombstone first, stops the matching worker, deletes source receipts/manifests/facts,
removes the generation directory and checkpoints WAL. Physical cleanup failure answers 202 and keeps the generation
revoked; retry or maintenance finishes it. Late uploads/worker commits always check the tombstone. Backups need the
same deletion policy: this service cannot erase disconnected backups, filesystem snapshots or journals owned by a
different system. Do not promise backup erasure until P4 has verified the actual host's backup process.

What each budget counts, the `/healthz` fields for it and the capacity figures are in "Budgets and capacity" below.
`/healthz` tells "alive" from "producing": `intake` (rows
taken today: `shared` = `/v1/games` + `/v1/constructed`, `records` = `/v1/events`), `stored` (rows kept per table)
and `analytics` (`built`, `stale`, `published` of the `bg-heroes-solo` snapshot). Intake counts quota-accounted writes,
including repeated submissions, not unique games. Zero intake with a green `ok` means none were counted today;
check client configuration and expected activity before calling the flow healthy or broken. Monitor health counts,
disk/WAL growth, worker failures and
503 rates without IDs or source snippets. Directory/SQL orphan cleanup runs before listening after a crash.
Provision larger capacity only after measured synthetic/pilot mode-specific size, parser time and retention
estimates; the 180-day TTL is an upper retention limit, not a capacity guarantee.

## Budgets and capacity

Intake is refused with 503 and `Retry-After: 30` by whichever budget is exceeded first. A 503 does not keep the
data: the client's queue is bounded, and a capture that waits there too long expires before it is ever stored.

| Error | Budget (default) | Counts |
|---|---|---|
| `archive_pressure` | `POOL_ARCHIVE_BYTES`, 256 MiB | per chunk with a receipt: uncompressed bytes + compressed bytes, also for unfinished and `failed` captures until forget or expiry removes them; per `parsed`/`partial` capture: its derived JSON, once; per running job: a fixed 64 MiB reservation in place of the result; the revocation ledger file |
| `metadata_pressure` | 64 MiB, not configurable from the environment | live pages of `pool.sqlite` (rows, indexes, receipts, manifests, tombstones, analytics facts, the legacy `/v1/*` tables and SQLite's own overhead) without the derived JSON the archive budget already counts, plus the whole `-wal` and `-shm` files |
| `daily_pressure` | `POOL_DAILY_BYTES` 128 MiB, `POOL_DAILY_CAPTURES` 1000 | uncompressed bytes and new captures accepted in the UTC day |
| `disk_pressure` | `POOL_MIN_FREE_BYTES`, 64 MiB | free space of the filesystem after the request |

The uncompressed half of the chunk count is deliberate: it pays for the work file a job writes next to the chunks
(`worker-*-input.jsonl`, removed when the job ends). A job starts only when the archive budget has room for its
64 MiB reservation and metadata is under its cap; otherwise the capture waits as `stored`. A job that was let in
commits its result even if intake crossed the metadata cap meanwhile, so that cap can be exceeded by one admitted
request or one job's facts and WAL frames. Completing already uploaded captures remains allowed under pressure; each completion can add metadata and WAL. This tail is bounded by the configured pending-capture limit, not by one request alone. The WAL is truncated after every job, every
forget and every minute by maintenance. Free pages inside `pool.sqlite` are not metadata: SQLite reuses them and
never returns them to the filesystem, so the file keeps its largest size while both budgets fall after forget or
expiry. Before 2026-11-16 the metadata measure was the size of the three files: every derived result was counted
in both budgets, and after a deletion the unshrunk file kept `metadata_pressure` on.

`/healthz` (numbers only, no ids or content): `archiveBytes` / `archiveCapBytes` are the archive budget;
`metadataBytes` / `metadataCapBytes` are the metadata budget; `sqliteFileBytes` is `pool.sqlite` + WAL + SHM on
disk and `sqliteFreeBytes` its reusable free pages. `sqliteWalBytes` and `sqliteShmBytes` expose journals separately: a busy external reader can prevent checkpoint truncation and retain pressure. `sqliteFileBytes` far above `metadataBytes` is expected: the
difference is derived results and free pages. `statuses` growing in `stored` with a configured worker means jobs
are waiting for one of the budgets.

Capacity is a calculation from the formulas above and local measurements, not a guarantee and not a tested load.
Measured by the local suite's fixtures on Windows, Node 24.19.0 (the real worker and Linux were not measured):
an empty service holds 143,360 metadata bytes; a parsed one-chunk capture adds about 3.5 KB of metadata and a
64-chunk one about 16 to 20 KiB (fixture and page-layout dependent); SQLite stores a 179,146-byte result in 180,224 bytes. With S = archive bytes per parsed
capture (uncompressed + compressed + derived):

- captures the archive budget holds: 256 MiB / S; captures that can still be parsed: (256 - 64) MiB / S, because a
  job needs its reservation. For a hypothetical S of 275 KB (not a verified pilot average) that is about 976 and about 732. Past the second
  figure uploads are accepted and stay `stored` until space is freed.
- captures the metadata budget holds: (64 MiB - 143,360 - legacy tables and facts) / 3.5 KB, about 18,900 one-chunk
  captures with empty legacy tables, roughly 3,270 to 4,100 if every capture had 64 chunks. Those metadata-only capacities are unreachable with the smaller archive cap. It is no longer the first limit.
- a day: 128 MiB of uncompressed source or 1000 new captures, whichever comes first.

At low pilot traffic retention dominates; a burst can exhaust the same cap in one day: at the 180-day TTL the default cap holds about five
parsed captures a day. Remeasure S and the split between source and derived on the pilot before changing a cap.

## Local checks

From the checkout root with the dedicated Node 24 binary:

```sh
node --test server/pool/test/*.test.mjs
```

These tests use generated safe records, temp directories, real local HTTP/SQLite/files and test worker processes.
P4 must separately validate the **real P3 .NET CLI**, Linux filesystem permissions, systemd, nginx/TLS and remote
staging restart/deletion. Local Windows tests do not establish production or Linux runtime evidence.

Accounting performance limit: both usage() and metadata() scan capture records. Accessing derived_bytes after a large derived field can walk SQLite overflow pages even though octet_length itself avoids reading the value. A warm Windows review measured about 70 ms over 69 MiB; cold-cache/Linux behavior is unmeasured. Do not extrapolate this as a latency guarantee. Reprocess can retain result-sized WAL until maintenance; external readers can delay checkpoint and admission.

## Record views (TASK-2026-11-26-pro-collection, A0)

The service computes Hearthpulse's own numbers from game records and serves them at `GET /v2/analytics/records/<view>`
([docs/analytics-records.md](../../../docs/analytics-records.md)). It publishes them **once a day**: the first pass
from 04:00 UTC (the timer looks every minute) builds every view in the service queue, in one transaction; nothing
else does, neither new records, nor a deletion, nor a new version, so a deploy's new view answers `not_published`, and
a view of new rules `rebuilding`, until the next 04:00. No migration (`snap` rows `records`, `records:<view>`, and per
view its index `records-in:<view>` and its count of withdrawals `records-out:<view>`).

**Deletion withdraws whole views.** A forget withdraws, in its own transaction, every view whose publication took that
installation's records, as a whole, until the next publication: all of its slices answer `rebuilding`, the other
views keep their numbers. Not only the slices its records were in: which slices went would tell the format, rank,
class and archetype of someone who used their right to deletion; which views go tells only Constructed,
Battlegrounds or Arena. For each view it withdrew the service logs `{"ok":true,"status":"records_withdrawn","view":…,
"withdrawals":…}` once the forget commits (no installation in it), and `records.withdrawals` of `/healthz` shows the
same by view: how many forgets withdrew it since the day's publication. The limit of misuse: one fake installation
with one record can blank the views of that record's line every day, from a forget soon after 04:00 UTC to the next
publication (analytics-records.md, "Deletion"). Watch for it after the deploy:

```
journalctl -u hearthpulse-pool --since "$(date -u +%F) 04:00 UTC" | grep records_withdrawn
journalctl -u hearthpulse-pool --since "$(date -u -d '7 days ago' +%F) 04:00 UTC" -o short-iso | grep records_withdrawn
curl -s http://127.0.0.1:3181/healthz
```

(The day's publication, the last seven, and `records.withdrawals` in the third. The time zone is written out:
journalctl reads a time without one in the host's.) Tell the owner when a view has `records_withdrawn` lines on 3 or
more of the last 7 publication days, or 3 or more in one publication day (`records.withdrawals` 3 or more before 04:00
UTC). That is misuse or more opt-outs than the pool carries: by the model in analytics-records.md ("What withdrawals
cost"), 3 days of 7 leave about a quarter of the evenings without the line's own numbers. Nothing on the host needs
changing, and each withdrawal ends at the next publication; what to change is the owner's choice among the options
listed there.

**The publication hour after a deploy.** `curl -s http://127.0.0.1:3181/healthz` shows `records.built`, the time of
the last publication, and `records.next`, the next one (ms since 1970, UTC; `date -ud @<ms/1000>` reads them). Right
after the first deploy of the daily rule the pass publishes within a minute: `built` is now and `next` the coming 04:00
UTC, today's when the deploy was before 04:00 (that first publication is then the day before, and 04:00 publishes the
day), tomorrow's otherwise. After a later deploy `built` stays the morning's. After 04:01 UTC: `built` moved to between
04:00 and 04:01 of the day and `next` to the next day's 04:00, and `journalctl -u hearthpulse-pool --since "$(date -u
+%F) 04:00 UTC" | grep records_` shows no `records_refresh_failed`. A `next` in the past means the day's publication is
late (the answers say `stale: true` 15 minutes after the hour): look for `records_refresh_failed` lines, which repeat
every minute until the pass goes through. A `built` later than now means the clock was ahead when that pass ran: no
publication comes until the clock reaches that day, and the answers say `stale: true` until it reaches `built`. Put the
clock right (NTP) and tell the owner when it lasted past a 04:00.

**The summary and the pair table of the records** (`/v1/events/summary`, `/v1/events/mulligan-pairs`,
TASK-2026-11-26-pro-collection A12; docs/game-stats.md, "Server") publish by the same rule, in the same timer job,
right after the views: once a day from 04:00 UTC, never built by a read. Migration `0011_events_daily.sql` runs at every
start and drops the triggers 0008 put on `e`. A forget of an installation with a record of their last 31 days withdraws
both until the next publication: they answer 200 with `"updated":null,"reason":"rebuilding"` and no numbers, which the
app takes as no pairs. Each such forget logs `{"ok":true,"status":"events_withdrawn"}` once it commits, also when an
earlier one had withdrawn them already (no installation in it; `records_withdrawn` names the views only). The misuse
above blanks them too, from any record of the 31 days, a finished Arena run or a Casual game included: watch it with
the commands above and `grep events_withdrawn`, and tell the owner on the same counts as for a view. `/healthz` shows
`events: {built, published, ms}`: the last publication (kept when withdrawn), whether it is served now, and how long the
last build that published took (`null` until one has since the start; the whole service waits that long, `/healthz`
and the record views included, and what piles up past `POOL_MAX_REQUESTS` gets 503 `intake_pressure`). After 04:01 UTC `built` is
between 04:00 and about 04:01 of the day; an older one means the day's publication has not gone through: look for
`events_publish_failed`. A failed build is tried again after a minute, then 2, 4, … minutes, at most an hour while it
keeps failing (the line has `failures` in a row and `retryMinutes`); a restart tries at once. After a deploy, as the
service account:

```
curl -s http://127.0.0.1:3181/v1/events/summary | head -c 160; echo
curl -s 'http://127.0.0.1:3181/v1/events/mulligan-pairs?fmt=standard&cls=MAGE' | head -c 300; echo
sqlite3 /var/lib/hearthpulse-pool/pool.sqlite "SELECT name FROM sqlite_master WHERE type = 'trigger' AND tbl_name = 'e'"
```

Expect `updated` (ms since 1970, UTC) in the current publication day: the minute after the start when the old code had
not built them since the last 04:00, else the old code's build, which stays until the next 04:00 (a summary without
`"rules"` is then the code before A3's; nothing to do, the next 04:00 publishes `"rules":"events-summary-2"`). No
trigger on `e` is listed. After the next 04:01 UTC both `updated` values are a minute or so after 04:00 of the day
(the view pass runs first) and the summary has `"rules":"events-summary-2"`. An operator who deletes records by SQL past
`/v1/events/forget` withdraws both by hand until the next publication: `sqlite3 /var/lib/hearthpulse-pool/pool.sqlite
"UPDATE snap SET body = '' WHERE mode IN ('events', 'mull-pairs')"` (deleting the rows instead makes the next minute
publish them again, with the deleted records gone, a second reading of the day).

Published counts carry the pool's noise (analytics-records.md, "Noise"). Its key is the `snap` row `records-key`, 32
random bytes the first pass made: no host setting, nothing to configure. Keep it with the database (a backup carries
it); never delete, edit or copy it elsewhere, never print it. The pass that makes it logs
`{"ok":true,"status":"records_noise_key","change":"made"}` (also on production's first deploy of the noise: its
earlier passes published no view). `"change":"replaced"` means the row was gone while a view row was there: every
published count took a new shift, which gives anyone who saved the old numbers a second reading, so find out how the
row went. A row that is not a key stops every pass (`records_refresh_failed`, cause
`records_noise_key_invalid`, once a minute; the published views stay as they were) and is never overwritten: put the
key back from a backup, or, when no backup has it, delete the row and let the next pass make a new one.

**Restoring an older copy of the database** (a deploy's rollback copy of `/var/lib/hearthpulse-pool`, or any older
backup). A copy taken before the first pass with a key holds none, and the restored service would make a new one:
every count moves once. Carry the current key over before the service starts. With the service stopped, move the
current `pool.sqlite` (with its `-wal` and `-shm`) aside, put the copy in its place, and as the service account:

```
sqlite3 /var/lib/hearthpulse-pool/pool.sqlite "ATTACH '<the current pool.sqlite, moved aside>' AS cur; INSERT OR REPLACE INTO snap SELECT * FROM cur.snap WHERE mode = 'records-key'; DETACH cur;"
```

Then start the service. A copy that already holds the same key needs nothing; when the current database is lost as
well, the copy's key, or a new one, stands, and the counts move once.

**Rolling back the code alone** to a release that keeps no index of the views (deploy 1's `8f8b9b1e` and older), the
data left as it is. Such code leaves the rows `records-in:<view>` and `records-out:<view>` alone: its forget does not
take the installation's key out of them, which a forget must. With the service stopped, before the old code starts, as
the service account:

```
sqlite3 /var/lib/hearthpulse-pool/pool.sqlite "DELETE FROM snap WHERE mode LIKE 'records-in:%' OR mode LIKE 'records-out:%'"
```

Leave `records-key`: the old code does not read it, and the next deploy of the views publishes with it again. A new
key would give every count a second reading.

Rolling the code alone back to a release before the daily summary and pair table (A12; deploy 1's included), also
delete a summary and a pair table a forget withdrew, before the old code starts:

```
sqlite3 /var/lib/hearthpulse-pool/pool.sqlite "DELETE FROM snap WHERE mode IN ('events', 'mull-pairs') AND body = ''"
```

Such code takes a row built today (UTC) for the day's numbers: it serves the withdrawn summary as an empty body and
answers every pair request 503 until midnight UTC, and the app has no pairs meanwhile. Without the rows it builds both
at the next read, as it always did. The rollback brings back its rule that a read builds them anew after a forget, so
two answers around a forget differ by the deleted records: the reading A12 closes. That is the price of the rollback,
not a fault; the next deploy of A12 publishes once a day again, at its first minute when no row is left.

`/healthz` shows `records: {built, next, views, published, withdrawn, withdrawals, failed, passMs, under0}`: `built`
and `next` the last and the next publication, `withdrawn` the views withdrawn now, `withdrawals` the views forgets
withdrew since the publication with how many forgets each (`{"<view>": n}`), `passMs` how long the last
pass took (the whole service waits that long: a pass is synchronous), `under0` the groups it hid for a corner under 0
(a number that jumps with a deploy of a view says its groups stopped nesting as it declares: tell the owner). Until
the first view is merged (wave 2) no view is loaded and every `/v2/analytics/records/<view>` answers the service's 404
`{"ok":false,"error":"unknown_view"}`.

**nginx, once, in the first deploy that carries A0.** The include's `location = /stats/v2/analytics/bg/heroes` becomes
`location ^~ /stats/v2/analytics/` with the same directives (GET only, zone `hearthpulse_stats_read`), so every later
view needs no proxy change. The same TLS server serves the data API:

1. Copy the live include aside (`cp -a <live include> <live include>.before-a0`).
2. Compare it with this file as it was before A0 (`git show <A0 merge>^:server/pool/deploy/nginx-source-capture.conf`).
   If they differ in anything but whitespace, stop and ask the owner: the host carries edits this repository does not
   know.
3. Install the new file in its place, `nginx -t`, and only on success `systemctl reload nginx`.
4. Check, each answering as listed: `https://api.kolodahearthstone.com/v1/system/sources` 200 (the data API),
   `/stats/v1/events/summary` 200, `/stats/v2/analytics/bg/heroes?mode=solo` 200,
   `/stats/v2/analytics/records/<view>` 200 with a JSON envelope once a view exists, before that 404 with
   `"error":"unknown_view"` (the service's own body, not nginx's), and `curl -X POST` on it 403.
5. Rollback: put `<live include>.before-a0` back, `nginx -t`, reload.

**After every deploy of the pool** (not only this one), once a minute has passed since the start, read every failure
line of the new run, not just the `_failed` codes: a malformed `balance-patches.json` no longer stops the service, so
only its line tells.

```sh
sudo journalctl -u hearthpulse-pool --since "$(systemctl show hearthpulse-pool -p ActiveEnterTimestamp --value)" \
  --no-pager -o cat | grep '"ok":false'
```

Empty is the pass. `records_patches_invalid` means the views are off: fix the file and deploy again.
`archive_maintain_failed` may be an old fault that was silent before 2026-11-26: tell the owner, it is not a reason to
roll back.

**Balance patches.** `server/pool/data/balance-patches.json` is kept by hand ([data/README.md](../data/README.md)): after
a Hearthstone patch that changes cards, append an entry with the patch's first build and day to each line it changed,
run `node --test server/pool/test/records-periods.test.mjs`, commit and deploy the pool. The build comes from the live
client (the captures' builds or a fresh `Power.log`), not from HearthstoneJSON's newest folder, which can run ahead
of it (data/README.md, "Find the build"). A forgotten entry merges two
patches in the numbers; it is part of the deploy checklist after every patch. A malformed file switches the views off
and nothing else: one journal line `records_patches_invalid` at start, every `/v2/analytics/records/<view>` answers
503 `records_off` (`retry-after: 60`), the next pass removes the published view rows, and the service runs on, the
intake of records included. Fix the file and deploy again. If no pass ran under the broken file (`records.views` of
`/healthz` is still the number of views), the views answer at once with the publication they had. A pass under it (the
first 04:00 UTC after the broken deploy, or the deploy's first pass when the day's publication was due) removed their
rows: they answer `not_published` until the next 04:00 UTC after the fix. A file broken on one day and fixed after
04:00 the next leaves the views without numbers for about 42 hours.

**Log codes** (one JSON line each, in the journal; codes, keys and counts only, never a record or an id):

| Code | Meaning | What waits |
|---|---|---|
| `records_refresh_failed` | the pass itself failed (`cause` is the error message, cut to 200 characters); rolled back. `cause: records_noise_key_invalid`: the `records-key` row is not a key ("Record views" above) | every view keeps its previous row; the next minute tries again, until the day's publication goes through |
| `events_publish_failed` | the day's publication of the summary and the pair table failed (`cause` as above; `events_build_overtaken`: deletions overtook the build three times; `failures` in a row, `retryMinutes` until the next try) | both keep what they had (the day before's numbers, or withdrawn); tried again after a minute, then 2, 4, … at most 60 while it keeps failing, until the day's publication goes through; a restart tries at once |
| `records_view_failed` | one view threw (`view`, `stage`: start, add, groups, finish, slice; `cause`: our code, as `noise_name` for one name on two counts of a group or `nesting_outside`, or `error` for any other throw), declared groups that do not nest as it says or are not Groups (`stage: groups`), published a number on a group it did not declare (`stage: finish`, `cause: nesting_undeclared`), or would have published an install id or a record id (`stage: install_id`, `record_id`) | that view keeps its previous row (or none) and its index, said `stale`; the others publish; retried by the next day's publication, so a broken view shows once a day |
| `records_index_unreadable` | a forget found a view's index unreadable (`view`); logged once the forget commits | that view is withdrawn until the next publication, which writes the index anew |
| `records_derive_failed` | a deriver threw on `records` records of the pass (`deriver`) | those records lack its fields in this pass; a code bug |
| `records_module_rejected` | at start, a module under `node/records/derive` or `views` did not load or broke the contract (`module`, `reason`) | that module is left out until a fixed deploy |
| `records_patches_invalid` | at start, `server/pool/data/balance-patches.json` is missing or malformed (`cause: invalid_balance_patches`) | every view is off until a deploy with a fixed file; the rest of the service runs |

A code that repeats every minute is a stuck step, as for the upkeep codes above.

Not a failure: `{"ok":true,"status":"records_withdrawn","view":…,"withdrawals":…}`, a forget that withdrew a view, and
`{"ok":true,"status":"events_withdrawn"}`, a forget that withdrew the summary and the pair table ("Record views" above,
both watched for misuse). Nor `{"ok":true,"status":"records_noise_key","change":"made"}` once,
when the first pass makes the noise key;
`"change":"replaced"` is the same key lost and made again ("Record views" above).

One line is not a failure: `{"ok":true,"status":"records_pass_slow","passMs":…,"records":…,"views":…}` says a pass took
more than 5 seconds, during which nothing else was answered. It does not show in the `"ok":false` check after a
deploy. Seen often, tell the owner: the pass is due for its planned rework (wave 3, F1: derived rows instead of
parsing every record). `{"ok":true,"status":"events_publish_slow","ms":…,"stored":…}` says the same of the build of the
summary and the pair table, 5 seconds or more (`stored`: the records stored then); seen often, tell the owner too.

**How far from publication** ([docs/analytics-coverage.md](../../../docs/analytics-coverage.md), A4). A read-only report
of installs, games and cells per metric family against the K3 thresholds, `<5` for 1 to 4; run it as the service
account (a stopped service's `-wal`/`-shm` files must stay its own), off peak: while it reads, the minute's WAL
checkpoint waits for it.

```sh
cd /opt/hearthpulse-pool/app
sudo -u hearthpulse-pool /opt/hearthpulse-pool/runtime/node-v24.19.0-linux-x64/bin/node \
  server/pool/node/report.mjs --data /var/lib/hearthpulse-pool
```

Add `--format json` for the machine form.

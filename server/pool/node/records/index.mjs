// Hearthpulse's own numbers from game records, Node service only (TASK-2026-11-26-pro-collection A0, contracts K0-K4,
// docs/analytics-records.md). refresh() is the pass: once a day, at PUBLISH_HOUR UTC (owner, 2026-12-01), it reads the
// records of the last 90 days once, runs the derivers, hands every record to each view in every window it belongs to
// and publishes all views in one transaction, outside HTTP. answer() serves a view from its published snapshot, parsed
// once per build. A forget withdraws the slices the installation's records are in (forget(), called by the forget of
// src/events.js in its transaction): they answer "rebuilding" until the next publication, which counts without them.
//
// Storage, `snap` rows, no migration (they appear with the first pass): "records:<view>" (last_row = records counted,
// built = publication time, body = the snapshot or '' once withdrawn as a whole), the state row "records" (the last
// pass: its count, time, day and publication day, failed views, duration), and per published view the slices of its
// snapshot ("records-slices:<view>"), the slices each installation's records are in ("records-in:<view>:<key>", the key
// a hash of the install id) and the slices deletions withdrew ("records-out:<view>"), each with the snapshot's `built`.
import { createHash, randomBytes } from 'node:crypto';
import { RECORD_VIEWS } from '../../src/events.js';
import { thresholds as analyticsThresholds } from '../analytics.mjs';
import { PATCH_ID, UNKNOWN, WINDOWS, latestPatch, windowsOf } from './periods.mjs';
import { scan } from './scan.mjs';
import { THRESHOLDS, createStats } from './stats.mjs';

const DAY = 86_400_000;
const HOUR = 3_600_000;
/**
 * The hour (UTC) of the daily publication (owner, 2026-12-01: one snapshot a day, at a fixed hour, so a reader gets one
 * reading a day): 07:00 in Moscow, before the evening's games of most of the pool's players, and after midnight UTC, so
 * the day a publication counts up to is the day it is made.
 */
export const PUBLISH_HOUR = 4;
/** The publication day of a time: a day runs from PUBLISH_HOUR UTC to the next. */
export const publicationOf = now => Math.floor((now - PUBLISH_HOUR * HOUR) / DAY);
/** When the publication of publication day `p` is due. */
export const publicationTime = p => p * DAY + PUBLISH_HOUR * HOUR;
/** An answer is `stale` when the day's publication is this late (a pass of a minute is not late). */
const LATE = 15 * 60_000;
/** A pass longer than this logs records_pass_slow: the whole service waits for it. */
export const SLOW_PASS_MS = 5000;
const STATE = 'records';
/** The `snap` row of the pool's noise key: no route reads it, no deletion withdraws it. */
export const NOISE_ROW = 'records-key';
const rowOf = key => RECORD_VIEWS + key;
const LIKE = RECORD_VIEWS + '%';
const slicesRow = key => `records-slices:${key}`;
const outRow = key => `records-out:${key}`;
const inPrefix = key => `records-in:${key}:`;
// 32 lowercase hex characters or more: where an install id or a record id would show if a view published one.
const HEX_RUN = /[0-9a-f]{32,}/g;

/**
 * The key of an installation in the rows of the slices its records are in: 64 bits of SHA-256 of the install id, so
 * no install id is kept outside the records themselves and only the app, which holds the id, finds its key.
 */
export const installKey = iid => createHash('sha256').update(`records-slices\u0000${iid}`).digest('hex').slice(0, 16);

const memos = new WeakMap();
/** What the process keeps per database: the parsed snapshots by view. */
function memo(db) {
  let m = memos.get(db);
  if (!m) memos.set(db, m = { parsed: new Map() });
  return m;
}

/**
 * The pass's thresholds: those of the analytics snapshot (ANALYTICS_MIN_SOURCES / _CELL), never under THRESHOLDS (5
 * installations, 10 games): a setting may raise them, not lower them (LEGAL L-m2). Deck rows keep minDeckGames.
 */
export function recordThresholds() {
  const t = analyticsThresholds();
  return { minInstalls: Math.max(THRESHOLDS.minInstalls, t.minSources), minGames: Math.max(THRESHOLDS.minGames, t.minCell) };
}

const versions = derivers => Object.fromEntries(derivers.map(d => [d.name, d.version]));

/**
 * The pool's noise key (docs/analytics-records.md, "Noise"): 32 random bytes the first pass that needs one makes and
 * keeps in `snap` row records-key, in the pass's transaction. Not a host setting and never served, logged or sent: whoever
 * reads it can read the records themselves. A new key gives every count a new shift, so a row that is not a key is
 * never replaced: the pass fails (records_noise_key_invalid) until the operator puts the key back or deletes the row
 * (LINUX-RUNBOOK, "Record views"). Returns {key, made}: `made` when this pass made it.
 */
function noiseKey(db, now) {
  const row = db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW);
  if (row) {
    if (typeof row.body === 'string' && /^[0-9a-f]{64}$/.test(row.body)) return { key: row.body, made: false };
    throw new Error('records_noise_key_invalid');
  }
  const key = randomBytes(32).toString('hex');
  db.prepare('INSERT INTO snap (mode, last_row, built, body) VALUES (?, 0, ?, ?)').run(NOISE_ROW, now, key);
  return { key, made: true };
}

/** The state row: the last pass's time, its publication day, failed views, duration and groups hidden for a corner under 0. */
function readState(db) {
  const r = db.prepare('SELECT built, body FROM snap WHERE mode = ?').get(STATE);
  if (!r) return null;
  let meta = {};
  try { meta = JSON.parse(r.body); } catch { /* an unreadable state is a day without a publication: the next pass publishes */ }
  const whole = x => (Number.isSafeInteger(x) && x >= 0 ? x : null);
  return { built: r.built, failed: Array.isArray(meta.failed) ? meta.failed : [], passMs: whole(meta.passMs), publication: whole(meta.publication),
    under0: whole(meta.under0) };
}

/** The view rows by key, without their bodies: {last_row, built, size}; size 0 is a withdrawn view. */
function viewRows(db) {
  const rows = db.prepare('SELECT mode, last_row, built, octet_length(body) AS size FROM snap WHERE mode LIKE ?').all(LIKE);
  return new Map(rows.map(r => [r.mode.slice(RECORD_VIEWS.length), r]));
}

/**
 * Whether a pass is due: once a publication day, at the first pass from PUBLISH_HOUR UTC (also the first pass of a new
 * pool, or after a day the service was down). Nothing else makes one due: records that came in, a deletion, a new
 * version or a view that failed wait for the next day's publication, so no new number is published outside it.
 */
const due = (state, now) => state === null || !(state.publication >= publicationOf(now));

/** Which id of the pass a serialized snapshot holds: 'install_id', 'record_id' or null. Such a view is not published. */
function leak(text, iids, recordIds) {
  for (const [run] of text.matchAll(HEX_RUN)) {
    for (let i = 0; i + 32 <= run.length; i++) {
      const part = run.slice(i, i + 32);
      if (iids.has(part)) return 'install_id';
      if (recordIds.has(part)) return 'record_id';
    }
  }
  return null;
}

// A failure's cause as the log line carries it: a code of ours (noise_name, nesting_outside, ...: lower case words
// joined by "_"), never an error's text, which could quote a record or an install id (review n7).
const CODE = /^[a-z][a-z0-9]*(?:_[a-z0-9]+)+$/;
const causeOf = e => (typeof e?.message === 'string' && e.message.length <= 48 && CODE.test(e.message) ? e.message : 'error');

/**
 * The slices of a view's windows that its published numbers are in, and the installations whose records are in each
 * (docs/analytics-records.md, "Deletion"): every group a helper read after the check (`stats.used`: a number stood on
 * it, or it counted in a `suppressed`) is in the slice of its window and of the values of its coordinates that the
 * view's query names, a coordinate it lacks standing for any value. A window where no group was read is one slice of
 * any value, made of every installation the window received. Returns {slices: [[window, params], ...], byInstall:
 * Map<iid, slice indices>}.
 */
function slicesOf(run, stats) {
  const names = Object.keys(run.view.query);
  const windowAt = new Map(run.windows.map((x, i) => [x.window, i]));
  const at = new Map();
  const slices = [];
  const members = [];
  const sliceOf = (w, params, key) => {
    let i = at.get(key);
    if (i === undefined) {
      at.set(key, i = slices.length);
      slices.push([w, params]);
      members.push(new Set());
    }
    return members[i];
  };
  const grouped = new Set();
  for (const { window, group } of run.entries) {
    if (!stats.used(group)) continue;
    const w = windowAt.get(window);
    grouped.add(w);
    const params = {};
    let key = String(w);
    for (const name of names) {
      const value = group.coords[name];
      if (value === undefined) continue;
      params[name] = value;
      key += `\u0000${name}\u0001${typeof value}\u0001${value}`;
    }
    const set = sliceOf(w, params, key);
    for (const iid of group.installs.keys()) set.add(iid);
  }
  run.windows.forEach((x, w) => {
    if (grouped.has(w) || x.iids.size === 0) return;
    const set = sliceOf(w, {}, String(w));
    for (const iid of x.iids) set.add(iid);
  });
  const byInstall = new Map();
  members.forEach((set, i) => {
    for (const iid of set) {
      const list = byInstall.get(iid);
      if (list) list.push(i); else byInstall.set(iid, [i]);
    }
  });
  return { slices, byInstall };
}

/** Runs every view over the records of the pass; returns the snapshots to publish and the views that failed. */
function build(db, { modules, patches, today, now, thresholds, noise, log }) {
  const stats = createStats({ ...thresholds, noise });
  const derivers = versions(modules.derivers);
  const fail = (run, stage, e = null) => {
    if (run.failed) return;
    run.failed = true;
    log(JSON.stringify({ ok: false, error: 'records_view_failed', view: run.view.key, stage, ...(e === null ? {} : { cause: causeOf(e) }) }));
  };
  const runs = modules.views.map(view => {
    const run = { view, modes: new Set(view.modes), failed: false, windows: [], entries: null };
    const latest = latestPatch(patches, view.line);
    for (const w of windowsOf(patches, view.line, today)) {
      const window = Object.freeze({ line: view.line, patch: w.patch, window: w.window, fromDay: w.fromDay, toDay: w.toDay, latest });
      run.windows.push({ w, window, ctx: Object.freeze({ today, now, window, thresholds, stats }), acc: undefined, low: null, high: null, iids: new Set() });
    }
    try { for (const x of run.windows) x.acc = view.start(x.ctx); } catch (e) { fail(run, 'start', e); }
    return run;
  });

  const modes = [...new Set(modules.views.flatMap(v => v.modes))];
  const counts = { read: 0, skipped: 0 };
  const iids = new Set();
  const recordIds = new Set();
  const deriveFailures = new Map();
  const deriveCtx = Object.freeze({ today, now });
  // Group.add counts each record by its id while the views take it (stats.record), never outside.
  try {
    for (const rec of scan(db, { today, patches, modes, counts })) {
      const takers = runs.filter(r => !r.failed && r.view.line === rec.line && r.modes.has(rec.mode));
      if (takers.length === 0) continue;
      iids.add(rec.iid);
      recordIds.add(rec.body.id);
      for (const d of modules.derivers) {
        try { d.derive(rec, deriveCtx); } catch { deriveFailures.set(d.name, (deriveFailures.get(d.name) ?? 0) + 1); }
      }
      stats.record(rec);
      for (const run of takers) {
        try {
          for (const x of run.windows) {
            if (!x.w.has(rec)) continue;
            run.view.add(x.acc, rec, x.ctx);
            x.iids.add(rec.iid);
            if (rec.build !== null) {
              x.low = x.low === null ? rec.build : Math.min(x.low, rec.build);
              x.high = x.high === null ? rec.build : Math.max(x.high, rec.build);
            }
          }
        } catch (e) { fail(run, 'add', e); }
      }
      stats.record(null);
    }
  } finally { stats.record(null); }
  // Derivers must not throw (unknown is null); one that does is a bug, reported once a pass with its count.
  for (const [deriver, records] of deriveFailures) log(JSON.stringify({ ok: false, error: 'records_derive_failed', deriver, records }));

  // The nesting check sees every group of every view before any view finishes: 7 days are inside 30, and a group of
  // one view is hidden with the groups of the others that have its window and coordinates.
  const declared = [];
  for (const run of runs) {
    if (run.failed) continue;
    try {
      const entries = [];
      for (const x of run.windows) for (const group of run.view.groups(x.acc, x.ctx)) entries.push({ window: x.window, group });
      run.entries = entries;
      declared.push({ key: run.view.key, entries, nesting: run.view.nesting, run });
    } catch (e) { fail(run, 'groups', e); }
  }
  const { failed, under0 } = stats.nestViews(declared);
  for (const d of declared) if (failed.has(d.key)) fail(d.run, 'groups', failed.get(d.key));

  const published = [];
  for (const run of runs) {
    if (run.failed) continue;
    try {
      const windows = run.windows.map(x => ({
        patch: x.w.patch, window: x.w.window,
        period: { line: run.view.line, patch: x.w.patch, builds: x.low === null ? null : [x.low, x.high], window: x.w.window, fromDay: x.w.fromDay, toDay: x.w.toDay },
        body: run.view.finish(x.acc, x.ctx) ?? null,
      }));
      const text = JSON.stringify({ v: 1, view: run.view.key, metric: run.view.metric, rules: run.view.rules, derivers, thresholds,
        day: today, latest: latestPatch(patches, run.view.line), windows });
      const found = leak(text, iids, recordIds);
      if (found) fail(run, found);
      else published.push({ key: run.view.key, text, ...slicesOf(run, stats) });
    } catch (e) { fail(run, 'finish', e); }
  }
  return { published, failed: runs.filter(r => r.failed).map(r => r.view.key), counts, under0 };
}

/** Removes a view's rows of slices: those of its snapshot, of each installation, of what deletions withdrew. */
function dropSlices(db, key) {
  db.prepare('DELETE FROM snap WHERE mode IN (?, ?)').run(slicesRow(key), outRow(key));
  db.prepare('DELETE FROM snap WHERE mode >= ? AND mode < ?').run(inPrefix(key), `records-in:${key};`);
}

/**
 * The pass (K0). Runs when due (see `due`: once a publication day) or with `force`, in one transaction: a failure
 * leaves every published row as it was and throws (the timer reports records_refresh_failed and tries again the next
 * minute). A view that throws, or whose snapshot would hold an install id or a record id, logs records_view_failed with
 * its key, the stage and the cause's code and keeps its previous row (and its slices); the others publish. How long the
 * pass took (`timer`, a stopwatch in milliseconds) goes to the state row (`passMs` of /healthz), and one line
 * records_pass_slow when it is over SLOW_PASS_MS. `noise`: the key of the noise on published counts; by default the
 * pool's own (`noiseKey`), `null` for none (tests). Returns {built: false} when nothing was due, else {built: true,
 * views, failed, records}.
 */
export function refresh(db, { modules, patches, now = Date.now(), force = false, thresholds = recordThresholds(), log = console.error,
  timer = () => performance.now(), noise } = {}) {
  const started = timer();
  const today = Math.floor(now / DAY);
  const m = memo(db);
  db.exec('SAVEPOINT records_refresh');
  try {
    if (!force && !due(readState(db), now)) {
      db.exec('RELEASE records_refresh');
      return { built: false };
    }
    const count = db.prepare('SELECT COUNT(*) AS n FROM e').get().n;
    // A key made where views were published before is a replaced one: every count takes a new shift once (review
    // m10). Decided by the view rows, not the state row: passes ran before any view did (review m13, QA N4).
    const made = noise === undefined ? noiseKey(db, now) : { key: noise, made: false };
    const change = made.made ? (viewRows(db).size > 0 ? 'replaced' : 'made') : null;
    const result = build(db, { modules, patches, today, now, thresholds, noise: made.key, log });
    const upsert = db.prepare(`INSERT INTO snap (mode, last_row, built, body) VALUES (?, ?, ?, ?)
      ON CONFLICT(mode) DO UPDATE SET last_row = excluded.last_row, built = excluded.built, body = excluded.body`);
    const insert = db.prepare('INSERT INTO snap (mode, last_row, built, body) VALUES (?, ?, ?, ?)');
    for (const p of result.published) {
      upsert.run(rowOf(p.key), count, now, p.text);
      // The slices of the new snapshot replace the old ones; what deletions withdrew from the old one goes with it.
      dropSlices(db, p.key);
      upsert.run(slicesRow(p.key), count, now, JSON.stringify(p.slices));
      for (const [iid, list] of p.byInstall) insert.run(inPrefix(p.key) + installKey(iid), list.length, now, JSON.stringify(list));
    }
    // A view that no longer loads is not served: its rows go.
    const loaded = new Set(modules.views.map(v => v.key));
    for (const key of viewRows(db).keys()) {
      if (loaded.has(key)) continue;
      db.prepare('DELETE FROM snap WHERE mode = ?').run(rowOf(key));
      dropSlices(db, key);
    }
    const passMs = Math.max(0, Math.round(timer() - started));
    upsert.run(STATE, count, now, JSON.stringify({ v: 1, day: today, publication: publicationOf(now), failed: result.failed, passMs,
      under0: result.under0 }));
    db.exec('RELEASE records_refresh');
    m.parsed.clear();
    if (change !== null) log(JSON.stringify({ ok: true, status: 'records_noise_key', change }));
    if (passMs > SLOW_PASS_MS) {
      log(JSON.stringify({ ok: true, status: 'records_pass_slow', passMs, records: result.counts.read, views: result.published.length }));
    }
    return { built: true, views: result.published.length, failed: result.failed, records: result.counts.read };
  } catch (e) {
    db.exec('ROLLBACK TO records_refresh; RELEASE records_refresh');
    throw e;
  }
}

/**
 * A forget (POST /v1/events/forget, in its transaction, before the records go): the slices of every published view
 * that installation `iid` has records in are withdrawn until the next publication, and its rows of slices go. Nothing
 * is rebuilt: no new snapshot to average, no difference of two snapshots that is the deleted records alone. An
 * installation the publication did not count (its records came after it) withdraws nothing. A view whose rows of
 * slices cannot be read is withdrawn as a whole (records_slices_unreadable). Returns {views, slices}: how many views
 * it withdrew from, and how many slices that were not withdrawn yet; `logWithdrawal` says so once the forget commits.
 */
export function forget(db, iid, { modules, log = console.error } = {}) {
  const key = installKey(iid);
  const get = db.prepare('SELECT built, body FROM snap WHERE mode = ?');
  const drop = db.prepare('DELETE FROM snap WHERE mode = ?');
  let views = 0;
  let slices = 0;
  for (const view of modules.views) {
    const mine = get.get(inPrefix(view.key) + key);
    if (!mine) continue;
    drop.run(inPrefix(view.key) + key);
    const head = db.prepare('SELECT built, octet_length(body) AS size FROM snap WHERE mode = ?').get(rowOf(view.key));
    // Rows of another snapshot than the one served (or none) withdraw nothing: nothing served is made of them.
    if (!head || head.size === 0 || head.built !== mine.built) continue;
    views++;
    let added = 0;
    try {
      const all = get.get(slicesRow(view.key));
      if (!all || all.built !== mine.built) throw new Error('records_slices_missing');
      const list = JSON.parse(all.body);
      const old = get.get(outRow(view.key));
      const out = old && old.built === mine.built ? JSON.parse(old.body) : [];
      const seen = new Set(out.map(s => JSON.stringify(s)));
      for (const i of JSON.parse(mine.body)) {
        const slice = list[i];
        if (!Array.isArray(slice)) throw new Error('records_slices_missing');
        const text = JSON.stringify(slice);
        if (seen.has(text)) continue;
        seen.add(text);
        out.push(slice);
        added++;
      }
      db.prepare(`INSERT INTO snap (mode, last_row, built, body) VALUES (?, ?, ?, ?)
        ON CONFLICT(mode) DO UPDATE SET last_row = excluded.last_row, built = excluded.built, body = excluded.body`)
        .run(outRow(view.key), out.length, mine.built, JSON.stringify(out));
    } catch {
      db.prepare("UPDATE snap SET body = '' WHERE mode = ?").run(rowOf(view.key));
      log(JSON.stringify({ ok: false, error: 'records_slices_unreadable', view: view.key }));
    }
    slices += added;
  }
  return { views, slices };
}

/** The line of a committed forget that withdrew slices (`forget`'s result): counts only, nothing of the installation. */
export function logWithdrawal(result, log = console.error) {
  if (result?.views > 0) log(JSON.stringify({ ok: true, status: 'records_withdrawn', views: result.views, slices: result.slices }));
}

/** The query of a request: {window, patch, params} with the view's values, or null for anything outside the contract. */
function readQuery(view, params) {
  const entries = params instanceof URLSearchParams ? [...params] : Object.entries(params ?? {});
  const raw = new Map();
  for (const [name, value] of entries) {
    if (raw.has(name) || typeof value !== 'string') return null;
    if (name !== 'window' && name !== 'patch' && !Object.hasOwn(view.query, name)) return null;
    raw.set(name, value);
  }
  const window = raw.get('window');
  const patch = raw.get('patch');
  if (window !== undefined && !WINDOWS.includes(window)) return null;
  if (patch !== undefined && patch !== UNKNOWN && !PATCH_ID.test(patch)) return null;
  const out = {};
  for (const [name, check] of Object.entries(view.query)) {
    let value;
    try { value = check(raw.get(name)); } catch { return null; }
    if (value === undefined) return null;
    out[name] = value;
  }
  return { window: window ?? null, patch: patch ?? null, params: Object.freeze(out) };
}

/** The published snapshot of a view: null (never published), {withdrawn: true}, or the parsed one (cached per build). */
function snapshot(db, key) {
  const m = memo(db);
  const head = db.prepare('SELECT last_row, built, octet_length(body) AS size FROM snap WHERE mode = ?').get(rowOf(key));
  if (!head || head.size === 0) {
    m.parsed.delete(key);
    return head ? { withdrawn: true } : null;
  }
  const hit = m.parsed.get(key);
  if (hit && hit.built === head.built && hit.count === head.last_row) return hit;
  const value = JSON.parse(db.prepare('SELECT body FROM snap WHERE mode = ?').get(rowOf(key)).body);
  const entry = { withdrawn: false, built: head.built, count: head.last_row, value };
  m.parsed.set(key, entry);
  return entry;
}

// A coordinate's value as a slice compares it: a value of the query and the same value in a group's coordinates, and
// "none" (null or absent) with "none".
const same = (a, b) => (a === null || a === undefined ? b === null || b === undefined : b !== null && b !== undefined && String(a) === String(b));

/** Whether a deletion withdrew the slice of window `w` and query `params` from the snapshot built at `built`. */
function withdrawnSlice(db, key, built, w, params) {
  const row = db.prepare('SELECT built, body FROM snap WHERE mode = ?').get(outRow(key));
  if (!row || row.built !== built) return false;
  let out;
  try { out = JSON.parse(row.body); } catch { return true; }
  return !Array.isArray(out) || out.some(s => !Array.isArray(s) || (s[0] === w && Object.entries(s[1] ?? {}).every(([name, value]) => same(value, params[name]))));
}

/**
 * GET /v2/analytics/records/<view> (K4): {status, body}. 404 unknown_view, 400 invalid_query, else 200 with the
 * envelope: available, or not_published / rebuilding / no_window / unsupported_mode with `data: null`. Reads only the
 * published rows; never builds. `stale` says the numbers are older than the publication they should come from: the
 * view failed in the last one, or the day's publication is late.
 */
export function answer(db, key, params, { modules, log = console.error, now = Date.now() } = {}) {
  const view = modules.views.find(v => v.key === key);
  if (!view) return { status: 404, body: { ok: false, error: 'unknown_view' } };
  const query = readQuery(view, params);
  if (!query) return { status: 400, body: { ok: false, error: 'invalid_query' } };
  const envelope = f => ({ status: 200, body: {
    v: 2, source: 'game_records', view: view.key, metric: view.metric, rulesVersion: view.rules,
    derivers: f.derivers ?? versions(modules.derivers), available: f.available ?? false, reason: f.reason ?? null,
    published: f.published ?? null, stale: f.stale ?? false, thresholds: f.thresholds ?? recordThresholds(),
    period: f.period ?? null, windows: f.windows ?? [], data: f.data ?? null,
  } });
  if (view.unsupported?.(query.params)) return envelope({ reason: 'unsupported_mode' });
  const snap = snapshot(db, view.key);
  if (!snap) return envelope({ reason: 'not_published' });
  // A snapshot of other rules may have another shape: it waits for the publication that the new version starts.
  if (snap.withdrawn || snap.value.rules !== view.rules) return envelope({ reason: 'rebuilding' });

  const state = readState(db);
  const day = publicationOf(now);
  const late = state !== null && !(state.publication >= day) && now - publicationTime(day) >= LATE;
  const known = {
    derivers: snap.value.derivers, published: snap.built, thresholds: snap.value.thresholds,
    stale: state !== null && (snap.built !== state.built || late),
    windows: snap.value.windows.map(w => ({ patch: w.patch, window: w.window })),
  };
  const patch = query.patch ?? snap.value.latest ?? UNKNOWN;
  const name = query.window ?? (patch === UNKNOWN ? '30d' : 'patch');
  const found = snap.value.windows.find(w => w.patch === patch && w.window === name);
  if (!found) return envelope({ ...known, reason: 'no_window' });
  // A slice a deletion withdrew serves nothing until the next publication counts without the deleted records.
  if (withdrawnSlice(db, view.key, snap.built, snap.value.windows.indexOf(found), query.params)) return envelope({ reason: 'rebuilding' });
  let data;
  try { data = view.slice(found.body, query.params); } catch (e) {
    log(JSON.stringify({ ok: false, error: 'records_view_failed', view: view.key, stage: 'slice', cause: causeOf(e) }));
    throw e;
  }
  return envelope({ ...known, available: true, period: found.period, data });
}

/**
 * Withdraws every published view in the caller's transaction, for an operator or a test: they answer "rebuilding"
 * until the next publication. Deletions withdraw slices instead (`forget`).
 */
export function withdraw(db) {
  return Number(db.prepare("UPDATE snap SET body = '' WHERE mode LIKE ? AND octet_length(body) > 0").run(LIKE).changes);
}

/**
 * For /healthz: the last publication (`built`, its time) and the next one (`next`; in the past when late), how long the
 * pass took, how many view rows are published or withdrawn as a whole, how many slices deletions withdrew until the
 * next publication, and how many groups a corner under 0 hid. Counts and times, no content.
 */
export function status(db, now = Date.now()) {
  const state = readState(db);
  const rows = viewRows(db);
  const published = [...rows.values()].filter(r => r.size > 0).length;
  let slices = 0;
  for (const r of db.prepare("SELECT mode, last_row, built FROM snap WHERE mode LIKE 'records-out:%'").all()) {
    if (rows.get(r.mode.slice('records-out:'.length))?.built === r.built) slices += r.last_row;
  }
  const day = publicationOf(now);
  return { built: state?.built ?? null, next: publicationTime(state?.publication >= day ? state.publication + 1 : day), views: rows.size, published,
    withdrawn: rows.size - published, slices, failed: state?.failed.length ?? 0, passMs: state?.passMs ?? null, under0: state?.under0 ?? null };
}

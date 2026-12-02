// GET /v2/analytics/records/<view> on the Node service (TASK-2026-11-26-pro-collection AC7, contract K4): the answers
// before and after a pass, the refusals, the routes that were there before, the minute's upkeep, /healthz, and the
// nginx include that opens the route.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { publicationOf, publicationTime } from '../node/records/index.mjs';
import { startPool } from '../node/server.mjs';
import { DAY, ID, setup } from './capture-fixture.mjs';
import { traceView, winrateView } from './records-kit.mjs';

const RECORDS = { modules: { views: [winrateView(), traceView()], derivers: [] }, patches: { v: 1, lines: { constructed: [], battlegrounds: [], arena: [] } } };
const iid = n => (0xabcd00 + n).toString(16).padStart(32, '0');
const game = (n, o = {}) => ({ id: (0x99000 + n).toString(16).padStart(32, '0'), day: DAY, mode: 'ranked', fmt: 'standard', rank: 'gold', cls: 'MAGE', res: n % 2 ? 'W' : 'L', ...o });
const get = (pool, path) => fetch(`${pool.url}${path}`);
const post = (pool, path, body) => fetch(`${pool.url}${path}`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) });
// The passes run at noon UTC of the records' day, inside that day's publication whatever the hour of the run: before
// 04:00 UTC the clock's own publication is the day before, whose windows end before the records (review m16), and an
// hour after 03:00 is the next publication (QA Q17).
const NOON = (DAY + 0.5) * 86_400_000;

/** Twelve games of six installs, through the public intake. */
async function seed(pool) {
  for (let n = 0; n < 12; n += 2) {
    const answer = await post(pool, '/v1/events', { v: 1, iid: iid(n), games: [game(n), game(n + 1)] });
    assert.equal(answer.status, 200);
  }
}

test('AC7: before any pass a view answers 200 not_published; refusals are 400, 404 and 405; no-store throughout', async t => {
  const f = await setup(t, { records: RECORDS });
  const answer = await get(f.pool, '/v2/analytics/records/test-winrate');
  assert.equal(answer.status, 200);
  assert.equal(answer.headers.get('cache-control'), 'no-store');
  assert.equal(answer.headers.get('content-type'), 'application/json');
  const body = await answer.json();
  assert.deepEqual([body.v, body.source, body.view, body.metric, body.rulesVersion], [2, 'game_records', 'test-winrate', 'test.winrate', 'test-winrate-1']);
  assert.deepEqual([body.available, body.reason, body.data, body.period, body.windows], [false, 'not_published', null, null, []]);

  for (const query of ['?cls=MAGE', '?fmt=classic', '?window=1y', '?rank=d5', '?fmt=standard&fmt=wild', '?patch=..%2F..']) {
    const refused = await get(f.pool, `/v2/analytics/records/test-winrate${query}`);
    assert.equal(refused.status, 400, query);
    assert.equal(refused.headers.get('cache-control'), 'no-store');
    assert.deepEqual(await refused.json(), { ok: false, error: 'invalid_query' }, query);
  }
  for (const path of ['/v2/analytics/records/nope', '/v2/analytics/records/', '/v2/analytics/records/test-winrate/x']) {
    const missing = await get(f.pool, path);
    assert.equal(missing.status, 404, path);
    assert.deepEqual(await missing.json(), { ok: false, error: 'unknown_view' }, path);
  }
  for (const path of ['/v2/analytics/other', '/v2/analytics/records', '/v2/x']) {
    const other = await get(f.pool, path);
    assert.equal(other.status, 404, path);
    assert.deepEqual(await other.json(), { ok: false, error: 'not_found' }, `${path}: answered outside the write queue`);
  }
  for (const method of ['POST', 'PUT', 'DELETE']) {
    const wrong = await fetch(`${f.pool.url}/v2/analytics/records/test-winrate`, { method, body: method === 'DELETE' ? undefined : '{}' });
    assert.equal(wrong.status, 405, method);
    assert.equal((await wrong.json()).error, 'method_not_allowed');
  }
  assert.equal(f.pool.store.sqlite.prepare("SELECT COUNT(*) AS n FROM snap WHERE mode LIKE 'records%'").get().n, 0, 'no request builds anything');
});

test('AC7: after the pass the view is published, and the routes that were there before answer as before', async t => {
  const f = await setup(t, { records: RECORDS });
  await seed(f.pool);
  assert.deepEqual((await f.pool.refreshRecords({ now: NOON })).built, true);
  const published = await (await get(f.pool, '/v2/analytics/records/test-winrate?rank=gold')).json();
  assert.equal(published.available, true);
  assert.deepEqual(published.period.patch, 'unknown');
  // The service publishes with the pool's noise key: 12 MAGE games of 6 installations, 6 won, each count moved by at
  // most 4, the games never under 10 (a value is shown), the installations never under 5 nor over the games, the wins
  // never over the games.
  const [row] = published.data.rows;
  assert.deepEqual([published.data.rows.length, row.cls, row.games, row.winrate.den], [1, 'MAGE', row.winrate.den, row.games]);
  assert.ok(row.games >= 10 && row.games <= 16 && row.installs >= 5 && row.installs <= Math.min(10, row.games), JSON.stringify(row));
  assert.ok(row.winrate.num >= 2 && row.winrate.num <= Math.min(10, row.games), JSON.stringify(row));
  const text = JSON.stringify(published);
  for (let n = 0; n < 12; n += 2) assert.equal(text.includes(iid(n)), false, 'no install id');
  // The key was made by this pass, kept in its own row and nowhere else.
  const key = f.pool.store.sqlite.prepare("SELECT body FROM snap WHERE mode = 'records-key'").get().body;
  assert.match(key, /^[0-9a-f]{64}$/);
  assert.equal(text.includes(key.slice(0, 16)), false, 'no part of the noise key');

  const heroes = await get(f.pool, '/v2/analytics/bg/heroes?mode=solo');
  assert.equal(heroes.status, 200);
  assert.deepEqual([(await heroes.json()).reason], ['not_published']);
  assert.equal((await get(f.pool, '/v2/analytics/bg/heroes?mode=x')).status, 400);
  assert.equal((await (await get(f.pool, '/v1/events/summary')).json()).games, 12);
  assert.equal((await get(f.pool, '/v1/events/mulligan-pairs?fmt=standard&cls=MAGE')).status, 200);

  const health = await (await get(f.pool, '/healthz')).json();
  assert.deepEqual({ ...health.records, built: typeof health.records.built, passMs: typeof health.records.passMs },
    { built: 'number', next: publicationTime(publicationOf(health.records.built) + 1), views: 2, published: 2, withdrawn: 0, withdrawals: {}, failed: 0,
      passMs: 'number', under0: 0 });
  assert.ok(Number.isSafeInteger(health.records.passMs) && health.records.passMs >= 0, 'the last pass in whole milliseconds (m5)');
  assert.equal(JSON.stringify(health).includes(iid(0)), false);
});

test('AC6 on the service: the minute upkeep that deletes nothing keeps the views; a forget withdraws its views until the next publication', async t => {
  const recordLines = [];
  const f = await setup(t, { records: { ...RECORDS, log: line => recordLines.push(JSON.parse(line)) } });
  await seed(f.pool);
  const at = NOON;
  await f.pool.refreshRecords({ now: at });
  const lines = [];
  await f.pool.maintenance(line => lines.push(line));
  assert.deepEqual(lines, []);
  assert.equal((await (await get(f.pool, '/v2/analytics/records/test-trace')).json()).available, true, 'nothing old was deleted');
  assert.equal((await f.pool.refreshRecords({ now: at })).built, false);

  assert.deepEqual(await (await post(f.pool, '/v1/events/forget', { iid: iid(0) })).json(), { ok: true, deleted: 2 });
  // Both views took its records: each goes as a whole, also a slice its records are not in.
  for (const path of ['test-winrate', 'test-winrate?rank=gold', 'test-winrate?rank=silver', 'test-trace']) {
    const a = await (await get(f.pool, `/v2/analytics/records/${path}`)).json();
    assert.deepEqual([a.available, a.reason, a.data], [false, 'rebuilding', null], path);
  }
  // The forget withdrew the summary and the pair table of the day as well (A12 round 3).
  assert.deepEqual(recordLines, [{ ok: true, status: 'records_noise_key', change: 'made' },
    { ok: true, status: 'records_withdrawn', view: 'test-trace', withdrawals: 1 }, { ok: true, status: 'records_withdrawn', view: 'test-winrate', withdrawals: 1 },
    { ok: true, status: 'events_withdrawn' }], 'a line a view, after the forget committed');
  assert.deepEqual((await (await get(f.pool, '/healthz')).json()).records.withdrawals, { 'test-trace': 1, 'test-winrate': 1 });
  assert.equal((await f.pool.refreshRecords({ now: at + 3_600_000 })).built, false, 'nothing is rebuilt in the day');
  assert.equal((await f.pool.refreshRecords({ now: publicationTime(publicationOf(at) + 1) })).built, true, 'the next publication');
  const rebuilt = await (await get(f.pool, '/v2/analytics/records/test-winrate')).json();
  // 10 games of 5 installations left; with the noise the games are 10 to 14 (a value is shown, so never under 10) and
  // the installations 5 to 9, never over the games.
  const left = rebuilt.data.rows[0];
  assert.ok(left.games >= 10 && left.games <= 14 && left.installs >= 5 && left.installs <= 9, JSON.stringify(left));
});

test('N5: a malformed balance-patches.json switches the views off with its own line; the service starts and takes records', async t => {
  const f = await setup(t, { records: RECORDS });
  await seed(f.pool);
  await f.pool.refreshRecords();
  assert.equal((await (await get(f.pool, '/v2/analytics/records/test-winrate')).json()).available, true);
  await f.pool.close();

  // The next deploy ships a file cut short: the service starts, says why in one line, and keeps its other work.
  const dir = mkdtempSync(path.join(tmpdir(), 'hp-records-patches-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const patchesFile = path.join(dir, 'balance-patches.json');
  writeFileSync(patchesFile, '{ "v": 1, "lines": { "constructed": [ { "id": "b1", "fromBuild": ');
  const lines = [];
  const pool = await startPool({ dataDir: f.dataDir, port: 0, schedule: false, archive: { minFreeBytes: 0 },
    records: { modules: RECORDS.modules, patchesFile, log: line => lines.push(JSON.parse(line)) } });
  // Closed here, before the fixture removes the data folder it holds.
  try {
    assert.deepEqual(lines, [{ ok: false, error: 'records_patches_invalid', cause: 'invalid_balance_patches' }], 'a code, nothing of the file');
    assert.deepEqual(pool.recordModules.views, [], 'no view loads');

    const stored = await post(pool, '/v1/events', { v: 1, iid: iid(20), games: [game(20), game(21)] });
    assert.deepEqual([stored.status, await stored.json()], [200, { ok: true, stored: 2 }], 'the intake works');
    assert.equal((await (await get(pool, '/v1/events/summary')).json()).games, 12, 'the summary of the day, as it was published');
    const next = publicationTime(publicationOf(Date.now()) + 1);
    assert.deepEqual(await pool.refreshRecords({ now: next }), { built: true, views: 0, failed: [], records: 0 }, 'the next publication reads nothing');
    assert.equal((await (await get(pool, '/v1/events/summary')).json()).games, 14, 'and publishes the summary, the views off or not');
    // A passing outage, not an unknown view: the app shows "offline" and asks again (A5 review m5), every view alike.
    for (const view of ['test-winrate', 'test-trace', 'not-a-view']) {
      const off = await get(pool, `/v2/analytics/records/${view}`);
      assert.deepEqual([off.status, off.headers.get('retry-after'), await off.json()], [503, '60', { ok: false, error: 'records_off' }], view);
    }
    assert.equal(pool.store.sqlite.prepare("SELECT COUNT(*) AS n FROM snap WHERE mode LIKE 'records:%'").get().n, 0,
      'the rows published under the old file are gone');
    const health = await (await get(pool, '/healthz')).json();
    assert.deepEqual({ ...health.records, built: typeof health.records.built, next: typeof health.records.next, passMs: typeof health.records.passMs },
      { built: 'number', next: 'number', views: 0, published: 0, withdrawn: 0, withdrawals: {}, failed: 0, passMs: 'number', under0: 0 });
  } finally {
    await pool.close();
  }
});

test('the shipped service loads the views of this checkout and answers an unknown view with the service own 404', async t => {
  const f = await setup(t);
  assert.deepEqual(f.pool.recordModules.views.map(v => v.key).filter(key => key.startsWith('test-')), []);
  const missing = await get(f.pool, '/v2/analytics/records/constructed-mulligan-x');
  assert.equal(missing.status, 404);
  assert.deepEqual(await missing.json(), { ok: false, error: 'unknown_view' });
  const health = await (await get(f.pool, '/healthz')).json();
  assert.equal(health.records.built, null, 'no pass yet');
  assert.equal(JSON.stringify(health).includes(ID.iid), false);
  // The pass runs on its own timer with its own failure code, as the other minute jobs do.
  const source = readFileSync(new URL('../node/server.mjs', import.meta.url), 'utf8');
  assert.match(source, /refreshRecords\(\)\.catch\(reportFailure\('records_refresh_failed'/);
});

test('the nginx include opens every analytics view read-only with the read zone, and no longer only the hero route', () => {
  const conf = readFileSync(new URL('../deploy/nginx-source-capture.conf', import.meta.url), 'utf8');
  assert.equal(conf.includes('location = /stats/v2/analytics/bg/heroes'), false);
  const block = /location \^~ \/stats\/v2\/analytics\/ \{([^}]*\{[^}]*\}[^}]*)\}/.exec(conf)?.[1];
  assert.ok(block, 'one prefix location for /stats/v2/analytics/');
  for (const directive of ['limit_except GET { deny all; }', 'limit_req zone=hearthpulse_stats_read burst=20 nodelay;', 'proxy_cache off;',
    'access_log off;', 'proxy_set_header Authorization "";', 'proxy_set_header X-Forwarded-For "";', 'rewrite ^/stats(/.*)$ $1 break;',
    'proxy_pass http://127.0.0.1:3181;']) assert.ok(block.includes(directive), directive);
  assert.equal(block.includes('add_header'), false, 'an add_header here would drop the server block\'s headers');
});

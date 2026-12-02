import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import path from 'node:path';
import { tmpdir } from 'node:os';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { request, createServer } from 'node:http';
import { gzipSync, gunzipSync } from 'node:zlib';
import test from 'node:test';
import { DAY, ID, setup, source, chunk, manifest, workerConfig } from './capture-fixture.mjs';
import { identity, MiB } from '../node/validation.mjs';
import { openDatabase, ResponseCache } from '../node/sqlite.mjs';
import { startPool } from '../node/server.mjs';

const post = (pool, route, body) => fetch(`${pool.url}${route}`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) });
const event = id => ({ id: id.toString(16).padStart(32, '0'), day: DAY, mode: 'ranked', fmt: 'standard', res: 'W', turns: 2, secs: 10 });

test('Node HTTP preserves games constructed events reads and durable SQLite restart contracts', async t => {
  const f = await setup(t);
  for (const [route, body] of [
    ['/v1/games', { v: 1, gameId: 'a'.repeat(32), mode: 'solo', bracket: 6500, picked: 'BG_HERO_A', offered: ['BG_HERO_A'], placement: 2 }],
    ['/v1/constructed', { v: 1, games: [{ id: 'b'.repeat(32), day: DAY, format: 'standard', won: true, picks: [[1, 'SOURCE_CARD', ['CARD_A', 'CARD_B'], ['CARD_B']]] }] }],
    ['/v1/events', { v: 1, iid: ID.iid, games: [event(1)] }],
  ]) {
    const answer = await post(f.pool, route, body);
    assert.equal(answer.status, 200, route);
    assert.equal((await answer.json()).stored, 1);
  }
  f.pool.store.sqlite.prepare('INSERT INTO meta(seq,body) VALUES(0,?)').run('{"synthetic":true}');
  for (const [route, property, expected] of [
    ['/v1/stats?mode=solo', 'games', 1], ['/v1/heroes', 'games', 1], ['/v1/choices', 'games', 1],
    // One install's games: the summary publishes its count from 5 installs (rule K3).
    ['/v1/events/summary', 'games', null], ['/v1/meta', 'synthetic', true],
    ['/v1/events/mulligan-pairs?fmt=standard&cls=MAGE', 'metric', 'mulligan.pair_winrate'],
  ]) {
    const answer = await fetch(`${f.pool.url}${route}`);
    assert.equal(answer.status, 200, route);
    assert.equal((await answer.json())[property], expected);
  }
  // The pair route is deletion-sensitive and validated in the shared code: never cached, 400 on a bad class.
  const pairs = await fetch(`${f.pool.url}/v1/events/mulligan-pairs?fmt=standard&cls=MAGE`);
  assert.equal(pairs.headers.get('cache-control'), 'no-store');
  assert.deepEqual((await pairs.json()).pairs, []);
  assert.equal((await fetch(`${f.pool.url}/v1/events/mulligan-pairs?fmt=standard&cls=mage`)).status, 400);
  await f.restart();
  for (const table of ['g', 'c', 'e']) assert.equal(f.pool.store.sqlite.prepare(`SELECT COUNT(*) AS n FROM ${table}`).get().n, 1);
  assert.equal((await fetch(`${f.pool.url}/private/captures`)).status, 404);
  const health = await (await fetch(`${f.pool.url}/healthz`)).json();
  assert.equal(health.ok, true);
  assert.equal(health.workerConfigured, false);
  // "Alive" is told apart from "producing": stored rows, today's intake and the snapshot's state.
  assert.deepEqual(health.stored, { shared: 1, picks: 1, records: 1 });
  assert.equal(health.intake.shared, 2);
  assert.equal(health.intake.records, 1);
  assert.deepEqual(health.analytics, { built: null, stale: false, published: false });
  assert.equal(JSON.stringify(health).includes(ID.iid), false);
});

test('legacy quota reservation is atomic and rolls back with a failed insert', async t => {
  const f = await setup(t, { legacyEnv: { EVENTS_DAILY: 1 }, maxRequests: 8 });
  const results = await Promise.all([post(f.pool, '/v1/events', { v: 1, iid: ID.iid, games: [event(1)] }), post(f.pool, '/v1/events', { v: 1, iid: ID.iid, games: [event(2)] })]);
  assert.deepEqual(results.map(r => r.status).sort(), [200, 503]);
  assert.equal(f.pool.store.sqlite.prepare('SELECT n FROM equota').get().n, 1);
  assert.equal(f.pool.store.sqlite.prepare('SELECT COUNT(*) AS n FROM e').get().n, 1);
  const rollback = await setup(t, { legacyEnv: { EVENTS_DAILY: 1 } });
  rollback.pool.store.sqlite.exec("CREATE TRIGGER forced_disk_error BEFORE INSERT ON e BEGIN SELECT RAISE(ABORT, 'synthetic'); END");
  assert.equal((await post(rollback.pool, '/v1/events', { v: 1, iid: ID.iid, games: [event(1)] })).status, 503);
  assert.equal(rollback.pool.store.sqlite.prepare('SELECT COUNT(*) AS n FROM equota').get().n, 0, 'failed intake did not consume quota');
  rollback.pool.store.sqlite.exec('DROP TRIGGER forced_disk_error');
  assert.equal((await post(rollback.pool, '/v1/events', { v: 1, iid: ID.iid, games: [event(1)] })).status, 200);
});

test('A12: the record pass timer publishes the summary and the pair table once a day; reads, records, the upkeep and SQL deletes build nothing; a forget withdraws them until the next publication', async t => {
  const f = await setup(t);
  const read = async route => {
    const answer = await fetch(`${f.pool.url}${route}`);
    assert.equal(answer.headers.get('cache-control'), 'no-store');
    return answer.json();
  };
  const both = () => Promise.all([read('/v1/events/summary'), read('/v1/events/mulligan-pairs?fmt=standard&cls=MAGE')]);
  const hour = h => DAY * 86_400_000 + h * 3_600_000;
  // The count is published from 5 installs (rule K3): six installs, two games each.
  const installs = [ID.iid, ...Array.from({ length: 5 }, (_, i) => (0xe1 + i).toString(16).padStart(32, '0'))];
  for (const [i, iid] of installs.entries()) await post(f.pool, '/v1/events', { v: 1, iid, games: [event(10 + 2 * i), event(11 + 2 * i)] });
  const [none, noPairs] = await both();
  assert.deepEqual([none.updated, none.reason, none.games, noPairs.reason, noPairs.pairs], [null, 'not_published', null, 'not_published', []], 'a read builds nothing');

  await f.pool.refreshRecords({ now: hour(4) });
  const published = await both();
  assert.deepEqual([published[0].updated, published[0].games, published[1].updated, published[1].reason], [hour(4), 12, hour(4), undefined]);
  // A record that comes in, the minute's upkeep, a later pass of the day and a row an operator deletes by SQL leave the
  // day's publication as it is: no trigger on `e` withdraws it, and nothing builds it again.
  await post(f.pool, '/v1/events', { v: 1, iid: 'f'.repeat(32), games: [event(2)] });
  await f.pool.maintenance();
  await f.pool.refreshRecords({ now: hour(18) });
  f.pool.store.sqlite.prepare('DELETE FROM e WHERE id = ?').run(event(10).id);
  assert.deepEqual(await both(), published);

  // A forget withdraws both until the next publication, which counts without that install.
  assert.equal((await (await post(f.pool, '/v1/events/forget', { iid: installs[1] })).json()).deleted, 2);
  const [gone, gonePairs] = await both();
  assert.deepEqual([gone.updated, gone.reason, gone.games, gonePairs.updated, gonePairs.reason, gonePairs.pairs], [null, 'rebuilding', null, null, 'rebuilding', []]);
  await f.pool.maintenance();
  await f.pool.refreshRecords({ now: hour(23) });
  assert.deepEqual((await both()).map(a => a.reason), ['rebuilding', 'rebuilding']);
  await f.pool.refreshRecords({ now: hour(28) });
  const next = await read('/v1/events/summary');
  assert.deepEqual([next.updated, next.games], [hour(28), 10], '12 - 2 forgotten - 1 deleted by SQL + 1 come in');
});

test('A12: a failed publication of the summary is a line of its own, the record pass publishes all the same, and the next minute tries again', async t => {
  const lines = [];
  const f = await setup(t, { records: { log: line => lines.push(JSON.parse(line)) } });
  const at4 = DAY * 86_400_000 + 4 * 3_600_000;
  f.pool.store.sqlite.exec("CREATE TRIGGER forced_publish_error BEFORE INSERT ON snap WHEN NEW.mode = 'events' BEGIN SELECT RAISE(ABORT, 'synthetic'); END");
  assert.equal((await f.pool.refreshRecords({ now: at4 })).built, true, 'the views were published');
  assert.deepEqual(lines.filter(l => !l.ok).map(l => l.error), ['events_publish_failed']);
  assert.equal((await (await fetch(`${f.pool.url}/v1/events/summary`)).json()).reason, 'not_published');
  f.pool.store.sqlite.exec('DROP TRIGGER forced_publish_error');
  assert.equal((await f.pool.refreshRecords({ now: at4 + 60_000 })).built, false, 'the views wait for the next day');
  assert.equal((await (await fetch(`${f.pool.url}/v1/events/summary`)).json()).updated, at4 + 60_000, 'the summary is published the next minute');
});

test('A12 round 3: a publication of the summary that keeps failing is tried after 1, 2, 4 ... minutes, at most an hour; after one that goes through, a failure waits a minute again', async t => {
  const lines = [];
  const f = await setup(t, { records: { log: line => lines.push(JSON.parse(line)) } });
  const at4 = DAY * 86_400_000 + 4 * 3_600_000;
  const failed = () => lines.filter(l => l.error === 'events_publish_failed');
  const fault = "CREATE TRIGGER forced_publish_error BEFORE INSERT ON snap WHEN NEW.mode = 'events' BEGIN SELECT RAISE(ABORT, 'synthetic'); END";
  f.pool.store.sqlite.exec(fault);
  // The timer's ticks, a minute apart, and the ones that tried the build.
  const tried = [];
  for (let minute = 0; minute <= 123; minute++) {
    const before = failed().length;
    await f.pool.refreshRecords({ now: at4 + minute * 60_000 });
    if (failed().length > before) tried.push(minute);
  }
  assert.deepEqual(tried, [0, 1, 3, 7, 15, 31, 63, 123]);
  assert.deepEqual(failed().map(l => [l.failures, l.retryMinutes, l.cause]), [[1, 1], [2, 2], [3, 4], [4, 8], [5, 16], [6, 32], [7, 60], [8, 60]]
    .map(([failures, minutes]) => [failures, minutes, 'synthetic']));

  // The fault is gone: the wait still runs out first, an hour after the last try.
  f.pool.store.sqlite.exec('DROP TRIGGER forced_publish_error');
  for (let minute = 124; minute <= 183; minute++) await f.pool.refreshRecords({ now: at4 + minute * 60_000 });
  assert.equal((await (await fetch(`${f.pool.url}/v1/events/summary`)).json()).updated, at4 + 183 * 60_000);
  f.pool.store.sqlite.exec(fault);
  await f.pool.refreshRecords({ now: at4 + 86_400_000 });
  assert.deepEqual([failed().at(-1).failures, failed().at(-1).retryMinutes], [1, 1]);
});

test('A12 round 3: /healthz shows the summary\'s last publication, whether it is served, and how long it took; a build of 5 s or more logs events_publish_slow', async t => {
  const lines = [];
  const f = await setup(t, { records: { log: line => lines.push(JSON.parse(line)) } });
  const hour = h => DAY * 86_400_000 + h * 3_600_000;
  const health = async () => (await (await fetch(`${f.pool.url}/healthz`)).json()).events;
  const slow = () => lines.filter(l => l.status === 'events_publish_slow');
  // A stopwatch that moves one step between any two readings: the record pass and the build take a step each.
  const stopwatch = step => {
    let clock = 0;
    return () => (clock += step);
  };
  assert.deepEqual(await health(), { built: null, published: false, ms: null });
  await post(f.pool, '/v1/events', { v: 1, iid: ID.iid, games: [event(1)] });

  await f.pool.refreshRecords({ now: hour(4), timer: stopwatch(4999) });
  assert.deepEqual(await health(), { built: hour(4), published: true, ms: 4999 });
  assert.deepEqual(slow(), []);
  await f.pool.refreshRecords({ now: hour(28), timer: stopwatch(5000) });
  assert.deepEqual(await health(), { built: hour(28), published: true, ms: 5000 });
  assert.deepEqual(slow(), [{ ok: true, status: 'events_publish_slow', ms: 5000, stored: 1 }]);
  // A forget of a record it read withdraws it; the time of the publication stays.
  await post(f.pool, '/v1/events/forget', { iid: ID.iid });
  assert.deepEqual(await health(), { built: hour(28), published: false, ms: 5000 });
});

test('A12 round 3: a forget that withdraws the summary and the pair table logs events_withdrawn once it commits; one that withdraws nothing, or rolls back, logs nothing', async t => {
  const lines = [];
  const f = await setup(t, { records: { log: line => lines.push(JSON.parse(line)) } });
  const withdrawn = () => lines.filter(l => l.status === 'events_withdrawn');
  const forget = iid => post(f.pool, '/v1/events/forget', { iid });
  await post(f.pool, '/v1/events', { v: 1, iid: ID.iid, games: [event(1)] });
  // An installation whose only record is older than the 31 days the publication reads.
  f.pool.store.sqlite.prepare("INSERT INTO e (id, iid, day, mode, fmt, v, body) VALUES ('old', ?, ?, 'ranked', 'standard', 1, '{}')").run('e'.repeat(32), DAY - 40);
  await f.pool.refreshRecords({ now: DAY * 86_400_000 + 4 * 3_600_000 });

  assert.equal((await (await forget('d'.repeat(32))).json()).deleted, 0, 'no record');
  assert.equal((await (await forget('e'.repeat(32))).json()).deleted, 1, 'none of the days read');
  f.pool.store.sqlite.exec("CREATE TRIGGER forced_forget_error BEFORE DELETE ON e BEGIN SELECT RAISE(ABORT, 'synthetic'); END");
  assert.equal((await forget(ID.iid)).status, 503, 'rolled back with its withdrawal');
  f.pool.store.sqlite.exec('DROP TRIGGER forced_forget_error');
  assert.deepEqual(withdrawn(), []);
  assert.equal(f.pool.store.sqlite.prepare("SELECT COUNT(*) AS n FROM snap WHERE mode IN ('events', 'mull-pairs') AND body <> ''").get().n, 2);

  assert.equal((await (await forget(ID.iid)).json()).deleted, 1);
  assert.deepEqual(withdrawn(), [{ ok: true, status: 'events_withdrawn' }]);
});

test('the shared games and picks of a previous day are built again on the next read', async t => {
  const f = await setup(t);
  for (const [mode, route] of [['solo', '/v1/stats'], ['choices-standard', '/v1/choices']]) {
    f.pool.store.sqlite.prepare('INSERT INTO snap(mode,last_row,built,body) VALUES(?,?,?,?)').run(mode, 0, Date.now() - 86400000, '{"games":999}');
    assert.equal((await (await fetch(`${f.pool.url}${route}`)).json()).games, 0, 'legacy day-based windows also expire without new intake');
  }
});

test('the minute upkeep deletes expired rows when the archive fails, and a failed step stops neither other step', async t => {
  const f = await setup(t);
  const db = f.pool.store.sqlite;
  const seed = (shared, records, counters) => {
    for (const day of shared) {
      db.prepare("INSERT INTO g(id,day,mode,bracket,hero,placement,src) VALUES(?,?,'solo',0,'BG_HERO_A',1,'live')").run(`g${day}`, day);
      db.prepare("INSERT INTO c(id,day,fmt,won,src,picks) VALUES(?,?,'standard',1,'live','[]')").run(`c${day}`, day);
      db.prepare('INSERT INTO quota(day,n) VALUES(?,1)').run(day);
    }
    for (const day of records) db.prepare("INSERT INTO e(id,iid,day,mode,fmt,v,body) VALUES(?,?,?,'ranked','standard',1,'{}')").run(`e${day}`, ID.iid, day);
    for (const day of counters) db.prepare('INSERT INTO equota(day,n) VALUES(?,1)').run(day);
  };
  const days = table => db.prepare(`SELECT day FROM ${table} ORDER BY day`).all().map(r => r.day);
  // One day inside each limit (60 days shared, 180 records, 7 record counters) and one past it.
  seed([DAY - 61, DAY - 59], [DAY - 181, DAY - 179], [DAY - 8, DAY - 6]);
  f.pool.archive.maintain = async () => { throw new Error('archive_io'); };
  const lines = [];
  await f.pool.maintenance(line => lines.push(JSON.parse(line)));
  for (const table of ['g', 'c', 'quota']) assert.deepEqual(days(table), [DAY - 59], table);
  assert.deepEqual(days('e'), [DAY - 179]);
  assert.deepEqual(days('equota'), [DAY - 6]);
  assert.deepEqual(lines, [{ ok: false, error: 'archive_maintain_failed', cause: 'archive_io' }]);

  db.exec("CREATE TRIGGER shared_io BEFORE DELETE ON c BEGIN SELECT RAISE(ABORT, 'shared_io'); END");
  seed([DAY - 61], [DAY - 181], []);
  let maintained = 0;
  f.pool.archive.maintain = async () => { maintained++; };
  const second = [];
  await f.pool.maintenance(line => second.push(JSON.parse(line)));
  assert.deepEqual(second, [{ ok: false, error: 'shared_prune_failed', cause: 'shared_io' }]);
  for (const table of ['g', 'c', 'quota']) assert.deepEqual(days(table), [DAY - 61, DAY - 59], `${table}: the shared batch is all or nothing`);
  assert.deepEqual(days('e'), [DAY - 179], 'the records clean-up ran on its own');
  assert.equal(maintained, 1);
  // The timer's last guard: an unhandled rejection would stop Node 24.
  assert.match(fs.readFileSync(new URL('../node/server.mjs', import.meta.url), 'utf8'), /maintenance\(\)\.catch\(reportFailure\('maintenance_failed'\)\)/);
});

test('source HTTP rejects caller commands malformed envelopes body overflow and forwarded operator authority', async t => {
  const f = await setup(t, { operatorToken: 'operator-test' });
  const wrongMethod = await fetch(`${f.pool.url}/v1/captures/chunks`);
  assert.equal(wrongMethod.status, 405);
  assert.equal((await f.post('chunks', '{')).status, 400);
  assert.equal((await f.post('chunks', { ...chunk(), command: 'shell', path: '/tmp/synthetic' })).status, 400);
  assert.equal((await f.post('status', { ...ID, iid: '../../etc' })).status, 400);
  assert.equal((await f.post('status', ID)).status, 404);
  assert.equal((await f.post('reprocess', ID, { 'x-forwarded-for': '127.0.0.1', 'x-operator-token': 'operator-test' })).status, 403);
  assert.equal((await f.post('reprocess', ID, { authorization: 'Bearer wrong' })).status, 403);
  assert.equal((await f.post('complete', ' '.repeat(65537))).status, 413);
  assert.equal((await f.post('chunks', ' '.repeat(6 * MiB + 1))).status, 413);
  assert.equal((await f.post('chunks', '{"v":1,"v":1}')).status, 400);
  assert.equal((await f.post('chunks', chunk(), { 'content-encoding': 'gzip' })).status, 400);
  const deep = '['.repeat(100) + '0' + ']'.repeat(100);
  assert.equal((await f.post('chunks', deep)).status, 400);
});

test('streamed HTTP body limit is enforced without content length', async t => {
  const f = await setup(t);
  const response = await new Promise((resolve, reject) => {
    const req = request(`${f.pool.url}/v1/captures/status`, { method: 'POST' }, res => {
      const data = [];
      res.on('data', b => data.push(b));
      res.on('end', () => resolve({ code: res.statusCode, body: Buffer.concat(data).toString() }));
    });
    req.on('error', reject);
    req.write(' '.repeat(65536)); req.end('x');
  });
  assert.equal(response.code, 413);
  assert.equal(JSON.parse(response.body).error, 'body_limit');
});

test('gzip metadata is discarded while exact validated uncompressed source bytes are preserved', async t => {
  const f = await setup(t);
  const bytes = source();
  const zipped = gzipSync(bytes);
  const header = Buffer.from(zipped.subarray(0, 10)); header[3] = 8;
  const namedGzip = Buffer.concat([header, Buffer.from('SyntheticPrivateMarker\0'), zipped.subarray(10)]);
  const response = await f.post('chunks', { ...chunk(bytes), data: namedGzip.toString('base64') });
  assert.equal(response.status, 201);
  const stored = fs.readFileSync(f.pool.archive.chunkPath(identity(ID), 0));
  assert.equal(stored.includes(Buffer.from('SyntheticPrivateMarker')), false);
  assert.deepEqual(gunzipSync(stored), bytes);
});

test('D1 adapter batch rolls back atomically and returns real selected rows and changes', t => {
  const dir = fs.mkdtempSync(path.join(tmpdir(), 'hp-d1-'));
  const store = openDatabase(path.join(dir, 'pool.sqlite'));
  t.after(() => { store.close(); fs.rmSync(dir, { force: true, recursive: true }); });
  return (async () => {
    const inserted = await store.DB.prepare('INSERT INTO meta(seq,body) VALUES(?1,?2)').bind(0, 'synthetic').run();
    assert.equal(inserted.meta.changes, 1);
    const rows = await store.DB.batch([store.DB.prepare('SELECT body FROM meta WHERE seq=?1').bind(0)]);
    assert.equal(rows[0].results[0].body, 'synthetic');
    await assert.rejects(store.DB.batch([store.DB.prepare('INSERT INTO meta VALUES(1,?)').bind('new'), store.DB.prepare('INSERT INTO missing_table VALUES(0)')]));
    assert.equal(await store.DB.prepare('SELECT body FROM meta WHERE seq=?1').bind(1).first(), null);
  })();
});

test('response cache clones bodies isolates instances and clears entries', async () => {
  const request = new Request('http://pool.test/v1/stats');
  const cache = new ResponseCache();
  await cache.put(request, new Response('{"games":1}', { headers: { 'cache-control': 'public, max-age=1800' } }));
  assert.equal((await (await cache.match(request)).json()).games, 1);
  assert.equal((await (await cache.match(request)).json()).games, 1, 'reading one clone does not consume the cached response');
  assert.equal(await new ResponseCache().match(request), null);
  cache.clear();
  assert.equal(await cache.match(request), null);
});

test('real Node entrypoint restarts after abrupt exit with persisted manifest and safe health output', async t => {
  const dataDir = fs.mkdtempSync(path.join(tmpdir(), 'hp-node-cli-'));
  let child;
  async function launch() {
    child = spawn(process.execPath, [path.resolve('server/pool/node/server.mjs')], {
      env: { ...process.env, POOL_DATA_DIR: dataDir, POOL_PORT: '0', POOL_HOST: '127.0.0.1', POOL_MIN_FREE_BYTES: '0',
        POOL_WORKER_EXECUTABLE: '', POOL_WORKER_ARGS: '' }, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'],
    });
    let output = '';
    const hello = await new Promise((resolve, reject) => {
      const timer = setTimeout(() => { child.kill(); reject(new Error('entrypoint_start_timeout')); }, 10000);
      child.once('exit', () => { clearTimeout(timer); reject(new Error('entrypoint_start_failed')); });
      child.stdout.on('data', data => {
        output += data;
        if (output.includes('\n')) { clearTimeout(timer); resolve(JSON.parse(output.trim())); }
      });
    });
    assert.equal(hello.status, 'listening');
    assert.equal(output.includes(ID.iid), false);
    return `http://127.0.0.1:${hello.port}`;
  }
  t.after(async () => {
    if (child?.exitCode === null) { child.kill('SIGKILL'); await once(child, 'exit'); }
    fs.rmSync(dataDir, { recursive: true, force: true });
  });
  const url = await launch();
  const send = (url, route, body) => fetch(`${url}/v1/captures/${route}`, { method: 'POST', body: JSON.stringify(body) });
  assert.equal((await send(url, 'chunks', chunk())).status, 201);
  assert.equal((await send(url, 'complete', manifest())).status, 202);
  child.kill('SIGKILL'); await once(child, 'exit');
  const restarted = await launch();
  assert.equal((await (await send(restarted, 'status', ID)).json()).status, 'stored');
  assert.equal((await fetch(`${restarted}/healthz`)).status, 200);
  assert.equal((await send(restarted, 'reprocess', ID)).status, 403);
  assert.equal((await send(restarted, 'forget', { v: 1, iid: ID.iid, generation: ID.generation })).status, 200);
});

test('single writer OS lock rejects another service and releases after normal shutdown', async t => {
  const f = await setup(t);
  await assert.rejects(startPool({ dataDir: f.dataDir, port: 0, schedule: false }));
  await f.restart();
  assert.equal((await fetch(`${f.pool.url}/healthz`)).status, 200);
});

test('corrupt complete revocation ledger fails closed before HTTP starts', async t => {
  const dir = fs.mkdtempSync(path.join(tmpdir(), 'hp-ledger-corrupt-'));
  t.after(() => fs.rmSync(dir, { force: true, recursive: true }));
  fs.mkdirSync(path.join(dir, 'private'));
  fs.writeFileSync(path.join(dir, 'private', 'revocations.jsonl'), 'not-json\n');
  await assert.rejects(startPool({ dataDir: dir, port: 0, schedule: false }), /revocation_ledger_corrupt/);
  fs.writeFileSync(path.join(dir, 'private', 'revocations.jsonl'), '');
  const recovered = await startPool({ dataDir: dir, port: 0, schedule: false });
  await recovered.close();
});

test('synthetic smoke preserves the stats mount prefix through upload status and deletion', async t => {
  const f = await setup(t, { schedule: true, archive: { worker: workerConfig('v2') } });
  const routes = [];
  const proxy = createServer((req, res) => {
    routes.push(req.url);
    if (!req.url.startsWith('/stats/')) { res.writeHead(404); res.end(); return; }
    const upstream = request(new URL(req.url.slice('/stats'.length), f.pool.url), { method: req.method, headers: req.headers }, response => {
      res.writeHead(response.statusCode, response.headers); response.pipe(res);
    });
    upstream.on('error', () => res.destroy());
    req.pipe(upstream);
  });
  await new Promise(resolve => proxy.listen(0, '127.0.0.1', resolve));
  t.after(() => new Promise(resolve => proxy.close(resolve)));
  const child = spawn(process.execPath, [path.resolve('server/pool/deploy/synthetic-smoke.mjs'), `http://127.0.0.1:${proxy.address().port}/stats`], {
    env: { ...process.env, POOL_OPERATOR_TOKEN: '' }, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'],
  });
  let out = ''; let error = '';
  child.stdout.on('data', b => { out += b; }); child.stderr.on('data', b => { error += b; });
  const timer = setTimeout(() => child.kill('SIGKILL'), 15000);
  const [code] = await once(child, 'exit'); clearTimeout(timer);
  assert.equal(code, 0, error);
  assert.equal(JSON.parse(out).status, 'synthetic_deleted');
  assert.ok(routes.includes('/stats/v1/captures/chunks'));
  assert.ok(routes.includes('/stats/v1/captures/complete'));
  assert.ok(routes.includes('/stats/v1/captures/forget'));
  assert.equal(f.pool.store.sqlite.prepare('SELECT COUNT(*) AS n FROM source_captures').get().n, 0);
});

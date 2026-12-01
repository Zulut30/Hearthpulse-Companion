// The record pass and its views (TASK-2026-11-26-pro-collection A0): thresholds and ranking (AC5), withdrawal on
// deletion (AC6), the loader against the contract and the catalogue (AC8), and what a broken view or deriver does.
// A6: the duration of the pass (m5), the floors of the thresholds (L-m2), the catalogue's thresholds; round 7: one
// publication a day; round 8: a forget that withdraws the views that took its records until the next one; round 9: a
// pass before 04:00 publishes the day before (m16), deploy 1's state row (Q18), a clock set back (n10), the clean-up's
// first day and the indexes it drops (m16, n12).
import assert from 'node:assert/strict';
import { mkdtempSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { PUBLISH_HOUR, SLOW_PASS_MS, installKey, recordThresholds } from '../node/records/index.mjs';
import { CATALOG_FILE, catalogProblems, loadModules, readCatalog } from '../node/records/loader.mjs';
import { Group, THRESHOLDS, createStats } from '../node/records/stats.mjs';
import { DAY, TODAY, install, ranked, recordsKit, traceView, winrateView } from './records-kit.mjs';

/** The Wilson score interval worked out by hand, apart from the code under test (z = 1.96). */
function wilsonByHand(k, n) {
  const z = 1.96;
  const p = k / n;
  const denominator = 1 + (z * z) / n;
  const centre = p + (z * z) / (2 * n);
  const spread = z * Math.sqrt((p * (1 - p)) / n + (z * z) / (4 * n * n));
  return [(centre - spread) / denominator, (centre + spread) / denominator];
}

/** `games` Ranked games of class `cls` spread over installs first..first+installs-1, the first `wins` won. */
function spread(kit, { cls, games, installs, wins = 0, first = 1, ...o }) {
  for (let i = 0; i < games; i++) kit.add(first + (i % installs), ranked({ cls, res: i < wins ? 'W' : 'L', ...o }));
}

test('AC5: a cell of 4 installs is suppressed, 9 games keep counts without a value, 7 of 10 is 0.7 with its Wilson interval and not rankable', () => {
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { cls: 'PRIEST', games: 10, installs: 4, wins: 5, first: 1 });
  spread(kit, { cls: 'ROGUE', games: 9, installs: 5, wins: 5, first: 11 });
  spread(kit, { cls: 'MAGE', games: 10, installs: 5, wins: 7, first: 21 });
  // With PRIEST the only hidden row, the totals minus the two published rows would be PRIEST's (A6): one more hidden
  // row from a fifth installation keeps the rest at 5 installations and 11 games.
  spread(kit, { cls: 'WARLOCK', games: 1, installs: 1, first: 31 });
  assert.equal(kit.refresh().built, true);
  const a = kit.answer('test-winrate');
  assert.equal(a.available, true);
  assert.equal(a.data.games, 30);
  assert.equal(a.data.suppressed, 2, 'the PRIEST row of 4 installs and the WARLOCK row of one');
  assert.equal(a.data.rows.some(r => r.cls === 'PRIEST'), false);

  const rogue = a.data.rows.find(r => r.cls === 'ROGUE');
  assert.deepEqual(rogue.winrate, { num: 5, den: 9, value: null, low: null, high: null, rankable: false });
  assert.equal(rogue.quality, 'small_sample');

  const mage = a.data.rows.find(r => r.cls === 'MAGE');
  const [low, high] = wilsonByHand(7, 10);
  assert.equal(mage.winrate.value, 0.7);
  assert.ok(Math.abs(mage.winrate.low - low) < 0.001 && Math.abs(mage.winrate.high - high) < 0.001, JSON.stringify(mage.winrate));
  assert.deepEqual([mage.winrate.low, mage.winrate.high], [0.397, 0.892]);
  assert.equal(mage.winrate.rankable, false, `half-width ${((high - low) / 2).toFixed(3)} is over 5 points`);
  assert.equal(mage.quality, 'ok');
  assert.equal(JSON.stringify(a).includes(install(21)), false, 'no install id in the answer');
});

test('the numbers of a pass: thresholds per number, mean and placement intervals, and what may order rows', () => {
  const s = createStats({ minInstalls: 5, minGames: 10 });
  assert.equal(s.rate(9, 10, 4), null, 'four installs: no number at all');
  assert.equal(s.rate(9, 10, new Set(['a', 'b', 'c', 'd'])), null);
  // 1000 games at 0.5: Wilson half-width 0.031, within 5 points.
  assert.equal(s.rate(500, 1000, 5).rankable, true);
  assert.equal(s.rate(50, 100, 5).rankable, false, 'half-width 0.096');
  // Mean ± 1.96·s/√n by hand: places 1..8 twice over (n 16, mean 4.5, s = 2.366).
  const places = [1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4, 5, 6, 7, 8];
  const sd = Math.sqrt(places.reduce((acc, p) => acc + (p - 4.5) ** 2, 0) / 15);
  const half = (1.96 * sd) / Math.sqrt(16);
  const placed = s.placement(places, 6);
  assert.deepEqual(placed, { n: 16, mean: 4.5, low: Math.round((4.5 - half) * 1000) / 1000, high: Math.round((4.5 + half) * 1000) / 1000,
    dist: [2, 2, 2, 2, 2, 2, 2, 2], rankable: false });
  assert.deepEqual(s.placement([1, 2, 3, 9, 0], 6), { n: 3, mean: null, low: null, high: null, dist: null, rankable: false }, 'places out of range are not counted; under 10 nothing shows');
  assert.equal(s.placement(Array(400).fill(4).concat(Array(400).fill(5)), 9).rankable, true, '800 places: half-width 0.035');
  assert.equal(s.mean(Array(50).fill(7), 5, 'wins').rankable, true, 'no spread, within 0.3 wins');
  assert.equal(s.mean(Array(50).fill(7), 5).rankable, false, 'a mean without a limit (turns) never ranks');
  assert.deepEqual(s.mean([3, 4], 5), { n: 2, mean: null, low: null, high: null, rankable: false });
  assert.throws(() => s.mean([1], 5, 'speed'), /unknown_rank_limit/);
  const ranked = s.rankFirst([{ v: 9, r: false }, { v: 1, r: true }, { v: 5, r: true }], x => x.r, (a, b) => b.v - a.v);
  assert.deepEqual(ranked.map(x => x.v), [5, 1, 9], 'an unrankable row never sorts above a rankable one');
});

test('Q1: a mean and a placement need 5 installations behind them, and 10 observations for a value', () => {
  const s = createStats({ minInstalls: 5, minGames: 10 });
  assert.equal(s.mean(Array(10).fill(3), 4), null, 'four installs: no mean, not even its count');
  assert.equal(s.mean(Array(10).fill(3), new Set(['a', 'b', 'c', 'd'])), null);
  assert.equal(s.placement(Array(10).fill(4), 4), null, 'four installs: no placement, not even its count');
  assert.deepEqual(s.mean(Array(9).fill(3), 5), { n: 9, mean: null, low: null, high: null, rankable: false }, 'nine values: the count only');
  assert.deepEqual(s.mean(Array(10).fill(3), 5), { n: 10, mean: 3, low: 3, high: 3, rankable: false }, 'ten values: the mean');
  assert.deepEqual(s.placement(Array(9).fill(4), 5), { n: 9, mean: null, low: null, high: null, dist: null, rankable: false }, 'nine places: no distribution');
  assert.deepEqual(s.placement(Array(10).fill(4), 5), { n: 10, mean: 4, low: 4, high: 4, dist: [0, 0, 0, 10, 0, 0, 0, 0], rankable: true });
});

test('Q5: the K3 thresholds are the foundation\'s: 5 installations, 10 games, 50 games behind a deck row', () => {
  assert.deepEqual(THRESHOLDS, { minInstalls: 5, minGames: 10, minDeckGames: 50 });
  const s = createStats();
  assert.deepEqual([s.minInstalls, s.minGames, s.minDeckGames], [5, 10, 50]);
  // AC14's three decks: 50 games of 5 installations, 49 of 5, 60 of 4.
  const decks = [{ key: 'a', games: 50, installs: 5 }, { key: 'b', games: 49, installs: 5 }, { key: 'c', games: 60, installs: 4 }];
  assert.deepEqual(s.deckRows(decks, d => ({ key: d.key })), { rows: [{ key: 'a' }], suppressed: 2 });
  assert.deepEqual(s.rows(decks, d => ({ key: d.key })), { rows: [{ key: 'a' }, { key: 'b' }], suppressed: 1 }, 'other rows need no 50 games');
  assert.deepEqual(s.deckRows([{ key: 'x', installs: 9 }], d => d), { rows: [], suppressed: 1 }, 'a deck cell without its games is no row');

  // A view reads them from its ctx, as the pass sets them.
  const kit = recordsKit({ views: [traceView({ finish: (acc, ctx) => ({ ...ctx.thresholds, minDeckGames: ctx.stats.minDeckGames }) })] });
  kit.refresh();
  assert.deepEqual(kit.answer('test-trace').data, { minInstalls: 5, minGames: 10, minDeckGames: 50 });
});

test('m2: the totals of a slice are numbers too: null under 5 installations, small_sample under 10 games', () => {
  const s = createStats();
  assert.deepEqual(s.totals(40, 4), { games: null, installs: null, quality: 'small_sample' });
  assert.deepEqual(s.totals(2, new Set(['a'])), { games: null, installs: null, quality: 'small_sample' });
  assert.deepEqual(s.totals(9, 5), { games: 9, installs: 5, quality: 'small_sample' });
  assert.deepEqual(s.totals(10, new Set(['a', 'b', 'c', 'd', 'e'])), { games: 10, installs: 5, quality: 'ok' });

  // The example view: a slice of one installation answers as a slice nobody played, with no number at all. The one
  // installation plays Wild, so no Standard slice holds its games (hidden rows inside a published slice: A6's tests).
  const kit = recordsKit({ views: [winrateView()] });
  kit.add(1, ranked({ cls: 'DEMONHUNTER', fmt: 'wild', rank: 'legend' }), ranked({ cls: 'DEMONHUNTER', fmt: 'wild', rank: 'legend' }));
  spread(kit, { cls: 'MAGE', games: 10, installs: 5, wins: 6, first: 11 });
  kit.refresh();
  const hidden = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };
  assert.deepEqual(kit.answer('test-winrate', { fmt: 'wild', rank: 'legend' }).data, hidden, 'two games of one installation at legend');
  assert.deepEqual(kit.answer('test-winrate', { fmt: 'wild' }).data, hidden, 'and the same two in all ranks');
  assert.deepEqual(kit.answer('test-winrate', { fmt: 'wild', rank: 'bronze' }).data, hidden, 'nobody at bronze');
  const gold = kit.answer('test-winrate', { rank: 'gold' }).data;
  assert.deepEqual([gold.games, gold.installs, gold.quality, gold.suppressed], [10, 5, 'ok', 0]);
  assert.equal(kit.db.prepare("SELECT body FROM snap WHERE mode = 'records:test-winrate'").get().body.includes('wild'), false,
    'a hidden slice is not in the snapshot');
});

test('AC6: a forget withdraws the views of its records in its own transaction; the next publication has lost that install; a clean-up that deletes nothing withdraws nothing', async () => {
  const kit = recordsKit({ views: [winrateView(), traceView()] });
  spread(kit, { cls: 'MAGE', games: 12, installs: 6, wins: 8, first: 1 });
  kit.refresh();
  assert.equal(kit.answer('test-winrate').data.rows[0].games, 12);

  // The minute's clean-up: nothing older than 180 days, nothing deleted, nothing withdrawn.
  await kit.prune();
  for (const view of ['test-winrate', 'test-trace']) assert.equal(kit.answer(view).available, true, `${view} after an empty clean-up`);
  assert.equal(kit.refresh().built, false, 'and no pass is due');

  // A forget that fails inside its batch withdraws nothing: the withdrawal is in the same transaction as the delete.
  kit.db.exec("CREATE TRIGGER forget_fails BEFORE DELETE ON e BEGIN SELECT RAISE(ABORT, 'synthetic'); END");
  await assert.rejects(kit.forget(6));
  assert.equal(kit.answer('test-winrate').available, true, 'rolled back with the delete');
  kit.db.exec('DROP TRIGGER forget_fails');

  const forgot = await kit.forget(6);
  assert.deepEqual(forgot.body, { ok: true, deleted: 2 });
  // Both views took install 6's records: each goes as a whole, a rank install 6 never played in as well.
  for (const [view, query] of [['test-winrate', {}], ['test-winrate', { rank: 'gold' }], ['test-winrate', { rank: 'silver' }], ['test-trace', {}]]) {
    const a = kit.answer(view, query);
    assert.deepEqual([a.available, a.reason, a.data, a.published, a.period], [false, 'rebuilding', null, null, null], `${view} ${JSON.stringify(query)}`);
  }
  assert.deepEqual(kit.logs.filter(l => l.status === 'records_withdrawn'),
    [{ ok: true, status: 'records_withdrawn', view: 'test-trace', withdrawals: 1 }, { ok: true, status: 'records_withdrawn', view: 'test-winrate', withdrawals: 1 }]);
  // Nothing is rebuilt in the day: the views wait for the next publication, which counts without install 6.
  assert.equal(kit.refresh().built, false, 'no new snapshot after a deletion');
  kit.nextPublication();
  assert.equal(kit.refresh().built, true, 'the next day at the publication hour');
  const after = kit.answer('test-winrate').data.rows[0];
  assert.deepEqual([after.games, after.installs], [10, 5], 'the publication no longer counts install 6');
  // A forget of an install with no records deletes nothing and withdraws nothing.
  assert.deepEqual((await kit.forget(99)).body, { ok: true, deleted: 0 });
  assert.equal(kit.answer('test-winrate').available, true);
});

test('AC6: the clean-up deletes records older than 180 days and withdraws nothing, as no view reads them', async () => {
  const kit = recordsKit({ views: [traceView()] });
  kit.add(1, ranked({ day: TODAY - 80 }));
  kit.add(2, ranked({ day: TODAY - 181 }));
  kit.add(3, ranked({ day: TODAY - 1 }));
  kit.refresh();
  const before = kit.answer('test-trace');
  assert.deepEqual(before.data.records.map(r => r[1]), [TODAY - 1], 'the pass reads 90 days, the 30 days of the unknown build show one');
  await kit.prune();
  assert.equal(kit.db.prepare('SELECT COUNT(*) AS n FROM e').get().n, 2);
  assert.deepEqual(kit.answer('test-trace'), before, 'the same answer');
  // A publication that read the record the clean-up deletes (80 days old then), 101 days later and none in between, is
  // withdrawn by it.
  await kit.prune(TODAY + 101);
  assert.equal(kit.db.prepare('SELECT COUNT(*) AS n FROM e').get().n, 1);
  assert.equal(kit.answer('test-trace').reason, 'rebuilding');
});

test('Q4: a record exactly 180 days old is kept, and the clean-up that keeps it withdraws nothing', async () => {
  const kit = recordsKit({ views: [traceView()] });
  kit.add(1, ranked({ day: TODAY - 10 }));
  kit.add(2, ranked({ day: TODAY - 180 }));
  assert.equal(kit.refresh().built, true);
  await kit.prune();
  assert.equal(kit.db.prepare('SELECT COUNT(*) AS n FROM e').get().n, 2, 'T-180 is within the 180 days');
  assert.equal(kit.answer('test-trace').available, true, 'nothing deleted, nothing withdrawn');
  assert.equal(kit.refresh().built, false, 'and no pass is due');
});

/** One balance patch in Constructed from build 1, so its window holds every record the pass reads. */
const ONE_PATCH = { v: 1, lines: { constructed: [{ id: 'b1', fromBuild: 1, fromDay: 0 }] } };

test('review m16: a publication made before 04:00 read from 90 days before its day, and the clean-up that deletes that day withdraws it', async () => {
  const kit = recordsKit({ views: [traceView()], patches: ONE_PATCH, now: Date.UTC(2026, 10, 26, 2, 38) });
  kit.add(1, ranked({ day: TODAY - 90, build: 5 }));
  kit.refresh();
  assert.deepEqual(kit.answer('test-trace').data.records, [[5, TODAY - 90]], 'the publication of the day before reads from TODAY − 90');
  await kit.prune(TODAY + 90);
  assert.equal(kit.answer('test-trace').available, true, 'that day is kept');
  await kit.prune(TODAY + 91);
  assert.equal(kit.db.prepare('SELECT COUNT(*) AS n FROM e').get().n, 0);
  assert.equal(kit.answer('test-trace').reason, 'rebuilding', 'the record it read is gone');
  assert.equal(kit.db.prepare("SELECT COUNT(*) AS n FROM snap WHERE mode = 'records-in:test-trace'").get().n, 0, 'and its index (review n12)');
  kit.close();
});

test('review n12: the clean-up that deletes records a publication read drops its index and its count, served or withdrawn by a forget', async () => {
  for (const forgotten of [false, true]) {
    const kit = recordsKit({ views: [traceView()], patches: ONE_PATCH });
    kit.add(1, ranked({ day: TODAY - 80, build: 5 }));
    kit.add(2, ranked({ build: 5 }));
    kit.add(3, ranked({ build: 5 }));
    kit.refresh();
    const rows = () => kit.db.prepare("SELECT mode, body FROM snap WHERE mode LIKE 'records-in:%' OR mode LIKE 'records-out:%' ORDER BY mode").all();
    assert.equal(rows()[0].body.includes(installKey(install(1))), true, 'install 1 is in the index');
    if (forgotten) await kit.forget(2);
    assert.deepEqual(rows().map(r => r.mode), forgotten ? ['records-in:test-trace', 'records-out:test-trace'] : ['records-in:test-trace']);
    // 101 days on, with no publication in between, the clean-up deletes install 1's record, which the publication read.
    await kit.prune(TODAY + 101);
    assert.equal(kit.answer('test-trace').reason, 'rebuilding');
    assert.deepEqual(rows(), [], `no key of install 1 is left, nor a count (forgotten: ${forgotten})`);
    assert.deepEqual(kit.status().withdrawals, {});
    kit.logs.length = 0;
    await kit.forget(3);
    assert.deepEqual(kit.logs, [], 'a forget of that publication finds no index: nothing to withdraw or count');
    kit.close();
  }
});

test('round 7: the views publish once a day at 04:00 UTC; every poll of a day reads one snapshot, and new records wait for the next', () => {
  assert.equal(PUBLISH_HOUR, 4);
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { cls: 'MAGE', games: 10, installs: 5, wins: 5 });
  assert.equal(kit.refresh().built, true, 'nothing published yet: the day\'s publication, at 12:00');
  const first = kit.answer('test-winrate');
  assert.deepEqual([first.published, first.stale, first.data.games], [kit.now, false, 10]);
  assert.equal(kit.status().next, Date.UTC(2026, 10, 27, 4), 'the next one: tomorrow at 04:00 UTC');
  spread(kit, { cls: 'MAGE', games: 1, installs: 1, first: 7 });
  // Polled at any time up to 03:59 the next morning, with records coming in: no pass, the same answer.
  for (const at of [Date.UTC(2026, 10, 26, 12, 1), Date.UTC(2026, 10, 26, 23, 59), Date.UTC(2026, 10, 27, 4) - 1]) {
    kit.advance(at - kit.now);
    assert.equal(kit.refresh().built, false, new Date(at).toISOString());
    assert.deepEqual(kit.answer('test-winrate'), first, new Date(at).toISOString());
  }
  kit.advance(1);
  assert.equal(kit.refresh().built, true, '04:00 UTC');
  const second = kit.answer('test-winrate');
  assert.deepEqual([second.published, second.stale, second.data.games], [Date.UTC(2026, 10, 27, 4), false, 11], 'a new snapshot, the new record in it');
  kit.advance(3_600_000);
  assert.equal(kit.refresh().built, false);
  assert.deepEqual(kit.answer('test-winrate'), second, 'two polls of a day: one snapshot');

  // A day's publication that does not come (the service down) is stale 15 minutes after the hour; the first pass of
  // the service publishes it.
  kit.advance(Date.UTC(2026, 10, 28, 4, 14, 59) - kit.now);
  assert.equal(kit.answer('test-winrate').stale, false);
  kit.advance(1000);
  assert.deepEqual([kit.answer('test-winrate').stale, kit.status().next], [true, Date.UTC(2026, 10, 28, 4)], 'late: next is past');
  assert.equal(kit.refresh().built, true);
  assert.equal(kit.answer('test-winrate').stale, false);
  // A clock set back a day publishes nothing again.
  kit.advance(-2 * DAY);
  assert.equal(kit.refresh().built, false);
});

test('review m16: a pool that starts before 04:00 UTC, as deploy 1 did at 02:38, publishes the day before at once and the day at 04:00: no day\'s windows twice', () => {
  const kit = recordsKit({ views: [traceView()], now: Date.UTC(2026, 10, 26, 2, 38) });
  kit.add(1, ranked({ day: TODAY - 1 }), ranked({ day: TODAY }));
  assert.equal(kit.refresh().built, true, 'nothing published yet: at once');
  const early = kit.answer('test-trace');
  assert.deepEqual([early.period.toDay, early.data.records], [TODAY - 1, [[null, TODAY - 1]]],
    'the publication of the day before: its windows end that day, the record of the day waits');
  assert.equal(kit.status().next, Date.UTC(2026, 10, 26, 4), 'the next is today at 04:00');
  kit.advance(Date.UTC(2026, 10, 26, 4) - 1 - kit.now);
  assert.equal(kit.refresh().built, false, '03:59:59.999');
  kit.advance(1);
  assert.equal(kit.refresh().built, true, '04:00');
  const day = kit.answer('test-trace');
  assert.deepEqual([day.period.toDay, day.data.records], [TODAY, [[null, TODAY - 1], [null, TODAY]]]);
  assert.equal(kit.status().next, Date.UTC(2026, 10, 27, 4));

  // Down from before 04:00 the next morning to 02:00 the morning after: the first pass publishes the day it missed,
  // 04:00 the day's own.
  kit.advance(Date.UTC(2026, 10, 28, 2) - kit.now);
  kit.add(2, ranked({ day: TODAY + 2 }));
  assert.equal(kit.refresh().built, true);
  assert.equal(kit.answer('test-trace').period.toDay, TODAY + 1, 'the missed day');
  kit.advance(2 * 3_600_000);
  assert.equal(kit.refresh().built, true);
  const own = kit.answer('test-trace');
  assert.deepEqual([own.period.toDay, own.data.records.at(-1)], [TODAY + 2, [null, TODAY + 2]], 'the day\'s own, at 04:00');
  kit.close();
});

test('QA Q18: deploy 2 on the state row of deploy 1, which holds no publication day, publishes at once, makes the key and names the coming 04:00 next', () => {
  // Deploy 1 (8f8b9b1e) ran its passes with no view; its state row is {v, sig, day, failed}, written an hour before.
  for (const [at, next] of [[Date.UTC(2026, 10, 26, 12), Date.UTC(2026, 10, 27, 4)], [Date.UTC(2026, 10, 26, 2, 38), Date.UTC(2026, 10, 26, 4)]]) {
    const kit = recordsKit({ views: [traceView()], now: at });
    kit.add(1, ranked({ day: TODAY - 1 }));
    kit.db.prepare("INSERT INTO snap (mode, last_row, built, body) VALUES ('records', 1, ?, ?)")
      .run(at - 3_600_000, JSON.stringify({ v: 1, sig: '0123456789abcdef', day: Math.floor(at / DAY), failed: [] }));
    const label = new Date(at).toISOString();
    assert.equal(kit.refresh({ noise: undefined }).built, true, label);
    assert.deepEqual([kit.answer('test-trace').available, kit.status().next], [true, next], label);
    assert.deepEqual(kit.logs.filter(l => l.status === 'records_noise_key'), [{ ok: true, status: 'records_noise_key', change: 'made' }], label);
    kit.close();
  }
});

test('review n10: a publication made by a clock that ran ahead answers stale once the clock is set back, until it reaches the publication', () => {
  const kit = recordsKit({ views: [traceView()] });
  kit.add(1, ranked());
  kit.refresh();
  // The clock runs three days ahead and the publication of that day goes out; then NTP sets the clock back.
  kit.advance(3 * DAY);
  assert.equal(kit.refresh().built, true);
  const built = kit.now;
  assert.equal(kit.answer('test-trace').stale, false);
  kit.advance(-3 * DAY);
  assert.equal(kit.refresh().built, false, 'no publication until the clock reaches that day');
  assert.equal(kit.answer('test-trace').stale, true, 'a publication from the future');
  kit.advance(built - 1 - kit.now);
  assert.equal(kit.answer('test-trace').stale, true);
  kit.advance(1);
  assert.equal(kit.answer('test-trace').stale, false, 'the clock has reached it');
  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  assert.equal(kit.answer('test-trace').stale, false);
  kit.close();
});

test('round 7: a new version, view or patches file waits for the next publication; a snapshot of other rules answers rebuilding until then', () => {
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { cls: 'MAGE', games: 10, installs: 5, wins: 5 });
  kit.refresh();
  const copy = kit.db.prepare("SELECT mode, last_row, built, body FROM snap WHERE mode LIKE 'records%'").all();
  const into = other => { for (const r of copy) other.db.prepare('INSERT INTO snap (mode, last_row, built, body) VALUES (?, ?, ?, ?)').run(r.mode, r.last_row, r.built, r.body); };
  const next = recordsKit({ views: [winrateView({ rules: 'test-winrate-2' }), traceView()] });
  into(next);
  spread(next, { cls: 'MAGE', games: 10, installs: 5, wins: 5 });
  assert.equal(next.answer('test-winrate').reason, 'rebuilding', 'a snapshot of rules test-winrate-1');
  assert.equal(next.answer('test-trace').reason, 'not_published', 'a new view');
  assert.equal(next.refresh().built, false, 'the day\'s publication is done');
  next.nextPublication();
  assert.equal(next.refresh().built, true);
  assert.equal(next.answer('test-winrate').rulesVersion, 'test-winrate-2');
  assert.equal(next.answer('test-trace').available, true);

  const patched = recordsKit({ views: [winrateView()], patches: { v: 1, lines: { constructed: [{ id: 'b1', fromBuild: 1, fromDay: 0 }] } } });
  into(patched);
  assert.equal(patched.refresh().built, false, 'a new patches file');
  patched.nextPublication();
  assert.equal(patched.refresh().built, true);
});

test('the snapshot is parsed once per build, not on every request', () => {
  const kit = recordsKit({ views: [traceView()] });
  kit.add(1, ranked());
  kit.refresh();
  const first = kit.answer('test-trace').data;
  assert.equal(kit.answer('test-trace').data, first, 'the same parsed object');
  kit.add(1, ranked());
  kit.refresh({ force: true });
  const rebuilt = kit.answer('test-trace').data;
  assert.notEqual(rebuilt, first);
  assert.equal(rebuilt.records.length, 2);
});

test('the envelope of K4: fields, an unknown or repeated parameter, a bad value, an unknown view, an unsupported mode', () => {
  const kit = recordsKit({ views: [winrateView(), traceView({ key: 'test-modes', query: { kind: v => v ?? 'a' }, unsupported: p => p.kind === 'b' })] });
  const before = kit.answer('test-winrate');
  assert.deepEqual(before, {
    v: 2, source: 'game_records', view: 'test-winrate', metric: 'test.winrate', rulesVersion: 'test-winrate-1', derivers: {},
    available: false, reason: 'not_published', published: null, stale: false, thresholds: { minInstalls: 5, minGames: 10 },
    period: null, windows: [], data: null,
  });
  kit.add(1, ranked());
  kit.refresh();
  const a = kit.answer('test-winrate', { fmt: 'standard', rank: 'gold', window: '30d', patch: 'unknown' });
  assert.deepEqual(Object.keys(a), ['v', 'source', 'view', 'metric', 'rulesVersion', 'derivers', 'available', 'reason', 'published', 'stale',
    'thresholds', 'period', 'windows', 'data']);
  assert.equal(a.published, kit.now);
  assert.deepEqual(a.data, { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] }, 'one installation: no totals (m2)');
  // m4: an answer with nothing to serve has published null; no_window serves the snapshot's time and window list.
  const unsupported = kit.answer('test-modes', { kind: 'b' });
  assert.deepEqual([unsupported.reason, unsupported.published, unsupported.period, unsupported.windows, unsupported.data],
    ['unsupported_mode', null, null, [], null]);
  const none = kit.answer('test-winrate', { patch: 'P0' });
  assert.deepEqual([none.reason, none.published, none.period, none.windows, none.data], ['no_window', kit.now, null, [{ patch: 'unknown', window: '30d' }], null]);
  for (const query of [{ cls: 'MAGE' }, { fmt: 'classic' }, { rank: 'd5' }, { window: '14d' }, { patch: 'p 1' }, { fmt: 'STANDARD' }]) {
    assert.deepEqual(kit.request('test-winrate', query), { status: 400, body: { ok: false, error: 'invalid_query' } }, JSON.stringify(query));
  }
  assert.equal(kit.request('test-winrate', new URLSearchParams('fmt=standard&fmt=wild')).status, 400, 'a repeated parameter');
  assert.deepEqual(kit.request('nope'), { status: 404, body: { ok: false, error: 'unknown_view' } });
  assert.equal(kit.answer('test-modes', { kind: 'b' }).reason, 'unsupported_mode');
  assert.equal(kit.answer('test-modes', { kind: 'a' }).available, true);
});

test('a view that throws logs its key and nothing else; a view that would publish an install id is held back; the others publish', () => {
  const broken = traceView({ key: 'test-broken', add: rec => { throw new Error(`boom ${rec.iid} ${JSON.stringify(rec.body)}`); } });
  const leaky = traceView({ key: 'test-leaky', add: (acc, rec) => { acc.push([rec.iid, rec.day]); } });
  const kit = recordsKit({ views: [winrateView(), broken, leaky] });
  kit.add(1, ranked());
  const result = kit.refresh();
  assert.deepEqual(result.failed, ['test-broken', 'test-leaky']);
  // The cause of a throw is a code of ours or "error": the message here quotes the record, so it is "error" (n7).
  assert.deepEqual(kit.logs, [
    { ok: false, error: 'records_view_failed', view: 'test-broken', stage: 'add', cause: 'error' },
    { ok: false, error: 'records_view_failed', view: 'test-leaky', stage: 'install_id' },
  ]);
  assert.equal(kit.answer('test-winrate').available, true);
  assert.equal(kit.answer('test-broken').reason, 'not_published');
  assert.equal(kit.answer('test-leaky').reason, 'not_published');
  assert.equal(kit.refresh().built, false, 'a view that failed is not retried before the next publication');
  assert.equal(kit.status().failed, 2);
});

test('m1: a view that keeps failing is retried at the next publication, not by a pass a minute', () => {
  const broken = traceView({ key: 'test-broken', start: () => { throw new Error('boom'); } });
  const kit = recordsKit({ views: [winrateView(), broken] });
  kit.add(1, ranked());
  assert.equal(kit.refresh().built, true);
  for (let minute = 1; minute <= 60; minute++) {
    kit.advance(60_000);
    kit.add(2, ranked());
    assert.equal(kit.refresh().built, false, `a record a minute: minute ${minute}`);
  }
  kit.nextPublication();
  assert.deepEqual(kit.refresh(), { built: true, views: 1, failed: ['test-broken'], records: 61 }, 'the next publication');
  assert.deepEqual(kit.logs.map(l => [l.error, l.stage, l.cause]), [['records_view_failed', 'start', 'error'], ['records_view_failed', 'start', 'error']],
    'one line a publication');
});

test('Q2: a view that would publish a record id is held back as one with an install id is', () => {
  const leaky = traceView({ key: 'test-record-id', add: (acc, rec) => { acc.push([`id:${rec.body.id}`, rec.day]); } });
  const kit = recordsKit({ views: [winrateView(), leaky] });
  const game = ranked();
  kit.add(1, game);
  assert.deepEqual(kit.refresh().failed, ['test-record-id']);
  assert.deepEqual(kit.logs, [{ ok: false, error: 'records_view_failed', view: 'test-record-id', stage: 'record_id' }]);
  assert.equal(JSON.stringify(kit.logs).includes(game.id), false);
  assert.equal(kit.answer('test-record-id').reason, 'not_published');
  assert.equal(kit.answer('test-winrate').available, true, 'the other view publishes');
  const rows = JSON.stringify(kit.db.prepare('SELECT mode, body FROM snap').all());
  assert.equal(rows.includes(game.id), false, 'the record id is in no published row');
});

test('Q6: an id glued to other hex characters is found all the same, a record id and an install id', () => {
  const gluedRecord = traceView({ key: 'test-glued-record', add: (acc, rec) => { acc.push([`ab${rec.body.id}cd`, rec.day]); } });
  const gluedInstall = traceView({ key: 'test-glued-install', add: (acc, rec) => { acc.push([`0f${rec.iid}e1`, rec.day]); } });
  const kit = recordsKit({ views: [winrateView(), gluedRecord, gluedInstall] });
  kit.add(1, ranked());
  assert.deepEqual(kit.refresh().failed, ['test-glued-record', 'test-glued-install']);
  assert.deepEqual(kit.logs, [
    { ok: false, error: 'records_view_failed', view: 'test-glued-record', stage: 'record_id' },
    { ok: false, error: 'records_view_failed', view: 'test-glued-install', stage: 'install_id' },
  ]);
  assert.equal(kit.answer('test-winrate').available, true, 'the other view publishes');
});

test('derivers run in order and fill rec.d once for every view; one that throws is counted, and the pass goes on', () => {
  const order = [];
  const deck = { name: 'deck', order: 10, version: 'deck-t1', derive: rec => { order.push('deck'); rec.d.deckKey = `k-${rec.body.cls}`; } };
  const arch = { name: 'archetypes', order: 20, version: 'arch-t1', derive: rec => { order.push('arch'); rec.d.arch = rec.d.deckKey === 'k-MAGE' ? 'Spell Mage' : null; } };
  const bad = { name: 'bad', order: 30, version: 'bad-t1', derive: () => { throw new Error('bad'); } };
  const archView = traceView({ key: 'test-arch', start: () => ({}), add: (acc, rec) => { acc[rec.d.arch ?? 'none'] = (acc[rec.d.arch ?? 'none'] ?? 0) + 1; }, finish: acc => acc });
  const kit = recordsKit({ views: [archView, traceView()], derivers: [bad, arch, deck] });
  kit.add(1, ranked({ cls: 'MAGE' }), ranked({ cls: 'MAGE' }), ranked({ cls: 'WARRIOR' }));
  kit.refresh();
  assert.deepEqual(order, ['deck', 'arch', 'deck', 'arch', 'deck', 'arch'], 'once a record, by order, not once a view');
  const a = kit.answer('test-arch');
  assert.deepEqual(a.data, { 'Spell Mage': 2, none: 1 });
  assert.deepEqual(a.derivers, { deck: 'deck-t1', archetypes: 'arch-t1', bad: 'bad-t1' });
  assert.deepEqual(kit.logs, [{ ok: false, error: 'records_derive_failed', deriver: 'bad', records: 3 }]);
});

test('a pass that fails leaves every published row as it was', () => {
  const kit = recordsKit({ views: [traceView()] });
  kit.add(1, ranked());
  kit.refresh();
  const published = kit.answer('test-trace').published;
  kit.add(1, ranked());
  kit.db.exec("CREATE TRIGGER publish_fails BEFORE UPDATE ON snap BEGIN SELECT RAISE(ABORT, 'synthetic'); END");
  assert.throws(() => kit.refresh({ force: true }), /synthetic/);
  kit.db.exec('DROP TRIGGER publish_fails');
  const a = kit.answer('test-trace');
  assert.equal(a.published, published);
  assert.equal(a.data.records.length, 1);
});

test('the view of a removed module is no longer kept, nor its index or withdrawals; a forget before that reaches its index too', () => {
  const kit = recordsKit({ views: [traceView(), traceView({ key: 'test-gone' })] });
  kit.add(1, ranked());
  kit.add(2, ranked());
  kit.refresh();
  const rows = () => kit.db.prepare("SELECT mode FROM snap WHERE mode LIKE 'records%' AND mode NOT IN ('records', 'records-key') ORDER BY mode").all()
    .map(r => r.mode);
  assert.deepEqual(rows(), ['records-in:test-gone', 'records-in:test-trace', 'records:test-gone', 'records:test-trace']);
  // A deploy removes the module: its rows stay until the next publication, and a forget takes its installation out of
  // them as well, so no key of it is left anywhere.
  kit.modules.views.splice(kit.modules.views.findIndex(v => v.key === 'test-gone'), 1);
  kit.forget(1);
  assert.deepEqual(rows(), ['records-in:test-gone', 'records-in:test-trace', 'records-out:test-gone', 'records-out:test-trace', 'records:test-gone', 'records:test-trace']);
  assert.equal(kit.db.prepare("SELECT body FROM snap WHERE mode = 'records-in:test-gone'").get().body, JSON.stringify([installKey(install(2))]));
  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  assert.deepEqual(rows(), ['records-in:test-trace', 'records:test-trace']);
});

// ---- The loader (AC8, loader part) ---------------------------------------------------------------------------------

const VIEW = (key, extra = '') => `export const key = '${key}'; export const metric = 'test.metric'; export const rules = 'test-1';
export const line = 'constructed'; export const modes = ['ranked']; export const query = {};
export const start = () => []; export const add = (acc) => {}; export const groups = () => []; export const finish = () => ({}); export const slice = b => b; ${extra}`;

function folder(t, files) {
  const dir = mkdtempSync(path.join(tmpdir(), 'hp-records-loader-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  for (const [name, text] of Object.entries(files)) {
    mkdirSync(path.join(dir, path.dirname(name)), { recursive: true });
    writeFileSync(path.join(dir, name), text);
  }
  return dir;
}

test('AC8: the loader finds derivers and views by folder, orders them and leaves out each module that breaks the contract', async t => {
  const dir = folder(t, {
    'derive/b-second.mjs': "export const name = 'second'; export const order = 20; export const version = 'v2'; export const derive = () => {};",
    'derive/a-first.mjs': "export const name = 'first'; export const order = 10; export const version = 'v1'; export const derive = () => {};",
    'derive/no-version.mjs': "export const name = 'nover'; export const order = 5; export const derive = () => {};",
    'derive/again.mjs': "export const name = 'first'; export const order = 30; export const version = 'v3'; export const derive = () => {};",
    'views/good.mjs': VIEW('good'),
    'views/mismatch.mjs': VIEW('other'),
    'views/no-slice.mjs': VIEW('no-slice').replace('export const slice = b => b;', ''),
    'views/bad-mode.mjs': VIEW('bad-mode').replace("['ranked']", "['casual']"),
    'views/bad-query.mjs': VIEW('bad-query').replace('export const query = {};', 'export const query = { window: v => v };'),
    'views/throws.mjs': "throw new Error('at import');",
    'views/notes.txt': 'not a module',
  });
  const lines = [];
  const loaded = await loadModules({ dir, catalog: null, log: line => lines.push(JSON.parse(line)) });
  assert.deepEqual(loaded.derivers.map(d => [d.name, d.order, d.version]), [['first', 10, 'v1'], ['second', 20, 'v2']]);
  assert.deepEqual(loaded.views.map(v => v.key), ['good']);
  assert.deepEqual(loaded.rejected, [
    { module: 'derive/again.mjs', reason: 'duplicate' },
    { module: 'derive/no-version.mjs', reason: 'version' },
    { module: 'views/bad-mode.mjs', reason: 'modes' },
    { module: 'views/bad-query.mjs', reason: 'query' },
    { module: 'views/mismatch.mjs', reason: 'key' },
    { module: 'views/no-slice.mjs', reason: 'functions' },
    { module: 'views/throws.mjs', reason: 'import' },
  ]);
  assert.deepEqual(lines.map(l => l.error), Array(7).fill('records_module_rejected'));
  assert.equal(lines.every(l => Object.keys(l).join() === 'ok,error,module,reason'), true, 'a code, the file and the reason: nothing else');
});

test('AC8: a view loads only when its metric is implemented in the catalogue with the same rules version', async t => {
  const dir = folder(t, {
    'views/ok.mjs': VIEW('ok'),
    'views/old-rules.mjs': VIEW('old-rules').replace("'test-1'", "'test-0'"),
    'views/defined.mjs': VIEW('defined').replace("'test.metric'", "'test.defined'"),
    'views/absent.mjs': VIEW('absent').replace("'test.metric'", "'test.absent'"),
  });
  const catalog = new Map([
    ['test.metric', { id: 'test.metric', status: 'implemented', rulesVersion: 'test-1', api: 'GET /stats/v2/analytics/records/ok' }],
    ['test.defined', { id: 'test.defined', status: 'defined' }],
  ]);
  const loaded = await loadModules({ dir, catalog, log: () => {} });
  assert.deepEqual(loaded.views.map(v => v.key), ['ok']);
  assert.deepEqual(loaded.rejected.map(r => [r.module, r.reason]), [
    ['views/absent.mjs', 'catalog'], ['views/defined.mjs', 'catalog'], ['views/old-rules.mjs', 'catalog'],
  ]);
  assert.deepEqual(catalogProblems(catalog, loaded.views), []);
  catalog.set('test.waiting', { id: 'test.waiting', status: 'implemented', rulesVersion: 'w-1', api: 'GET /stats/v2/analytics/records/waiting?fmt=standard' });
  assert.deepEqual(catalogProblems(catalog, loaded.views), [{ metric: 'test.waiting', problem: 'no_view', view: 'waiting' }]);
});

test('an unreadable catalogue is logged and the views load without its check; a missing one is no catalogue', async t => {
  const dir = folder(t, { 'views/ok.mjs': VIEW('ok'), 'catalog.json': '{ not json' });
  const lines = [];
  const broken = await loadModules({ dir, catalogFile: path.join(dir, 'catalog.json'), log: line => lines.push(JSON.parse(line)) });
  assert.deepEqual(broken.views.map(v => v.key), ['ok']);
  assert.deepEqual(lines, [{ ok: false, error: 'records_catalog_unreadable' }]);
  const missing = await loadModules({ dir, catalogFile: path.join(dir, 'absent.json'), log: line => lines.push(line) });
  assert.deepEqual(missing.views.map(v => v.key), ['ok']);
  assert.equal(lines.length, 1, 'nothing logged for a deployed pool without docs/');
  assert.throws(() => readCatalog(path.join(dir, 'catalog.json')), SyntaxError, 'the strict read, as CI uses it');
});

test('AC8: the views in this checkout agree with docs/analytics-metrics.json', async () => {
  const catalog = readCatalog();
  assert.ok(catalog instanceof Map && catalog.size > 0, 'the catalogue is in the checkout');
  const loaded = await loadModules({ catalog, log: () => {} });
  assert.deepEqual(loaded.rejected, [], 'every module of node/records loads');
  for (const view of loaded.views) {
    const metric = catalog.get(view.metric);
    assert.equal(metric.status, 'implemented', view.key);
    assert.equal(metric.rulesVersion, view.rules, view.key);
  }
  assert.deepEqual(catalogProblems(catalog, loaded.views), [], 'a metric naming a records route has its view');
});

test('withdraw() empties every view row and leaves the state row', () => {
  const kit = recordsKit({ views: [traceView()] });
  kit.add(1, ranked());
  kit.refresh();
  assert.equal(kit.withdraw(), 1);
  assert.equal(kit.withdraw(), 0, 'already withdrawn');
  assert.equal(kit.answer('test-trace').reason, 'rebuilding');
  assert.deepEqual(kit.status(), { built: kit.now, next: Date.UTC(2026, 10, 27, 4), views: 1, published: 0, withdrawn: 1, withdrawals: {}, failed: 0,
    passMs: 0, under0: 0 });
  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  assert.equal(kit.status().published, 1);
});

// ---- A6: the duration of the pass (m5), the floors of the thresholds (L-m2), the catalogue ---------------------------

test('round 7: a forget a minute makes no pass: what it withdrew waits for the next publication', async () => {
  // Fake installations that send a record and forget it, again and again: no pass in the day, so no new snapshot to
  // average and no snapshot before and after a deletion to subtract. Installation 99's records were never published,
  // so its forgets withdraw nothing; one counted by the publication withdraws the view, once (round 8).
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { cls: 'MAGE', games: 12, installs: 6, wins: 6 });
  spread(kit, { cls: 'MAGE', games: 10, installs: 5, rank: 'silver', first: 11 });
  assert.equal(kit.refresh().built, true);
  const gold = kit.answer('test-winrate', { rank: 'gold' });
  const silver = kit.answer('test-winrate', { rank: 'silver' });
  for (let minute = 1; minute <= 30; minute++) {
    kit.advance(60_000);
    kit.add(99, ranked());
    assert.deepEqual((await kit.forget(99)).body, { ok: true, deleted: 1 }, `minute ${minute}`);
    assert.equal(kit.refresh().built, false, `minute ${minute}`);
    assert.deepEqual(kit.answer('test-winrate', { rank: 'gold' }), gold, `minute ${minute}: nothing of 99 was published`);
  }
  assert.deepEqual(kit.logs, [], 'no withdrawal');
  assert.equal(silver.available, true);
  await kit.forget(6);
  for (const rank of ['gold', undefined, 'silver']) assert.equal(kit.answer('test-winrate', rank ? { rank } : {}).reason, 'rebuilding', rank ?? 'all');
  assert.deepEqual(kit.status().withdrawals, { 'test-winrate': 1 });
  // Forgotten again (its key went with the first forget): nothing more.
  await kit.forget(6);
  assert.deepEqual(kit.logs, [{ ok: true, status: 'records_withdrawn', view: 'test-winrate', withdrawals: 1 }]);
  assert.equal(kit.refresh().built, false);
  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  assert.deepEqual([kit.answer('test-winrate', { rank: 'gold' }).data.games, kit.answer('test-winrate', { rank: 'silver' }).data, kit.status().withdrawals],
    [10, silver.data, {}], 'the next publication counts without 6');
});

test('m5: the time of the last pass is records.passMs of /healthz, and a pass over 5 s logs one line of counts', () => {
  const kit = recordsKit({ views: [winrateView(), traceView()] });
  spread(kit, { cls: 'MAGE', games: 10, installs: 5 });
  const stopwatch = (...readings) => () => readings.shift();
  assert.equal(SLOW_PASS_MS, 5000);
  kit.refresh({ timer: stopwatch(1000, 6000.4) });
  assert.equal(kit.status().passMs, 5000);
  assert.deepEqual(kit.logs, [], 'exactly 5 s is not slow');
  kit.refresh({ force: true, timer: stopwatch(0, 7250.6) });
  assert.equal(kit.status().passMs, 7251);
  assert.deepEqual(kit.logs, [{ ok: true, status: 'records_pass_slow', passMs: 7251, records: 10, views: 2 }]);
  assert.equal(kit.refresh({ timer: stopwatch(0, 9000) }).built, false, 'a pass that is not due');
  assert.equal(kit.status().passMs, 7251, 'keeps the last pass that built');
  assert.equal(kit.logs.length, 1);
});

test('L-m2: a setting may raise the thresholds of the record views, never lower them under 5 installations and 10 games', t => {
  const saved = [process.env.ANALYTICS_MIN_SOURCES, process.env.ANALYTICS_MIN_CELL];
  t.after(() => {
    for (const [name, value] of [['ANALYTICS_MIN_SOURCES', saved[0]], ['ANALYTICS_MIN_CELL', saved[1]]]) {
      if (value === undefined) delete process.env[name]; else process.env[name] = value;
    }
  });
  const set = (sources, cell) => { process.env.ANALYTICS_MIN_SOURCES = sources; process.env.ANALYTICS_MIN_CELL = cell; };
  delete process.env.ANALYTICS_MIN_SOURCES; delete process.env.ANALYTICS_MIN_CELL;
  assert.deepEqual(recordThresholds(), { minInstalls: 5, minGames: 10 });
  set('1', '1');
  assert.deepEqual(recordThresholds(), { minInstalls: 5, minGames: 10 }, 'the capture snapshot may go to 1 in a test; the record views do not');
  set('7', '20');
  assert.deepEqual(recordThresholds(), { minInstalls: 7, minGames: 20 });
  set('0', '10');
  assert.throws(() => recordThresholds(), /invalid_environment/, 'a malformed value still stops the start');

  // The pass with the settings at 1: a row of 4 installations stays out, and a deck row still needs 50 games.
  set('1', '1');
  const decks = traceView({ key: 'test-decks', start: () => new Map(),
    add: (acc, rec, ctx) => { (acc.get(rec.body.cls) ?? acc.set(rec.body.cls, new Group({ deck: rec.body.cls }, ctx.stats.minDeckGames)).get(rec.body.cls)).add(rec.iid); },
    groups: acc => [...acc.values()],
    finish: (acc, ctx) => ({ thresholds: ctx.thresholds, minDeckGames: ctx.stats.minDeckGames, decks: ctx.stats.deckRows(acc.values(), c => ({ games: c.games })) }) });
  const kit = recordsKit({ views: [winrateView(), decks] });
  spread(kit, { cls: 'PRIEST', games: 12, installs: 4, first: 1 });
  spread(kit, { cls: 'MAGE', games: 49, installs: 5, first: 11 });
  spread(kit, { cls: 'ROGUE', games: 10, installs: 5, first: 21 });
  kit.refresh({ thresholds: undefined });
  const a = kit.answer('test-winrate');
  assert.deepEqual(a.thresholds, { minInstalls: 5, minGames: 10 });
  assert.equal(a.data.rows.some(r => r.cls === 'PRIEST'), false, 'four installations');
  assert.deepEqual(kit.answer('test-decks').data, { thresholds: { minInstalls: 5, minGames: 10 }, minDeckGames: 50, decks: { rows: [], suppressed: 3 } });
});

test('the thresholds of the catalogue\'s record block are THRESHOLDS of stats.mjs', () => {
  const catalog = JSON.parse(readFileSync(CATALOG_FILE, 'utf8'));
  assert.deepEqual(catalog.records.thresholds, { ...THRESHOLDS });
});

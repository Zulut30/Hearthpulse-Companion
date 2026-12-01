// A forget and the views of game records (TASK-2026-11-26-pro-collection A6 rounds 7 and 8; owner, 2026-12-01: the
// views publish once a day, and a deletion takes the numbers it is in away at once, with no new snapshot before the
// next publication; round 8: the whole view that took its records, docs/analytics-records.md, "Deletion"): which views
// a forget withdraws, what the index keeps, the count of withdrawals, and what a view that failed, or an index that
// cannot be read, do.
import assert from 'node:assert/strict';
import test from 'node:test';
import { oneOf, param } from '../node/records/buckets.mjs';
import { installKey } from '../node/records/index.mjs';
import { Group } from '../node/records/stats.mjs';
import { TODAY, arenaRun, battlegrounds, install, ranked, recordsKit, traceView, winrateView } from './records-kit.mjs';

const NONE = Object.freeze({ games: null, installs: null });

/**
 * A view of slices by class and archetype, as the mulligan's (C1): `cls` asked for, `arch` absent for the class's own
 * slice. Class groups lack `arch`, archetype groups carry it; each slice publishes its totals.
 */
function archView(o = {}) {
  return {
    key: 'test-arch', metric: 'test.arch', rules: 'test-arch-1', line: 'constructed', modes: ['ranked'],
    query: { fmt: oneOf(['standard', 'wild'], 'standard'), rank: param.rank, cls: v => (typeof v === 'string' ? v : undefined), arch: v => v ?? null },
    nesting: { arch: 'split' },
    start: () => new Map(),
    add(acc, rec) {
      for (const rank of rec.ranks) {
        const own = { fmt: rec.fmt, rank, cls: rec.body.cls };
        for (const coords of [own, { ...own, arch: rec.body.oarch }]) {
          const name = JSON.stringify(coords);
          if (!acc.has(name)) acc.set(name, new Group(coords));
          acc.get(name).add(rec.iid);
        }
      }
    },
    groups: acc => [...acc.values()],
    finish: (acc, ctx) => Object.fromEntries([...acc.values()].map(g => [JSON.stringify({ fmt: g.coords.fmt, rank: g.coords.rank, cls: g.coords.cls, arch: g.coords.arch ?? null }), ctx.stats.totals(g)])),
    slice: (body, p) => body[JSON.stringify({ fmt: p.fmt, rank: p.rank, cls: p.cls, arch: p.arch })] ?? NONE,
    ...o,
  };
}

// Views of the other lines: they publish what they received, record by record.
const soloView = () => traceView({ key: 'test-solo', line: 'battlegrounds', modes: ['bg'] });
const duosView = () => traceView({ key: 'test-duos', line: 'battlegrounds', modes: ['duos'] });
const arenaView = () => traceView({ key: 'test-arena', line: 'arena', modes: ['arena_run'] });

/** `games` records of installations first … first + installs − 1, made by `make()`. */
function spread(kit, make, { games, installs, first }) {
  for (let i = 0; i < games; i++) kit.add(first + (i % installs), make());
}

const withdrawn = (view, withdrawals) => ({ ok: true, status: 'records_withdrawn', view, withdrawals });

test('round 8: a forget withdraws every view that took its records as a whole, every class and rank of it, and no view of another line', async () => {
  // MAGE "Spell" i1-i5, MAGE "Big" i6-i10, PRIEST "Control" i11-i15, gold, two games each; Battlegrounds i21-i25, Arena
  // i31-i35. Install 1 played MAGE "Spell" in gold: both Constructed views go in every slice, the class it never
  // played and the rank it never played in as well, so which slices went tells nothing of what it played.
  const kit = recordsKit({ views: [archView(), winrateView(), soloView(), arenaView()] });
  spread(kit, () => ranked({ cls: 'MAGE', oarch: 'Spell' }), { games: 10, installs: 5, first: 1 });
  spread(kit, () => ranked({ cls: 'MAGE', oarch: 'Big' }), { games: 10, installs: 5, first: 6 });
  spread(kit, () => ranked({ cls: 'PRIEST', oarch: 'Control' }), { games: 10, installs: 5, first: 11 });
  spread(kit, () => battlegrounds(), { games: 10, installs: 5, first: 21 });
  spread(kit, () => arenaRun(), { games: 10, installs: 5, first: 31 });
  kit.refresh();
  const asks = [['test-arch', { cls: 'MAGE' }], ['test-arch', { cls: 'MAGE', arch: 'Spell' }], ['test-arch', { cls: 'PRIEST' }],
    ['test-arch', { cls: 'PRIEST', arch: 'Control' }], ['test-arch', { cls: 'PRIEST', rank: 'silver' }], ['test-arch', { cls: 'MAGE', fmt: 'wild' }],
    ['test-winrate', {}], ['test-winrate', { rank: 'silver' }], ['test-winrate', { fmt: 'wild' }]];
  assert.equal(kit.answer('test-arch', { cls: 'MAGE' }).data.games, 20);
  assert.equal(kit.answer('test-arch', { cls: 'PRIEST', arch: 'Control' }).data.games, 10);
  for (const [view, q] of asks) assert.equal(kit.answer(view, q).available, true, `${view} ${JSON.stringify(q)} before`);
  const others = ['test-solo', 'test-arena'].map(view => kit.answer(view));
  assert.deepEqual(others.map(a => a.data.records.length), [10, 10]);

  kit.forget(1);
  for (const [view, q] of asks) {
    const a = kit.answer(view, q);
    assert.deepEqual([a.available, a.reason, a.published, a.data], [false, 'rebuilding', null, null], `${view} ${JSON.stringify(q)}`);
  }
  assert.deepEqual(['test-solo', 'test-arena'].map(view => kit.answer(view)), others, 'the views of the lines install 1 never played');
  assert.deepEqual(kit.logs, [withdrawn('test-arch', 1), withdrawn('test-winrate', 1)], 'one line a view, in order of key');
  const health = kit.status();
  assert.deepEqual([health.published, health.withdrawn, health.withdrawals], [2, 2, { 'test-arch': 1, 'test-winrate': 1 }]);
});

test('round 8: a view that took none of its records stays as published, also in the same line; a record no window took withdraws nothing', async () => {
  // Install 21 played Battlegrounds solo only: the solo view goes; the duos view, of the same line, stays, as do the
  // Constructed and Arena views. Install 41's one ranked record is 40 days old: the pass read it (90 days) but no
  // window took it (with no patch, the unknown build's 30 days), so no published number holds it.
  const kit = recordsKit({ views: [winrateView(), soloView(), duosView(), arenaView()] });
  spread(kit, () => ranked(), { games: 12, installs: 6, first: 1 });
  spread(kit, () => battlegrounds(), { games: 10, installs: 5, first: 21 });
  spread(kit, () => battlegrounds({}, { mode: 'duos' }), { games: 10, installs: 5, first: 26 });
  spread(kit, () => arenaRun(), { games: 10, installs: 5, first: 31 });
  kit.add(41, ranked({ day: TODAY - 40 }));
  kit.refresh();
  const ask = () => Object.fromEntries(['test-winrate', 'test-solo', 'test-duos', 'test-arena'].map(view => [view, kit.answer(view)]));
  const before = ask();
  for (const [view, a] of Object.entries(before)) assert.equal(a.available, true, view);

  assert.deepEqual((await kit.forget(41)).body, { ok: true, deleted: 1 });
  assert.deepEqual(ask(), before, 'a record outside every window');
  assert.deepEqual(kit.logs, []);

  kit.forget(21);
  const after = ask();
  assert.equal(after['test-solo'].reason, 'rebuilding');
  for (const view of ['test-winrate', 'test-duos', 'test-arena']) assert.deepEqual(after[view], before[view], view);
  assert.deepEqual(kit.logs, [withdrawn('test-solo', 1)]);
  assert.deepEqual(kit.status().withdrawals, { 'test-solo': 1 });
});

test('round 8: the next publication brings every view back without the installation, and its withdrawals start again from none', async () => {
  const kit = recordsKit({ views: [archView(), soloView()] });
  spread(kit, () => ranked({ cls: 'MAGE', oarch: 'Spell' }), { games: 12, installs: 6, first: 1 });
  spread(kit, () => battlegrounds(), { games: 10, installs: 5, first: 21 });
  kit.refresh();
  kit.forget(1);
  kit.forget(21);
  assert.deepEqual(['test-arch', 'test-solo'].map(view => kit.answer(view, view === 'test-arch' ? { cls: 'MAGE' } : {}).reason), ['rebuilding', 'rebuilding']);
  assert.equal(kit.refresh().built, false, 'nothing is rebuilt in the day');

  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  const mage = kit.answer('test-arch', { cls: 'MAGE' });
  assert.deepEqual([mage.available, mage.data.games, mage.data.installs], [true, 10, 5], 'counted without install 1');
  assert.deepEqual([kit.answer('test-solo').available, kit.answer('test-solo').data.records.length], [true, 8]);
  assert.deepEqual(kit.status().withdrawals, {});
  assert.deepEqual(kit.db.prepare("SELECT mode FROM snap WHERE mode LIKE 'records-out:%'").all(), [], 'no count of the day before is kept');

  kit.forget(2);
  assert.deepEqual(kit.logs.slice(2), [withdrawn('test-arch', 1)], 'the first withdrawal of this publication');
});

test('round 8: every forget that takes records from a view counts, in its line and in /healthz, until the next publication', async () => {
  // The view is withdrawn by the first forget; the second finds it withdrawn and counts all the same: how many
  // installations deleted their records from it in the day is the number misuse would show in.
  const kit = recordsKit({ views: [winrateView(), soloView()] });
  spread(kit, () => ranked(), { games: 12, installs: 6, first: 1 });
  spread(kit, () => battlegrounds(), { games: 10, installs: 5, first: 21 });
  kit.refresh();
  kit.forget(3);
  kit.forget(4);
  kit.forget(99);
  kit.forget(3);
  assert.deepEqual(kit.logs, [withdrawn('test-winrate', 1), withdrawn('test-winrate', 2)], 'an installation of no view, and one forgotten again, count nothing');
  assert.deepEqual(kit.status().withdrawals, { 'test-winrate': 2 });
  kit.forget(22);
  assert.deepEqual(kit.status().withdrawals, { 'test-solo': 1, 'test-winrate': 2 });
  kit.nextPublication();
  kit.refresh();
  assert.deepEqual(kit.status().withdrawals, {});
});

test('round 8: the index holds no install id; a forget takes its installation\'s key out of every view; the next publication writes it anew', async () => {
  const kit = recordsKit({ views: [winrateView(), traceView()] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked());
  kit.refresh();
  const rows = () => kit.db.prepare("SELECT mode, last_row, body FROM snap WHERE mode LIKE 'records-in:%' ORDER BY mode").all().map(r => ({ ...r }));
  const text = JSON.stringify(rows());
  for (let n = 1; n <= 6; n++) assert.equal(text.includes(install(n)), false, `install ${n}`);
  const keys = Array.from({ length: 6 }, (_, i) => installKey(install(i + 1))).sort();
  assert.deepEqual(rows(), ['test-trace', 'test-winrate'].map(view => ({ mode: `records-in:${view}`, last_row: 6, body: JSON.stringify(keys) })),
    'one row a view, its installations\' keys');
  kit.forget(2);
  const left = keys.filter(k => k !== installKey(install(2)));
  assert.deepEqual(rows().map(r => [r.last_row, r.body]), [[5, JSON.stringify(left)], [5, JSON.stringify(left)]], 'nothing derived from install 2 is left in them');
  kit.nextPublication();
  kit.refresh();
  assert.deepEqual(rows().map(r => [r.last_row, r.body]), [[5, JSON.stringify(left)], [5, JSON.stringify(left)]], 'the next publication: five installations');
  assert.equal(kit.db.prepare("SELECT COUNT(*) AS n FROM snap WHERE mode LIKE 'records-out:%'").get().n, 0, 'and nothing withdrawn');
});

test('round 7: a view that failed in a publication keeps its snapshot, and a forget still withdraws it', async () => {
  let fail = false;
  const flaky = winrateView({ key: 'test-flaky', add: (acc, rec, ctx) => { if (fail) throw new Error('flaky'); return winrateView().add(acc, rec, ctx); } });
  const kit = recordsKit({ views: [winrateView(), flaky] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked());
  kit.refresh();
  const old = kit.answer('test-flaky');
  fail = true;
  kit.add(7, ranked());
  kit.nextPublication();
  assert.deepEqual(kit.refresh().failed, ['test-flaky']);
  const kept = kit.answer('test-flaky');
  assert.deepEqual([kept.published, kept.stale, kept.data], [old.published, true, old.data], 'the old snapshot, said stale');
  kit.forget(3);
  assert.equal(kit.answer('test-flaky').reason, 'rebuilding', 'install 3 is in the snapshot served');
  assert.equal(kit.answer('test-winrate').reason, 'rebuilding');
  assert.deepEqual(kit.status().withdrawals, { 'test-flaky': 1, 'test-winrate': 1 });
});

test('round 7: a forget has done all its writes when the call returns, as the service\'s queue needs', () => {
  // The hook and the batch are synchronous (node:sqlite): the next statement of the caller, awaited or not, sees the
  // records gone and the views withdrawn (the views' tests call it so).
  const kit = recordsKit({ views: [winrateView()] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked());
  kit.refresh();
  const pending = kit.forget(4);
  assert.equal(kit.db.prepare('SELECT COUNT(*) AS n FROM e WHERE iid = ?').get(install(4)).n, 0);
  assert.equal(kit.answer('test-winrate').reason, 'rebuilding');
  assert.equal(kit.db.isTransaction, false, 'committed');
  return pending.then(a => assert.deepEqual(a.body, { ok: true, deleted: 2 }));
});

test('round 8: an index that cannot be read withdraws its view, with one line once the forget commits (review n11)', async () => {
  const kit = recordsKit({ views: [winrateView(), traceView()] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked());
  kit.refresh();
  kit.db.prepare("UPDATE snap SET body = 'not json' WHERE mode = 'records-in:test-winrate'").run();
  // A forget that fails in its batch rolls back what its hook did: nothing happened, so nothing is said.
  kit.db.exec("CREATE TRIGGER forget_fails BEFORE DELETE ON e BEGIN SELECT RAISE(ABORT, 'synthetic'); END");
  await assert.rejects(kit.forget(1));
  kit.db.exec('DROP TRIGGER forget_fails');
  assert.deepEqual(kit.logs, []);
  assert.equal(kit.answer('test-winrate').available, true);
  await kit.forget(1);
  for (const q of [{}, { rank: 'silver' }, { fmt: 'wild' }]) assert.equal(kit.answer('test-winrate', q).reason, 'rebuilding', JSON.stringify(q));
  assert.equal(kit.answer('test-trace').reason, 'rebuilding');
  assert.deepEqual(kit.logs, [{ ok: false, error: 'records_index_unreadable', view: 'test-winrate' }, withdrawn('test-trace', 1), withdrawn('test-winrate', 1)]);
});

test('round 8: a view goes for any record it took, also one no published number stood on, so whether it goes tells nothing of what was published', async () => {
  // A view declares a group of every rank but publishes only gold's. Install 11 played silver only: no number of the
  // view holds its records, and the view goes all the same, as it would for a gold record (round 7 withdrew nothing
  // here: which views went then told whether the installation's groups were published).
  const goldOnly = winrateView({ key: 'test-gold', finish(acc, ctx) {
    const body = {};
    for (const [key, slice] of acc) if (slice.coords.rank === 'gold') body[key] = ctx.stats.totals(slice);
    return body;
  } });
  const kit = recordsKit({ views: [goldOnly, traceView()] });
  for (let i = 0; i < 10; i++) kit.add(1 + (i % 5), ranked());
  for (let i = 0; i < 10; i++) kit.add(11 + (i % 5), ranked({ rank: 'silver' }));
  kit.refresh();
  assert.equal(kit.answer('test-gold', { rank: 'gold' }).available, true);
  kit.forget(11);
  assert.equal(kit.answer('test-gold', { rank: 'gold' }).reason, 'rebuilding');
  assert.equal(kit.answer('test-trace').reason, 'rebuilding');
  assert.deepEqual(kit.logs, [withdrawn('test-gold', 1), withdrawn('test-trace', 1)]);
});

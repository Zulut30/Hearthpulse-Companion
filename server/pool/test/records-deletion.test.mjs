// A forget and the views of game records (TASK-2026-11-26-pro-collection A6 round 7; owner, 2026-12-01: the views
// publish once a day, and a deletion takes the numbers it is in away at once, with no new snapshot before the next
// publication; docs/analytics-records.md, "Deletion"): which slices a forget withdraws, what the rows of slices keep,
// and what a view that failed, or rows that cannot be read, do.
import assert from 'node:assert/strict';
import test from 'node:test';
import { oneOf, param } from '../node/records/buckets.mjs';
import { installKey } from '../node/records/index.mjs';
import { Group } from '../node/records/stats.mjs';
import { install, ranked, recordsKit, traceView, winrateView } from './records-kit.mjs';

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

/** `games` records of installations first … first + installs − 1, made by `make()`. */
function spread(kit, make, { games, installs, first }) {
  for (let i = 0; i < games; i++) kit.add(first + (i % installs), make());
}

test('round 7: a forget withdraws the slices its records are in: its class and that class\'s archetypes, not another class', async () => {
  // MAGE "Spell" i1-i5, MAGE "Big" i6-i10, PRIEST "Control" i11-i15, gold, two games each. The archetype rides as
  // `oarch` here (a field the record keeps) for the test view. A class group lacks `arch`, so it stands for every
  // archetype of its class: install 1's forget withdraws MAGE and its two archetypes, in all ranks and in gold.
  const kit = recordsKit({ views: [archView()] });
  spread(kit, () => ranked({ cls: 'MAGE', oarch: 'Spell' }), { games: 10, installs: 5, first: 1 });
  spread(kit, () => ranked({ cls: 'MAGE', oarch: 'Big' }), { games: 10, installs: 5, first: 6 });
  spread(kit, () => ranked({ cls: 'PRIEST', oarch: 'Control' }), { games: 10, installs: 5, first: 11 });
  kit.refresh();
  const ask = q => kit.answer('test-arch', q);
  const before = Object.fromEntries(['MAGE', 'PRIEST'].flatMap(cls => [null, 'Spell', 'Big', 'Control'].map(arch => {
    const q = { cls, ...(arch === null ? {} : { arch }) };
    return [JSON.stringify(q), ask(q)];
  })));
  assert.equal(before['{"cls":"MAGE"}'].data.games, 20);
  assert.equal(before['{"cls":"PRIEST","arch":"Control"}'].data.games, 10);
  await kit.forget(1);
  for (const rank of [undefined, 'gold']) {
    for (const arch of [undefined, 'Spell', 'Big']) {
      const q = { cls: 'MAGE', ...(arch ? { arch } : {}), ...(rank ? { rank } : {}) };
      assert.equal(ask(q).reason, 'rebuilding', JSON.stringify(q));
    }
  }
  for (const key of ['{"cls":"PRIEST"}', '{"cls":"PRIEST","arch":"Control"}']) assert.deepEqual(ask(JSON.parse(key)), before[key], key);
  assert.equal(ask({ cls: 'MAGE', rank: 'silver' }).available, true, 'a rank install 1 never played in');
  assert.deepEqual(kit.logs, [{ ok: true, status: 'records_withdrawn', views: 1, slices: 4 }], 'two class slices and two archetype slices');
});

test('round 7: the rows of slices hold no install id; a forget takes its installation\'s rows; the next publication writes them anew', async () => {
  const kit = recordsKit({ views: [winrateView(), traceView()] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked());
  kit.refresh();
  const rows = () => kit.db.prepare("SELECT mode, body FROM snap WHERE mode LIKE 'records-%'").all();
  const text = JSON.stringify(rows());
  for (let n = 1; n <= 6; n++) assert.equal(text.includes(install(n)), false, `install ${n}`);
  const mine = () => rows().filter(r => r.mode.endsWith(`:${installKey(install(2))}`)).map(r => r.mode).sort();
  assert.deepEqual(mine(), [`records-in:test-trace:${installKey(install(2))}`, `records-in:test-winrate:${installKey(install(2))}`]);
  assert.equal(rows().filter(r => r.mode.startsWith('records-in:')).length, 12, 'six installations, two views');
  await kit.forget(2);
  assert.deepEqual(mine(), [], 'nothing derived from install 2 is left in them');
  assert.equal(rows().filter(r => r.mode.startsWith('records-in:')).length, 10);
  kit.nextPublication();
  kit.refresh();
  assert.equal(rows().filter(r => r.mode.startsWith('records-in:')).length, 10, 'the next publication: five installations');
  assert.equal(rows().some(r => r.mode.startsWith('records-out:')), false, 'and nothing withdrawn');
});

test('round 7: a view that failed in a publication keeps its snapshot, and a forget still withdraws from it', async () => {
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
  await kit.forget(3);
  assert.equal(kit.answer('test-flaky').reason, 'rebuilding', 'install 3 is in the snapshot served');
  assert.equal(kit.answer('test-winrate').reason, 'rebuilding');
});

test('round 7: a forget has done all its writes when the call returns, as the service\'s queue needs', () => {
  // The hook and the batch are synchronous (node:sqlite): the next statement of the caller, awaited or not, sees the
  // records gone and the slices withdrawn (the views' tests call it so).
  const kit = recordsKit({ views: [winrateView()] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked());
  kit.refresh();
  const pending = kit.forget(4);
  assert.equal(kit.db.prepare('SELECT COUNT(*) AS n FROM e WHERE iid = ?').get(install(4)).n, 0);
  assert.equal(kit.answer('test-winrate').reason, 'rebuilding');
  assert.equal(kit.db.isTransaction, false, 'committed');
  return pending.then(a => assert.deepEqual(a.body, { ok: true, deleted: 2 }));
});

test('round 7: rows of slices that cannot be read withdraw their view as a whole, with one line', async () => {
  const kit = recordsKit({ views: [winrateView(), traceView()] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked());
  kit.refresh();
  kit.db.prepare("UPDATE snap SET body = 'not json' WHERE mode = 'records-slices:test-winrate'").run();
  await kit.forget(1);
  for (const q of [{}, { rank: 'silver' }, { fmt: 'wild' }]) assert.equal(kit.answer('test-winrate', q).reason, 'rebuilding', JSON.stringify(q));
  assert.equal(kit.answer('test-trace').reason, 'rebuilding');
  assert.deepEqual(kit.logs, [{ ok: false, error: 'records_slices_unreadable', view: 'test-winrate' },
    { ok: true, status: 'records_withdrawn', views: 2, slices: 1 }]);
});

test('round 7: a group no number stood on withdraws nothing; a window whose numbers stand on no group is one slice', async () => {
  // A view declares a group of every class for the check but publishes only gold's: a forget of a silver record leaves
  // it as published. The trace view publishes records with no group: any forget of one of them withdraws its window.
  const goldOnly = winrateView({ key: 'test-gold', finish(acc, ctx) {
    const body = {};
    for (const [key, slice] of acc) if (slice.coords.rank === 'gold') body[key] = ctx.stats.totals(slice);
    return body;
  } });
  const kit = recordsKit({ views: [goldOnly, traceView()] });
  for (let i = 0; i < 10; i++) kit.add(1 + (i % 5), ranked());
  for (let i = 0; i < 10; i++) kit.add(11 + (i % 5), ranked({ rank: 'silver' }));
  kit.refresh();
  const gold = kit.answer('test-gold', { rank: 'gold' });
  await kit.forget(11);
  assert.deepEqual(kit.answer('test-gold', { rank: 'gold' }), gold);
  assert.equal(kit.answer('test-trace').reason, 'rebuilding');
  assert.deepEqual(kit.logs, [{ ok: true, status: 'records_withdrawn', views: 1, slices: 1 }]);
});

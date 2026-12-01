// TASK-2026-11-26-pro-collection C2 on A6 rounds 4 and 5 (handover-A6 §14, §16; docs/analytics-records.md, "Noise"): the
// three Constructed views publish every count and every row's installations through a helper (round 5: installations
// move too), a row's share of its slice is the row's own published games of the slice's, and the same records publish
// the same numbers in every pass: a group's records are kept per installation id, which the noise's cell key reads.
// The AC13 records of constructed-records.mjs under noise keys.
import assert from 'node:assert/strict';
import test from 'node:test';
import { createStats } from '../node/records/stats.mjs';
import * as archetypes from '../node/records/views/constructed-archetypes.mjs';
import * as classes from '../node/records/views/constructed-classes.mjs';
import * as matchups from '../node/records/views/constructed-matchups.mjs';
import { steadyNumbers } from './records-audit.mjs';
import { NOISE_KEY, ranked, recordsKit } from './records-kit.mjs';
import { BUILD, DECKS, PATCHES, archetypesByHand, scenario } from './constructed-records.mjs';

/** The AC13 records with the three views, built under the noise key `noise`. */
function built(noise) {
  const kit = recordsKit({ views: [classes, archetypes, matchups], derivers: [archetypesByHand], patches: PATCHES, noise });
  scenario(kit);
  assert.equal(kit.refresh().built, true);
  return kit;
}

/** Eight noise keys, as steadyNumbers makes them. */
const KEYS = Array.from({ length: 8 }, (_, k) => `${(k + 1).toString(16)}`.repeat(64).slice(0, 64));
const QUERIES = [
  ['constructed-classes', {}], ['constructed-archetypes', {}], ['constructed-matchups', { by: 'class' }], ['constructed-matchups', { by: 'archetype' }],
  ['constructed-classes', { window: '7d' }], ['constructed-archetypes', { rank: 'gold' }],
];
const nameOf = r => `${r.cls ?? r.a}|${r.arch ?? ''}|${r.b ?? ''}`;

test('C2 on A6 r.5: under the noise only suppressed stays put: every count and every installations count goes through a helper', () => {
  // Rows by name: the noise may reorder rows of close games, and a path names a row by its place. Only the counts: a
  // value or an interval is no count, and here some are whole under every key (MAGE against WARRIOR, 10 won of 10: 1).
  const notCounts = new Set(['value', 'low', 'high']);
  const ask = kit => QUERIES.map(([view, q]) => {
    const data = kit.answer(view, q).data;
    const rows = [...data.rows].sort((a, b) => (nameOf(a) < nameOf(b) ? -1 : 1));
    return JSON.parse(JSON.stringify({ ...data, rows }, (k, v) => (notCounts.has(k) ? undefined : v)));
  });
  assert.deepEqual(steadyNumbers(built, ask), ['*.suppressed']);
});

test("C2 on A6 r.4: a row's share of its slice is its own published games of the slice's, and the class's in the tier list", () => {
  for (const noise of KEYS) {
    const kit = built(noise);
    const table = kit.answer('constructed-classes').data;
    const classGames = new Map(table.rows.map(r => [r.cls, r.games]));
    for (const r of table.rows) assert.deepEqual([r.share.num, r.share.den], [Math.min(r.games, table.games), table.games], r.cls);
    const tier = kit.answer('constructed-archetypes').data;
    // The two slices are the same records: one count.
    assert.equal(tier.games, table.games);
    for (const r of tier.rows) {
      assert.deepEqual([r.shareAll.num, r.shareAll.den], [Math.min(r.games, tier.games), tier.games], nameOf(r));
      assert.deepEqual([r.shareClass.num, r.shareClass.den], [Math.min(r.games, classGames.get(r.cls)), classGames.get(r.cls)], nameOf(r));
    }
    kit.close();
  }
});

test('C2 on A6 r.4: the same records publish the same numbers in a later pass, wherever a new installation sorts', () => {
  const kit = built(NOISE_KEY);
  const ask = () => QUERIES.map(([view, q]) => kit.answer(view, q).data);
  const before = ask();
  // A Wild game of a new installation, read first of the day (records are read by day, mode and id): no Standard group
  // gains or loses a record, so every Standard number keeps its shift. A number of the pass's own would have moved them.
  kit.add(99, ranked({ id: '0'.repeat(32), fmt: 'wild', build: BUILD, cls: 'MAGE', deck: DECKS.spell, res: 'W' }));
  assert.equal(kit.refresh({ force: true }).built, true);
  assert.deepEqual(ask(), before);
  kit.close();
});

test("C2 on A6 r.4: a group's records are kept per installation id, in each of the three views", () => {
  const rec = iid => ({ iid, fmt: 'standard', ranks: ['all'], coin: ['any', 'first'], body: { cls: 'MAGE', ocls: 'PALADIN', res: 'W' }, d: { arch: 'Spell Mage', oarch: 'Aggro Paladin' } });
  for (const view of [classes, archetypes, matchups]) {
    const stats = createStats();
    const acc = view.start();
    view.add(acc, rec('b'.repeat(32)), { stats });
    view.add(acc, rec('a'.repeat(32)), { stats });
    view.add(acc, rec('b'.repeat(32)), { stats });
    for (const group of view.groups(acc)) assert.deepEqual([...group.installs.keys()].sort(), ['a'.repeat(32), 'b'.repeat(32)], `${view.key} ${JSON.stringify(group.coords)}`);
  }
});

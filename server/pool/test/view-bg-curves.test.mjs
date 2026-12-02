// The view bg-curves (TASK-2026-12-02-bg-overlay-redesign AC13c; metric bg.curve.records): on which turn the tavern
// reached each tier, with the share of the games that reached the tier and the place of each, by mode and MMR range. The
// curves of tiers 2, 3 and 4 are not published (review M2 of C2): `curves` is empty in every answer. Every expectation is
// worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-curves.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, tiers: [], curves: [] };
/** A row by hand: its games and installations, its share of `of` games and the places of its games (8 solo, 4 Duos). */
const row = (games, installs, of, places, last = 8) => ({ games, installs, share: rateByHand(games, of), placement: placementByHand(places, last), quality: 'ok' });
const tierRow = (tier, turn, ...rest) => ({ tier, turn, ...row(...rest) });

/**
 * The worked example, solo: installations 1-10, two games each. A: tiers 2-5 on turns 2, 3, 5 and 7, 2nd. B: tiers 2-4 on
 * turns 2, 4 and 6, 6th. Each installation also has a game that never left tier 1 (8th), and installations 1-5 one back
 * from a reconnect ([[10, 5]], 4th): both count in the slice's totals only. Duos: installations 1-5, two games each,
 * tiers 2-4 on turns 2, 3 and 5, at places 1 and 4, and a sixth installation's game placed 5.
 */
function games(kit) {
  for (let n = 1; n <= 10; n++) {
    kit.add(n,
      battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4], [7, 5]], placement: 2 }),
      battlegrounds({ tierups: [[2, 2], [4, 3], [6, 4]], placement: 6 }),
      battlegrounds({ tierups: [], placement: 8 }));
  }
  for (let n = 1; n <= 5; n++) kit.add(n, battlegrounds({ tierups: [[10, 5]], placement: 4 }));
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 4].map(placement => battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4]], placement }, { mode: 'duos' })));
  kit.add(6, battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4]], placement: 5 }, { mode: 'duos' }));
}

test('AC13c: each tier\'s turns with their share of the games that reached it and their places; no curves', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  // The slice is every game, 35 of 10 installations; only the 20 with a whole list are in rows.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [35, 10, 'ok', 0]);
  const a = repeat([2], 10);
  const b = repeat([6], 10);
  assert.deepEqual(d.tiers, [
    // Tier 2 on turn 2: all 20. Tier 3: A on turn 3 ("3 on 3") and B on 4, half each. Tier 4: A on 5, B on 6. Tier 5:
    // A alone, on turn 7: all the games that reached it. Tier 6: none.
    tierRow(2, 2, 20, 10, 20, repeat([2, 6], 10)),
    tierRow(3, 3, 10, 10, 20, a), tierRow(3, 4, 10, 10, 20, b),
    tierRow(4, 5, 10, 10, 20, a), tierRow(4, 6, 10, 10, 20, b),
    tierRow(5, 7, 10, 10, 10, a),
  ]);
  // 2-3-5 and 2-4-6 would each be 10 games of 10 installations: not published.
  assert.deepEqual(d.curves, []);
  assert.deepEqual(d.tiers.find(r => r.tier === 3 && r.turn === 3).share, { num: 10, den: 20, value: 0.5, low: 0.299, high: 0.701, rankable: false });
});

test('AC13c: in Duos the places are 1 to 4, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5], 'the game placed 5 counts nowhere');
  const places = repeat([1, 4], 5);
  assert.deepEqual(d.tiers, [tierRow(2, 2, 10, 5, 10, places, 4), tierRow(3, 3, 10, 5, 10, places, 4), tierRow(4, 5, 10, 5, 10, places, 4)]);
  assert.deepEqual(d.curves, []);
});

test('a whole list to tier 7 counts on tiers 2-6; one with a skipped tier or after a reconnect in no row', () => {
  const kit = recordsKit({ views: [view] });
  // Installations 1-5, two games each through tier 7 (turns 1, 3, 5, 7, 9, 11), 1st. Installations 6-10: once a list
  // without tier 3 ([[2, 2], [5, 4]]), once one after a reconnect at tier 3 ([[6, 3], [8, 4]]), both 7th.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 1].map(placement => battlegrounds({ tierups: [[1, 2], [3, 3], [5, 4], [7, 5], [9, 6], [11, 7]], placement })));
  for (let n = 6; n <= 10; n++) kit.add(n, battlegrounds({ tierups: [[2, 2], [5, 4]], placement: 7 }), battlegrounds({ tierups: [[6, 3], [8, 4]], placement: 7 }));
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs], [20, 10]);
  const firsts = repeat([1], 10);
  assert.deepEqual(d.tiers, [[2, 1], [3, 3], [4, 5], [5, 7], [6, 9]].map(([tier, turn]) => tierRow(tier, turn, 10, 5, 10, firsts)));
  assert.deepEqual(d.curves, []);
});

test('nesting: a turn of a few games hides one more turn of its tier', () => {
  const kit = recordsKit({ views: [view] });
  // Installations 1-6, two games each: 2-3-5, 3rd. Installation 7, one game: 2-4-5, 8th. Installations 8-12, two games
  // each: 2-3-6, 5th. Tier 3 on turn 4 is one game of one installation: tier 3 on turn 3 would give it (and its place) as
  // the games that reached tier 3 minus it, so it goes too.
  for (let n = 1; n <= 6; n++) kit.add(n, ...[3, 3].map(placement => battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4]], placement })));
  kit.add(7, battlegrounds({ tierups: [[2, 2], [4, 3], [5, 4]], placement: 8 }));
  for (let n = 8; n <= 12; n++) kit.add(n, ...[5, 5].map(placement => battlegrounds({ tierups: [[2, 2], [3, 3], [6, 4]], placement })));
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  const all = [...repeat([3], 12), 8, ...repeat([5], 10)];
  assert.deepEqual(d.tiers, [
    tierRow(2, 2, 23, 12, 23, all),
    tierRow(4, 5, 13, 7, 23, [...repeat([3], 12), 8]),
    tierRow(4, 6, 10, 5, 23, repeat([5], 10)),
  ]);
  assert.deepEqual(d.curves, []);
  assert.equal(d.suppressed, 2, 'tier 3 on turns 3 and 4');
});

test('review M2: a turn of tier 3 minus the curves through it no longer gives the places of one installation', () => {
  const kit = recordsKit({ views: [view, tierups] });
  const pool = bgAuditPool(kit);
  // Two games each. 1-6: 2-4-6, 3rd. 11-16: 3-4-6, 5th. 21-26: 2-3-6, 2nd, and tier 3 on turn 3 without tier 4, 7th.
  // 31-36: tier 3 on turn 5 without tier 4, 6th, and 2-5-6, 4th. Installation 9: tier 3 on turn 4 without tier 4, 8th.
  // Tier 3 on turn 4 is 26 games of 13 installations; the curves 2-4-6 and 3-4-6 through it were 12 games of 6
  // installations each, so the row minus them was installation 9's two 8th places. Tier 4 on turn 6 holds games of three
  // turns of tier 3, so the tier rows alone give no such difference.
  const add = (from, to, tierups, placement) => {
    for (let n = from; n <= to; n++) pool.add(n, ...[placement, placement].map(p => battlegrounds({ tierups, placement: p })));
  };
  add(1, 6, [[2, 2], [4, 3], [6, 4]], 3);
  add(11, 16, [[3, 2], [4, 3], [6, 4]], 5);
  add(21, 26, [[2, 2], [3, 3], [6, 4]], 2);
  add(21, 26, [[2, 2], [3, 3]], 7);
  add(31, 36, [[2, 2], [5, 3]], 6);
  add(31, 36, [[2, 2], [5, 3], [6, 4]], 4);
  add(9, 9, [[2, 2], [4, 3]], 8);
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.equal(d.tiers.find(r => r.tier === 3 && r.turn === 4).games, 26, 'the row the subtraction started from is published');
  assert.equal(d.tiers.find(r => r.tier === 4 && r.turn === 6).games, 48);
  for (const w of kit.answer('bg-curves').windows) {
    for (const mmr of ['all', '0-3999', '4000-5999', '6000-7999', '8000+']) {
      const data = kit.answer('bg-curves', { mode: 'solo', mmr, patch: w.patch, window: w.window }).data;
      assert.deepEqual(data.curves, [], `${w.patch}/${w.window} ${mmr}`);
    }
  }
  const groups = bgPublished(kit, ['bg-curves', 'bg-tierups'], [{ mode: 'solo', mmr: 'all' }]).filter(g => g.places);
  assert.deepEqual(bgAudit(pool, groups), []);
});

test('golden: the worked example as the route answers it, which OwnBgCurvesTests reads', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  assert.deepEqual(kit.answer('bg-curves', { mode: 'solo', mmr: '8000+' }).data, HIDDEN);
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '8000+' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-curves', query) })));
});

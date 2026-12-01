// The view bg-trinkets (TASK-2026-11-26-pro-collection D1, AC16; metric bg.trinket.records): Battlegrounds trinkets
// from game records by mode and MMR range. Every expectation is worked out by hand in the comments.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-trinkets.mjs';
import * as heroes from '../node/records/views/bg-heroes.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const T = n => `BG30_MagicItem_4${String(n).padStart(2, '0')}`;
const EIGHT = [1, 2, 3, 4, 5, 6, 7, 8].map(T);
const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };

/**
 * The worked example, solo: ten installations, four games each. 1: offered T1-T8 (install 1 also T9, installs 1-5 also
 * T10; install 2 lists T3 twice), picked T1 and T5, place 2. 2: offered T1-T8 (installs 1-5: T2 lost from the list of
 * offers, still among the picks), picked T2 and T5, place 6 (installs 6-10: 8). 3: an empty list of trinkets. 4: no
 * trinkets at all.
 */
function soloGames(kit) {
  for (let n = 1; n <= 10; n++) {
    const extra = [...(n === 1 ? [T(9)] : []), ...(n <= 5 ? [T(10)] : []), ...(n === 2 ? [T(3)] : [])];
    kit.add(n,
      battlegrounds({ trinkets: { o: [...EIGHT, ...extra], p: [T(1), T(5)] }, placement: 2 }),
      battlegrounds({ trinkets: { o: n <= 5 ? EIGHT.filter(t => t !== T(2)) : EIGHT, p: [T(2), T(5)] }, placement: n <= 5 ? 6 : 8 }),
      battlegrounds({ trinkets: { o: [], p: [] }, placement: 1 }),
      battlegrounds({ placement: 1 }));
  }
}

test('AC16: a trinket\'s pick share counts the games that offered it, its places the games that picked it', () => {
  const kit = recordsKit({ views: [view] });
  soloGames(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-trinkets', { mode: 'solo' }).data;
  // The slice is every game, 40 of 10 installations; games 3 and 4 had no trinket and count in the totals only. T9,
  // offered once by one installation, is not listed and counts in suppressed.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [40, 10, 'ok', 1]);
  const row = n => d.rows.find(r => r.trinket === T(n));

  // T1: offered in 20 games, picked in game 1 (10), always 2nd: the mean has no spread and is rankable; top 4: 10 of 10.
  assert.deepEqual(row(1), { trinket: T(1), offered: 20, pick: rateByHand(10, 20), placement: placementByHand(repeat([2], 10)), top: rateByHand(10, 10), quality: 'ok' });
  assert.equal(row(1).placement.rankable, true);
  // T2: picked in game 2 (10); the five games whose list lost it still offered it, so 10 of 20, not 10 of 15. Places 6
  // ×5 and 8 ×5: mean 7, never in the top 4.
  assert.deepEqual(row(2), { trinket: T(2), offered: 20, pick: rateByHand(10, 20), placement: placementByHand(repeat([6, 8], 5)), top: rateByHand(0, 10), quality: 'ok' });
  assert.deepEqual([row(2).placement.mean, row(2).placement.low, row(2).placement.high], [7, 6.347, 7.653]);
  // T5: picked in both games, 20 of 20; places 2 ×10, 6 ×5, 8 ×5 (mean 90/20 = 4.5); top 4: 10 of 20.
  assert.deepEqual(row(5), {
    trinket: T(5), offered: 20, pick: rateByHand(20, 20), placement: placementByHand([...repeat([2], 10), ...repeat([6, 8], 5)]), top: rateByHand(10, 20), quality: 'ok',
  });
  assert.equal(row(5).placement.mean, 4.5);
  // Never picked: no place. T3 was listed twice in one game and is offered in 20 games, not 21.
  for (const n of [3, 4, 6, 7, 8]) {
    assert.deepEqual(row(n), { trinket: T(n), offered: 20, pick: rateByHand(0, 20), placement: null, top: null, quality: 'small_sample' }, `T${n}`);
  }
  // T10: five games of five installations, listed with its counts and no value.
  assert.deepEqual(row(10), { trinket: T(10), offered: 5, pick: { num: 0, den: 5, value: null, low: null, high: null, rankable: false }, placement: null, top: null, quality: 'small_sample' });
  // A trinket row names no installations (contract K5).
  assert.equal(d.rows.some(r => 'installs' in r), false);
  // T1 by its rankable place, then by offered and id.
  assert.deepEqual(d.rows.map(r => r.trinket), [1, 2, 3, 4, 5, 6, 7, 8, 10].map(T));
});

test('in Duos the top is the top 2, and a record placed above 4 counts nowhere', () => {
  const kit = recordsKit({ views: [view] });
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ...[1, 3].map(placement => battlegrounds({ trinkets: { o: [T(1), T(2)], p: [T(1)] }, placement }, { mode: 'duos' })));
  }
  kit.add(6, battlegrounds({ trinkets: { o: [T(1), T(2)], p: [T(1)] }, placement: 5 }, { mode: 'duos' }));
  kit.refresh();
  const d = kit.answer('bg-trinkets', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5]);
  // T1's places 1 ×5 and 3 ×5 of four; top 2: 5 of 10.
  assert.deepEqual(d.rows.find(r => r.trinket === T(1)), {
    trinket: T(1), offered: 10, pick: rateByHand(10, 10), placement: placementByHand(repeat([1, 3], 5), 4), top: rateByHand(5, 10), quality: 'ok',
  });
});

test('nesting: a trinket row is inside its slice, and its picks nest by MMR range as the row does', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5 at 6000: two games offered T1 and T2, T1 picked, places 1 and 2. Install 6 without a rating: two
  // games offered T2 and T3, T2 picked, places 8 and 8.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 2].map(placement => battlegrounds({ trinkets: { o: [T(1), T(2)], p: [T(1)] }, placement, mmr: 6000 })));
  kit.add(6, ...[8, 8].map(placement => battlegrounds({ trinkets: { o: [T(2), T(3)], p: [T(2)] }, placement })));
  kit.refresh();
  // all: 12 games of 6 installations. T1's row is 10 of 5: all minus it is install 6's 2 games, so T1 is hidden in all.
  // In 6000-7999 the slice is T1's games: T1 is listed there, and all − 6000-7999 is a slice of 2 games of one
  // installation, so the range is hidden instead.
  const all = kit.answer('bg-trinkets', { mode: 'solo' }).data;
  assert.deepEqual([all.games, all.suppressed, all.rows.map(r => r.trinket)], [12, 2, [T(2)]]);
  assert.deepEqual(kit.answer('bg-trinkets', { mode: 'solo', mmr: '6000-7999' }).data, HIDDEN);
});

test('a trinket\'s picks are inside the slice: picked in every game but one installation\'s, they go', () => {
  const kit = recordsKit({ views: [view, tierups] });
  const pool = bgAuditPool(kit);
  // Every game offers T1 and T2 and reaches tier 3. Installs 1-10 pick T1 twice (places 1, 4); install 11 picks T2
  // twice (8, 8).
  const to3 = [[2, 2], [4, 3]];
  for (let n = 1; n <= 10; n++) pool.add(n, ...[1, 4].map(placement => battlegrounds({ trinkets: { o: [T(1), T(2)], p: [T(1)] }, placement, tierups: to3 })));
  pool.add(11, ...[8, 8].map(placement => battlegrounds({ trinkets: { o: [T(1), T(2)], p: [T(2)] }, placement, tierups: to3 })));
  kit.refresh();
  // The slice and the tier-2 row are the 22 games of 11 installations (place sum 66). T1's picks are 20 of 10: the
  // slice without them is install 11's two games, so they are hidden; else 66 − T1's 50 would be install 11's 16. Both
  // rows are every game and stay, with their shares.
  const d = kit.answer('bg-trinkets', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => [r.trinket, r.offered, r.pick.num, r.placement]), [[T(1), 22, 20, null], [T(2), 22, 2, null]]);
  assert.deepEqual(kit.answer('bg-tierups', { mode: 'solo' }).data.rows.map(r => [r.tier, r.games, r.placement.mean]), [[2, 22, 3], [3, 22, 3]]);
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-trinkets', 'bg-tierups'], [{ mode: 'solo', mmr: 'all' }])), []);
});

test('known limit: the slice\'s places minus every published trinket pick, when each game with trinkets picks as many', {
  todo: 'docs/analytics-metrics.md, bg.trinket.records: a trinket\'s picks overlap and make no line (docs/analytics-records.md, Known limits)',
}, () => {
  const kit = recordsKit({ views: [heroes, view] });
  const pool = bgAuditPool(kit);
  // Installs 1-5 pick H1 and T1, offered alone, twice (places 1, 3), installs 6-10 H2 and T2 (2, 4); install 11 picks
  // H1 twice without trinkets (8, 8).
  for (let n = 1; n <= 10; n++) {
    const [hero, trinket, places] = n <= 5 ? ['TB_BaconShop_HERO_01', T(1), [1, 3]] : ['TB_BaconShop_HERO_02', T(2), [2, 4]];
    pool.add(n, ...places.map(placement => battlegrounds({ offered: [hero], picked: hero, trinkets: { o: [trinket], p: [trinket] }, placement })));
  }
  pool.add(11, ...[8, 8].map(placement => battlegrounds({ offered: ['TB_BaconShop_HERO_01'], picked: 'TB_BaconShop_HERO_01', placement })));
  kit.refresh();
  // Both heroes' picks are published and make the slice, 22 games, place sum 66; both trinkets' rows and picks too (10
  // games of 5 installations each, 12 of 6 short of the slice), one pick a game with trinkets, 50. 66 − 50 is install
  // 11's two games.
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-heroes', 'bg-trinkets'], [{ mode: 'solo', mmr: 'all' }])), []);
});

test('golden: the worked example as the route answers it, which OwnBattlegroundsTests reads', () => {
  const kit = recordsKit({ views: [view] });
  soloGames(kit);
  kit.refresh();
  const queries = [{ mode: 'solo' }, { mode: 'duos' }];
  assert.deepEqual(kit.answer('bg-trinkets', { mode: 'duos' }).data, HIDDEN);
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-trinkets', query) })));
});

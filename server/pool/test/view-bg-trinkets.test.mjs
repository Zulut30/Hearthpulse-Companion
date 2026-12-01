// The view bg-trinkets (TASK-2026-11-26-pro-collection D1, AC16; metric bg.trinket.records): Battlegrounds trinkets
// from game records by mode and MMR range. Every expectation is worked out by hand in the comments.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-trinkets.mjs';
import * as heroes from '../node/records/views/bg-heroes.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, noiseKeys, noisyReads, placeSum, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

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
  // Never picked: no place, and no pick share either, as its num would be the count of picks of no installation (A6
  // round 4: a share's num is its group's own count). T3 was listed twice in one game and is offered in 20 games, not 21.
  for (const n of [3, 4, 6, 7, 8]) {
    assert.deepEqual(row(n), { trinket: T(n), offered: 20, pick: null, placement: null, top: null, quality: 'small_sample' }, `T${n}`);
  }
  // T10: five games of five installations, listed with its offered count; never picked, so no share.
  assert.deepEqual(row(10), { trinket: T(10), offered: 5, pick: null, placement: null, top: null, quality: 'small_sample' });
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
  // rows are every game and stay. Their shares go: T1's picks are hidden, T2's are install 11's (A6 round 4: a share's
  // num is its group's own count; round 2 published 20 and 2, and 22 − 20 was install 11's two games).
  const d = kit.answer('bg-trinkets', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => [r.trinket, r.offered, r.pick, r.placement]), [[T(1), 22, null, null], [T(2), 22, null, null]]);
  assert.deepEqual(kit.answer('bg-tierups', { mode: 'solo' }).data.rows.map(r => [r.tier, r.games, r.placement.mean]), [[2, 22, 3], [3, 22, 3]]);
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-trinkets', 'bg-tierups'], [{ mode: 'solo', mmr: 'all' }])), []);
});

test('known limit: the slice\'s places minus every published trinket pick, when each game with trinkets picks as many', {
  todo: 'docs/analytics-metrics.md, bg.trinket.records: a trinket\'s picks overlap and make no line (docs/analytics-records.md, Known limits)',
}, () => {
  const kit = recordsKit({ views: [heroes, view] });
  const pool = bgAuditPool(kit);
  withoutTrinkets(pool);
  kit.refresh();
  // Both heroes' picks are published and make the slice, 22 games, place sum 66; both trinkets' rows and picks too (10
  // games of 5 installations each, 12 of 6 short of the slice), one pick a game with trinkets, 50. 66 − 50 is install
  // 11's two games.
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-heroes', 'bg-trinkets'], [{ mode: 'solo', mmr: 'all' }])), []);
});

/**
 * The known limit as documented: installs 1-5 pick H1 and T1, offered alone, twice (places 1, 3), installs 6-10 H2 and
 * T2 (2, 4); install 11 picks H1 twice without trinkets (8, 8).
 */
function withoutTrinkets(pool) {
  for (let n = 1; n <= 10; n++) {
    const [hero, trinket, places] = n <= 5 ? ['TB_BaconShop_HERO_01', T(1), [1, 3]] : ['TB_BaconShop_HERO_02', T(2), [2, 4]];
    pool.add(n, ...places.map(placement => battlegrounds({ offered: [hero], picked: hero, trinkets: { o: [trinket], p: [trinket] }, placement })));
  }
  pool.add(11, ...[8, 8].map(placement => battlegrounds({ offered: ['TB_BaconShop_HERO_01'], picked: 'TB_BaconShop_HERO_01', placement })));
}

/**
 * The known limit with a hidden trinket (review round 2, m5): every game is offered T1-T3 and picks one; installs 1-5
 * pick T1 twice (places 1, 3), installs 6-10 T2 (2, 4), install 11 T3 (8, 7); every game picks H1, offered alone.
 */
function hiddenTrinket(pool) {
  const pickOf = n => (n <= 5 ? [T(1), [1, 3]] : n <= 10 ? [T(2), [2, 4]] : [T(3), [8, 7]]);
  for (let n = 1; n <= 11; n++) {
    const [trinket, places] = pickOf(n);
    pool.add(n, ...places.map(placement => battlegrounds({ offered: ['TB_BaconShop_HERO_01'], picked: 'TB_BaconShop_HERO_01', trinkets: { o: [T(1), T(2), T(3)], p: [trinket] }, placement })));
  }
}

test('known limit with a hidden trinket: the slice\'s places minus the published trinkets\' picks are the places of the one hidden', {
  todo: 'docs/analytics-metrics.md, bg.trinket.records: a trinket\'s picks overlap and make no line (review round 2, m5)',
}, () => {
  const kit = recordsKit({ views: [heroes, view] });
  const pool = bgAuditPool(kit);
  hiddenTrinket(pool);
  kit.refresh();
  // T3 is listed (offered in 22 games of 11 installations) with no places and no pick share: its picks are install 11's.
  // But every game picks one trinket, and in the real game it does (a lesser or a greater offer, a pick of its own), so
  // H1's 22 picks minus T1's and T2's 10 each are T3's: install 11's places 8 and 7.
  const t3 = kit.answer('bg-trinkets', { mode: 'solo' }).data.rows.find(r => r.trinket === T(3));
  assert.deepEqual([t3.offered, t3.pick, t3.placement], [22, null, null]);
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-heroes', 'bg-trinkets'], [{ mode: 'solo', mmr: 'all' }])), []);
});

/** The picks with places of H1 and of the trinkets of a slice's answers: {n, places, dist} each, or null. */
function picksWithPlaces(data, trinkets) {
  const h1 = data('bg-heroes').rows.find(r => r.hero === 'TB_BaconShop_HERO_01')?.placement;
  const shown = data('bg-trinkets').rows.filter(r => r.placement?.dist);
  if (!h1?.dist || shown.length !== trinkets) return null;
  const minus = (f, g) => f(h1) - shown.reduce((a, r) => a + g(r.placement), 0);
  return { n: minus(p => p.n, p => p.n), places: Math.round(minus(placeSum, placeSum)), dist: h1.dist.map((c, i) => c - shown.reduce((a, r) => a + r.placement.dist[i], 0)) };
}

test('A6 round 4: under noise both forms of the trinket limit read install 11\'s games only roughly', () => {
  // Without noise the subtraction is exact: install 11's two games, without trinkets (places 8, 8) or with the hidden T3
  // (8 and 7, the count of each place). With it every count, sum and place count takes its own shift: the same
  // subtraction gives other numbers under other keys, and the reader cannot tell which is right. Measured on A6 round 5
  // (handover-D1): one snapshot reads the games off by 1.5 and 1.9 on average (6 and 10 at most), the place sum by 7.4
  // and 6.9 (27 and 32 at most), T3's place counts by 13.9 in all on average (52 at most; 2,000 keys); averaged over 48
  // passes the games stay off by 1.3 and 1.6 (4.4 and 5.2 at most), the place sum by 8.4 and 7.5 (32 and 26 at most;
  // 400 keys).
  const forms = [
    { build: withoutTrinkets, truth: { n: 2, places: 16 } },
    { build: hiddenTrinket, truth: { n: 2, places: 15, dist: [0, 0, 0, 0, 0, 0, 1, 1] } },
  ];
  for (const { build, truth } of forms) {
    const fill = kit => build({ add: (n, ...g) => kit.add(n, ...g) });
    // The documented form subtracts both heroes' picks: H2 adds its own.
    const read = data => {
      const x = picksWithPlaces(data, 2);
      if (x === null || truth.dist) return x;
      const h2 = data('bg-heroes').rows.find(r => r.hero === 'TB_BaconShop_HERO_02')?.placement;
      return h2?.dist ? { n: x.n + h2.n, places: Math.round(x.places + placeSum(h2)) } : null;
    };
    const [exact] = noisyReads([heroes, view], [null], fill, read);
    assert.deepEqual(truth.dist ? exact : { n: exact.n, places: exact.places }, truth);
    const reads = noisyReads([heroes, view], noiseKeys(), fill, read);
    assert.equal(reads.includes(null), false);
    assert.ok(new Set(reads.map(v => v.n)).size > 1 && new Set(reads.map(v => v.places)).size > 1, JSON.stringify(reads));
    if (truth.dist) assert.ok(reads.some(v => v.dist.join() !== truth.dist.join()));
  }
});

test('A6 round 4: a trinket\'s pick share counts its own picks, the number its places and top count', () => {
  // Under noise the share's num is the picks' published count, the n of their places and the den of their top: a num
  // counted as games of the trinket's row took the row's shift, a second reading of the picks (round 2).
  for (const key of noiseKeys(8)) {
    const kit = recordsKit({ views: [view], noise: key });
    soloGames(kit);
    kit.refresh();
    for (const row of kit.answer('bg-trinkets', { mode: 'solo' }).data.rows.filter(r => r.placement)) {
      assert.deepEqual([row.placement.n, row.top.den], [row.pick.num, row.pick.num], `${key.slice(0, 2)} ${row.trinket}`);
    }
    kit.close();
  }
});

test('golden: the worked example as the route answers it, which OwnBattlegroundsTests reads', () => {
  const kit = recordsKit({ views: [view] });
  soloGames(kit);
  kit.refresh();
  const queries = [{ mode: 'solo' }, { mode: 'duos' }];
  assert.deepEqual(kit.answer('bg-trinkets', { mode: 'duos' }).data, HIDDEN);
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-trinkets', query) })));
});

// The view bg-curves (metric bg.curve.records, rules bg-rec-curve-2): the turns of tiers 2, 3 and 4 as one curve, how
// often each is played among the games that reached tier 4 and how they ended, by mode and MMR range. Every expectation
// is worked out by hand; the disclosure tests audit it together with bg-tierups, whose rows of tiers 5-7 cut across the
// curves (review M2 of C2).
import assert from 'node:assert/strict';
import test from 'node:test';
import { loadModules } from '../node/records/loader.mjs';
import * as view from '../node/records/views/bg-curves.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, curveByHand, golden, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, curves: [] };
const SOLO = [{ mode: 'solo', mmr: 'all' }];

/** A curve row by hand: its games and installations, its share of `of` games, its places (8 solo, 4 Duos). */
function row(curve, installs, of, places, last = 8) {
  const games = places.length;
  const top = places.filter(p => p <= last / 2).length;
  const first = places.filter(p => p === 1).length;
  return { curve, games, installs, share: rateByHand(games, of), placement: placementByHand(places, last),
    top: rateByHand(top, games), first: rateByHand(first, games), quality: 'ok' };
}

// Lists of tier-ups: A is 2-3-5, B 2-4-6, C 3-4-6; `5` goes on to tier 5 on turn 7 or 8.
const A = [[2, 2], [3, 3], [5, 4]];
const A5 = [...A, [7, 5]];
const B = [[2, 2], [4, 3], [6, 4]];
const B5 = [...B, [8, 5]];
const C = [[3, 2], [4, 3], [6, 4]];
const C5 = [...C, [8, 5]];

/**
 * The worked example, solo: installations 1-10, five games each: A to tier 5 (2nd), A stopping at 4 (4th), B stopping
 * at 4 (6th), B to tier 5 (3rd) and one that never left tier 1 (8th); installations 1-5 also one back from a reconnect
 * ([[10, 5]], 4th). The last two count in the slice's totals only. Duos: installations 1-5, A twice at places 1 and 4,
 * and a sixth installation's A placed 5.
 */
function games(kit) {
  for (let n = 1; n <= 10; n++) {
    kit.add(n, battlegrounds({ tierups: A5, placement: 2 }), battlegrounds({ tierups: A, placement: 4 }),
      battlegrounds({ tierups: B, placement: 6 }), battlegrounds({ tierups: B5, placement: 3 }), battlegrounds({ tierups: [], placement: 8 }));
  }
  for (let n = 1; n <= 5; n++) kit.add(n, battlegrounds({ tierups: [[10, 5]], placement: 4 }));
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 4].map(placement => battlegrounds({ tierups: A, placement }, { mode: 'duos' })));
  kit.add(6, battlegrounds({ tierups: A, placement: 5 }, { mode: 'duos' }));
}

test('the curve is the turns of tiers 2, 3 and 4, late turns joined', () => {
  assert.equal(view.curveOf([2, 5, 7]), '2-5-7');
  assert.equal(view.curveOf([0, 3, 5, 7, 9]), '0-3-5', 'the tiers past 4 are not in the curve');
  assert.equal(view.curveOf([4, 7, 9]), '4+-7+-9+');
  assert.equal(view.curveOf([3, 6, 12]), '3-6-9+');
  for (const list of [A, A5, [[0, 2], [7, 3], [11, 4]], [[5, 2], [6, 3], [8, 4], [9, 5], [10, 6], [11, 7]]]) {
    assert.equal(view.curveOf(list.map(step => step[0])), curveByHand(list), JSON.stringify(list));
  }
});

test('each curve with its share of the games that reached tier 4, its places, top 4 and firsts', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  // The slice is every game, 55 of 10 installations; the 40 that reached tier 4 with a whole list are in curves.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [55, 10, 'ok', 0]);
  // Same games, so by name: 2-3-5 (2nd and 4th: top 4 all, no first) before 2-4-6 (6th and 3rd: top 4 half).
  assert.deepEqual(d.curves, [row('2-3-5', 10, 40, repeat([2, 4], 10)), row('2-4-6', 10, 40, repeat([6, 3], 10))]);
  assert.deepEqual(d.curves[0].share, { num: 20, den: 40, value: 0.5, low: 0.352, high: 0.648, rankable: false });
  assert.deepEqual(d.curves[1].top, { num: 10, den: 20, value: 0.5, low: 0.299, high: 0.701, rankable: false });
});

test('in Duos the places are 1 to 4, top is the top 2, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5], 'the game placed 5 counts nowhere');
  assert.deepEqual(d.curves, [row('2-3-5', 5, 10, repeat([1, 4], 5), 4)]);
});

test('lists to tier 7 and late turns count; a skipped tier, a reconnect or tier 3 at most count in the totals only', () => {
  const kit = recordsKit({ views: [view] });
  // Installations 1-5, two games each through tier 7 (turns 1, 4, 9, 10, 11, 12), 1st. Installations 6-10: once a list
  // without tier 3 ([[2, 2], [5, 4]]), once one after a reconnect at tier 3 ([[6, 3], [8, 4]]), once to tier 3, all 7th.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 1].map(placement => battlegrounds({ tierups: [[1, 2], [4, 3], [9, 4], [10, 5], [11, 6], [12, 7]], placement })));
  for (let n = 6; n <= 10; n++) {
    kit.add(n, ...[[[2, 2], [5, 4]], [[6, 3], [8, 4]], [[2, 2], [4, 3]]].map(tierups => battlegrounds({ tierups, placement: 7 })));
  }
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs, d.suppressed], [25, 10, 0]);
  assert.deepEqual(d.curves, [row('1-4-9+', 5, 10, repeat([1], 10))]);
});

test('a curve under 5 installations counts in suppressed, and the rest it leaves hides one more', () => {
  const kit = recordsKit({ views: [view] });
  // 1-6: A twice, 3rd; 8-12: B twice, 5th; 7: C once, 8th. A and B minus the games that reached tier 4 would be C's one
  // game, so the smaller of them (B) goes with it.
  for (let n = 1; n <= 6; n++) kit.add(n, ...[3, 3].map(placement => battlegrounds({ tierups: A, placement })));
  for (let n = 8; n <= 12; n++) kit.add(n, ...[5, 5].map(placement => battlegrounds({ tierups: B, placement })));
  kit.add(7, battlegrounds({ tierups: C, placement: 8 }));
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.deepEqual(d.curves, [row('2-3-5', 6, 23, repeat([3], 12))]);
  assert.equal(d.suppressed, 2, 'B and C');
});

/** Two games each of installations from..to with this list of tier-ups and place. */
const adder = pool => (from, to, tierups, placement) => {
  for (let n = from; n <= to; n++) pool.add(n, ...[placement, placement].map(p => battlegrounds({ tierups, placement: p })));
};

/**
 * Review M2, with curves (round 5): every game that went on to tier 5 came through A. 1-6: A to tier 5, 2nd; 9: A
 * stopping at 4, 8th; 11-16: B stopping at 4, 5th. bg-tierups publishes tier 4 (26 games), tier 5 (12) and their
 * difference (14 of 7 installations); A (14 of 7) minus tier 5 is installation 9's two games.
 */
function oneThroughA(pool) {
  const add = adder(pool);
  add(1, 6, A5, 2);
  add(9, 9, A, 8);
  add(11, 16, B, 5);
}

/**
 * The same with two curves: tier 5 came through A and B, each over the thresholds, and A + B minus tier 5 is the two
 * games each of installations 5 and 15 (C, 21-26, keeps tier 4 minus tier 5 over them).
 */
function twoThroughAAndB(pool) {
  const add = adder(pool);
  add(1, 4, A5, 2);
  add(5, 5, A, 8);
  add(11, 14, B5, 3);
  add(15, 15, B, 7);
  add(21, 26, C, 5);
}

/** The groups a curve over the thresholds would be, every one published: the view without its table check. */
const naive = pool => {
  const curves = new Map();
  for (const r of pool.records) {
    const curve = curveByHand(r.bg.tierups);
    if (curve !== null) (curves.get(curve) ?? curves.set(curve, new Set()).get(curve)).add(r.iid);
  }
  return [...curves].filter(([, installs]) => installs.size >= 5)
    .map(([curve]) => ({ name: `naive curve ${curve}`, places: true, has: r => r.mode === 'solo' && curveByHand(r.bg.tierups) === curve }));
};

for (const [name, scene, found] of [['one curve', oneThroughA, [[1, 2]]], ['two curves', twoThroughAAndB, [[2, 4]]]]) {
  test(`review M2, ${name}: a curve minus bg-tierups' tier 5 gives one installation's places unless the table check hides it`, () => {
    const kit = recordsKit({ views: [view, tierups] });
    const pool = bgAuditPool(kit);
    scene(pool);
    kit.refresh();
    const tiers = bgPublished(kit, ['bg-tierups'], SOLO).filter(g => g.places);
    assert.ok(tiers.some(g => g.name.endsWith('tier 5')), 'bg-tierups publishes tier 5');
    // Without the table check: the subtraction gives the set.
    const leak = bgAudit(pool, [...tiers, ...naive(pool)]);
    assert.deepEqual(leak.map(f => [f.installs, f.records]).slice(0, 1), found, JSON.stringify(leak));
    // With it: no curve, nothing to subtract, and bg-tierups as it was.
    const d = kit.answer('bg-curves', { mode: 'solo' }).data;
    assert.deepEqual(d.curves, []);
    assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-curves', 'bg-tierups'], SOLO).filter(g => g.places)), []);
  });
}

/**
 * Review M1 of bg-rec-curve-2: bg-tierups hides row 5 (row 4 minus it is installation 31's two games) and shows row 6, so
 * a reader has the games that stopped at tier 4 or 5 as one column. 1-8: C to tier 5, 12 games, 3rd; 11-22: B to tier
 * 6, 2nd; 31: A stopping at 4 twice, 8th; 32-33: A to tier 6, 4th; 41-50: no list, 5th. With C published, row 4 minus
 * row 6 minus C is installation 31's games: C lies in the merged column alone.
 */
function rowFiveHidden(pool) {
  const one = (from, to, tierups, placement) => { for (let n = from; n <= to; n++) pool.add(n, battlegrounds({ tierups, placement })); };
  one(1, 4, C5, 3);
  one(1, 8, C5, 3);
  one(11, 22, [...B5, [9, 6]], 2);
  adder(pool)(31, 31, A, 8);
  one(32, 33, [...A5, [8, 6]], 4);
  one(41, 50, [], 5);
}

test('review M1: a curve inside the column of a hidden tier row does not split it again', () => {
  const kit = recordsKit({ views: [view, tierups] });
  const pool = bgAuditPool(kit);
  rowFiveHidden(pool);
  kit.refresh();
  const rows = kit.answer('bg-tierups', { mode: 'solo' }).data.rows;
  assert.deepEqual(rows.map(r => [r.tier, r.games]), [[2, 28], [3, 28], [4, 28], [6, 14]], 'bg-tierups hides row 5 only');
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-curves', 'bg-tierups'], SOLO).filter(g => g.places)), []);
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.deepEqual([d.curves, d.suppressed], [[], 3]);
});

/** A seeded generator (mulberry32): the same pools on every run. */
function random(seed) {
  let a = seed;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const RANGES = ['all', '0-3999', '6000-7999'].map(mmr => ({ mode: 'solo', mmr }));
/** A whole list `list` to tier 4 that goes on to tier `top` (4 to 7) on turns 8, 9 and 10. */
const onTo = (list, top) => [...list, ...[[8, 5], [9, 6], [10, 7]].slice(0, top - 4)];

test('random pools: no combination of curves and tier rows in a range is the places of fewer than 5 installations', () => {
  // 15 to 44 installations, each with no rating, 3500 or 6000 and 1 to 3 games of one curve (A, B, C or D, the last
  // 3-5-7, each drawn 10 %, 30 % or 100 % as often); a curve stops at tier 4, 5, 6 or 7 by weights drawn per pool (0,
  // 10 % or 100 %, half of them 0), so a row of tiers 5-7 is often hidden under a shown one (review M1) and a curve
  // lies in one column or across them; 10 % of the games stop at tier 3. Strict audit (records-audit.mjs: the reader
  // knows which cells are empty) of each range apart: combinations across ranges are past these rules (the metric's
  // "Known limits"). With the columns taken from the rows' installations only (600f6e29), 7 of these 1000 pools give
  // a set.
  const curves = [A, B, C, [[3, 2], [5, 3], [7, 4]]];
  const failed = [];
  let published = 0;
  let middle = 0;
  for (let seed = 1; seed <= 1000; seed++) {
    const next = random(seed);
    const pick = list => list[Math.floor(next() * list.length)];
    const kit = recordsKit({ views: [view, tierups] });
    const pool = bgAuditPool(kit);
    const popular = curves.map(() => pick([0.1, 0.3, 1]));
    const weights = curves.map(() => {
      const w = [0, 1, 2, 3].map(() => pick([0, 0, 0.1, 1]));
      return w.some(x => x > 0) ? w : [1, 0, 0, 0];
    });
    const draw = w => {
      let i = 0;
      for (let x = next() * w.reduce((a, b) => a + b); x >= w[i] && i < w.length - 1; i++) x -= w[i];
      return i;
    };
    const installs = 15 + Math.floor(next() * 30);
    for (let n = 1; n <= installs; n++) {
      const c = draw(popular);
      const mmr = pick([undefined, 3500, 6000]);
      for (let g = 1 + Math.floor(next() * 3); g > 0; g--) {
        const top = 4 + draw(weights[c]);
        const tierups = next() < 0.1 ? [[2, 2], [4, 3]] : onTo(curves[c], top);
        pool.add(n, battlegrounds({ tierups, placement: 1 + Math.floor(next() * 8), mmr }));
      }
    }
    kit.refresh();
    for (const q of RANGES) {
      published += kit.answer('bg-curves', q).data.curves.length;
      const tiers = kit.answer('bg-tierups', q).data.rows.map(r => r.tier);
      if ([5, 6].some(t => !tiers.includes(t) && tiers.some(u => u > t))) middle++;
      const found = bgAudit(pool, bgPublished(kit, ['bg-curves', 'bg-tierups'], [q]).filter(g => g.places));
      if (found.length > 0) failed.push(`seed ${seed} ${q.mmr}: ${JSON.stringify(found[0])}`);
    }
    kit.close();
  }
  assert.deepEqual(failed, []);
  assert.ok(published >= 150, `curves published in the pools: ${published}`);
  assert.ok(middle >= 400, `ranges with a hidden row of tier 5 or 6 under a shown one: ${middle}`);
});

test('review m3: the table check after the nesting check sees a row the check hid through the all-to-ranges line', () => {
  // The pool of seed 759 in review round 2: 3 curves over the ranges 3500 and 6000. The nesting check hides row 7 of
  // 6000-7999 through the line from "all", which the prediction before it misses; without the second table check in
  // finish, the curves and rows of the three ranges give 6 games of 4 installations.
  const curves = [A, B, C];
  const next = random(759);
  const pick = list => list[Math.floor(next() * list.length)];
  const weights = curves.map(() => {
    const w = [0, 1, 2, 3].map(() => pick([0, 0, 0.1, 1]));
    return w.some(x => x > 0) ? w : [1, 0, 0, 0];
  });
  const draw = w => {
    let i = 0;
    for (let x = next() * w.reduce((a, b) => a + b); x >= w[i] && i < w.length - 1; i++) x -= w[i];
    return i;
  };
  const kit = recordsKit({ views: [view, tierups] });
  const pool = bgAuditPool(kit);
  const installs = 25 + Math.floor(next() * 40);
  for (let n = 1; n <= installs; n++) {
    const c = Math.floor(next() * curves.length);
    const mmr = pick([3500, 6000]);
    for (let g = 1 + Math.floor(next() * 3); g > 0; g--) {
      const tierups = next() < 0.1 ? [[2, 2], [4, 3]] : onTo(curves[c], 4 + draw(weights[c]));
      pool.add(n, battlegrounds({ tierups, placement: 1 + Math.floor(next() * 8), mmr }));
    }
  }
  kit.refresh();
  const high = kit.answer('bg-tierups', RANGES[2]).data.rows.map(r => r.tier);
  assert.ok(!high.includes(7), `the pool still hides row 7 of 6000-7999: ${high}`);
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-curves', 'bg-tierups'], RANGES).filter(g => g.places)), []);
  kit.close();
});

test('the check hides the games that reached tier 4: no curve, as curves and tier 5 would add up to them', () => {
  // 1-6: A twice, 4th; 11-15: B to tier 5 twice, 2nd; 9: one game stopping at tier 3, 6th. bg-tierups hides tier 4
  // (tier 3 minus it is installation 9's game); with A published, tier 3 minus A minus tier 5 would be that game again.
  const kit = recordsKit({ views: [view, tierups] });
  const pool = bgAuditPool(kit);
  adder(pool)(1, 6, A, 4);
  adder(pool)(11, 15, B5, 2);
  pool.add(9, battlegrounds({ tierups: [[2, 2], [3, 3]], placement: 6 }));
  kit.refresh();
  assert.ok(!kit.answer('bg-tierups', { mode: 'solo' }).data.rows.some(r => r.tier === 4), 'bg-tierups hides tier 4');
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.deepEqual([d.curves, d.suppressed], [[], 2]);
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-curves', 'bg-tierups'], SOLO).filter(g => g.places)), []);
});

test('a curve keeps its row when its one game at tier 5 cannot be told apart', () => {
  // The worked example's A and B (both at tiers 4 and 5) and C (11-16, twice, 5th) of which one game (17) went on to
  // tier 5: the table has two full rows, so no subtraction isolates C's game at tier 5.
  const kit = recordsKit({ views: [view, tierups] });
  const pool = bgAuditPool(kit);
  for (let n = 1; n <= 10; n++) {
    pool.add(n, battlegrounds({ tierups: A5, placement: 2 }), battlegrounds({ tierups: A, placement: 4 }),
      battlegrounds({ tierups: B, placement: 6 }), battlegrounds({ tierups: B5, placement: 3 }));
  }
  adder(pool)(11, 16, C, 5);
  pool.add(17, battlegrounds({ tierups: C5, placement: 1 }));
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.deepEqual(d.curves.map(r => [r.curve, r.games]), [['2-3-5', 20], ['2-4-6', 20], ['3-4-6', 13]]);
  assert.deepEqual(d.curves[2], row('3-4-6', 7, 53, [...repeat([5], 12), 1]));
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-curves', 'bg-tierups'], SOLO).filter(g => g.places)), []);
});

test('the table check: a dense table keeps every curve, a cell only a subtraction gives hides its curve', () => {
  const thresholds = { minInstalls: 5, minGames: 10 };
  const cell = (from, to, n = 2) => ({ games: (to - from + 1) * n, installs: new Map(Array.from({ length: to - from + 1 }, (_, i) => [from + i, n])) });
  const none = { games: 0, installs: new Map() };
  const curve = (name, cells) => {
    const installs = new Map();
    let games = 0;
    for (const c of cells) for (const [iid, n] of c.installs) { installs.set(iid, (installs.get(iid) ?? 0) + n); games += n; }
    return { curve: name, games, installs, levels: cells };
  };
  const sum = curves => curves[0].levels.map((_, l) => {
    const installs = new Map();
    for (const c of curves) for (const [iid, n] of c.levels[l].installs) installs.set(iid, (installs.get(iid) ?? 0) + n);
    return { games: curves.reduce((t, c) => t + c.levels[l].games, 0), installs };
  });
  // a and b at levels 4 and 5 over the thresholds, c with one game at 6: every row is full, nothing isolates c's game.
  const a = curve('a', [cell(1, 10), cell(11, 20), none, none]);
  const b = curve('b', [cell(21, 30), cell(31, 40), cell(41, 41, 1), none]);
  const c = curve('c', [cell(51, 60), cell(61, 70), cell(71, 71, 1), none]);
  assert.deepEqual(view.auditCurves({ levels: sum([a, b, c]) }, [a, b, c], thresholds), [a, b, c]);
  // d: level 4 only; e: level 5 only, plus one installation at level 4 that is the only other game there. Level 4 is
  // d's and that game, so level 4 minus d gives it: e, the curve of that cell, goes; then d with it.
  const d = curve('d', [cell(1, 10), none, none, none]);
  const e = curve('e', [cell(11, 11), cell(21, 30), none, none]);
  assert.deepEqual(view.auditCurves({ levels: sum([d, e]) }, [d, e], thresholds), []);
});

const MMRS = ['all', '0-3999', '4000-5999', '6000-7999', '8000+'];

test('the pool loads bg-curves under bg-rec-curve-2 and answers it in every window and range', async () => {
  for (const catalog of [undefined, null]) {
    const loaded = await loadModules({ catalog, log: () => {} });
    assert.deepEqual(loaded.rejected, [], `catalog ${catalog}`);
    assert.equal(loaded.views.find(v => v.key === 'bg-curves')?.rules, 'bg-rec-curve-2', `catalog ${catalog}`);
  }
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  for (const w of kit.answer('bg-curves', { mode: 'solo' }).windows) {
    for (const mode of ['solo', 'duos']) {
      for (const mmr of MMRS) {
        const reply = kit.request('bg-curves', { mode, mmr, patch: w.patch, window: w.window });
        assert.equal(reply.status, 200, `${w.patch}/${w.window} ${mode}/${mmr}`);
      }
    }
  }
});

test('golden: the worked example as the route answers it, which OwnBgCurvesTests reads', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  assert.deepEqual(kit.answer('bg-curves', { mode: 'solo', mmr: '8000+' }).data, HIDDEN);
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '8000+' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-curves', query) })));
});

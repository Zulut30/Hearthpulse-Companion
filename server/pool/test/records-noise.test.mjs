// The noise on published counts (TASK-2026-11-26-pro-collection A6, owner 2026-12-01: "правило 2×2 + шум"; round 5:
// the hybrid shift, review M4; docs/analytics-records.md, "Noise"): each count moves by a steady shift, picked by
// where its group is published and the count's name, plus a cell shift, picked by the group's records and the count's
// value. Reading the route again and again averages the cell shift away, never the steady one. Every decision
// (thresholds, sides of a bound, rankable) reads the true counts, and a published count never contradicts it.
import assert from 'node:assert/strict';
import test from 'node:test';
import { Group, Moments, NOISE, createStats } from '../node/records/stats.mjs';
import { NOISE_ROW } from '../node/records/index.mjs';
import { checkView } from '../node/records/loader.mjs';
import { checkPatches } from '../node/records/periods.mjs';
import { installations, steadyNumbers } from './records-audit.mjs';
import { NOISE_KEY, TODAY, ranked, recordsKit, winrateView } from './records-kit.mjs';

/** A seeded generator (mulberry32): the same groups on every run. */
function random(seed) {
  let a = seed;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** A group of {installation: records}, filled outside a pass (as views that fill their groups after the scan do). */
function group(perInstall, coords = {}, floor = 0) {
  const g = new Group(coords, floor);
  for (const [iid, n] of Object.entries(perInstall)) g.add(iid, n);
  return g;
}

/** `count` groups of 5 to 14 installations with `low` to `high` records each, all different, each its own coordinates. */
function groups(seed, count, low = 2, high = 5) {
  const next = random(seed);
  return Array.from({ length: count }, (_, k) => {
    const per = {};
    const installs = 5 + Math.floor(next() * 10);
    for (let i = 0; i < installs; i++) per[`g${k}i${Math.floor(next() * 1e6)}`] = low + Math.floor(next() * (high - low + 1));
    return group(per, { cls: `C${seed}x${k}` });
  });
}
/** A key of the noise for trial k. */
const keyOf = (k, pad = '0') => `${k.toString(16)}`.padStart(64, pad);
/** The total shift's weights out of 81: the steady part's and the cell part's tables, both −2…+2 weighted 1, 2, 3, 2, 1. */
const BOTH = new Map([[-4, 1], [-3, 4], [-2, 10], [-1, 16], [0, 19], [1, 16], [2, 10], [3, 4], [4, 1]]);

test('a count moves by a steady and a cell shift, each −2 to +2 weighted 1, 2, 3, 2, 1: −4 to +4 in all, mean 0', () => {
  assert.deepEqual([NOISE.steady.shifts, NOISE.steady.weights, NOISE.cell.shifts, NOISE.cell.weights],
    [[-2, -1, 0, 1, 2], [1, 2, 3, 2, 1], [-2, -1, 0, 1, 2], [1, 2, 3, 2, 1]]);
  const s = createStats({ noise: NOISE_KEY });
  const seen = new Map([...BOTH.keys()].map(x => [x, 0]));
  let sum = 0;
  // 2,000 groups of 15 games or more and at most 14 installations: no shift meets a bound.
  for (const g of groups(1, 2000, 3, 5)) {
    const shift = s.count(g) - g.games;
    assert.ok(seen.has(shift), `shift ${shift}`);
    seen.set(shift, seen.get(shift) + 1);
    sum += shift;
  }
  for (const [x, w] of BOTH) assert.ok(Math.abs(seen.get(x) / 2000 - w / 81) < 0.035, `shift ${x}: ${seen.get(x) / 2000}`);
  assert.ok(Math.abs(sum / 2000) < 0.15, `mean ${sum / 2000}`);
});

test('the same records in the same place give the same number in every pass; other records with as many games move by the cell part', () => {
  const a = createStats({ noise: NOISE_KEY });
  const b = createStats({ noise: NOISE_KEY });
  const list = groups(2, 500, 2, 4);
  let same = 0;
  for (const g of list) {
    // The same records and coordinates, counted by another pass: the same number.
    assert.equal(b.count(group(Object.fromEntries(g.installs), g.coords)), a.count(g));
    // One record moved from one installation to another: as many games, other records, the same place.
    const [[first, n], [second, m]] = g.installs;
    const moved = group({ ...Object.fromEntries(g.installs), [first]: n - 1, [second]: m + 1 }, g.coords);
    if (a.count(moved) === a.count(g)) same++;
  }
  // The steady shifts are equal, the cell shifts independent: they agree by chance (1 + 4 + 9 + 4 + 1) / 81 = 0.23.
  assert.ok(same / 500 > 0.15 && same / 500 < 0.32, `same ${same / 500}`);
});

test('review M4: the steady shift holds while the records change, so a group read in every pass averages to the truth plus it', () => {
  // A group that takes one more record before each of 120 passes: its cell shift is drawn again every pass, its steady
  // shift never. The mean of (published − true) is the steady shift, a whole number of −2 to +2, and it is not 0 in
  // about two groups of three (round 4 read every such group exactly).
  let off = 0;
  let loose = 0;
  for (let k = 0; k < 150; k++) {
    let error = 0;
    const per = Object.fromEntries(Array.from({ length: 5 }, (_, i) => [`m${k}i${i}`, 6]));
    for (let p = 1; p <= 120; p++) {
      per[`m${k}i${p % 5}`]++;
      const g = group(per, { cls: `M${k}` });
      error += createStats({ noise: NOISE_KEY }).count(g) - g.games;
    }
    const mean = error / 120;
    assert.ok(Math.abs(Math.round(mean)) <= 2, `group ${k}: ${mean}`);
    // The cell shifts' mean of 120 draws: σ 0.1, so the mean sits on its whole number but in a few groups.
    if (Math.abs(mean - Math.round(mean)) > 0.3) loose++;
    if (Math.round(mean) !== 0) off++;
  }
  assert.ok(loose <= 6, `groups whose mean is not near a whole number: ${loose}`);
  assert.ok(off > 150 * 0.5 && off < 150 * 0.82, `groups still off after 120 passes: ${off} of 150`);
});

test('review M4, the probe as a test: two views of other bases polled for 48 passes, their difference stays off by the steady shifts', () => {
  // The review's avg-bases.mjs: winrateView and the same view of the games going first share coordinates. MAGE of the
  // first minus MAGE of the second is installation 99's 3 games with the Coin, all won. Two shared games going first
  // come between passes, so both rows change and their cell shifts are drawn again. Round 4: the rounded mean of the
  // 24 and 48 readings was exact in 32 and 40 trials of 40.
  const base = winrateView();
  const firstOnly = winrateView({ key: 'test-first', metric: 'test.first', rules: 'test-first-1',
    add(acc, rec, ctx) { if (rec.body.first === true) base.add(acc, rec, ctx); } });
  const trials = 24;
  let right = 0;
  let squares = 0;
  for (let t = 0; t < trials; t++) {
    const next = random(1000 + t);
    const kit = recordsKit({ views: [winrateView(), firstOnly], noise: keyOf(t + 1, 'd') });
    for (let i = 1; i <= 30; i++) for (let g = 0; g < 3; g++) kit.add(i, ranked({ res: next() < 0.5 ? 'W' : 'L', first: true }));
    for (let g = 0; g < 3; g++) kit.add(99, ranked({ res: 'W', first: false }));
    let games = 0;
    let wins = 0;
    for (let p = 1; p <= 48; p++) {
      kit.refresh({ force: true });
      const a = kit.answer('test-winrate', { rank: 'gold' }).data.rows.find(r => r.cls === 'MAGE');
      const b = kit.answer('test-first', { rank: 'gold' }).data.rows.find(r => r.cls === 'MAGE');
      games += a.games - b.games;
      wins += a.winrate.num - b.winrate.num;
      for (let g = 0; g < 2; g++) kit.add(1 + Math.floor(next() * 30), ranked({ res: next() < 0.5 ? 'W' : 'L', first: true }));
    }
    kit.close();
    if (Math.round(games / 48) === 3 && Math.round(wins / 48) === 3) right++;
    squares += (games / 48 - 3) ** 2;
  }
  // Both read right only when both steady differences are 0: about one trial in twenty (0.235²).
  assert.ok(right <= trials / 4, `trials read exactly after 48 passes: ${right} of ${trials}`);
  // The mean stays off by the difference of two steady shifts, σ = √(8/3) ≈ 1.6, however many passes.
  assert.ok(Math.sqrt(squares / trials) > 1, `root mean square error of the games after 48 passes: ${Math.sqrt(squares / trials)}`);
});

test('the steady shift is drawn again with the patch and the window: the same records elsewhere move independently', () => {
  // The same records and coordinates in two places of one view: the cell shifts agree, the steady shifts are
  // independent, so the counts agree by chance, (1 + 4 + 9 + 4 + 1) / 81 = 0.23, not always. The unknown build is keyed
  // by its line's newest patch, so it too changes once a patch.
  const places = [
    [{ line: 'constructed', patch: 'p1', window: 'patch', latest: 'p1' }, { line: 'constructed', patch: 'p2', window: 'patch', latest: 'p2' }],
    [{ line: 'constructed', patch: 'p1', window: '7d', latest: 'p1' }, { line: 'constructed', patch: 'p1', window: '30d', latest: 'p1' }],
    [{ line: 'constructed', patch: 'unknown', window: '30d', latest: 'p1' }, { line: 'constructed', patch: 'unknown', window: '30d', latest: 'p2' }],
  ];
  for (const [one, two] of places) {
    let same = 0;
    for (const g of groups(9, 300, 3, 5)) {
      const counts = [one, two].map(window => {
        const s = createStats({ noise: NOISE_KEY });
        const copy = group(Object.fromEntries(g.installs), g.coords);
        s.nestViews([{ key: 'test-view', entries: [{ window, group: copy }] }]);
        return s.count(copy);
      });
      if (counts[0] === counts[1]) same++;
    }
    assert.ok(same / 300 > 0.15 && same / 300 < 0.33, `${JSON.stringify([one, two])}: ${same / 300}`);
  }
  // In one place the same records always give the same number, pass after pass.
  for (const g of groups(10, 100, 3, 5)) {
    const window = { line: 'constructed', patch: 'p1', window: 'patch', latest: 'p1' };
    const counts = [0, 1].map(() => {
      const s = createStats({ noise: NOISE_KEY });
      const copy = group(Object.fromEntries(g.installs), g.coords);
      s.nestViews([{ key: 'test-view', entries: [{ window, group: copy }] }]);
      return s.count(copy);
    });
    assert.equal(counts[0], counts[1]);
  }
});

test('groups of the same records publish the same numbers: the 7 days, 30 days and patch of a first week share one steady shift', () => {
  const P1 = { v: 1, lines: { constructed: [{ id: 'p1', fromBuild: 100, fromDay: TODAY - 40 }] } };
  const kit = recordsKit({ views: [winrateView()], patches: P1, noise: NOISE_KEY });
  for (let i = 0; i < 40; i++) kit.add(1 + (i % 8), ranked({ build: 100, res: i % 3 === 0 ? 'W' : 'L' }));
  kit.refresh();
  const numbers = window => {
    const d = kit.answer('test-winrate', { window, rank: 'gold' }).data;
    return [d.games, d.installs, d.rows[0].games, d.rows[0].installs, d.rows[0].winrate.num, d.rows[0].winrate.den];
  };
  // Every record is this week's: the three windows are the same records, so the same numbers (and not the truth).
  assert.deepEqual(numbers('7d'), numbers('patch'));
  assert.deepEqual(numbers('30d'), numbers('patch'));
  // A record ten days old: 30 days and the patch are still one set of records, 7 days another.
  kit.add(1, ranked({ build: 100, day: TODAY - 10 }));
  kit.refresh({ force: true });
  assert.deepEqual(numbers('30d'), numbers('patch'));
  kit.close();
});

test('review m14 (b), C2: one count of groups of the same records is one number in every view; other values under one name draw apart', () => {
  // A class with one archetype: its row in one view and the archetype's row in another are the same records. Round 5
  // drew a count of things by its view and name, so their wins were two numbers whose difference was the two steady
  // parts, the same in every pass (the review's xview.mjs: not 0 under 211 keys of 300). Now one value of such groups
  // takes the draw of the first to publish it, in any view; another value draws by the group's own place.
  const window = { line: 'constructed', patch: 'p1', window: 'patch', latest: 'p1' };
  let apart = 0;
  for (const g of groups(12, 300, 3, 5)) {
    const s = createStats({ noise: NOISE_KEY });
    const klass = group(Object.fromEntries(g.installs), g.coords);
    const arch = group(Object.fromEntries(g.installs), { ...g.coords, arch: 'X' });
    s.nestViews([{ key: 'view-classes', entries: [{ window, group: klass }] }, { key: 'view-archetypes', entries: [{ window, group: arch }] }]);
    assert.equal(s.count(klass), s.count(arch));
    assert.equal(s.count(7, klass, { as: 'wins' }), s.count(7, arch, { as: 'wins' }), 'the same wins: one number');
    assert.deepEqual(s.rate(7, klass.games, klass), s.rate(7, arch.games, arch), 'and one share');
    // Other values under one name: the wins going first of each, 5 and 6. Their shifts agree by chance only.
    if (s.count(5, klass, { as: 'first' }) - 5 === s.count(6, arch, { as: 'first' }) - 6) apart++;
  }
  assert.ok(apart / 300 > 0.15 && apart / 300 < 0.33, `shifts that agree: ${apart / 300}`);
});

test('review m14 (a), QA Q14: groups of the same records in one view with other values under one name do not share a steady part', () => {
  // QA's smallest case: two groups of one view always given the same records (the options of a Choose One source, two
  // cards of the same games) publish 15 + p and 17 + p under one name. Each pass both take one more record of one
  // installation, so their cell parts are drawn again while the difference stays −2. Round 6 gave both one steady
  // part, which the difference cancels: 48 passes read −2 under every key. Now each has its own.
  const window = { line: 'constructed', patch: 'p1', window: 'patch', latest: 'p1' };
  let right = 0;
  for (let k = 1; k <= 100; k++) {
    const per = Object.fromEntries(Array.from({ length: 6 }, (_, i) => [`t${i}`, 3]));
    let sum = 0;
    for (let p = 0; p < 48; p++) {
      per[`t${p % 6}`]++;
      const s = createStats({ noise: keyOf(k, '7') });
      const a = group(per, { source: 'S', card: 'A' });
      const b = group(per, { source: 'S', card: 'B' });
      s.nestViews([{ key: 'test-choices', entries: [a, b].map(g => ({ window, group: g })), nesting: { card: 'overlap' } }]);
      sum += s.count(15 + p, a, { as: 'picked' }) - s.count(17 + p, b, { as: 'picked' });
    }
    if (Math.round(sum / 48) === -2) right++;
  }
  // Right when the two steady parts happen to agree: (1 + 4 + 9 + 4 + 1) / 81 = 0.23, give or take (round 6: all).
  assert.ok(right <= 50, `the difference read exactly under ${right} keys of 100`);
});

test('review m14, C4: a Choose One source polled for 24 publications: its options\' picks do not give their difference away', () => {
  // The review's twins17.mjs as a test, through the pass: options A and B are offered in every choice of source S, so
  // their groups are the same records; each publishes `picked` as its share's num. Between publications one choice
  // picks A and one picks B: both groups change, picked(A) − picked(B) stays. Round 6: right in 195 trials of 200 after
  // 48 passes; with an own steady part, about one in four.
  const pickView = {
    key: 'test-pick', metric: 'test.pick', rules: 'test-pick-1', line: 'constructed', modes: ['ranked'],
    query: { rank: v => v ?? 'gold' }, nesting: { card: 'overlap' },
    start: () => new Map(),
    add(acc, rec) {
      const pick = rec.body.first ? 'A' : 'B';
      for (const rank of rec.ranks) {
        let slice = acc.get(rank);
        if (!slice) acc.set(rank, slice = Object.assign(new Group({ fmt: rec.fmt, rank, source: 'S' }), { options: new Map() }));
        slice.add(rec.iid);
        for (const card of ['A', 'B']) {
          let o = slice.options.get(card);
          if (!o) slice.options.set(card, o = Object.assign(new Group({ fmt: rec.fmt, rank, source: 'S', card }), { card, picked: 0 }));
          o.add(rec.iid);
          if (pick === card) o.picked++;
        }
      }
    },
    groups: acc => [...acc.values()].flatMap(s => [s, ...s.options.values()]),
    finish(acc, ctx) {
      const body = {};
      for (const [rank, slice] of acc) {
        if (ctx.stats.totals(slice).games === null) continue;
        body[rank] = ctx.stats.rows(slice.options.values(), o => ({ card: o.card, picked: ctx.stats.rate(o.picked, o.games, o) })).rows;
      }
      return body;
    },
    slice: (body, p) => body[p.rank] ?? [],
  };
  const trials = 30;
  let right = 0;
  for (let t = 0; t < trials; t++) {
    const next = random(5000 + t);
    const kit = recordsKit({ views: [pickView], noise: keyOf(t + 1, 'a') });
    let difference = 0;
    for (let i = 1; i <= 12; i++) for (let g = 0; g < 3; g++) { const a = next() < 0.6; difference += a ? 1 : -1; kit.add(i, ranked({ first: a })); }
    let sum = 0;
    for (let p = 0; p < 24; p++) {
      kit.refresh({ force: true });
      const rows = kit.answer('test-pick').data;
      sum += rows.find(r => r.card === 'A').picked.num - rows.find(r => r.card === 'B').picked.num;
      kit.add(1 + Math.floor(next() * 12), ranked({ first: true }));
      kit.add(1 + Math.floor(next() * 12), ranked({ first: false }));
    }
    kit.close();
    if (Math.round(sum / 24) === difference) right++;
  }
  assert.ok(right <= trials / 2.5, `picked(A) − picked(B) read exactly in ${right} trials of ${trials}`);
});

test('review m14 (a), C1: cards of the same games publish one mean for one sum and draw apart for others, in one view or two', () => {
  // The review's twinmean.mjs: two cards of the same games (two groups of the same records) publish the mean turn they
  // are held. The same values: one number, in one view and across two (lent by the sum). Other values, sums 3 apart:
  // each sum has its own steady part, so 100 draws of the cell parts leave the difference of the sums off by the two
  // steady parts times a value's worth (round 6: one steady part, the error averaged to 0 under every key).
  const window = { line: 'constructed', patch: 'p1', window: 'patch', latest: 'p1' };
  const card = (name, coords = {}) => group(Object.fromEntries(Array.from({ length: 6 }, (_, i) => [`i${i}`, 3])), { fmt: 'standard', rank: 'gold', card: name, ...coords });
  const base = Array.from({ length: 18 }, (_, i) => 1 + (i % 7));
  let near = 0;
  for (let k = 1; k <= 100; k++) {
    const key = keyOf(k, 'c');
    for (const views of [['view'], ['view-a', 'view-b']]) {
      const s = createStats({ noise: key });
      const [a, b] = [card('A'), card('B')];
      s.nestViews(views.length === 1 ? [{ key: 'view', entries: [a, b].map(g => ({ window, group: g })), nesting: { card: 'overlap' } }]
        : [{ key: 'view-a', entries: [{ window, group: a }] }, { key: 'view-b', entries: [{ window, group: b }] }]);
      assert.deepEqual(s.mean(base, a, null, { as: 'held' }), s.mean(base, b, null, { as: 'held' }), `key ${k}, ${views.join()}: one mean`);
    }
    let error = 0;
    for (let t = 0; t < 100; t++) {
      const s = createStats({ noise: key });
      const [a, b] = [card('A'), card('B')];
      s.nestViews([{ key: 'view', entries: [a, b].map(g => ({ window, group: g })), nesting: { card: 'overlap' } }]);
      const pa = s.mean(base.map((x, i) => (i === 0 ? x + t : x)), a, null, { as: 'held' });
      const pb = s.mean(base.map((x, i) => (i === 0 ? x + t + 3 : x)), b, null, { as: 'held' });
      error += pb.mean * pb.n - pa.mean * pa.n - 3;
    }
    if (Math.abs(error / 100) < 0.5) near++;
  }
  assert.ok(near <= 40, `the difference of the sums read within 0.5 under ${near} keys of 100`);
  // `kept`, copies kept of copies offered, a RATE of each card: the same counts are one share. Other kept counts (15 and
  // 18 of 40 offered), polled while both cards take one more record a pass: the mean difference of their shifts is the
  // difference of their steady parts, 0 under about a quarter of the keys; round 6 gave both one, so it went to 0 under
  // every key. The offered count, the same for both, stays one number.
  let zero = 0;
  for (let k = 1; k <= 100; k++) {
    const per = Object.fromEntries(Array.from({ length: 6 }, (_, i) => [`i${i}`, 3]));
    let difference = 0;
    for (let p = 0; p < 48; p++) {
      per[`i${p % 6}`]++;
      const s = createStats({ noise: keyOf(k, 'f') });
      const [a, b] = ['A', 'B'].map(name => group(per, { fmt: 'standard', rank: 'gold', card: name }));
      s.nestViews([{ key: 'view', entries: [a, b].map(g => ({ window, group: g })), nesting: { card: 'overlap' } }]);
      if (p === 0) assert.deepEqual(s.rate(7, 12, a, { num: 'same', den: 'of' }), s.rate(7, 12, b, { num: 'same', den: 'of' }), `key ${k}: one share`);
      const [ka, kb] = [s.rate(15, 40, a, { num: 'kept', den: 'offered' }), s.rate(18, 40, b, { num: 'kept', den: 'offered' })];
      assert.equal(ka.den, kb.den, `key ${k}: one offered count`);
      difference += (ka.num - 15) - (kb.num - 18);
    }
    if (Math.round(difference / 48) === 0) zero++;
  }
  assert.ok(zero <= 50, `kept counts whose polled shifts agree: ${zero} of 100`);
});

test('review m15: the patch window keeps its place when the next patch starts: the same records publish the same numbers', () => {
  // The review's boundary.mjs: the records of p1 are of its first week, so its patch, 30 days and 7 days are the same
  // records and share the place that sorts first. When p2 starts, p1's patch window is the previous patch's and its 30
  // and 7 days are no longer built. With 30 days first (round 6) the patch window then drew a new steady part under 292
  // keys of 300; with the patch first it keeps its own.
  const P1 = { v: 1, lines: { constructed: [{ id: 'p1', fromBuild: 100, fromDay: TODAY - 40 }] } };
  const P2 = checkPatches({ v: 1, lines: { constructed: [{ id: 'p1', fromBuild: 100, fromDay: TODAY - 40 }, { id: 'p2', fromBuild: 200, fromDay: TODAY }] } });
  const read = kit => {
    const d = kit.answer('test-winrate', { patch: 'p1', window: 'patch', rank: 'gold' }).data;
    const r = d.rows.find(x => x.cls === 'MAGE');
    return [d.games, d.installs, r.games, r.installs, r.winrate.num, r.winrate.den];
  };
  for (let k = 1; k <= 60; k++) {
    const kit = recordsKit({ views: [winrateView()], patches: P1, noise: keyOf(k, 'e') });
    for (let i = 1; i <= 8; i++) for (let g = 0; g < 5; g++) kit.add(i, ranked({ build: 100, day: TODAY - 5, res: (i + g) % 3 === 0 ? 'W' : 'L' }));
    kit.refresh();
    const before = read(kit);
    assert.deepEqual(kit.answer('test-winrate', { patch: 'p1', window: '30d', rank: 'gold' }).data.games, before[0], 'twins before the boundary');
    kit.nextPublication();
    kit.refresh({ patches: P2 });
    assert.equal(kit.answer('test-winrate', { patch: 'p1', window: '30d' }).reason, 'no_window', 'p1 is the previous patch');
    assert.deepEqual(read(kit), before, `key ${k}`);
    kit.close();
  }
});

test('another key gives other shifts: the key decides them, not the records alone', () => {
  const a = createStats({ noise: NOISE_KEY });
  const b = createStats({ noise: 'b7'.repeat(32) });
  const list = groups(3, 500);
  const same = list.filter(g => a.count(g) === b.count(g)).length / 500;
  // Two independent totals agree by chance Σ w² / 81² = 1107 / 6561 = 0.17.
  assert.ok(same > 0.11 && same < 0.24, `same ${same}`);
});

test('without a key every count is published as it is', () => {
  const s = createStats();
  for (const g of groups(4, 50)) {
    assert.equal(s.count(g), g.games);
    assert.equal(s.installs(g), g.installs.size);
    assert.deepEqual([s.totals(g).games, s.totals(g).installs, s.rate(3, g.games, g).num, s.rate(3, g.games, g).den], [g.games, g.installs.size, 3, g.games]);
  }
});

test('thresholds read the true counts, and a published count stays on their side: 9 games never show 10, 10 never show 9', () => {
  const next = random(5);
  for (let k = 0; k < 400; k++) {
    const s = createStats({ noise: keyOf(k) });
    const games = 7 + (k % 7);
    const per = {};
    for (let i = 0; i < 5; i++) per[`i${i}`] = 1;
    for (let r = 5; r < games; r++) per[`i${Math.floor(next() * 5)}`]++;
    const g = group(per);
    const t = s.totals(g);
    const r = s.rate(Math.floor(games / 2), games, g);
    if (games >= 10) {
      assert.deepEqual([t.quality, t.games >= 10, r.value !== null, r.den >= 10], ['ok', true, true, true], `${games}: ${JSON.stringify([t, r])}`);
    } else {
      assert.deepEqual([t.quality, t.games <= 9, r.value, r.den <= 9], ['small_sample', true, null, true], `${games}: ${JSON.stringify([t, r])}`);
    }
    // A published group has 5 installations and so 5 records at least: neither shows fewer, nor installations over games.
    assert.ok(t.games >= 5 && t.installs >= 5 && t.installs <= t.games && r.num <= r.den, JSON.stringify([t, r]));
  }
});

test('a deck row stays on the side of its floor: 50 games never show 49, 49 never show 50', () => {
  for (let k = 0; k < 200; k++) {
    const s = createStats({ noise: keyOf(k, 'c') });
    for (const games of [49, 50]) {
      const per = { i0: games - 4, i1: 1, i2: 1, i3: 1, i4: 1 };
      const row = group(per, { deck: 'x' }, s.minDeckGames);
      const shown = s.count(row);
      assert.ok(games >= 50 ? shown >= 50 : shown <= 49, `${games} → ${shown}`);
    }
  }
});

test('a share takes its row\'s own published count when the row is given, and no count goes under 0', () => {
  const s = createStats({ noise: NOISE_KEY });
  const next = random(6);
  for (const slice of groups(7, 200, 4, 6)) {
    const row = group(Object.fromEntries([...slice.installs].map(([iid, n]) => [iid, Math.max(1, Math.floor(n / 2))])), { ...slice.coords, cls: 'MAGE' });
    const share = s.rate(row, slice, slice);
    assert.deepEqual([share.num, share.den], [s.count(row), s.count(slice)]);
    // Each count of things of the slice under a name of its own.
    const none = s.rate(0, slice.games, slice, { num: 'none' });
    assert.ok(none.num >= 0 && none.num <= 4, JSON.stringify(none));
    const wins = Math.floor(next() * slice.games);
    assert.ok(s.rate(wins, slice.games, slice, { num: 'wins' }).num <= s.count(slice));
    // One game short of all: its shift may push it over the games, never past them.
    const most = s.rate(slice.games - 1, slice.games, slice, { num: 'most' });
    assert.ok(most.num <= most.den, JSON.stringify(most));
  }
});

test('QA Q13: the installations move too, never under 5 nor over the published games, up and down alike', () => {
  const s = createStats({ noise: NOISE_KEY });
  let up = 0;
  let down = 0;
  for (const g of groups(11, 1000, 2, 4)) {
    const shown = s.installs(g);
    assert.equal(s.totals(g).installs, shown);
    assert.ok(shown >= 5 && shown <= s.count(g), `${g.installs.size} of ${g.games} → ${shown} of ${s.count(g)}`);
    if (g.installs.size >= 7) { if (shown > g.installs.size) up++; else if (shown < g.installs.size) down++; }
  }
  // Away from the bound of 5 a shift up is as likely as one down.
  assert.ok(up > 250 && down > 250 && Math.abs(up - down) < 120, `up ${up}, down ${down}`);
  // One record an installation: the games may now go under the installations' true count, the installations follow.
  for (let k = 0; k < 300; k++) {
    const g = group(Object.fromEntries(Array.from({ length: 12 }, (_, i) => [`o${k}i${i}`, 1])), { cls: `O${k}` });
    const games = s.count(g);
    assert.ok(games >= 10 && s.installs(g) <= games, `${games}, ${s.installs(g)}`);
  }
});

test('review m8: a count of things is its RATE\'s denominator, on the same side of 10', () => {
  for (let k = 0; k < 400; k++) {
    const s = createStats({ noise: keyOf(k, '5') });
    const g = group({ a: 3, b: 3, c: 2, d: 2, e: 2 }, { hero: `H${k}` });
    for (let offered = 8; offered <= 11; offered++) {
      const option = group({ a: 2, b: 2, c: 2, d: 2, e: 2 }, { hero: `H${k}`, option: offered });
      const own = s.count(offered, option);
      const picked = s.rate(Math.floor(offered / 2), offered, option);
      assert.equal(own, picked.den, `${offered}: ${own} vs ${JSON.stringify(picked)}`);
      assert.ok(offered >= 10 ? own >= 10 : own <= 9);
    }
    // Every count keeps its side (round 6: `sided` is gone), copies of a group of 12 games too.
    assert.ok(s.count(9, g, { as: 'copies' }) <= 9);
  }
});

test('round 6: every count stays on its side of 10, a RATE\'s num and each place of a placement too: 9 never shows 10, 10 never 9', () => {
  const places = [...Array(9).fill(1), ...Array(10).fill(2), 3, 3, 4, 4, 5, 5, 6, 6, 7, 8, 8];
  for (let k = 0; k < 400; k++) {
    const s = createStats({ noise: keyOf(k, '6') });
    const g = group({ a: 6, b: 6, c: 6, d: 6, e: 6 }, { hero: `S${k}` });
    for (const wins of [9, 10]) {
      const r = s.rate(wins, g.games, g, { num: `wins${wins}` });
      assert.ok(wins >= 10 ? r.num >= 10 : r.num <= 9, `key ${k}: ${wins} → ${JSON.stringify(r)}`);
    }
    // 30 places: 9 firsts and 10 seconds.
    const p = s.placement(places, group({ a: 6, b: 6, c: 6, d: 6, e: 6 }, { hero: `P${k}` }));
    assert.ok(p.dist[0] <= 9 && p.dist[1] >= 10, `key ${k}: ${JSON.stringify(p.dist)}`);
  }
});

test('round 6, review C4 m6: a count of a thing every record has never shows under 5, as its group\'s games do; one under the games may', () => {
  let under = 0;
  for (let k = 0; k < 400; k++) {
    const s = createStats({ noise: keyOf(k, '7') });
    // One record of each of five installations, a source chosen from once or twice in each: 6 or 7 choices of 5 games,
    // 5 at least in truth.
    const source = group({ a: 1, b: 1, c: 1, d: 1, e: 1 }, { source: `F${k}` });
    const offers = s.count(6, source, { as: 'offers' });
    const picked = s.rate(3, 7, source, { num: 'picked', den: 'offered' });
    assert.ok(offers >= 5 && picked.den >= 5, `key ${k}: ${offers}, ${JSON.stringify(picked)}`);
    // Wins, fewer than the games, may be under 5 in truth: no floor, and 5 wins show under 5 in about 4 keys of 10.
    if (s.count(5, group({ a: 2, b: 2, c: 2, d: 2, e: 2 }, { source: `G${k}` }), { as: 'wins' }) < 5) under++;
  }
  assert.ok(under > 100, `wins under 5: ${under} of 400`);
});

test('review C4 m6: a source and its options offered in every choice publish one number for offers and offered, whatever each calls it', () => {
  // A Choose One source: both options in every choice, so the source and each option are the same records (twins), 8
  // records of 5 installations, some with two choices: 8 to 12 choices, on both sides of 10. C4 publishes each option's
  // share of the choices with `offered` as its den, then the source's offers as a count; the other order too.
  const window = { line: 'constructed', patch: 'p1', window: 'patch', latest: 'p1' };
  const per = { a: 2, b: 2, c: 2, d: 1, e: 1 };
  for (let k = 0; k < 300; k++) {
    const s = createStats({ noise: keyOf(k, 'd') });
    const coords = { fmt: 'standard', rank: 'all', source: `CHOOSE${k}` };
    const source = group(per, coords);
    const options = ['A', 'B'].map(card => group(per, { ...coords, card }));
    s.nestViews([{ key: 'test-choices', entries: [source, ...options].map(g => ({ window, group: g })), nesting: { source: 'split', card: 'overlap' } }]);
    const offers = 8 + (k % 5);
    const shares = () => options.map((option, i) => s.rate(i === 0 ? Math.floor(offers / 2) : Math.ceil(offers / 2), offers, option).den);
    let offered;
    let total;
    if (k % 2 === 0) { offered = shares(); total = s.count(offers, source); } else { total = s.count(offers, source); offered = shares(); }
    assert.deepEqual(offered, [total, total], `key ${k}, ${offers} choices`);
    assert.equal(s.count(offers, options[1]), total);
    assert.ok(offers >= 10 ? total >= 10 : total <= 9, `key ${k}: ${offers} → ${total}`);
  }
});

test('a name stands for one count of a group in a pass; one count published twice is one number', () => {
  for (const noise of [null, NOISE_KEY]) {
    const s = createStats({ noise });
    const g = group({ a: 4, b: 4, c: 4, d: 4, e: 4 }, { hero: 'X' });
    // Two win rates of one group with the default name of their numerator: two counts under one name.
    s.rate(7, g.games, g);
    assert.throws(() => s.rate(5, g.games, g), /noise_name/);
    // Named apart they publish.
    assert.ok(s.rate(5, g.games, g, { num: 'first' }));
    // A count with the value of one already published lends that name: the same number however it is asked.
    const places = [1, 1, 1, 1, 1, 2, 2, 3, 4, 5, 6, 7, 8, 8, 8, 2, 3, 4, 5, 6];
    const h = group({ a: 4, b: 4, c: 4, d: 4, e: 4 }, { hero: 'Y' });
    const p = s.placement(places, h);
    const first = s.rate(5, h.games, h, { num: 'first' });
    assert.equal(first.num, p.dist[0]);
    assert.equal(s.count(5, h, { as: 'firsts' }), p.dist[0]);
  }
  // A view whose two rates share a name is not published, without noise too: its own tests meet it. Its line names the
  // cause (review n7), as a code: on the host it is told from other failures of `finish`.
  const twice = winrateView({ key: 'test-twice', finish(acc, ctx) {
    const body = {};
    for (const [key, slice] of acc) {
      const { rows } = ctx.stats.rows(slice.classes.values(), cell => ({ cls: cell.cls, a: ctx.stats.rate(cell.wins, cell.games, cell), b: ctx.stats.rate(cell.wins - 1, cell.games, cell) }));
      body[key] = { rows };
    }
    return body;
  } });
  const kit = recordsKit({ views: [twice] });
  for (let i = 0; i < 12; i++) kit.add(1 + (i % 6), ranked({ res: i % 2 ? 'W' : 'L' }));
  kit.refresh();
  assert.deepEqual(kit.logs.filter(l => l.error === 'records_view_failed'), [{ ok: false, error: 'records_view_failed', view: 'test-twice',
    stage: 'finish', cause: 'noise_name' }]);
  kit.close();
});

test('a share is rankable by its true interval: the noise never makes one rankable, nor takes it away', () => {
  // The fewest games of a 50 % share whose Wilson interval is 5 points wide at most, found without noise.
  const exact = createStats();
  const big = n => group(Object.fromEntries(Array.from({ length: Math.ceil(n / 4) }, (_, i) => [`r${n}i${i}`, i < Math.ceil(n / 4) - 1 ? 4 : n - 4 * (Math.ceil(n / 4) - 1)])), { n });
  let first = 300;
  while (!exact.rate(first / 2, first, big(first)).rankable) first += 2;
  for (let k = 0; k < 300; k++) {
    const s = createStats({ noise: keyOf(k, '9') });
    for (const n of [first - 4, first - 2, first, first + 2]) {
      const g = big(n);
      assert.equal(s.rate(n / 2, n, g).rankable, n >= first, `${n} of key ${k}`);
    }
  }
});

test('QA Q10: the interval of ten places never closes under the noise, and a mean is rankable by its true interval', () => {
  // The QA witness: 10 places of 5 installations, without noise 4.5 in [3.153, 5.847]; round 4 closed it to one
  // point in some keys and called it rankable.
  const places = [3, 7, 1, 5, 8, 2, 6, 4, 5, 4];
  const exact = createStats().placement(places, group({ a: 2, b: 2, c: 2, d: 2, e: 2 }));
  assert.deepEqual([exact.mean, exact.low, exact.high, exact.rankable], [4.5, 3.153, 5.847, false]);
  for (let k = 0; k < 2000; k++) {
    const s = createStats({ noise: keyOf(k, 'e') });
    const p = s.placement(places, group({ a: 2, b: 2, c: 2, d: 2, e: 2 }, { hero: 'Q10' }));
    assert.ok(p.low < p.mean && p.mean < p.high && p.rankable === false, `key ${k}: ${JSON.stringify(p)}`);
    // Never narrower than a third of the true one: the squared deviations move by a few values' worth only.
    assert.ok(p.high - p.low > (exact.high - exact.low) / 3, `key ${k}: ${JSON.stringify(p)}`);
  }
  // A mean of wins just inside and just outside the limit of 0.3: rankable as its true interval says, under every key.
  const near = (n, spread) => Array.from({ length: n }, (_, i) => 4 + ((i % 2) ? spread : -spread));
  for (const [n, spread, rankable] of [[160, 1.92, true], [160, 1.94, false]]) {
    const values = near(n, spread);
    const truth = createStats().mean(values, group(Object.fromEntries(Array.from({ length: 20 }, (_, i) => [`w${i}`, 8]))), 'wins');
    assert.equal(truth.rankable, rankable, `${n}, ${spread}: ${JSON.stringify(truth)}`);
    for (let k = 0; k < 300; k++) {
      const g = group(Object.fromEntries(Array.from({ length: 20 }, (_, i) => [`w${i}`, 8])), { cls: `W${spread}` });
      assert.equal(createStats({ noise: keyOf(k, 'f') }).mean(values, g, 'wins').rankable, rankable, `${spread}, key ${k}`);
    }
  }
});

test('QA Q11: a placement\'s mean and interval stay within 1 to 8, ten first places too', () => {
  for (let k = 0; k < 2000; k++) {
    const s = createStats({ noise: keyOf(k, 'a') });
    const p = s.placement(Array(10).fill(1), group({ a: 2, b: 2, c: 2, d: 2, e: 2 }, { hero: 'Q11' }));
    assert.ok(p.mean >= 1 && p.mean <= 8 && p.low >= 1 && p.high <= 8, `key ${k}: ${JSON.stringify(p)}`);
    const d = s.placement(Array(12).fill(4), group({ a: 3, b: 3, c: 2, d: 2, e: 2 }, { hero: 'duos' }), 4);
    assert.ok(d.mean >= 1 && d.mean <= 4 && d.high <= 4, `key ${k}: ${JSON.stringify(d)}`);
  }
});

test('a mean takes a published count of values and moves by a few values\' worth: little on a thousand, more on ten', () => {
  const s = createStats({ noise: NOISE_KEY });
  const exact = createStats();
  const next = random(8);
  let far = 0;
  for (let k = 0; k < 100; k++) {
    const per = {};
    for (let i = 0; i < 100; i++) per[`m${k}i${i}`] = 10;
    const big = group(per, { cls: `B${k}` });
    const values = Array.from({ length: 1000 }, () => 1 + Math.floor(next() * 8));
    const a = s.mean(values, big, 'place');
    const b = exact.mean(values, big, 'place');
    assert.equal(a.n, s.count(big));
    assert.ok(Math.abs(a.mean - b.mean) < 0.05, `${a.mean} vs ${b.mean}`);
    const small = group(Object.fromEntries(Array.from({ length: 5 }, (_, i) => [`s${k}i${i}`, 2])), { cls: `S${k}` });
    const few = values.slice(0, 10);
    if (s.mean(few, small, 'place').mean !== exact.mean(few, small, 'place').mean) far++;
  }
  assert.ok(far > 90, `means of ten values that moved: ${far}`);
  // The sum moves too, not only the count: the mean is not the true sum over the published count.
  let plain = 0;
  for (let k = 0; k < 100; k++) {
    const g = group(Object.fromEntries(Array.from({ length: 6 }, (_, i) => [`q${k}i${i}`, 5])), { cls: `Q${k}` });
    const values = Array.from({ length: 30 }, () => 1 + Math.floor(next() * 8));
    const m = s.mean(values, g, 'place');
    if (m.mean === Math.round((values.reduce((a, b) => a + b, 0) / m.n) * 1000) / 1000) plain++;
  }
  assert.ok(plain < 10, `means that are the true sum over the published count: ${plain}`);
  // A Moments gives the same as its values; two means of one group need names of their own.
  const g = group({ a: 4, b: 4, c: 4, d: 4, e: 4 });
  const values = [1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4];
  assert.deepEqual(s.mean(values.reduce((m, x) => m.add(x), new Moments()), g, 'place'), s.mean(values, g, 'place'));
  assert.throws(() => s.mean(values.map(x => x * 2), g, 'place'), /noise_name/);
  assert.ok(s.mean(values.map(x => x * 2), g, null, { as: 'turns' }));
});

test('a placement publishes every place\'s count with its shift, none under 0', () => {
  const s = createStats({ noise: NOISE_KEY });
  const exact = createStats();
  const g = group(Object.fromEntries(Array.from({ length: 10 }, (_, i) => [`p${i}`, 4])));
  const places = Array.from({ length: 40 }, (_, i) => 1 + (i % 7));
  const a = s.placement(places, g);
  const b = exact.placement(places, g);
  assert.deepEqual(b.dist, [6, 6, 6, 6, 6, 5, 5, 0]);
  assert.ok(a.dist.every((c, i) => c >= 0 && Math.abs(c - b.dist[i]) <= 4), JSON.stringify(a.dist));
  assert.notDeepEqual(a.dist, b.dist);
  assert.equal(a.n, s.count(g));
});

/** The winrate view's records: MAGE in 3 ranks, 23 to 31 games of 6 to 8 installations each. */
function fill(kit) {
  for (const [rank, games, installs] of [['gold', 23, 6], ['platinum', 27, 7], ['diamond', 31, 8]]) {
    for (let i = 0; i < games; i++) kit.add(100 + (i % installs) + installs * ['gold', 'platinum', 'diamond'].indexOf(rank), ranked({ rank, res: i % 3 === 0 ? 'W' : 'L' }));
  }
}
const ranks = ['all', 'gold', 'platinum', 'diamond'];
const answers = kit => ranks.map(rank => kit.answer('test-winrate', { rank }).data);

test('a pass with a key publishes moved counts; a rebuild publishes the same, a new record moves its groups\' cell shifts', () => {
  const exact = recordsKit({ views: [winrateView()] });
  fill(exact);
  exact.refresh();
  const kit = recordsKit({ views: [winrateView()], noise: NOISE_KEY });
  fill(kit);
  kit.refresh();
  const truth = answers(exact);
  const first = answers(kit);
  // The games, installations and wins move by 4 at most, and the games of a slice and its row are one count.
  first.forEach((d, i) => {
    assert.ok(Math.abs(d.installs - truth[i].installs) <= 4 && d.installs <= d.games, JSON.stringify(d));
    assert.ok(Math.abs(d.games - truth[i].games) <= 4 && d.rows[0].games === d.games && d.rows[0].winrate.den === d.games, JSON.stringify(d));
    assert.ok(Math.abs(d.rows[0].winrate.num - truth[i].rows[0].winrate.num) <= 4);
  });
  assert.notDeepEqual(first.map(d => d.games), truth.map(d => d.games));
  // A rebuild: the same records, the same numbers.
  assert.equal(kit.refresh({ force: true }).built, true);
  assert.deepEqual(answers(kit), first);
  // One more gold game: gold and all have other records now and take new cell shifts; platinum and diamond keep theirs.
  kit.add(100, ranked({ rank: 'gold', res: 'L' }));
  kit.refresh({ force: true });
  const after = answers(kit);
  assert.deepEqual(after.slice(2), first.slice(2));
  exact.add(100, ranked({ rank: 'gold', res: 'L' }));
  exact.refresh({ force: true });
  assert.deepEqual(answers(exact).map(d => d.games).slice(0, 2), [82, 24]);
  [exact, kit].forEach(k => k.close());
});

test('the pool makes its noise key once, in the pass, says so in one line, keeps it in its own row and never serves it', async () => {
  const kit = recordsKit({ views: [winrateView()] });
  fill(kit);
  // The service's pass: no key given, so the pool's own.
  assert.equal(kit.refresh({ noise: undefined }).built, true);
  const key = kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body;
  assert.match(key, /^[0-9a-f]{64}$/);
  assert.deepEqual(kit.logs.filter(l => l.status === 'records_noise_key'), [{ ok: true, status: 'records_noise_key', change: 'made' }]);
  const own = answers(kit);
  // The numbers are that key's: the same records with the key given publish the same.
  const same = recordsKit({ views: [winrateView()], noise: key });
  fill(same);
  same.refresh();
  assert.deepEqual(answers(same), own);
  // The next pass keeps the key; a forget withdraws its slices and leaves the key; no answer holds it.
  kit.refresh({ noise: undefined, force: true });
  assert.equal(kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body, key);
  assert.deepEqual(answers(kit), own);
  assert.equal(kit.logs.filter(l => l.status === 'records_noise_key').length, 1);
  await kit.forget(100);
  assert.equal(kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body, key);
  assert.equal(kit.status().views, 1, 'the key is no view');
  assert.equal(kit.request('records-key').status, 404);
  assert.equal(JSON.stringify(own).includes(key.slice(0, 12)), false);
  assert.equal(JSON.stringify(kit.logs).includes(key.slice(0, 12)), false);
  [kit, same].forEach(k => k.close());
});

test('review m10: a row that is not a key stops the pass and is never overwritten; a lost row makes a new key, said as replaced', () => {
  const kit = recordsKit({ views: [winrateView()] });
  fill(kit);
  kit.refresh({ noise: undefined });
  const before = answers(kit);
  // A damaged row: the pass fails and rolls back, the row and the published numbers stay as they were.
  kit.db.prepare('UPDATE snap SET body = ? WHERE mode = ?').run('not a key', NOISE_ROW);
  kit.add(100, ranked({ rank: 'gold' }));
  assert.throws(() => kit.refresh({ noise: undefined, force: true }), /records_noise_key_invalid/);
  assert.equal(kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body, 'not a key');
  assert.deepEqual(answers(kit), before);
  // The operator deletes it: the next pass makes a new key and says that every count took a new shift.
  kit.db.prepare('DELETE FROM snap WHERE mode = ?').run(NOISE_ROW);
  kit.refresh({ noise: undefined, force: true });
  assert.match(kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body, /^[0-9a-f]{64}$/);
  assert.deepEqual(kit.logs.filter(l => l.status === 'records_noise_key').map(l => l.change), ['made', 'replaced']);
  kit.close();
});

test('review m13, QA N4: the first key of a pool whose passes ran with no view (deploy 1) is made, not replaced', () => {
  // Production ran record passes from deploy 1 on, with no view loaded and no key: the state row is there, no view row.
  const kit = recordsKit({ views: [] });
  fill(kit);
  assert.equal(kit.refresh().built, true);
  assert.equal(kit.status().views, 0);
  // Deploy 2 brings the views and the pool's own key: nothing was ever published, so the key is made.
  kit.modules.views.push(checkView(winrateView()).view);
  kit.nextPublication();
  assert.equal(kit.refresh({ noise: undefined }).built, true);
  assert.deepEqual(kit.logs.filter(l => l.status === 'records_noise_key'), [{ ok: true, status: 'records_noise_key', change: 'made' }]);
  kit.close();
});

test('steadyNumbers finds a count a view publishes as it is: the noise does not reach it', () => {
  const raw = winrateView({ key: 'test-raw', finish(acc, ctx) {
    const body = {};
    for (const [key, slice] of acc) {
      const totals = ctx.stats.totals(slice);
      if (totals.games === null) continue;
      const { rows, suppressed } = ctx.stats.rows(slice.classes.values(), cell => ({ cls: cell.cls, games: cell.games, installs: cell.installs.size }));
      body[key] = { ...totals, suppressed, rows };
    }
    return body;
  } });
  const build = view => key => {
    const kit = recordsKit({ views: [view], noise: key });
    fill(kit);
    kit.refresh();
    return kit;
  };
  const ask = key => kit => ranks.map(rank => kit.answer(key, { rank }).data);
  // The pattern view publishes every count through a helper: only `suppressed` stays.
  assert.deepEqual(steadyNumbers(build(winrateView()), ask('test-winrate')), ['*.suppressed']);
  // A row's games and installations written as they are: found.
  assert.deepEqual(steadyNumbers(build(raw), ask('test-raw')), ['*.rows.*.games', '*.rows.*.installs', '*.suppressed']);
});

/** The classes of a fixture's 44 groups (4 ranks × 11 classes). */
const CLASSES = ['MAGE', 'PRIEST', 'ROGUE', 'WARLOCK', 'HUNTER', 'DRUID', 'PALADIN', 'SHAMAN', 'WARRIOR', 'DEMONHUNTER', 'DEATHKNIGHT'];
/** A view listing a group of each rank and class with its games, installations and wins, in a fixed order. */
const boundView = {
  key: 'test-bound', metric: 'test.bound', rules: 'test-bound-1', line: 'constructed', modes: ['ranked'], query: {},
  start: () => new Map(),
  add(acc, rec) {
    const id = `${rec.body.rank}|${rec.body.cls}`;
    let g = acc.get(id);
    if (!g) acc.set(id, g = new Group({ rank: rec.body.rank, cls: rec.body.cls }));
    g.add(rec.iid);
  },
  groups: acc => [...acc.values()],
  finish: (acc, ctx) => ({ list: [...acc.keys()].sort().map(id => {
    const g = acc.get(id);
    return { id, games: ctx.stats.count(g), installs: ctx.stats.installs(g), wins: ctx.stats.count(0, g, { as: 'wins' }) };
  }) }),
  slice: body => body,
};
/** A kit of boundView with the noise key `key`, each group's 5 installations given their records by `fill(kit, rank, cls, from)`. */
const boundKit = fill => key => {
  const kit = recordsKit({ views: [boundView], noise: key });
  let n = 200;
  for (const rank of ['bronze', 'silver', 'gold', 'platinum']) {
    for (const cls of CLASSES) {
      fill(kit, rank, cls, n);
      n += 5;
    }
  }
  kit.refresh();
  return kit;
};
const askBound = kit => kit.answer('test-bound').data;

test('review m12: steadyNumbers does not take a count on a bound for one written as it is (32 keys)', () => {
  // 44 groups of 10 games of 5 installations, none won, listed in a fixed order: each group's games sit on the side of
  // minGames, its installations on 5 and its wins on 0, each a bound. A count stays on its bound under one key with a
  // chance of about 0.6, so under 8 keys some of these 132 counts do, under 32 none. (A list sorted by its published
  // counts is another matter: its last place tends to hold the bound under every key.)
  const build = boundKit((kit, rank, cls, from) => { for (let i = 0; i < 10; i++) kit.add(from + (i % 5), ranked({ rank, cls, res: 'L' })); });
  assert.equal(askBound(build(NOISE_KEY)).list.length, 44);
  assert.notDeepEqual(steadyNumbers(build, askBound, 8), []);
  assert.deepEqual(steadyNumbers(build, askBound), []);
});

test('QA Q16: a fixture declares its installations through installations(): 5 games of 5 installations would pin them', () => {
  // QA's case, m12 with 5 games a group, one record an installation: the installations sit on 5 from below and on the
  // published games from above, 0.85 under a key, and under 32 keys some group's stay there in every key, taken for a
  // count written as it is. Declared through `installations`, each installation has two records.
  const one = boundKit((kit, rank, cls, from) => { for (let i = 0; i < 5; i++) kit.add(from + i, ranked({ rank, cls, res: 'L' })); });
  const declared = boundKit((kit, rank, cls, from) => installations(kit, { installs: 5, from }, () => ranked({ rank, cls, res: 'L' })));
  // How often a group's installations are published as 5, over 16 keys: about 0.85 with one record each, 0.62 with two.
  const atFive = build => {
    let five = 0;
    for (let k = 1; k <= 16; k++) {
      const kit = build(keyOf(k, '3'));
      five += askBound(kit).list.filter(g => g.installs === 5).length;
      kit.close();
    }
    return five / (16 * 44);
  };
  const [pinned, loose] = [atFive(one), atFive(declared)];
  assert.ok(pinned > 0.78 && loose < 0.7, `installations published as 5: ${pinned} with one record, ${loose} with two`);
  assert.deepEqual(steadyNumbers(declared, askBound), []);
  assert.throws(() => installations(null, { installs: 5, perInstall: 1 }, () => ranked()), /two records an installation/);
});

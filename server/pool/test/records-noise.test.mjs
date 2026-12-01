// The noise on published counts (TASK-2026-11-26-pro-collection A6 round 4, owner 2026-12-01: "правило 2×2 + шум";
// docs/analytics-records.md, "Noise"): each count moves by −2…+2, picked by its group's records and its own value, so the
// same records give the same numbers on every pass and no difference of published numbers is exact. Thresholds read the
// true counts, and a published count never contradicts what was decided on its true value.
import assert from 'node:assert/strict';
import test from 'node:test';
import { Group, Moments, NOISE, createStats } from '../node/records/stats.mjs';
import { NOISE_ROW } from '../node/records/index.mjs';
import { steadyNumbers } from './records-audit.mjs';
import { NOISE_KEY, ranked, recordsKit, winrateView } from './records-kit.mjs';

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

/** `count` groups of 5 to 14 installations with `low` to `high` records each, all different. */
function groups(seed, count, low = 2, high = 5) {
  const next = random(seed);
  return Array.from({ length: count }, (_, k) => {
    const per = {};
    const installs = 5 + Math.floor(next() * 10);
    for (let i = 0; i < installs; i++) per[`g${k}i${Math.floor(next() * 1e6)}`] = low + Math.floor(next() * (high - low + 1));
    return group(per);
  });
}

test('a count moves by −2 to +2, weighted 1, 2, 3, 2, 1 out of 9: mean 0, and a third of the counts stay', () => {
  const s = createStats({ noise: NOISE_KEY });
  const seen = new Map(NOISE.shifts.map(x => [x, 0]));
  let sum = 0;
  // 2,000 groups of 14 games or more and at most 14 installations: no shift meets a bound.
  for (const g of groups(1, 2000, 3, 5)) {
    const shift = s.count(g) - g.games;
    assert.ok(seen.has(shift), `shift ${shift}`);
    seen.set(shift, seen.get(shift) + 1);
    sum += shift;
  }
  NOISE.shifts.forEach((x, i) => {
    const share = seen.get(x) / 2000;
    assert.ok(Math.abs(share - NOISE.weights[i] / 9) < 0.035, `shift ${x}: ${share}`);
  });
  assert.ok(Math.abs(sum / 2000) < 0.1, `mean ${sum / 2000}`);
});

test('the same records give the same shift on every pass and in every group; other records with as many games give another', () => {
  const a = createStats({ noise: NOISE_KEY });
  const b = createStats({ noise: NOISE_KEY });
  const list = groups(2, 500, 2, 4);
  let same = 0;
  for (const g of list) {
    // The same records under other coordinates, counted by another pass: the same number.
    const twin = group(Object.fromEntries(g.installs), { cls: 'OTHER' });
    assert.equal(b.count(twin), a.count(g));
    // One record moved from one installation to another: as many games, other records.
    const [[first, n], [second, m]] = g.installs;
    const moved = group({ ...Object.fromEntries(g.installs), [first]: n - 1, [second]: m + 1 });
    assert.equal(moved.games, g.games);
    if (a.count(moved) === a.count(g)) same++;
  }
  // Independent shifts agree with chance (1 + 4 + 9 + 4 + 1) / 81 = 0.23; a shift picked by the value alone would agree always.
  assert.ok(same / 500 > 0.15 && same / 500 < 0.32, `same ${same / 500}`);
});

test('another key gives other shifts: the key decides them, not the records alone', () => {
  const a = createStats({ noise: NOISE_KEY });
  const b = createStats({ noise: 'b7'.repeat(32) });
  const list = groups(3, 500);
  const same = list.filter(g => a.count(g) === b.count(g)).length / 500;
  assert.ok(same > 0.15 && same < 0.32, `same ${same}`);
});

test('without a key every count is published as it is', () => {
  const s = createStats();
  for (const g of groups(4, 50)) {
    assert.equal(s.count(g), g.games);
    assert.deepEqual([s.totals(g).games, s.rate(3, g.games, g).num, s.rate(3, g.games, g).den], [g.games, 3, g.games]);
  }
});

test('thresholds read the true counts, and a published count stays on their side: 9 games never show 10, 10 never show 9', () => {
  const next = random(5);
  for (let k = 0; k < 400; k++) {
    const s = createStats({ noise: `${k}`.padStart(64, '0') });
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
    // Every installation has a record: the games are never published under the installations.
    assert.ok(t.games >= 5 && r.num <= r.den, JSON.stringify([t, r]));
  }
});

test('a deck row stays on the side of its floor: 50 games never show 49, 49 never show 50', () => {
  for (let k = 0; k < 200; k++) {
    const s = createStats({ noise: `${k}`.padStart(64, 'c') });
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
    const row = group(Object.fromEntries([...slice.installs].map(([iid, n]) => [iid, Math.max(1, Math.floor(n / 2))])));
    const share = s.rate(row, slice, slice);
    assert.deepEqual([share.num, share.den], [s.count(row), s.count(slice)]);
    const none = s.rate(0, slice.games, slice);
    assert.ok(none.num >= 0 && none.num <= 2, JSON.stringify(none));
    const wins = Math.floor(next() * slice.games);
    assert.ok(s.rate(wins, slice.games, slice).num <= s.count(slice));
    // One game short of all: its shift may push it over the games, never past them.
    const most = s.rate(slice.games - 1, slice.games, slice);
    assert.ok(most.num <= most.den, JSON.stringify(most));
  }
});

test('the games never go under the installations: a group of one record per installation shows at least its installations', () => {
  const s = createStats({ noise: NOISE_KEY });
  let moved = 0;
  for (let k = 0; k < 300; k++) {
    const installs = 10 + (k % 20);
    const g = group(Object.fromEntries(Array.from({ length: installs }, (_, i) => [`o${k}i${i}`, 1])));
    const shown = s.count(g);
    assert.ok(shown >= installs && shown <= installs + 2, `${installs} → ${shown}`);
    if (shown !== installs) moved++;
  }
  // A shift down meets the bound (4 in 9 of them stay at the installations), a shift up does not.
  assert.ok(moved > 60 && moved < 160, `moved ${moved}`);
});

test('a mean takes a published count of values and moves by a few values\' worth: little on a thousand, more on ten', () => {
  const s = createStats({ noise: NOISE_KEY });
  const exact = createStats();
  const next = random(8);
  let far = 0;
  for (let k = 0; k < 100; k++) {
    const per = {};
    for (let i = 0; i < 100; i++) per[`m${k}i${i}`] = 10;
    const big = group(per);
    const values = Array.from({ length: 1000 }, () => 1 + Math.floor(next() * 8));
    const a = s.mean(values, big, 'place');
    const b = exact.mean(values, big, 'place');
    assert.equal(a.n, s.count(big));
    assert.ok(Math.abs(a.mean - b.mean) < 0.05, `${a.mean} vs ${b.mean}`);
    const small = group(Object.fromEntries(Array.from({ length: 5 }, (_, i) => [`s${k}i${i}`, 2])));
    const few = values.slice(0, 10);
    if (s.mean(few, small, 'place').mean !== exact.mean(few, small, 'place').mean) far++;
  }
  assert.ok(far > 90, `means of ten values that moved: ${far}`);
  // The sum moves too, not only the count: the mean is not the true sum over the published count.
  let plain = 0;
  for (let k = 0; k < 100; k++) {
    const g = group(Object.fromEntries(Array.from({ length: 6 }, (_, i) => [`q${k}i${i}`, 5])));
    const values = Array.from({ length: 30 }, () => 1 + Math.floor(next() * 8));
    const m = s.mean(values, g, 'place');
    if (m.mean === Math.round((values.reduce((a, b) => a + b, 0) / m.n) * 1000) / 1000) plain++;
  }
  assert.ok(plain < 10, `means that are the true sum over the published count: ${plain}`);
  // A Moments gives the same as its values.
  const g = group({ a: 4, b: 4, c: 4, d: 4, e: 4 });
  const values = [1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4];
  assert.deepEqual(s.mean(values.reduce((m, x) => m.add(x), new Moments()), g, 'place'), s.mean(values, g, 'place'));
});

test('a placement publishes every place\'s count with its shift, none under 0', () => {
  const s = createStats({ noise: NOISE_KEY });
  const exact = createStats();
  const g = group(Object.fromEntries(Array.from({ length: 10 }, (_, i) => [`p${i}`, 4])));
  const places = Array.from({ length: 40 }, (_, i) => 1 + (i % 7));
  const a = s.placement(places, g);
  const b = exact.placement(places, g);
  assert.deepEqual(b.dist, [6, 6, 6, 6, 6, 5, 5, 0]);
  assert.ok(a.dist.every((c, i) => c >= 0 && Math.abs(c - b.dist[i]) <= 2), JSON.stringify(a.dist));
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

test('a pass with a key publishes moved counts; a rebuild publishes the same, a new record moves its groups\' counts', () => {
  const exact = recordsKit({ views: [winrateView()] });
  fill(exact);
  exact.refresh();
  const kit = recordsKit({ views: [winrateView()], noise: NOISE_KEY });
  fill(kit);
  kit.refresh();
  const truth = answers(exact);
  const first = answers(kit);
  // The installations are exact; the games and wins move by 2 at most, and the games of a slice and its row are one count.
  first.forEach((d, i) => {
    assert.equal(d.installs, truth[i].installs);
    assert.ok(Math.abs(d.games - truth[i].games) <= 2 && d.rows[0].games === d.games && d.rows[0].winrate.den === d.games, JSON.stringify(d));
    assert.ok(Math.abs(d.rows[0].winrate.num - truth[i].rows[0].winrate.num) <= 2);
  });
  assert.notDeepEqual(first.map(d => d.games), truth.map(d => d.games));
  // A rebuild: the same records, the same numbers.
  assert.equal(kit.refresh({ force: true }).built, true);
  assert.deepEqual(answers(kit), first);
  // One more gold game: gold and all have other records now and take new shifts; platinum and diamond keep theirs.
  kit.add(100, ranked({ rank: 'gold', res: 'L' }));
  kit.refresh({ force: true });
  const after = answers(kit);
  assert.deepEqual(after.slice(2), first.slice(2));
  exact.add(100, ranked({ rank: 'gold', res: 'L' }));
  exact.refresh({ force: true });
  assert.deepEqual(answers(exact).map(d => d.games).slice(0, 2), [82, 24]);
  [exact, kit].forEach(k => k.close());
});

test('the pool makes its noise key once, in the pass, keeps it in its own row and never serves it', () => {
  const kit = recordsKit({ views: [winrateView()] });
  fill(kit);
  // The service's pass: no key given, so the pool's own.
  assert.equal(kit.refresh({ noise: undefined }).built, true);
  const key = kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body;
  assert.match(key, /^[0-9a-f]{64}$/);
  const own = answers(kit);
  // The numbers are that key's: the same records with the key given publish the same.
  const same = recordsKit({ views: [winrateView()], noise: key });
  fill(same);
  same.refresh();
  assert.deepEqual(answers(same), own);
  // The next pass keeps the key; a forget withdraws the views and leaves the key; no answer holds it.
  kit.refresh({ noise: undefined, force: true });
  assert.equal(kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body, key);
  assert.deepEqual(answers(kit), own);
  kit.forget(100);
  assert.equal(kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(NOISE_ROW).body, key);
  assert.equal(kit.status().views, 1, 'the key is no view');
  assert.equal(kit.request('records-key').status, 404);
  assert.equal(JSON.stringify(own).includes(key.slice(0, 12)), false);
  [kit, same].forEach(k => k.close());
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
  // The pattern view publishes every count through a helper: only the installations and suppressed stay.
  assert.deepEqual(steadyNumbers(build(winrateView()), ask('test-winrate')), ['*.installs', '*.rows.*.installs', '*.suppressed']);
  // A row's games written as they are: found.
  assert.deepEqual(steadyNumbers(build(raw), ask('test-raw')), ['*.installs', '*.rows.*.games', '*.rows.*.installs', '*.suppressed']);
});

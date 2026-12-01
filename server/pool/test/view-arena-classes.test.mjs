// The view arena-classes (metric arena.class.runs, rules arena-run-1): Arena classes by finished runs, AC17 of
// TASK-2026-11-26-pro-collection (package E1). The pool counts the runs, their share, the share with 7 wins or more,
// the win rate of their games and the mean wins of each class as a hand calculation does: the expected numbers below
// come from the runs as listed, with a Wilson interval and a mean interval written out here, not taken from stats.mjs.
// golden/arena-classes.json holds the route's answers to the fixture; the .NET test OwnArenaTests reads them with the
// app's parser. HP_REGEN_ARENA_CLASSES=1 writes the file again.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import test from 'node:test';
import * as arenaClasses from '../node/records/views/arena-classes.mjs';
import { checkView, loadModules } from '../node/records/loader.mjs';
import { steadyNumbers } from './records-audit.mjs';
import { TODAY, arenaRun, install, recordsKit } from './records-kit.mjs';

const VIEW = 'arena-classes';
const GOLDEN = new URL('./golden/arena-classes.json', import.meta.url);
const BUILD = 255790;
const PATCH = 'b255790';
const PATCHES = Object.freeze({ v: 1, lines: { constructed: [], battlegrounds: [], arena: [{ id: PATCH, fromBuild: BUILD, fromDay: TODAY - 10 }] } });
const HIDDEN = { runs: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };

// The fixture: [installation, kind, class, wins, losses] of finished runs, all on the kit's day and build.
const RUNS = [
  // MAGE, installations 1-6, two runs each: 12 runs, wins 75, losses 33.
  [1, 'arena', 'MAGE', 12, 1], [1, 'arena', 'MAGE', 7, 3], [2, 'arena', 'MAGE', 5, 3], [2, 'arena', 'MAGE', 3, 3],
  [3, 'arena', 'MAGE', 9, 3], [3, 'arena', 'MAGE', 0, 3], [4, 'arena', 'MAGE', 7, 3], [4, 'arena', 'MAGE', 12, 2],
  [5, 'arena', 'MAGE', 4, 3], [5, 'arena', 'MAGE', 6, 3], [6, 'arena', 'MAGE', 2, 3], [6, 'arena', 'MAGE', 8, 3],
  // PRIEST, 7-11, two 7-3 runs each; WARRIOR, 12-16, two 3-3 runs each: 10 runs apiece, all alike.
  ...[7, 8, 9, 10, 11].flatMap(n => [[n, 'arena', 'PRIEST', 7, 3], [n, 'arena', 'PRIEST', 7, 3]]),
  ...[12, 13, 14, 15, 16].flatMap(n => [[n, 'arena', 'WARRIOR', 3, 3], [n, 'arena', 'WARRIOR', 3, 3]]),
  // HUNTER, 17-21: six runs of five installations, wins 36, losses 15.
  [17, 'arena', 'HUNTER', 5, 3], [17, 'arena', 'HUNTER', 12, 0], [18, 'arena', 'HUNTER', 1, 3], [19, 'arena', 'HUNTER', 4, 3],
  [20, 'arena', 'HUNTER', 8, 3], [21, 'arena', 'HUNTER', 6, 3],
  // ROGUE, 22-25, and SHAMAN, 26-29: six runs of four installations each.
  [22, 'arena', 'ROGUE', 0, 3], [22, 'arena', 'ROGUE', 1, 3], [23, 'arena', 'ROGUE', 2, 3], [23, 'arena', 'ROGUE', 3, 3],
  [24, 'arena', 'ROGUE', 4, 3], [25, 'arena', 'ROGUE', 5, 3],
  [26, 'arena', 'SHAMAN', 6, 3], [26, 'arena', 'SHAMAN', 7, 3], [27, 'arena', 'SHAMAN', 8, 3], [27, 'arena', 'SHAMAN', 9, 3],
  [28, 'arena', 'SHAMAN', 10, 3], [29, 'arena', 'SHAMAN', 11, 3],
  // Underground, DEMONHUNTER, 30-34, two runs each (loss limit 5): wins 65, losses 44.
  [30, 'underground', 'DEMONHUNTER', 12, 4], [30, 'underground', 'DEMONHUNTER', 6, 5], [31, 'underground', 'DEMONHUNTER', 3, 5],
  [31, 'underground', 'DEMONHUNTER', 9, 5], [32, 'underground', 'DEMONHUNTER', 12, 0], [32, 'underground', 'DEMONHUNTER', 1, 5],
  [33, 'underground', 'DEMONHUNTER', 5, 5], [33, 'underground', 'DEMONHUNTER', 7, 5], [34, 'underground', 'DEMONHUNTER', 10, 5],
  [34, 'underground', 'DEMONHUNTER', 0, 5],
];

/**
 * A kit with the fixture's runs, two runs without a build and ten Arena games (mode arena), which the view takes and
 * never counts; with `noise`, the key of the noise on published counts (none by default: the hand calculation is exact).
 */
function fixture(noise = null) {
  const kit = recordsKit({ views: [arenaClasses], patches: PATCHES, noise });
  for (const [n, kind, cls, wins, losses] of RUNS) kit.add(n, arenaRun({ kind, cls, wins, losses }, { build: BUILD }));
  kit.add(35, arenaRun({ cls: 'MAGE', wins: 7, losses: 3 }));
  kit.add(36, arenaRun({ cls: 'MAGE', wins: 2, losses: 3 }));
  for (let n = 40; n < 50; n++) kit.add(n, { id: `${(0xa0000 + n).toString(16).padStart(32, '0')}`, day: TODAY, mode: 'arena', res: 'W', cls: 'ROGUE', build: BUILD });
  assert.equal(kit.refresh().built, true);
  return kit;
}

// The hand calculation. Shares: the Wilson interval, z = 1.96, clamped to 0..1; means: mean +/- 1.96 s / sqrt(n) with
// the sample standard deviation; values rounded to 3 decimals as the pool rounds them; nothing under 10 in the
// denominator has a value.
const Z = 1.96;
const r3 = x => Math.round(x * 1000) / 1000;
function share(num, den) {
  if (den < 10) return { num, den, value: null, low: null, high: null, rankable: false };
  const p = num / den;
  const centre = (p + Z * Z / (2 * den)) / (1 + Z * Z / den);
  const half = Z * Math.sqrt(p * (1 - p) / den + Z * Z / (4 * den * den)) / (1 + Z * Z / den);
  // Every share here is of 108 games or fewer: its half-width is above 5 points, so none is rankable.
  return { num, den, value: r3(p), low: r3(Math.max(0, centre - half)), high: r3(Math.min(1, centre + half)), rankable: false };
}
function meanWins(list, rankable) {
  const n = list.length;
  if (n < 10) return { n, mean: null, low: null, high: null, rankable: false };
  const mean = list.reduce((a, x) => a + x, 0) / n;
  const s = Math.sqrt(list.reduce((a, x) => a + (x - mean) ** 2, 0) / (n - 1));
  const half = Z * s / Math.sqrt(n);
  return { n, mean: r3(mean), low: r3(mean - half), high: r3(mean + half), rankable };
}
const winsOf = cls => RUNS.filter(r => r[2] === cls).map(r => r[3]);

test('AC17: Arena classes by runs are the hand calculation: share, 7+ wins, win rate, mean wins, order and suppressed', () => {
  const kit = fixture();
  const answer = kit.answer(VIEW);
  assert.equal(answer.available, true);
  assert.equal(answer.metric, 'arena.class.runs');
  assert.equal(answer.rulesVersion, 'arena-run-1');
  assert.deepEqual(answer.period, { line: 'arena', patch: PATCH, builds: [BUILD, BUILD], window: 'patch', fromDay: TODAY - 10, toDay: TODAY });

  // The kind: 50 runs (MAGE 12, PRIEST 10, WARRIOR 10, HUNTER 6, ROGUE 6, SHAMAN 6) of installations 1-29. ROGUE and
  // SHAMAN have four installations each: not listed, counted in suppressed. Their 12 runs of 8 installations are what
  // the kind holds beyond its listed classes: 10 runs and 5 installations or more, so no class is hidden for them.
  const d = answer.data;
  assert.deepEqual([d.runs, d.installs, d.quality, d.suppressed], [50, 29, 'ok', 2]);

  // MAGE: 6 runs of 12 with 7+ wins (12, 7, 9, 7, 12, 8); 75 wins, 33 losses; mean 75/12 = 6.25, s = sqrt(152.25/11)
  // = 3.720, half 1.96 * 3.720 / sqrt 12 = 2.105: not rankable (above 0.3 wins).
  // PRIEST: ten 7-3 runs: 7+ 10/10, win rate 70/100, mean 7 with s = 0: rankable. WARRIOR: ten 3-3 runs: 7+ 0/10, win
  // rate 30/60, mean 3, rankable. HUNTER: six runs (5, 12, 1, 4, 8, 6 wins; 15 losses): 7+ 2/6 and the mean of six
  // runs have no value under 10 runs; its 51 games give the win rate 36/51.
  const expected = {
    MAGE: { cls: 'MAGE', runs: 12, installs: 6, share: share(12, 50), seven: share(6, 12), winrate: share(75, 108), wins: meanWins(winsOf('MAGE'), false), quality: 'ok' },
    PRIEST: { cls: 'PRIEST', runs: 10, installs: 5, share: share(10, 50), seven: share(10, 10), winrate: share(70, 100), wins: meanWins(winsOf('PRIEST'), true), quality: 'ok' },
    WARRIOR: { cls: 'WARRIOR', runs: 10, installs: 5, share: share(10, 50), seven: share(0, 10), winrate: share(30, 60), wins: meanWins(winsOf('WARRIOR'), true), quality: 'ok' },
    HUNTER: { cls: 'HUNTER', runs: 6, installs: 5, share: share(6, 50), seven: share(2, 6), winrate: share(36, 51), wins: meanWins(winsOf('HUNTER'), false), quality: 'small_sample' },
  };
  assert.deepEqual(expected.MAGE.wins, { n: 12, mean: 6.25, low: 4.145, high: 8.355, rankable: false });
  assert.deepEqual(expected.PRIEST.wins, { n: 10, mean: 7, low: 7, high: 7, rankable: true });
  assert.deepEqual(expected.HUNTER.seven, { num: 2, den: 6, value: null, low: null, high: null, rankable: false });

  // Order: the rankable rows by mean wins (PRIEST 7, WARRIOR 3), then the rest by runs (MAGE 12, HUNTER 6).
  assert.deepEqual(d.rows.map(r => r.cls), ['PRIEST', 'WARRIOR', 'MAGE', 'HUNTER']);
  for (const row of d.rows) assert.deepEqual(row, expected[row.cls], row.cls);
});

test('AC17: Underground is a slice of its own: its runs never count in Arena, and the Arena query is the default', () => {
  const kit = fixture();
  assert.deepEqual(kit.answer(VIEW, { kind: 'arena' }).data, kit.answer(VIEW).data);
  // DEMONHUNTER, ten runs of installations 30-34: 7+ wins 5/10 (12, 9, 12, 7, 10); 65 wins, 44 losses; mean 6.5,
  // s = sqrt(166.5/9) = 4.301, half 1.96 * 4.301 / sqrt 10 = 2.666; the only class: share 10/10.
  const d = kit.answer(VIEW, { kind: 'underground' }).data;
  assert.deepEqual([d.runs, d.installs, d.quality, d.suppressed], [10, 5, 'ok', 0]);
  assert.deepEqual(d.rows, [{ cls: 'DEMONHUNTER', runs: 10, installs: 5, share: share(10, 10), seven: share(5, 10), winrate: share(65, 109),
    wins: meanWins(winsOf('DEMONHUNTER'), false), quality: 'ok' }]);
  assert.deepEqual(d.rows[0].wins, { n: 10, mean: 6.5, low: 3.834, high: 9.166, rankable: false });
});

test('a run without a build is in the unknown window only; Arena games and a query outside the contract are not counted', () => {
  const kit = fixture();
  const unknown = kit.answer(VIEW, { patch: 'unknown' });
  // Two runs of two installations: under 5 installations, the slice publishes nothing.
  assert.equal(unknown.available, true);
  assert.equal(unknown.period.window, '30d');
  assert.deepEqual(unknown.data, HIDDEN);
  assert.deepEqual(kit.answer(VIEW).windows, [
    { patch: PATCH, window: 'patch' }, { patch: PATCH, window: '7d' }, { patch: PATCH, window: '30d' }, { patch: 'unknown', window: '30d' },
  ]);
  // Every record of the fixture is today's: the windows of the patch hold the same runs.
  for (const window of ['7d', '30d']) assert.deepEqual(kit.answer(VIEW, { window }).data, kit.answer(VIEW).data, window);

  assert.equal(kit.request(VIEW, { kind: 'draft' }).status, 400);
  assert.equal(kit.request(VIEW, { kind: 'arena', fmt: 'standard' }).status, 400);
});

test('a kind of fewer than 5 installations publishes nothing; a class of fewer than 5 counts in suppressed', () => {
  const kit = recordsKit({ views: [arenaClasses], patches: PATCHES });
  for (let n = 1; n <= 4; n++) kit.add(n, arenaRun({ cls: 'MAGE' }, { build: BUILD }), arenaRun({ cls: 'MAGE' }, { build: BUILD }), arenaRun({ cls: 'MAGE' }, { build: BUILD }));
  kit.refresh();
  // Twelve runs of four installations.
  assert.deepEqual(kit.answer(VIEW).data, HIDDEN);

  kit.add(5, arenaRun({ cls: 'PALADIN', wins: 12, losses: 0 }, { build: BUILD }));
  kit.refresh({ force: true });
  // Thirteen runs of five installations: the kind is published, MAGE (four installations) and PALADIN (one) are not.
  // Its rest after no listed class is the whole kind, which passes.
  assert.deepEqual(kit.answer(VIEW).data, { runs: 13, installs: 5, quality: 'ok', suppressed: 2, rows: [] });
});

test('the rest of a kind after its listed classes passes the thresholds, or its smallest listed class is hidden too', () => {
  const kit = recordsKit({ views: [arenaClasses], patches: PATCHES });
  for (let n = 1; n <= 5; n++) kit.add(n, arenaRun({ cls: 'MAGE', wins: 4 }, { build: BUILD }), arenaRun({ cls: 'MAGE', wins: 6 }, { build: BUILD }));
  for (let n = 6; n <= 10; n++) kit.add(n, arenaRun({ cls: 'PRIEST' }, { build: BUILD }), arenaRun({ cls: 'PRIEST' }, { build: BUILD }));
  kit.add(10, arenaRun({ cls: 'PRIEST' }, { build: BUILD }), arenaRun({ cls: 'PRIEST' }, { build: BUILD }));
  kit.add(11, arenaRun({ cls: 'ROGUE', wins: 12, losses: 1 }, { build: BUILD }), arenaRun({ cls: 'ROGUE' }, { build: BUILD }), arenaRun({ cls: 'ROGUE', wins: 0 }, { build: BUILD }));
  kit.refresh();
  // By hand: the kind is 25 runs of 11 installations; MAGE 10 of 5, PRIEST 12 of 5, ROGUE 3 of 1 (not listed). With
  // MAGE and PRIEST listed, the kind minus both would be ROGUE's 3 runs of one installation, under 10 runs: the
  // smaller class, MAGE, is hidden as well, and the rest becomes MAGE and ROGUE, 13 runs of 6 installations.
  const d = kit.answer(VIEW).data;
  assert.deepEqual([d.runs, d.installs, d.suppressed], [25, 11, 2]);
  assert.deepEqual(d.rows.map(r => [r.cls, r.runs, r.installs]), [['PRIEST', 12, 5]]);
});

test('A6 r.8: a forget withdraws the whole view, the other kind too, and so does one of Arena games only; the next publication counts without it', () => {
  const kit = fixture();
  const asks = [{}, { kind: 'underground' }, { window: '7d' }, { patch: 'unknown' }];
  const withdrawn = () => {
    for (const q of asks) {
      const a = kit.answer(VIEW, q);
      assert.deepEqual([a.available, a.reason, a.published, a.data], [false, 'rebuilding', null, null], JSON.stringify(q));
    }
  };
  // Arena, as in AC17: 50 runs of installations 1-29, four classes listed, ROGUE and SHAMAN suppressed.
  const arenaOf = d => [d.runs, d.installs, d.suppressed, d.rows.map(r => [r.cls, r.runs, r.installs])];
  const ARENA = [50, 29, 2, [['PRIEST', 10, 5], ['WARRIOR', 10, 5], ['MAGE', 12, 6], ['HUNTER', 6, 5]]];
  assert.deepEqual(arenaOf(kit.answer(VIEW).data), ARENA);

  // Installation 30: two Underground runs and nothing in Arena.
  kit.forget(30);
  withdrawn();
  assert.deepEqual(kit.logs, [{ ok: true, status: 'records_withdrawn', view: VIEW, withdrawals: 1 }]);
  assert.deepEqual(kit.status().withdrawals, { [VIEW]: 1 });
  assert.equal(kit.refresh().built, false, 'nothing is rebuilt before the next publication');

  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  // Underground: DEMONHUNTER's eight runs of installations 31-34, under 5 installations: the kind publishes nothing.
  assert.deepEqual(kit.answer(VIEW, { kind: 'underground' }).data, HIDDEN);
  assert.deepEqual(arenaOf(kit.answer(VIEW).data), ARENA);
  assert.deepEqual(kit.status().withdrawals, {});

  // Installation 40: one Arena game and no run. The view took it with the line's modes, so it goes all the same.
  kit.forget(40);
  withdrawn();
  assert.deepEqual(kit.logs.slice(1), [{ ok: true, status: 'records_withdrawn', view: VIEW, withdrawals: 1 }]);
  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  assert.deepEqual(arenaOf(kit.answer(VIEW).data), ARENA, 'its game was never counted');
});

test('the pool loads the view with the catalog: arena.class.runs is implemented with the rules arena-run-1', async () => {
  assert.equal(checkView(arenaClasses, { file: 'arena-classes.mjs' }).view.key, VIEW);
  const lines = [];
  const modules = await loadModules({ log: line => lines.push(line) });
  assert.ok(modules.views.some(v => v.key === VIEW && v.metric === 'arena.class.runs' && v.rules === 'arena-run-1'), JSON.stringify(modules.rejected));
  assert.equal(modules.rejected.filter(r => r.module === 'views/arena-classes.mjs').length, 0);
});

// A6 rounds 4 and 5 (handover-A6 §14, §16; docs/analytics-records.md, "Noise"): the noise reaches every count the view
// publishes, its installations too.
const byClass = (a, b) => (a.cls < b.cls ? -1 : a.cls > b.cls ? 1 : 0);
/** Eight noise keys, as steadyNumbers makes them. */
const KEYS = Array.from({ length: 8 }, (_, k) => `${(k + 1).toString(16)}`.repeat(64).slice(0, 64));

test('A6 r.5: under the noise only suppressed stays put: every count and every installations count goes through a helper', () => {
  // Rows by class: the noise may reorder rows of close runs, and a path names a row by its place. Only the counts: a
  // value, an interval or a mean is no count, and here some are whole under every key (PRIEST, ten runs of 7 wins: 7+ in
  // 10 of 10, a share of 1).
  const notCounts = new Set(['value', 'low', 'high', 'mean']);
  const ask = kit => ['arena', 'underground'].map(kind => {
    const data = kit.answer(VIEW, { kind }).data;
    return JSON.parse(JSON.stringify({ ...data, rows: [...data.rows].sort(byClass) }, (k, v) => (notCounts.has(k) ? undefined : v)));
  });
  assert.deepEqual(steadyNumbers(fixture, ask), ['*.suppressed']);
});

test("A6 r.4: a class's share of its kind is its own published runs of the kind's, and the rows follow them", () => {
  for (const noise of KEYS) {
    const kit = fixture(noise);
    for (const kind of ['arena', 'underground']) {
      const d = kit.answer(VIEW, { kind }).data;
      for (const r of d.rows) assert.deepEqual([r.share.num, r.share.den], [Math.min(r.runs, d.runs), d.runs], `${kind} ${r.cls}`);
      // The rows whose mean wins cannot be ranked come by their published runs.
      const rest = d.rows.filter(r => !r.wins?.rankable);
      for (let i = 1; i < rest.length; i++) assert.ok(rest[i - 1].runs > rest[i].runs || (rest[i - 1].runs === rest[i].runs && rest[i - 1].cls < rest[i].cls));
    }
    kit.close();
  }
});

test('no installation id reaches an answer', () => {
  const kit = fixture();
  const text = JSON.stringify([kit.answer(VIEW), kit.answer(VIEW, { kind: 'underground' }), kit.answer(VIEW, { patch: 'unknown' })]);
  for (let n = 1; n <= 50; n++) assert.equal(text.includes(install(n)), false, `install ${n}`);
});

/** The route's answers to the fixture that the golden file holds: Arena, Underground, and a slice that publishes nothing. */
function answers() {
  const kit = fixture();
  return {
    v: 1, view: VIEW, rules: arenaClasses.rules,
    answers: {
      arena: kit.answer(VIEW, { kind: 'arena' }),
      underground: kit.answer(VIEW, { kind: 'underground' }),
      unknown: kit.answer(VIEW, { kind: 'arena', patch: 'unknown' }),
    },
  };
}

if (process.env.HP_REGEN_ARENA_CLASSES === '1') writeFileSync(GOLDEN, JSON.stringify(answers(), null, 2) + '\n');

test('golden: the answers the .NET parser reads are what the view publishes for the fixture', () => {
  assert.deepEqual(JSON.parse(readFileSync(GOLDEN, 'utf8')), answers());
});

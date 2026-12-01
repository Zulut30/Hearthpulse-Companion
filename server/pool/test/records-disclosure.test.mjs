// What subtraction gives away (TASK-2026-11-26-pro-collection A6, round 2): the witnesses of QA Q1 (T1-T4, 12-14),
// Q3 (X, two views) and Q4 (15), and the paths A and B of review M1 and M2, each through the real pass and route. Each
// test works the outcome out by hand in its comments, then audits the whole snapshot with records-audit.mjs: no
// combination of the published numbers is the count of fewer than 5 installations, whatever the combination.
import assert from 'node:assert/strict';
import test from 'node:test';
import { COIN, RANKS, oneOf, param } from '../node/records/buckets.mjs';
import { Group } from '../node/records/stats.mjs';
import { auditPool, disclosures, exactDisclosures, rankedCells, windowOf } from './records-audit.mjs';
import { TODAY, ranked, recordsKit, winrateView } from './records-kit.mjs';

const STANDARD = RANKS.map(rank => ({ fmt: 'standard', rank }));
/** Patch p1 since day TODAY − 40, so its windows are patch, 30d and 7d; records of build 100 are in it. */
const P1 = { v: 1, lines: { constructed: [{ id: 'p1', fromBuild: 100, fromDay: TODAY - 40 }] } };

/** Whether an audit record is in the group of these coordinates (the buckets by the record's own buckets). */
function matches(rec, coords) {
  return Object.entries(coords).every(([dim, value]) => (dim === 'rank' ? rec.ranks.includes(value)
    : dim === 'coin' ? rec.coins.includes(value)
      : dim === 'arch' ? (rec.oarch ?? null) === value
        : (rec[dim] ?? null) === value));
}

/**
 * The groups a view published in every window of its snapshot: each slice of `queries` whose totals it shows and each
 * row it lists (the row's coordinates are its fields named in `rowDims`), as the audit reads them.
 */
function published(kit, key, queries, rowDims = ['cls']) {
  const out = [];
  for (const w of kit.answer(key).windows) {
    const inWindow = windowOf(kit, w);
    for (const q of queries) {
      const data = kit.answer(key, { ...q, patch: w.patch, window: w.window }).data;
      if (data.games === null) continue;
      out.push({ name: `${key} ${w.window} ${JSON.stringify(q)}`, has: r => inWindow(r) && matches(r, q) });
      for (const row of data.rows) {
        const coords = { ...q, ...Object.fromEntries(rowDims.filter(dim => Object.hasOwn(row, dim)).map(dim => [dim, row[dim]])) };
        out.push({ name: `${key} ${w.window} ${JSON.stringify(coords)}`, has: r => inWindow(r) && matches(r, coords) });
      }
    }
  }
  return out;
}

const label = r => `i${r.iid} ${r.rank ?? '-'}${r.band ? '/' + r.band : ''} ${r.cls}${r.oarch ? '/' + r.oarch : ''} ${r.first === true ? 'first' : r.first === false ? 'coin' : '?'} d${TODAY - r.day}`;
/** The audit of a whole pass: every view's published groups together. */
const audit = (pool, ...groups) => disclosures(pool.records, groups.flat(), { label });
/** The rank buckets a winrateView-shaped view publishes, in the default window. */
const shownRanks = (kit, key = 'test-winrate', query = {}) => RANKS.filter(rank => kit.answer(key, { ...query, rank }).data.games !== null);

/**
 * A test view of slices (`slices(rec)`: the coordinates of each slice a record is in, built by `ask(params)` for a
 * query) with totals and a base win rate, and rows below each slice (`rows(rec)`: each row's own coordinates, listed
 * with their values) with a win rate. Every slice and row is a Group, all handed to the check.
 */
function tableView({ key, query, ask, slices, rows = () => [], nesting = {} }) {
  return {
    key, metric: `test.${key}`, rules: `${key}-1`, line: 'constructed', modes: ['ranked'], query, nesting,
    start: () => new Map(),
    add(acc, rec) {
      const won = rec.body.res === 'W' ? 1 : 0;
      for (const coords of slices(rec)) {
        const id = JSON.stringify(coords);
        let slice = acc.get(id);
        if (!slice) acc.set(id, slice = Object.assign(new Group(coords), { wins: 0, rows: new Map() }));
        slice.add(rec.iid);
        slice.wins += won;
        for (const own of rows(rec)) {
          const rid = JSON.stringify(own);
          let row = slice.rows.get(rid);
          if (!row) slice.rows.set(rid, row = Object.assign(new Group({ ...coords, ...own }), { wins: 0, own }));
          row.add(rec.iid);
          row.wins += won;
        }
      }
    },
    groups: acc => [...acc.values()].flatMap(slice => [slice, ...slice.rows.values()]),
    finish(acc, ctx) {
      const body = {};
      for (const [id, slice] of acc) {
        const totals = ctx.stats.totals(slice);
        if (totals.games === null) continue;
        const { rows: out, suppressed } = ctx.stats.rows(slice.rows.values(), row => ({ ...row.own, games: ctx.stats.count(row), winrate: ctx.stats.rate(row.wins, row.games, row) }));
        body[id] = { ...totals, base: ctx.stats.rate(slice.wins, slice.games, slice), suppressed, rows: out };
      }
      return body;
    },
    slice: (body, p) => body[JSON.stringify(ask(p))] ?? { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] },
  };
}

const fmtRank = { fmt: oneOf(['standard', 'wild'], 'standard'), rank: param.rank };
const bySlice = rec => rec.ranks.map(rank => ({ fmt: rec.fmt, rank }));

test('QA T1: all − gold − d4-legend would be silver, 2 wins of 2 games of one installation, when d4-legend holds only legend', () => {
  const kit = recordsKit({ views: [winrateView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'legend', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'gold', games: 15, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'silver', games: 2, installs: 1, wins: 2, from: 11 });
  kit.refresh();
  // By hand: all 27 games of 11 installations, gold 15/5, legend = d4-legend 10/5 (twins), silver 2/1 under the
  // thresholds. The rest of all after its leagues is silver alone: legend, the smaller, goes, and its twin d4-legend
  // with it (before round 2 d4-legend stayed and gave legend back). All publishes the rest legend + silver, 12 games.
  assert.deepEqual(shownRanks(kit), ['all', 'gold']);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

test('QA T2: the same with d4-1 for legend: diamond, d4-1 and d4-legend are one set of records and go together', () => {
  const kit = recordsKit({ views: [winrateView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'diamond', band: 'd4-1', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'gold', games: 15, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'silver', games: 2, installs: 1, wins: 2, from: 11 });
  kit.refresh();
  assert.deepEqual(shownRanks(kit), ['all', 'gold']);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

test('QA T3: all − gold − diamond − (d4-legend − d4-1) would be silver; the second cover of all closes it', () => {
  const kit = recordsKit({ views: [winrateView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'legend', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'diamond', band: 'd4-1', games: 15, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'gold', games: 20, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { rank: 'silver', games: 2, installs: 1, wins: 2, from: 16 });
  kit.refresh();
  // By hand: all 47/16, legend 10/5, diamond = d4-1 15/5, d4-legend 25/10, gold 20/5, silver 2/1.
  // - all by leagues: the rest is silver, so legend (10) goes; then legend + silver is 12 games of 6 installations.
  // - all by bronze..platinum + d4-legend: the rest is silver again, so gold (20 < 25) goes.
  // - d4-legend = d4-1 + legend: its rest would be legend alone, a hidden part: d4-1 goes, and diamond, its twin.
  // Left: all 47 and d4-legend 25; all − d4-legend is gold + silver, 22 games.
  assert.deepEqual(shownRanks(kit), ['all', 'd4-legend']);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

const ARCH = { cls: 'split', arch: 'split' };
/** Slices per format and rank, rows per class and per archetype (the record's `oarch` stands for its archetype here). */
const archView = () => tableView({ key: 'test-arch', query: fmtRank, ask: p => ({ fmt: p.fmt, rank: p.rank }), slices: bySlice, nesting: ARCH,
  rows: rec => [{ cls: rec.body.cls }, { cls: rec.body.cls, arch: rec.body.oarch }] });

test('QA T4: the only archetype of a hidden class is the same records: it goes with the class', () => {
  const kit = recordsKit({ views: [archView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { cls: 'MAGE', oarch: 'Spell Mage', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { cls: 'PRIEST', oarch: 'Control Priest', games: 15, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { cls: 'ROGUE', oarch: 'Tempo Rogue', games: 2, installs: 1, wins: 2, from: 11 });
  kit.refresh();
  // By hand: slice 27/11; MAGE = Spell Mage 10/5; PRIEST = Control Priest 15/5; ROGUE 2/1. The rest of the slice
  // after its classes is ROGUE: MAGE goes, and Spell Mage with it. Before round 2: slice − PRIEST − Spell Mage = ROGUE.
  const data = kit.answer('test-arch').data;
  assert.deepEqual(data.rows.map(r => [r.cls, r.arch ?? null, r.games]), [['PRIEST', null, 15], ['PRIEST', 'Control Priest', 15]]);
  assert.deepEqual(audit(pool, published(kit, 'test-arch', STANDARD, ['cls', 'arch'])), []);
});

test('a hidden class whose published archetypes make all of it: one archetype goes too', () => {
  const kit = recordsKit({ views: [archView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { cls: 'MAGE', oarch: 'Spell Mage', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { cls: 'MAGE', oarch: 'Big Spell Mage', games: 10, installs: 5, wins: 3, from: 1 });
  pool.spread(ranked, { cls: 'PRIEST', oarch: 'Control Priest', games: 25, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { cls: 'ROGUE', oarch: 'Tempo Rogue', games: 2, installs: 1, wins: 2, from: 11 });
  kit.refresh();
  // By hand: slice 47/11; MAGE 20/5 = Spell 10/5 + Big Spell 10/5; PRIEST 25/5; ROGUE 2/1. The slice's rest is ROGUE:
  // MAGE (20 < 25) goes. Both archetypes pass by themselves and against MAGE (10 games of 5 installations each), but
  // together they are MAGE: the smaller goes (a tie of 10/5: the first one met, Spell Mage).
  // Without that, slice − PRIEST − Spell − Big Spell = ROGUE.
  const data = kit.answer('test-arch').data;
  assert.deepEqual(data.rows.map(r => [r.cls, r.arch ?? null]), [['MAGE', 'Big Spell Mage'], ['PRIEST', null], ['PRIEST', 'Control Priest']]);
  assert.deepEqual(audit(pool, published(kit, 'test-arch', STANDARD, ['cls', 'arch'])), []);
});

test('QA 12: (7d, all) − (7d, legend) would be the hidden (7d, gold); a line keeps two hidden parts', () => {
  const kit = recordsKit({ views: [winrateView()], patches: P1 });
  const pool = auditPool(kit);
  const old = { build: 100, day: TODAY - 10 };
  pool.spread(ranked, { rank: 'legend', build: 100, games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'legend', ...old, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'gold', build: 100, games: 10, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { rank: 'gold', ...old, games: 2, installs: 1, wins: 2, from: 16 });
  kit.refresh();
  // By hand: 30d (= patch) gold 12/6 ⊃ 7d gold 10/5, the difference i16's 2 games: 7d gold goes. 7d all = 7d legend
  // + 7d gold exactly, so 7d all − 7d legend would be 7d gold, and (30d, gold) minus that, i16: 7d legend goes too
  // (with 7d d4-legend, its twin). 30d keeps every bucket; 7d keeps all only.
  assert.deepEqual(shownRanks(kit, 'test-winrate', { window: '7d' }), ['all']);
  assert.deepEqual(shownRanks(kit, 'test-winrate', { window: '30d' }), ['all', 'gold', 'legend', 'd4-legend']);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

test('the 30 days that are the same records as the last 7 go with them: (7d, all) − (7d, legend) − (30d, gold) would be silver', () => {
  const kit = recordsKit({ views: [winrateView()], patches: P1 });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'legend', build: 100, games: 15, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'gold', build: 100, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'silver', build: 100, games: 2, installs: 1, wins: 2, from: 11 });
  pool.spread(ranked, { rank: 'silver', build: 100, day: TODAY - 10, games: 10, installs: 5, wins: 5, from: 12 });
  kit.refresh();
  // By hand: 7d all 27/11 = legend 15 + gold 10 + silver 2 (one installation): gold goes. 30d gold is the same 10
  // records (no older gold): its twin, so it goes too; else 7d all − 7d legend − 30d gold = 7d silver. Then 30d all =
  // legend + gold + silver 12 exactly with gold hidden: silver, the smaller shown part, goes as well.
  assert.deepEqual(shownRanks(kit, 'test-winrate', { window: '7d' }), ['all', 'legend', 'd4-legend']);
  assert.deepEqual(shownRanks(kit, 'test-winrate', { window: '30d' }), ['all', 'legend', 'd4-legend']);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

const COIN_QUERIES = RANKS.flatMap(rank => COIN.map(coin => ({ fmt: 'standard', rank, coin })));
/** Slices per format, rank and coin with a base win rate (the shape of the mulligan slice, C1). */
const coinView = () => tableView({ key: 'test-coin', query: { ...fmtRank, coin: param.coin }, ask: p => ({ fmt: p.fmt, rank: p.rank, coin: p.coin }),
  slices: rec => rec.ranks.flatMap(rank => rec.coin.map(coin => ({ fmt: rec.fmt, rank, coin }))) });

test('QA 13: rank × coin with a base rate: the hidden cell of a 2 × 2 table is not one line\'s rest', () => {
  const kit = recordsKit({ views: [coinView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'legend', first: true, games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'legend', first: false, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'gold', first: true, games: 10, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { rank: 'gold', first: false, games: 2, installs: 1, wins: 2, from: 16 });
  kit.refresh();
  // By hand: (gold, any) − (gold, first) and (all, coin) − (legend, coin) are i16's 2 games: (gold, first) and
  // (legend, coin) go. (all, first) = (legend, first) + (gold, first) would then give (gold, first) back:
  // (legend, first) goes too. Left the margins: (all|legend|gold, any), (all, first), (all, coin); the four cells
  // are hidden and move together.
  const shown = COIN_QUERIES.filter(q => kit.answer('test-coin', q).data.games !== null).map(q => `${q.rank}/${q.coin}`);
  assert.deepEqual(shown, ['all/any', 'all/first', 'all/coin', 'gold/any', 'legend/any', 'd4-legend/any']);
  assert.deepEqual(audit(pool, published(kit, 'test-coin', COIN_QUERIES)), []);
});

test('QA 14: rank × class: gold − (all, MAGE) + (legend, MAGE) would be (gold, PRIEST), 2 games of one installation', () => {
  const kit = recordsKit({ views: [winrateView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'legend', cls: 'MAGE', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'legend', cls: 'PRIEST', games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'gold', cls: 'MAGE', games: 10, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { rank: 'gold', cls: 'PRIEST', games: 2, installs: 1, wins: 2, from: 16 });
  kit.refresh();
  // By hand: gold − (gold, MAGE) and (all, PRIEST) − (legend, PRIEST) are (gold, PRIEST): both go; then legend's
  // line would be (legend, MAGE) + a hidden (legend, PRIEST): (legend, MAGE) goes. Left: slices and (all, *) rows.
  const rows = rank => kit.answer('test-winrate', { rank }).data.rows.map(r => r.cls);
  assert.deepEqual([rows('all'), rows('legend'), rows('gold')], [['MAGE', 'PRIEST'], [], []]);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

test('review M1, path A: d4-legend − diamond would be legend when diamond is d4-1 only; diamond goes with d4-1', () => {
  const kit = recordsKit({ views: [winrateView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'gold', games: 10, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { rank: 'diamond', band: 'd4-1', games: 20, installs: 5, wins: 10, from: 1 });
  pool.spread(ranked, { rank: 'legend', games: 3, installs: 1, wins: 3, from: 6 });
  kit.refresh();
  // By hand: d4-legend 23/6 − d4-1 20/5 = legend, 3 games of one installation: d4-1 goes, and diamond, the same
  // records. Before round 2 diamond stayed (the pair diamond ⊃ d4-1 is empty) and d4-legend − diamond was legend.
  assert.deepEqual(shownRanks(kit), ['all', 'gold', 'd4-legend']);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

test('review M1, path B: two lines of rank × class; silver − (silver, PRIEST) was the hidden (silver, MAGE)', () => {
  const kit = recordsKit({ views: [winrateView()] });
  const pool = auditPool(kit);
  pool.add(1, ranked({ rank: 'gold', cls: 'MAGE' }), ranked({ rank: 'gold', cls: 'MAGE' }), ranked({ rank: 'gold', cls: 'MAGE' }));
  pool.spread(ranked, { rank: 'gold', cls: 'PRIEST', games: 12, installs: 5, wins: 6, from: 11 });
  pool.spread(ranked, { rank: 'silver', cls: 'MAGE', games: 12, installs: 5, wins: 4, from: 21 });
  pool.spread(ranked, { rank: 'silver', cls: 'PRIEST', games: 12, installs: 5, wins: 7, from: 31 });
  kit.refresh();
  // By hand: (all, MAGE) − (silver, MAGE) and gold − (gold, PRIEST) are (gold, MAGE), one installation: (silver, MAGE)
  // and (gold, PRIEST) go. Silver = (silver, MAGE) + (silver, PRIEST) exactly, so (silver, PRIEST) goes as well.
  const rows = rank => kit.answer('test-winrate', { rank }).data.rows.map(r => r.cls);
  assert.deepEqual([rows('all'), rows('gold'), rows('silver')], [['PRIEST', 'MAGE'], [], []]);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

/** Rows per class and, below each, the games going first (the shape of `first` in constructed-classes, C2): no coin on the row. */
const firstView = () => tableView({ key: 'test-first', query: fmtRank, ask: p => ({ fmt: p.fmt, rank: p.rank }), slices: bySlice, nesting: { cls: 'split' },
  rows: rec => [{ cls: rec.body.cls }, ...(rec.body.first === true ? [{ cls: rec.body.cls, coin: 'first' }] : [])] });

test('review M2, QA 15: the games going first inside a row without a coin coordinate; the row is coin any', () => {
  const kit = recordsKit({ views: [firstView()] });
  const pool = auditPool(kit);
  for (let n = 1; n <= 5; n++) pool.add(n, ranked({ first: true, res: 'W' }), ranked({ first: true, res: 'L' }));
  pool.add(6, ranked({ first: false }), ranked({ first: false }), ranked({ first: false }));
  kit.refresh();
  // By hand: MAGE 13 games of 6 installations, 8 won; going first 10 of 5, 5 won; MAGE − first = i6's 3 games with
  // the Coin, all won. The row has no coin, so it is coin any and holds `first`: first goes.
  const data = kit.answer('test-first').data;
  assert.deepEqual(data.rows.map(r => [r.cls, r.coin ?? 'any', r.games, r.winrate.num]), [['MAGE', 'any', 13, 8]]);
  assert.deepEqual(audit(pool, published(kit, 'test-first', STANDARD, ['cls', 'coin'])), []);
});

/** Rows per class and, below each, the games going first and the games with the Coin (rows of their own, as C1 has them). */
const coinRowsView = () => tableView({ key: 'test-coin-rows', query: fmtRank, ask: p => ({ fmt: p.fmt, rank: p.rank }), slices: bySlice, nesting: { cls: 'split' },
  rows: rec => [{ cls: rec.body.cls }, ...(typeof rec.body.first === 'boolean' ? [{ cls: rec.body.cls, coin: rec.body.first ? 'first' : 'coin' }] : [])] });
const coinRows = kit => kit.answer('test-coin-rows').data.rows.map(r => [r.cls, r.coin ?? 'any', r.games]);

test('review M3, three groups: a hidden class stood in for by its coin rows; slice − (PRIEST, first) − (PRIEST, coin) would be 13 games of 3 installations', () => {
  const kit = recordsKit({ views: [coinRowsView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { cls: 'PRIEST', first: true, games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { cls: 'PRIEST', first: false, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { cls: 'PRIEST', first: undefined, games: 4, installs: 1, wins: 4, from: 11 });
  pool.spread(ranked, { cls: 'ROGUE', games: 9, installs: 2, wins: 9, from: 12 });
  kit.refresh();
  // By hand (the review's seed 206): slice 33 games of 13 installations; PRIEST 24 of 11 = going first 10 of 5 + the
  // Coin 10 of 5 + 4 games of i11 with the coin unknown; ROGUE 9 of 2, under the thresholds. Slice − PRIEST is ROGUE,
  // 9 games: PRIEST goes. Its coin rows pass by themselves and against the slice (23 games of 8 installations each),
  // but together they stand in for PRIEST: slice − (PRIEST, first) − (PRIEST, coin) is ROGUE and PRIEST's unknown
  // coin, 13 games of 3 installations. So the smaller coin row goes too (a tie of 10/5: the first one met, first).
  assert.deepEqual(coinRows(kit), [['PRIEST', 'coin', 10]]);
  assert.deepEqual(audit(pool, published(kit, 'test-coin-rows', STANDARD, ['cls', 'coin'])), []);
});

test('review M3, a hidden part of a published line stood in for by its own line: slice − MAGE − (PRIEST, first) − (PRIEST, coin) would be 5 games of 2 installations', () => {
  const kit = recordsKit({ views: [coinRowsView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { cls: 'MAGE', games: 25, installs: 5, wins: 10, from: 1 });
  pool.spread(ranked, { cls: 'PRIEST', first: true, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { cls: 'PRIEST', first: false, games: 10, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { cls: 'PRIEST', first: undefined, games: 2, installs: 1, wins: 2, from: 16 });
  pool.spread(ranked, { cls: 'ROGUE', games: 3, installs: 1, wins: 3, from: 17 });
  kit.refresh();
  // By hand: slice 50 games of 17 installations = MAGE 25 of 5 + PRIEST 22 of 11 + ROGUE 3 of 1. The slice's rest
  // after both classes is ROGUE: PRIEST, the smaller, goes, and the rest PRIEST + ROGUE passes. PRIEST's coin rows
  // (10 of 5 each) pass against PRIEST and the slice; but in the slice's line they stand in for the hidden PRIEST:
  // slice − MAGE − (PRIEST, first) − (PRIEST, coin) = PRIEST's 2 games with the coin unknown + ROGUE's 3, 2
  // installations. The smallest of the three published parts goes: a coin row (the first one met, first).
  assert.deepEqual(coinRows(kit), [['MAGE', 'any', 25], ['MAGE', 'first', 25], ['PRIEST', 'coin', 10]]);
  assert.deepEqual(audit(pool, published(kit, 'test-coin-rows', STANDARD, ['cls', 'coin'])), []);
});

test('round 3, three groups: a hidden class stood in for by its only published coin row; slice − MAGE − (PRIEST, first) would be 7 games of 4 installations', () => {
  const kit = recordsKit({ views: [coinRowsView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { cls: 'MAGE', games: 5, installs: 5, wins: 2, from: 1 });
  pool.spread(ranked, { cls: 'PRIEST', first: true, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { cls: 'PRIEST', first: false, games: 4, installs: 4, wins: 2, from: 11 });
  pool.spread(ranked, { cls: 'ROGUE', games: 3, installs: 1, wins: 3, from: 11 });
  kit.refresh();
  // By hand: slice 22 games of 14 installations = MAGE 5 of 5 + PRIEST 14 of 9 + ROGUE 3 of i11. Slice − PRIEST is
  // 8 games: PRIEST goes. PRIEST's games with the Coin (4 of 4) make no row, so (PRIEST, first) has no line: against
  // PRIEST it leaves 4 games, so it is checked past the hidden PRIEST against the slice, 12 games of 9: it passes. But
  // in the slice's line it stands in for PRIEST: slice − MAGE − (PRIEST, first) = PRIEST's Coin games and ROGUE's, 7
  // games of 4 installations. The smaller of MAGE and (PRIEST, first) goes: MAGE, with (MAGE, first), the same records.
  assert.deepEqual(coinRows(kit), [['PRIEST', 'first', 10]]);
  assert.deepEqual(audit(pool, published(kit, 'test-coin-rows', STANDARD, ['cls', 'coin'])), []);
});

const CLASSES = ['MAGE', 'PRIEST', 'ROGUE'];
/** Slices per format, rank and class with a base rate and no slice of all classes (the class slices of C1). */
const classView = () => tableView({ key: 'test-class', query: { ...fmtRank, cls: oneOf(CLASSES, 'MAGE') }, ask: p => ({ fmt: p.fmt, rank: p.rank, cls: p.cls }),
  slices: rec => rec.ranks.map(rank => ({ fmt: rec.fmt, rank, cls: rec.body.cls })) });

test('QA X, two views: a class hidden in one view\'s table is hidden as the other view\'s class slice', () => {
  const kit = recordsKit({ views: [winrateView(), classView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { cls: 'MAGE', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { cls: 'PRIEST', games: 15, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { cls: 'ROGUE', games: 2, installs: 1, wins: 2, from: 11 });
  kit.refresh();
  // By hand: the table's rest after MAGE and PRIEST is ROGUE: MAGE goes. The class view's MAGE slice has the same
  // window and coordinates {fmt, rank, cls}: one fate. Else table − PRIEST − the other view's MAGE = ROGUE.
  assert.deepEqual(kit.answer('test-winrate').data.rows.map(r => r.cls), ['PRIEST']);
  assert.deepEqual(CLASSES.map(cls => kit.answer('test-class', { cls }).data.games), [null, 15, null]);
  const classQueries = STANDARD.flatMap(q => CLASSES.map(cls => ({ ...q, cls })));
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD), published(kit, 'test-class', classQueries)), []);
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
const LEAGUES = [{ rank: 'silver' }, { rank: 'gold' }, { rank: 'diamond' }, { rank: 'diamond', band: 'd4-1' }, { rank: 'legend' }];

test('random small pools, rank × class and rank × coin: no combination of the published numbers is fewer than 5 installations', () => {
  // The review's check: pools of 6 to 14 installations, two or more leagues (diamond with and without the band), two
  // classes or the coin, each installation one or two runs of 1 to 4 games. The audit is exact: a reader is not told
  // which cells are empty. (Before round 2, 16 and 17 pools of 300 gave a set of fewer than 5 installations.)
  const shapes = [
    { view: winrateView, key: 'test-winrate', queries: STANDARD, rowDims: ['cls'], classes: ['MAGE', 'PRIEST'], coin: false },
    { view: coinView, key: 'test-coin', queries: COIN_QUERIES, rowDims: [], classes: ['MAGE'], coin: true },
  ];
  for (const shape of shapes) {
    const cells = rankedCells({ days: [TODAY], classes: shape.classes });
    for (let seed = 1; seed <= 100; seed++) {
      const next = random(seed);
      const pick = list => list[Math.floor(next() * list.length)];
      const kit = recordsKit({ views: [shape.view()] });
      const pool = auditPool(kit);
      const leagues = LEAGUES.filter(() => next() < 0.6);
      if (leagues.length < 2) leagues.push(LEAGUES[1], LEAGUES[4]);
      const installs = 6 + Math.floor(next() * 9);
      for (let n = 1; n <= installs; n++) {
        for (let run = 1 + Math.floor(next() * 2); run > 0; run--) {
          const game = { ...pick(leagues), cls: pick(shape.classes), first: shape.coin ? next() < 0.5 : true };
          for (let g = 1 + Math.floor(next() * 4); g > 0; g--) pool.add(n, ranked({ ...game, res: next() < 0.5 ? 'W' : 'L' }));
        }
      }
      kit.refresh();
      const groups = published(kit, shape.key, shape.queries, shape.rowDims);
      assert.deepEqual(exactDisclosures(pool.records, cells, groups, { label }), [], `${shape.key}, seed ${seed}`);
    }
  }
});

test('the table rule, rank × window: (30d, all) − (7d, all) − (30d, diamond) + (7d, diamond) would be 12 games of 4 installations', () => {
  const kit = recordsKit({ views: [winrateView()], patches: P1 });
  const pool = auditPool(kit);
  const old = { build: 100, day: TODAY - 10 };
  pool.spread(ranked, { rank: 'diamond', build: 100, games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'diamond', ...old, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: undefined, build: 100, games: 10, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { rank: undefined, ...old, games: 12, installs: 4, wins: 4, from: 16 });
  kit.refresh();
  // By hand: every group passes by itself and against its neighbours: 7d all 20/10, 30d all 42/19, 7d diamond 10/5,
  // 30d diamond 20/10 (patch = 30d); each pair and line leaves 10 games of 5 installations or more. Their table's
  // corner, the older games without a rank, is (30d, all) − (7d, all) − (30d, diamond) + (7d, diamond): 12 games of
  // 4 installations, so the narrowest group, (7d, diamond), goes. 7d all then holds a hidden diamond and 10 games
  // without a rank: two unknowns.
  assert.deepEqual(shownRanks(kit, 'test-winrate', { window: '7d' }), ['all']);
  assert.deepEqual(shownRanks(kit, 'test-winrate', { window: '30d' }), ['all', 'diamond']);
  assert.deepEqual(shownRanks(kit, 'test-winrate', { window: 'patch' }), ['all', 'diamond']);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

test('the table rule, rank × class (the review\'s seeds 37 and 182): all − (all, ROGUE) − diamond + (diamond, ROGUE) would be gold MAGE', () => {
  const kit = recordsKit({ views: [winrateView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'diamond', cls: 'ROGUE', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'diamond', cls: 'MAGE', games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'diamond', cls: 'HUNTER', games: 2, installs: 1, wins: 1, from: 11 });
  pool.spread(ranked, { rank: 'gold', cls: 'ROGUE', games: 10, installs: 5, wins: 5, from: 12 });
  pool.spread(ranked, { rank: undefined, cls: 'ROGUE', games: 2, installs: 1, wins: 1, from: 17 });
  pool.spread(ranked, { rank: 'gold', cls: 'MAGE', games: 3, installs: 1, wins: 3, from: 18 });
  kit.refresh();
  // By hand: all 37 games of 18 installations; gold (13 of 6), (gold, ROGUE), (all, MAGE) and (diamond, MAGE) go by the
  // pairs and lines; all, diamond (22 of 11), (all, ROGUE) (22 of 11) and (diamond, ROGUE) (10 of 5) pass them. Their
  // table's corner, outside diamond and outside ROGUE, is gold MAGE: 37 − 22 − 22 + 10 = 3 games of one installation,
  // so (diamond, ROGUE) goes. Diamond is left with no row: all its classes are hidden.
  assert.deepEqual(shownRanks(kit), ['all', 'diamond']);
  const rows = rank => kit.answer('test-winrate', { rank }).data.rows.map(r => r.cls);
  assert.deepEqual([rows('all'), rows('diamond')], [['ROGUE'], []]);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD)), []);
});

test('the table rule, rank × coin (the review\'s seed 141): (all, any) − (all, first) − (d4-legend, any) + (d4-legend, first) would be gold with the Coin', () => {
  const kit = recordsKit({ views: [coinView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'legend', first: true, games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'legend', first: false, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'legend', first: undefined, games: 2, installs: 1, wins: 1, from: 17 });
  pool.spread(ranked, { rank: 'gold', first: true, games: 10, installs: 5, wins: 5, from: 11 });
  pool.spread(ranked, { rank: undefined, first: true, games: 2, installs: 1, wins: 1, from: 18 });
  pool.spread(ranked, { rank: 'gold', first: false, games: 3, installs: 1, wins: 3, from: 16 });
  kit.refresh();
  // By hand: (all, any) 37 games of 18 installations, (all, first) 22 of 11, (d4-legend, any) = (legend, any) 22 of 11
  // and (d4-legend, first) = (legend, first) 10 of 5 pass the pairs and lines (gold and the Coin cells go). Their
  // table's corner, outside d4-legend and not going first, is gold with the Coin: 37 − 22 − 22 + 10 = 3 games of one
  // installation, so (d4-legend, first) goes, and (legend, first), the same records.
  const shown = COIN_QUERIES.filter(q => kit.answer('test-coin', q).data.games !== null).map(q => `${q.rank}/${q.coin}`);
  assert.deepEqual(shown, ['all/any', 'all/first', 'legend/any', 'd4-legend/any']);
  assert.deepEqual(audit(pool, published(kit, 'test-coin', COIN_QUERIES)), []);
});

test('the table rule, coin × window (the review\'s seed 94): (patch, any) − (patch, first) − (30d, any) + (30d, first) would be 3 older games with the Coin', () => {
  const kit = recordsKit({ views: [coinView()], patches: P1 });
  const pool = auditPool(kit);
  const old = { build: 100, day: TODAY - 35 };
  pool.spread(ranked, { build: 100, first: true, games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { build: 100, first: false, games: 10, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { build: 100, first: undefined, games: 2, installs: 1, wins: 1, from: 11 });
  pool.spread(ranked, { ...old, first: true, games: 10, installs: 5, wins: 5, from: 12 });
  pool.spread(ranked, { ...old, first: false, games: 3, installs: 1, wins: 3, from: 17 });
  kit.refresh();
  // By hand: patch 35 games of 17 installations, 30 days (= 7 days) 22 of 11; going first 20 of 10 and 10 of 5. The
  // Coin cells go; the four left pass every pair and line. Their table's corner, older than 30 days and not going
  // first, is 35 − 20 − 22 + 10 = 3 games with the Coin of one installation: (30d, first) goes, and (7d, first), the
  // same records.
  const shown = window => COIN.filter(coin => kit.answer('test-coin', { rank: 'all', coin, window }).data.games !== null);
  assert.deepEqual([shown('7d'), shown('30d'), shown('patch')], [['any'], ['any'], ['any', 'first']]);
  assert.deepEqual(audit(pool, published(kit, 'test-coin', COIN_QUERIES)), []);
});

/** The winrate view counted on another base: only the games going first (as a mulligan view counts its own records). */
const firstOnlyView = () => {
  const base = winrateView({ key: 'test-first-only', metric: 'test.first-only', rules: 'test-first-only-1' });
  return { ...base, add: (acc, rec, ctx) => { if (rec.body.first === true) base.add(acc, rec, ctx); } };
};

test('review C3 r.2: a tie across views of different bases joins different records; their pair is checked all the same', () => {
  const kit = recordsKit({ views: [winrateView(), firstOnlyView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { cls: 'MAGE', first: true, games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { cls: 'PRIEST', first: false, games: 3, installs: 1, wins: 3, from: 6 });
  kit.refresh();
  // By hand (the C3 developer's probe): the winrate view's gold is 13 games of 6 installations and its MAGE 10 of 5;
  // the second view counts only the games going first, so its gold and its MAGE are the same 10 records (twins), and
  // each is tied to the first view's group of the same coordinates. One fate joins the first view's gold and its MAGE
  // though their records differ by i6's 3 games: before the fix the pair was skipped as one fate, and gold − MAGE gave
  // those 3 games and 3 wins. Now the pair is checked: it fails, and the whole fate is hidden, in both views.
  for (const key of ['test-winrate', 'test-first-only']) assert.deepEqual(shownRanks(kit, key), [], key);
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD), published(kit, 'test-first-only', STANDARD)), []);
});

const ARCHES = ['Spell Mage', 'Control Priest', 'Tempo Rogue'];
/** Slices per format, rank and archetype, with no slice of all archetypes: an archetype's records under another name than its class. */
const archOnlyView = () => tableView({ key: 'test-arch-only', query: { ...fmtRank, arch: oneOf(ARCHES, ARCHES[0]) },
  ask: p => ({ fmt: p.fmt, rank: p.rank, arch: p.arch }), slices: rec => rec.ranks.map(rank => ({ fmt: rec.fmt, rank, arch: rec.body.oarch })) });

test('review C3 r.2: groups of the same records under other coordinates share one fate, in one view or two', () => {
  const kit = recordsKit({ views: [winrateView(), archOnlyView()] });
  const pool = auditPool(kit);
  pool.spread(ranked, { rank: 'legend', cls: 'MAGE', oarch: 'Spell Mage', games: 10, installs: 5, wins: 5, from: 1 });
  pool.spread(ranked, { rank: 'gold', cls: 'PRIEST', oarch: 'Control Priest', games: 15, installs: 5, wins: 5, from: 6 });
  pool.spread(ranked, { rank: 'silver', cls: 'ROGUE', oarch: 'Tempo Rogue', games: 2, installs: 1, wins: 2, from: 11 });
  kit.refresh();
  // By hand: the winrate view's all is 27 games of 11 installations; its leagues leave silver's 2 games, so legend (10,
  // the smaller) goes, and its twins (all, MAGE) and (legend, MAGE). The archetype view has no slice of all archetypes,
  // so no line of its own: its (all, Spell Mage) is MAGE's 10 records under another coordinate. Before the fix it
  // stayed, and all − (all, PRIEST) − (all, Spell Mage) was ROGUE's 2 games of one installation. Now the same records
  // share one fate: every Spell Mage slice goes with MAGE.
  assert.deepEqual(kit.answer('test-winrate').data.rows.map(r => r.cls), ['PRIEST']);
  assert.deepEqual(ARCHES.map(arch => kit.answer('test-arch-only', { arch }).data.games), [null, 15, null]);
  const archQueries = STANDARD.flatMap(q => ARCHES.map(arch => ({ ...q, arch })));
  assert.deepEqual(audit(pool, published(kit, 'test-winrate', STANDARD), published(kit, 'test-arch-only', archQueries)), []);
});

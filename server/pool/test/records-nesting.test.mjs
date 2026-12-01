// The nesting check of the record pass (TASK-2026-11-26-pro-collection A6, review m6, LEGAL L-m1): a published group
// inside another published group leaves a difference that must pass the K3 thresholds too (5 installations, 10 games),
// and so must the rest of a group after its published parts. Every expectation is worked out by hand in the comments.
import assert from 'node:assert/strict';
import test from 'node:test';
import { Group, NestingError, createStats } from '../node/records/stats.mjs';
import { TODAY, ranked, recordsKit, traceView, winrateView } from './records-kit.mjs';
import { checkView } from '../node/records/loader.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };

/** `games` Ranked games spread over installs first..first+installs-1, the first `wins` won; `o` goes into every record. */
function spread(kit, { games, installs, wins = 0, first = 1, ...o }) {
  for (let i = 0; i < games; i++) kit.add(first + (i % installs), ranked({ res: i < wins ? 'W' : 'L', ...o }));
}

/** A group of the unit tests: {iid: records} as a Map, or as a Set when `asSet`. */
function group(coords, perInstall, { asSet = false, floor = 0 } = {}) {
  const g = new Group(coords, floor);
  for (const [iid, n] of Object.entries(perInstall)) g.add(iid, n);
  if (asSet) g.installs = new Set(g.installs.keys());
  return g;
}
/** n installations i<from>..i<from+n-1> with `each` records apiece. */
const each = (n, records, from = 1) => Object.fromEntries(Array.from({ length: n }, (_, i) => [`i${from + i}`, records]));
const at = (window, g, patch = 'p') => ({ window: { patch, window }, group: g });

test('m6, the review\'s probe: d4-legend − d4-1 would be legend, 3 wins of 3 games of one installation; d4-1 and diamond are hidden', () => {
  const kit = recordsKit({ views: [winrateView()] });
  // Five installations play MAGE at diamond 4-1, two games each, one of them won; one installation plays three MAGE
  // games at legend and wins all three. Before A6: d4-legend MAGE {num 8, den 13} and d4-1 MAGE {num 5, den 10}.
  for (let n = 1; n <= 5; n++) kit.add(n, ranked({ rank: 'diamond', band: 'd4-1', res: 'W' }), ranked({ rank: 'diamond', band: 'd4-1', res: 'L' }));
  kit.add(6, ranked({ rank: 'legend' }), ranked({ rank: 'legend' }), ranked({ rank: 'legend' }));
  assert.equal(kit.refresh().built, true);

  // By hand: all = d4-legend = 13 games of 6 installations; diamond = d4-1 = 10 of 5; legend = 3 of 1 (under 5).
  // d4-legend − d4-1 and all − diamond are legend's 3 games of one installation: under 10 games and 5 installations,
  // so the inner groups go. all − d4-legend is empty: both stay, and they publish the same numbers.
  for (const rank of ['d4-1', 'diamond', 'legend']) assert.deepEqual(kit.answer('test-winrate', { rank }).data, HIDDEN, rank);
  for (const rank of ['all', 'd4-legend']) {
    const d = kit.answer('test-winrate', { rank }).data;
    assert.deepEqual([d.games, d.installs, d.suppressed], [13, 6, 0], rank);
    assert.deepEqual(d.rows.map(r => [r.cls, r.games, r.winrate.num, r.winrate.den]), [['MAGE', 13, 8, 13]], rank);
  }

  // And no two published rank slices of the snapshot differ by fewer than 10 games unless they are the same games.
  const holds = { all: ['bronze', 'silver', 'gold', 'platinum', 'diamond', 'd4-1', 'legend', 'd4-legend'], diamond: ['d4-1'], 'd4-legend': ['d4-1', 'legend'] };
  const body = JSON.parse(kit.db.prepare("SELECT body FROM snap WHERE mode = 'records:test-winrate'").get().body).windows[0].body;
  for (const [outer, inners] of Object.entries(holds)) {
    for (const inner of inners) {
      const a = body[`standard|${outer}`];
      const b = body[`standard|${inner}`];
      if (!a || !b) continue;
      const left = a.games - b.games;
      assert.ok(left === 0 || left >= 10, `${outer} − ${inner}: ${left} games`);
    }
  }
});

test('m6: all − silver would be gold, 2 wins of 2 games of one installation, when every record has a rank: silver is hidden', () => {
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { games: 10, installs: 5, wins: 5, rank: 'silver' });
  kit.add(6, ranked({ rank: 'gold' }), ranked({ rank: 'gold' }));
  kit.refresh();
  // all = 12 games of 6 installations; silver = 10 of 5; all − silver = gold, 2 games of 1: silver goes.
  assert.deepEqual(kit.answer('test-winrate', { rank: 'silver' }).data, HIDDEN);
  assert.deepEqual(kit.answer('test-winrate', { rank: 'gold' }).data, HIDDEN);
  const all = kit.answer('test-winrate').data;
  assert.deepEqual([all.games, all.installs, all.rows.map(r => [r.cls, r.winrate.num, r.winrate.den])], [12, 6, [['MAGE', 7, 12]]]);
});

test('the rest of a slice after its published rows passes the thresholds, or its smallest published row is hidden too', () => {
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { cls: 'MAGE', games: 10, installs: 5, wins: 4, first: 1 });
  spread(kit, { cls: 'PRIEST', games: 12, installs: 5, wins: 6, first: 11 });
  spread(kit, { cls: 'ROGUE', games: 2, installs: 1, wins: 2, first: 21 });
  kit.refresh();
  // By hand: totals 24 games of 11 installations; ROGUE is under 5 installations. With MAGE and PRIEST published the
  // rest is ROGUE's 2 games of one installation: the smaller of the two, MAGE (10 games), is hidden as well, and the
  // rest is MAGE and ROGUE, 12 games of 6 installations.
  const d = kit.answer('test-winrate').data;
  assert.deepEqual([d.games, d.installs, d.suppressed], [24, 11, 2]);
  assert.deepEqual(d.rows.map(r => [r.cls, r.games, r.winrate.num]), [['PRIEST', 12, 6]]);
  assert.deepEqual(kit.answer('test-winrate', { rank: 'gold' }).data, d, 'gold holds the same games');
});

test('the rest is checked again after each hidden row, until it passes', () => {
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { cls: 'MAGE', games: 5, installs: 5, first: 1 });
  spread(kit, { cls: 'PRIEST', games: 6, installs: 5, first: 11 });
  spread(kit, { cls: 'WARRIOR', games: 20, installs: 5, wins: 10, first: 21 });
  spread(kit, { cls: 'ROGUE', games: 2, installs: 1, first: 31 });
  kit.refresh();
  // Rest ROGUE: 2 games. Without MAGE (5): 7 games, still under 10. Without PRIEST (6) too: 13 games of 11
  // installations. WARRIOR alone stays.
  const d = kit.answer('test-winrate').data;
  assert.deepEqual([d.games, d.suppressed, d.rows.map(r => r.cls)], [33, 3, ['WARRIOR']]);
});

test('windows: the last 7 days are hidden when the 30 days around them add 3 games of one installation, and kept when the rest passes', () => {
  const patches = { v: 1, lines: { constructed: [{ id: 'p1', fromBuild: 100, fromDay: TODAY - 20 }] } };
  const kit = recordsKit({ views: [winrateView()], patches });
  spread(kit, { games: 10, installs: 5, wins: 5, build: 100 });
  kit.add(6, ranked({ build: 100, day: TODAY - 10 }), ranked({ build: 100, day: TODAY - 10 }), ranked({ build: 100, day: TODAY - 12 }));
  kit.refresh();
  // patch = 30d = 13 games of 6 installations; 7d = 10 of 5; 30d − 7d = 3 games of one installation: 7d goes.
  assert.deepEqual(kit.answer('test-winrate', { window: '7d' }).data, HIDDEN);
  for (const window of ['30d', 'patch']) assert.deepEqual([kit.answer('test-winrate', { window }).data.games], [13], window);

  const wide = recordsKit({ views: [winrateView()], patches });
  spread(wide, { games: 10, installs: 5, wins: 5, build: 100 });
  spread(wide, { games: 10, installs: 5, build: 100, day: TODAY - 10, first: 11 });
  wide.refresh();
  // 30d − 7d = 10 games of 5 other installations: every window is published.
  assert.deepEqual(['7d', '30d', 'patch'].map(window => wide.answer('test-winrate', { window }).data.games), [10, 20, 20]);
});

test('a group inside another in two coordinates at once is checked too, when the groups between them are hidden', () => {
  const s = createStats();
  // patch/all = 30 records of 6 installations; patch/d4-1 = 28 and 7d/all = 27 (each 2 or 3 records of i6 less);
  // 7d/d4-1 = 25 of 5. The first two go against patch/all (2 and 3 records of one installation); 7d/d4-1 is then
  // checked against patch/all straight away: 5 records of i6, hidden.
  const a = group({ rank: 'all' }, { ...each(5, 5), i6: 5 });
  const m1 = group({ rank: 'd4-1' }, { ...each(5, 5), i6: 3 });
  const m2 = group({ rank: 'all' }, { ...each(5, 5), i6: 2 });
  const b = group({ rank: 'd4-1' }, each(5, 5));
  assert.equal(s.nest([at('patch', a), at('patch', m1), at('7d', m2), at('7d', b)]), 3);
  assert.deepEqual([a, m1, m2, b].map(s.shown), [true, false, false, false]);
});

test('coin: any is first, coin and the records without the field; the rest after first and coin passes or coin goes', () => {
  const s = createStats();
  const any = group({ coin: 'any' }, { ...each(5, 3), ...each(5, 2, 6) /* 6..10 */, i11: 2 });
  const first = group({ coin: 'first' }, each(5, 3));
  const coin = group({ coin: 'coin' }, each(5, 2, 6));
  // any − first = 12 records of 6 installations, any − coin = 17 of 6: both pairs pass. The rest after both is i11's
  // 2 records: coin, the smaller (10 records against 15), is hidden, and the rest is 12 records of 6 installations.
  assert.equal(s.nest([at('30d', any, 'unknown'), at('30d', first, 'unknown'), at('30d', coin, 'unknown')]), 1);
  assert.deepEqual([any, first, coin].map(s.shown), [true, true, false]);
});

test('mmr: all holds the four ranges; a range is hidden when all minus the published ranges is one installation', () => {
  const s = createStats();
  const all = group({ mode: 'solo', mmr: 'all' }, { ...each(5, 3), ...each(5, 2, 6), i11: 1 });
  const low = group({ mode: 'solo', mmr: '0-3999' }, each(5, 3));
  const high = group({ mode: 'solo', mmr: '8000+' }, each(5, 2, 6));
  const duos = group({ mode: 'duos', mmr: '8000+' }, each(5, 1, 6));
  // all − low − high = i11's single record: the smaller range, 8000+ (10 records), goes. The duos group is another
  // mode: plain coordinates must be equal, so it is inside nothing here.
  assert.equal(s.nest([at('patch', all), at('patch', low), at('patch', high), at('patch', duos)]), 1);
  assert.deepEqual([all, low, high, duos].map(s.shown), [true, true, false, true]);
});

test('overlapping rows (cards) are checked in pairs only: a record is in several, so they have no rest', () => {
  const s = createStats();
  const slice = group({ cls: 'MAGE' }, each(6, 2));
  const always = group({ cls: 'MAGE', card: 'A' }, each(6, 2));
  const most = group({ cls: 'MAGE', card: 'B' }, each(5, 2));
  // Card A is in every game: slice − A is empty. Card B misses i6's 2 games: slice − B is one installation, B goes.
  assert.equal(s.nest([at('patch', slice), at('patch', always), at('patch', most)], { card: 'overlap' }), 1);
  assert.deepEqual([slice, always, most].map(s.shown), [true, true, false]);
  // Two cards in every game hold 24 records of a slice of 12: fine for overlapping rows, impossible for split ones.
  const cards = () => [at('patch', group({ cls: 'MAGE' }, each(6, 2))), at('patch', group({ cls: 'MAGE', card: 'A' }, each(6, 2))),
    at('patch', group({ cls: 'MAGE', card: 'C' }, each(6, 2)))];
  assert.equal(createStats().nest(cards(), { card: 'overlap' }), 0);
  assert.throws(() => createStats().nest(cards(), { card: 'split' }), NestingError);
});

test('records per installation give the exact difference; with Sets only the installations missing from the inner group count', () => {
  // P: i1..i5 with 4 records, i6 with 2; C: i1..i5 with 2. P − C = 2 records of each of i1..i6: 12 of 6 installations.
  const exact = createStats();
  const [p, c] = [group({ rank: 'all' }, { ...each(5, 4), i6: 2 }), group({ rank: 'gold' }, each(5, 2))];
  assert.equal(exact.nest([at('patch', p), at('patch', c)]), 0);
  // As Sets the check cannot tell that i1..i5 keep records outside C: it counts i6 alone, and C goes.
  const sets = createStats();
  const [ps, cs] = [group({ rank: 'all' }, { ...each(5, 4), i6: 2 }, { asSet: true }), group({ rank: 'gold' }, each(5, 2), { asSet: true })];
  assert.equal(sets.nest([at('patch', ps), at('patch', cs)]), 1);
  assert.equal(sets.shown(cs), false);
});

test('only published groups take part: under 5 installations or under its floor a group hides nothing', () => {
  const s = createStats();
  const deck = group({ deck: '1x2' }, each(5, 8), { floor: s.minDeckGames });
  const slice = group({}, { ...each(5, 8), i6: 1 });
  // The deck has 40 games, under its floor of 50: not published, so slice − deck (1 game) needs no hiding.
  assert.equal(s.nest([at('patch', slice), at('patch', deck)], { deck: 'split' }), 0);
  assert.equal(s.nest([at('patch', group({ rank: 'all' }, each(4, 9))), at('patch', group({ rank: 'gold' }, each(4, 3)))]), 0, 'four installations publish nothing');
});

test('a group outside the group that should hold it, a repeated group or a malformed one is refused', () => {
  const s = createStats();
  assert.throws(() => s.nest([at('patch', group({ rank: 'all' }, each(5, 2))), at('patch', group({ rank: 'gold' }, each(5, 3)))]), /nesting_outside/);
  // i9 has games in gold and none in all: found when the difference (14 games) needs its installations counted and
  // the count reaches i9 (it stops at 5).
  assert.throws(() => s.nest([at('patch', group({ rank: 'all' }, each(6, 4))), at('patch', group({ rank: 'gold' }, { i9: 2, ...each(4, 2) }))]), /nesting_outside/);
  assert.throws(() => s.nest([at('patch', group({ rank: 'gold' }, each(5, 2))), at('patch', group({ rank: 'gold' }, each(5, 2)))]), /nesting_repeated/);
  // A row without a coin coordinate is coin any (review M2): the same group as one that says so.
  assert.throws(() => s.nest([at('patch', group({ cls: 'MAGE' }, each(5, 2))), at('patch', group({ cls: 'MAGE', coin: 'any' }, each(5, 2)))]), /nesting_repeated/);
  for (const bad of [null, {}, Object.assign(new Group(), { coords: [] }), Object.assign(new Group(), { games: -1 }),
    Object.assign(new Group(), { installs: [] }), new Group({ cls: {} }), Object.assign(new Group(), { floor: '50' })]) {
    assert.throws(() => s.nest([at('patch', bad)]), /nesting_group/, JSON.stringify(bad));
  }
});

test('QA 16, review m1: only a Group is a group; a plain object of the same shape is refused (nesting_group)', () => {
  // Before round 2 such an object was hidden for rows() but not for totals() or rate() of its parts.
  const plain = { coords: { rank: 'gold' }, games: 10, installs: group({}, each(5, 2)).installs, floor: 0 };
  assert.throws(() => createStats().nest([at('patch', group({ rank: 'all' }, each(6, 2))), at('patch', plain)]), /nesting_group/);
});

test('QA 15, review M2: a row without a coin coordinate is coin any, so it holds its games going first', () => {
  const s = createStats();
  const row = group({ cls: 'MAGE' }, { ...each(5, 2), i6: 2 });
  const first = group({ cls: 'MAGE', coin: 'first' }, each(5, 2));
  // The row: 12 records of 6 installations; going first: 10 of 5; the difference is i6's 2 records: first goes.
  assert.equal(s.nest([at('patch', row), at('patch', first)], { cls: 'split' }), 1);
  assert.deepEqual([row, first].map(s.shown), [true, false]);
});

test('review m1: once the check has run, a number stands only on a group it was given', () => {
  const s = createStats();
  const all = group({ rank: 'all' }, { ...each(5, 2), i6: 3 });
  const gold = group({ rank: 'gold' }, each(5, 2));
  const five = new Set(['a', 'b', 'c', 'd', 'e']);
  // Before the check the helpers take a Set, a Map or a count, as their unit tests do.
  assert.equal(s.rate(1, 10, five).den, 10);
  assert.equal(s.nest([at('patch', all), at('patch', gold)]), 1);
  // A cell that wraps a group's installs is that group: gold is hidden through it too.
  assert.deepEqual(s.rows([{ installs: gold.installs, games: gold.games }, { installs: all.installs, games: all.games }], c => c.games), { rows: [13], suppressed: 1 });
  assert.deepEqual(s.totals(gold.games, gold.installs), { games: null, installs: null, quality: 'small_sample' });
  // Anything else is a group the view did not declare.
  for (const installs of [five, new Map([['a', 1]]), 5, group({ rank: 'gold' }, each(5, 2))]) {
    assert.throws(() => s.rate(1, 10, installs), /nesting_undeclared/);
  }
  assert.throws(() => s.totals(group({ rank: 'silver' }, each(5, 2))), /nesting_undeclared/);
  assert.throws(() => s.rows([{ installs: five, games: 10 }], c => c), /nesting_undeclared/);
  assert.throws(() => s.shown(group({}, each(5, 1))), /nesting_undeclared/);
});

test('review m1: a view that publishes a group it did not hand to the check is not published, with one line', () => {
  // Classes left out of `groups`, or rebuilt for it: either way the rows are not the groups the check saw.
  const forgot = winrateView({ key: 'test-forgot', groups: acc => [...acc.values()] });
  const rebuilt = winrateView({ key: 'test-rebuilt', groups: acc => [...acc.values()].flatMap(slice => [slice,
    ...[...slice.classes.values()].map(cell => Object.assign(new Group(cell.coords), { games: cell.games, installs: cell.installs }))]) });
  const kit = recordsKit({ views: [winrateView(), forgot, rebuilt] });
  spread(kit, { games: 10, installs: 5 });
  assert.deepEqual(kit.refresh().failed, ['test-forgot', 'test-rebuilt']);
  assert.deepEqual(kit.logs, [{ ok: false, error: 'records_view_failed', view: 'test-forgot', stage: 'finish' },
    { ok: false, error: 'records_view_failed', view: 'test-rebuilt', stage: 'finish' }]);
  assert.equal(kit.answer('test-winrate').available, true);
  assert.equal(kit.answer('test-forgot').reason, 'not_published');
});

test('review m5: an installs map stands for one group; two groups of a pass that share one are refused', () => {
  // The review's probe: all (base) 13 records of 6 installations, gold (base) 10 of 5; all − gold is i6's 3 records,
  // so gold is hidden. A second group of gold's records under another value of a coordinate the view does not nest
  // (n), built on gold's map, took the map over: rate(5, 10, gold.installs) gave 5 of 10, the hidden group's number.
  const all = group({ rank: 'all', n: 'base' }, { ...each(5, 2), i6: 3 });
  const gold = group({ rank: 'gold', n: 'base' }, each(5, 2));
  const twin = Object.assign(new Group({ rank: 'gold', n: 'played' }), { games: gold.games, installs: gold.installs });
  for (const order of [[all, gold, twin], [all, twin, gold]]) {
    assert.throws(() => createStats().nest(order.map(g => at('patch', g))), /nesting_group/);
  }
  // With a map of its own, the number on gold's map is gold's: hidden. The copy has gold's records under another
  // coordinate: one fate with gold (review C3 r.2), so it is hidden too.
  const s = createStats();
  const copy = group({ rank: 'gold', n: 'played' }, Object.fromEntries(gold.installs));
  assert.equal(s.nest([at('patch', all), at('patch', gold), at('patch', copy)]), 2);
  assert.equal(s.rate(5, 10, gold.installs), null);
  assert.equal(s.shown(copy), false);
});

test('review m5: a view whose two groups share one installs map is not published, with one line', () => {
  const shared = winrateView({ key: 'test-shared', groups: acc => [...acc.values()].flatMap(slice => [slice,
    Object.assign(new Group({ ...slice.coords, n: 'played' }), { games: slice.games, installs: slice.installs }), ...slice.classes.values()]) });
  const kit = recordsKit({ views: [winrateView(), shared] });
  spread(kit, { games: 10, installs: 5 });
  assert.deepEqual(kit.refresh().failed, ['test-shared']);
  assert.deepEqual(kit.logs, [{ ok: false, error: 'records_view_failed', view: 'test-shared', stage: 'groups' }]);
  assert.equal(kit.answer('test-shared').reason, 'not_published');
});

test('review m6: a walk goes on through a key no group has; archetype rows without class rows meet their slice', () => {
  // The review's probe: a view with archetype rows and no class rows. Slice 12 records of 6 installations, the
  // archetype 10 of 5: the slice holds it only through the class key {fmt, rank, cls}, which no group has. Slice −
  // archetype is i6's 2 records, so the archetype is hidden; a walk that ended at the missing key kept it.
  const s = createStats();
  const slice = group({ fmt: 'standard', rank: 'gold' }, { ...each(5, 2), i6: 2 });
  const arch = group({ fmt: 'standard', rank: 'gold', cls: 'MAGE', arch: 'Spell Mage' }, each(5, 2));
  assert.equal(s.nest([at('patch', slice), at('patch', arch)], { cls: 'split', arch: 'split' }), 1);
  assert.deepEqual([slice, arch].map(s.shown), [true, false]);
});

test('the helpers read the check: a hidden group gives no totals, no number, and counts in suppressed', () => {
  const s = createStats();
  const all = group({ rank: 'all' }, { ...each(5, 2), i6: 3 });
  const gold = Object.assign(group({ rank: 'gold' }, each(5, 2)), { wins: 6 });
  assert.equal(s.nest([at('patch', all), at('patch', gold)]), 1);
  assert.equal(s.shown(gold), false);
  assert.deepEqual(s.totals(gold), { games: null, installs: null, quality: 'small_sample' });
  assert.deepEqual(s.totals(all), { games: 13, installs: 6, quality: 'ok' });
  assert.equal(s.rate(gold.wins, gold.games, gold), null);
  assert.deepEqual(s.rate(6, 13, all).den, 13);
  assert.deepEqual(s.rows([all, gold], g => ({ games: g.games })), { rows: [{ games: 13 }], suppressed: 1 });
});

test('a view declares its groups and how its row coordinates nest; the loader refuses anything else', () => {
  const view = winrateView();
  assert.deepEqual(checkView(view).view.nesting, { cls: 'split' });
  assert.deepEqual(checkView(traceView()).view.nesting, {}, 'no nesting declared: only rank, coin, mmr and windows nest');
  assert.equal(checkView({ ...view, groups: undefined }).reason, 'functions', 'every view hands its groups to the check');
  for (const nesting of [{ rank: 'split' }, { coin: 'overlap' }, { cls: 'tree' }, { 'my-cls': 'split' }, ['cls'], 'split']) {
    assert.equal(checkView({ ...view, nesting }).reason, 'nesting', JSON.stringify(nesting));
  }
});

test('a view whose groups break the nesting is not published, with one line; the others publish', () => {
  // Classes declared as overlapping cards would be fine; classes whose cells hold more than their slice are not.
  const swollen = winrateView({ key: 'test-swollen', groups: acc => [...acc.values()].flatMap(slice => {
    const cells = [...slice.classes.values()];
    for (const cell of cells) cell.add('extra');
    return [slice, ...cells];
  }) });
  const kit = recordsKit({ views: [winrateView(), swollen] });
  spread(kit, { games: 10, installs: 5 });
  assert.deepEqual(kit.refresh().failed, ['test-swollen']);
  assert.deepEqual(kit.logs, [{ ok: false, error: 'records_view_failed', view: 'test-swollen', stage: 'groups' }]);
  assert.equal(kit.answer('test-winrate').available, true);
  assert.equal(kit.answer('test-swollen').reason, 'not_published');
});

test('a new nesting declaration changes the signature: the pass is due at once', () => {
  const kit = recordsKit({ views: [winrateView()] });
  spread(kit, { games: 10, installs: 5 });
  kit.refresh();
  const copy = kit.db.prepare("SELECT mode, last_row, built, body FROM snap WHERE mode LIKE 'records%'").all();
  const next = recordsKit({ views: [winrateView({ nesting: { cls: 'overlap' } })] });
  for (const r of copy) next.db.prepare('INSERT INTO snap (mode, last_row, built, body) VALUES (?, ?, ?, ?)').run(r.mode, r.last_row, r.built, r.body);
  spread(next, { games: 10, installs: 5 });
  assert.equal(next.refresh().built, true);
});

/** Two cards of the same counts in the same installations (i1-i5, 2 records each): card A loses its gold row to i6's 2 games, card B keeps its own. */
function twoCards(s, { a, b, aAll, bAll }) {
  s.nestViews([{ key: 'test-cards', nesting: { card: 'overlap' }, entries: [aAll, a, bAll, b].map(g => ({ window: { patch: 'p', window: 'patch' }, group: g })) }]);
  // By hand: (gold, A) inside (all, A) leaves i6's 2 games, so it goes; (gold, B) inside (all, B) leaves 20 games of 5
  // installations and stays, unless the check takes it for the same records as (gold, A).
  return [s.shown(a), s.shown(b)];
}

test('review m9: groups filled after the scan with their records\' hash are tied only to the same records', () => {
  const s = createStats();
  const hashOf = (prefix, iid, n) => Array.from({ length: n }, (_, j) => s.hashOf({ id: `${prefix}-${iid}-${j}` })).reduce((sum, h) => (sum + h) >>> 0, 0);
  const fill = (coords, per, prefix) => {
    const g = new Group(coords);
    for (const [iid, n] of Object.entries(per)) g.add(iid, n, prefix === null ? undefined : hashOf(prefix, iid, n));
    return g;
  };
  const groups = prefix => ({
    a: fill({ fmt: 'standard', rank: 'gold', card: 'A' }, each(5, 2), prefix && 'a'),
    aAll: fill({ fmt: 'standard', card: 'A' }, { ...each(5, 2), i6: 2 }, prefix && 'a'),
    b: fill({ fmt: 'standard', rank: 'gold', card: 'B' }, each(5, 2), prefix && 'b'),
    bAll: fill({ fmt: 'standard', card: 'B' }, { ...each(5, 2), ...each(5, 4, 7) }, prefix && 'b'),
  });
  // With the hashes of their records (a view that counts per installation and sums stats.hashOf of what it counted):
  // other records, so card B keeps its row.
  assert.deepEqual(twoCards(s, groups('x')), [false, true]);
  // Without them the records are unknown, and the same counts per installation tie the two: B goes with A.
  assert.deepEqual(twoCards(createStats(), groups(null)), [false, false]);
});

test('review n5: Group.add counts the record of the moment for its own installation only; a late add makes the records unknown', () => {
  const s = createStats();
  const a = new Group({ fmt: 'standard', rank: 'gold', card: 'A' });
  const aAll = new Group({ fmt: 'standard', card: 'A' });
  const b = new Group({ fmt: 'standard', rank: 'gold', card: 'B' });
  const bAll = new Group({ fmt: 'standard', card: 'B' });
  // The pass hands A's 10 records one by one, installations taking turns. A view adds each to A when it comes, and the
  // same records to B one record late, while the next one is handed over: B is A's records under another name.
  let late = null;
  const hand = (rec, now) => {
    s.record(rec);
    now(rec);
    if (late !== null) { b.add(late.iid); bAll.add(late.iid); }
    late = null;
  };
  for (let k = 0; k < 10; k++) {
    hand({ iid: `i${1 + (k % 5)}`, id: `a${k}` }, rec => { a.add(rec.iid); aAll.add(rec.iid); });
    late = { iid: `i${1 + (k % 5)}` };
  }
  for (let k = 0; k < 2; k++) hand({ iid: 'i6', id: `a6-${k}` }, rec => aAll.add(rec.iid));
  for (let k = 0; k < 20; k++) hand({ iid: `i${7 + (k % 5)}`, id: `b${k}` }, rec => bAll.add(rec.iid));
  s.record(null);
  assert.deepEqual([...b.installs], [...a.installs]);
  // B was given each record while another installation's was handed over: its records are unknown, so the same
  // counts tie it to A, and it goes with A. Counted by the record of the moment, B would look like other records.
  assert.deepEqual(twoCards(s, { a, aAll, b, bAll }), [false, false]);
});

test('review n3: a bucket value outside its ladder is refused (nesting_group)', () => {
  for (const coords of [{ fmt: 'standard', rank: 'Gold' }, { fmt: 'standard', rank: null }, { mode: 'bg', mmr: '6000-8000' }, { fmt: 'standard', coin: 'second' }]) {
    assert.throws(() => createStats().nest([at('patch', group(coords, each(5, 2)))]), /nesting_group/, JSON.stringify(coords));
  }
  // The ladder's own values are taken.
  assert.equal(createStats().nest([at('patch', group({ fmt: 'standard', rank: 'gold', coin: 'first' }, each(5, 2)))]), 0);
});

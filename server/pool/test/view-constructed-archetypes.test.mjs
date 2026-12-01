// TASK-2026-11-26-pro-collection C2, AC13: the archetype tier list (view constructed-archetypes, metric
// constructed.archetype, rules cons-arch-1). Every expectation is worked out by hand from the records of
// constructed-records.mjs or of the test itself; the intervals by wilsonByHand, apart from the code under test.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as archetypes from '../node/records/derive/archetypes.mjs';
import { createStats } from '../node/records/stats.mjs';
import * as view from '../node/records/views/constructed-archetypes.mjs';
import { ranked, recordsKit } from './records-kit.mjs';
import { BUILD, DECKS, PATCHES, archetypesByHand, caseRecords, golden, rateByHand, scenario } from './constructed-records.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };
const kitOf = () => recordsKit({ views: [view], derivers: [archetypesByHand], patches: PATCHES });

/** A Ranked Standard gold game of the patch, going first. */
const game = o => ranked({ build: BUILD, first: true, ...o });

/** `games` such games over installs from..from+installs-1, the first `wins` won. */
function spread(kit, { games, installs, wins = 0, from = 1, ...o }) {
  for (let i = 0; i < games; i++) kit.add(from + (i % installs), game({ res: i < wins ? 'W' : 'L', ...o }));
}

test('AC13: archetype rows by hand: two archetypes and the unrecognised decks of their class, shares of the class and of all, first and Coin', () => {
  const kit = kitOf();
  scenario(kit);
  assert.equal(kit.refresh().built, true);
  const answer = kit.answer('constructed-archetypes');
  assert.deepEqual([answer.available, answer.rulesVersion, answer.period.patch, answer.period.window], [true, 'cons-arch-1', '34.2.0', 'patch']);

  // 70 Ranked Standard games of 15 installations: MAGE 40 (installs 1-5), PRIEST 20 (6-10), ROGUE 10 (11-15). The
  // Wild, Classic, Casual and classless records are not in this slice.
  // - Spell Mage: per install F W, F L, C W, C W: 15 W and 5 L of 20; going first 5 of 10, with the Coin 10 of 10.
  // - MAGE unrecognised: per install F W, F L, C L, C L: 5 of 20; first 5 of 10; Coin 0 of 10.
  // - Control Priest: per install F W, F W, C L, C T: 10 W, 5 L, 5 ties; the ties are games, not win rates: 10 of 15;
  //   first 10 of 10; with the Coin 0 W of 5 decided games: counts without a value.
  // - ROGUE unrecognised: F W, C L: 5 of 10. Its games going first (5) are the row minus its Coin games (5) and the
  //   other way round: each part leaves 5 games, under 10, so the nesting check hides both.
  // Shares: of the class 20/40, 20/40, 20/20, 10/10; of all 20/70, 20/70, 20/70, 10/70.
  // No win rate is rankable (at 20 games the half-width is over 15 points): the rows go by games, then class, the
  // unrecognised row of a class after its archetypes.
  const data = answer.data;
  assert.deepEqual([data.games, data.installs, data.quality, data.suppressed], [70, 15, 'ok', 0]);
  assert.deepEqual(data.rows, [
    { arch: 'Spell Mage', cls: 'MAGE', games: 20, installs: 5, winrate: rateByHand(15, 20), shareClass: rateByHand(20, 40), shareAll: rateByHand(20, 70),
      first: rateByHand(5, 10), coin: rateByHand(10, 10), quality: 'ok' },
    { arch: null, cls: 'MAGE', games: 20, installs: 5, winrate: rateByHand(5, 20), shareClass: rateByHand(20, 40), shareAll: rateByHand(20, 70),
      first: rateByHand(5, 10), coin: rateByHand(0, 10), quality: 'ok' },
    { arch: 'Control Priest', cls: 'PRIEST', games: 20, installs: 5, winrate: rateByHand(10, 15), shareClass: rateByHand(20, 20), shareAll: rateByHand(20, 70),
      first: rateByHand(10, 10), coin: rateByHand(0, 5), quality: 'ok' },
    { arch: null, cls: 'ROGUE', games: 10, installs: 5, winrate: rateByHand(5, 10), shareClass: rateByHand(10, 10), shareAll: rateByHand(10, 70),
      first: null, coin: null, quality: 'ok' },
  ]);
  assert.deepEqual(data.rows[2].coin, { num: 0, den: 5, value: null, low: null, high: null, rankable: false });

  // Every record is gold and of today: gold, the 7 and 30 days of the patch hold the same games; the Wild slice of three
  // installations, a rank nobody played and the unknown build publish nothing.
  for (const query of [{ rank: 'gold' }, { window: '7d' }, { window: '30d' }]) assert.deepEqual(kit.answer('constructed-archetypes', query).data, data, JSON.stringify(query));
  for (const query of [{ fmt: 'wild' }, { rank: 'legend' }, { patch: 'unknown' }]) {
    assert.deepEqual(kit.answer('constructed-archetypes', query).data, HIDDEN, JSON.stringify(query));
  }
  assert.equal(kit.request('constructed-archetypes', { fmt: 'classic' }).status, 400, 'Classic is not a format of the view');
  golden('constructed-archetypes', [{ query: { fmt: 'standard', rank: 'all' }, answer }]);
});

test('ranked rows by win rate first, highest first; the rest below them by games, whatever their games', () => {
  const kit = kitOf();
  spread(kit, { cls: 'MAGE', deck: DECKS.spell, games: 100, installs: 5, wins: 100, from: 1 });
  spread(kit, { cls: 'PRIEST', deck: DECKS.control, games: 100, installs: 5, wins: 0, from: 6 });
  spread(kit, { cls: 'ROGUE', deck: DECKS.rogue, games: 12, installs: 5, wins: 6, from: 11 });
  spread(kit, { cls: 'WARLOCK', deck: DECKS.rogue, games: 150, installs: 5, wins: 75, from: 16 });
  kit.refresh();
  // 100 of 100 and 0 of 100 have a half-width under 2 points: ranked, 1 before 0. 75 of 150 (8 points) and 6 of 12
  // are not: below them, WARLOCK's 150 games before ROGUE's 12, though WARLOCK has more games than either ranked row.
  const rows = kit.answer('constructed-archetypes').data.rows;
  assert.deepEqual(rows.map(r => [r.cls, r.arch, r.winrate.value, r.winrate.rankable]),
    [['MAGE', 'Spell Mage', 1, true], ['PRIEST', 'Control Priest', 0, true], ['WARLOCK', null, 0.5, false], ['ROGUE', null, 0.5, false]]);
  assert.deepEqual(rows[0].winrate, rateByHand(100, 100));
});

test('a game without first counts in the win rate and the shares, neither going first nor with the Coin', () => {
  const kit = kitOf();
  spread(kit, { cls: 'MAGE', deck: DECKS.spell, games: 10, installs: 5, wins: 8, from: 1 });
  spread(kit, { cls: 'MAGE', deck: DECKS.spell, games: 10, installs: 5, wins: 3, from: 6, first: false });
  spread(kit, { cls: 'MAGE', deck: DECKS.spell, games: 10, installs: 5, wins: 5, from: 11, first: undefined });
  kit.refresh();
  // Spell Mage: 30 games of 15 installations, 16 won; going first 8 of 10, with the Coin 3 of 10. The 10 games without
  // the field are the rest of the row after both parts: 10 games of 5 installations, so both parts stay.
  const [row] = kit.answer('constructed-archetypes').data.rows;
  assert.deepEqual([row.games, row.winrate, row.shareAll, row.first, row.coin], [30, rateByHand(16, 30), rateByHand(30, 30), rateByHand(8, 10), rateByHand(3, 10)]);
});

test('class ⊃ archetype: an archetype is hidden when its class minus the listed archetypes would be under 10 games, and listed when it is not', () => {
  const kit = kitOf();
  spread(kit, { cls: 'MAGE', deck: DECKS.spell, games: 20, installs: 5, wins: 10, from: 1 });
  kit.add(6, game({ cls: 'MAGE', deck: DECKS.oddMage }), game({ cls: 'MAGE', deck: DECKS.oddMage }));
  kit.refresh();
  // MAGE = 22 games of 6 installations: Spell Mage 20 of 5, unrecognised 2 of one. With Spell Mage listed, MAGE minus
  // Spell Mage (shareClass's 22 minus the row's 20) would be that installation's 2 games: Spell Mage is hidden too. The
  // slice stays: it is MAGE itself, and its totals are 22 games of 6 installations.
  const hidden = kit.answer('constructed-archetypes').data;
  assert.deepEqual([hidden.games, hidden.installs, hidden.suppressed, hidden.rows], [22, 6, 2, []]);

  const wide = kitOf();
  spread(wide, { cls: 'MAGE', deck: DECKS.spell, games: 20, installs: 5, wins: 10, from: 1 });
  spread(wide, { cls: 'MAGE', deck: DECKS.oddMage, games: 10, installs: 5, wins: 2, from: 6 });
  wide.refresh();
  // The rest is 10 games of 5 other installations: both rows are listed, each with its share of the class's 30.
  const listed = wide.answer('constructed-archetypes').data;
  assert.deepEqual(listed.rows.map(r => [r.arch, r.games, r.shareClass.num, r.shareClass.den]), [['Spell Mage', 20, 20, 30], [null, 10, 10, 30]]);
});

test('the class is a group of the view: hidden by the nesting check, it gives its archetype no shareClass', () => {
  const kit = kitOf();
  spread(kit, { cls: 'MAGE', deck: DECKS.spell, games: 30, installs: 5, wins: 15, from: 1 });
  spread(kit, { cls: 'PRIEST', deck: DECKS.control, games: 10, installs: 5, wins: 5, from: 6 });
  spread(kit, { cls: 'PRIEST', deck: DECKS.big, games: 6, installs: 3, from: 11 });
  spread(kit, { cls: 'PRIEST', deck: DECKS.shadow, games: 6, installs: 2, from: 14 });
  kit.add(16, game({ cls: 'WARLOCK' }), game({ cls: 'WARLOCK' }));
  kit.refresh();
  // Slice 54 games of 16 installations: MAGE 30 of 5 (Spell Mage), PRIEST 22 of 10 (Control Priest 10 of 5, Big Priest
  // 6 of 3, Shadow Priest 6 of 2), WARLOCK 2 of one. PRIEST minus Control Priest is 12 games of 5 installations: the
  // pair passes. The slice minus its two published classes is WARLOCK's 2 games: the smaller class, PRIEST (22 games),
  // is hidden, and the rest is 24 games of 11 installations. Control Priest stays, without shareClass: PRIEST's games
  // are not published, not even as a denominator. The slice minus the two listed rows is 14 games of 6 installations.
  const data = kit.answer('constructed-archetypes').data;
  assert.deepEqual([data.games, data.installs, data.suppressed], [54, 16, 3]);
  assert.deepEqual(data.rows.map(r => [r.cls, r.arch, r.games, r.shareClass, r.shareAll.num, r.shareAll.den]),
    [['MAGE', 'Spell Mage', 30, rateByHand(30, 30), 30, 54], ['PRIEST', 'Control Priest', 10, null, 10, 54]]);
});

test('the groups the view declares: the slice, each class, each archetype row carrying its class, and its games going first and with the Coin', () => {
  const stats = createStats();
  const acc = view.start();
  const rec = (iid, o) => ({ iid, fmt: 'standard', ranks: ['all', 'gold'], coin: o.first === undefined ? ['any'] : ['any', o.first ? 'first' : 'coin'],
    body: { cls: 'MAGE', res: 'W', ...o }, d: { arch: o.arch ?? null } });
  view.add(acc, rec('i1', { first: true, arch: 'Spell Mage' }), { stats });
  view.add(acc, rec('i2', { first: false }), { stats });
  view.add(acc, rec('i3', {}), { stats });
  assert.deepEqual(view.nesting, { cls: 'split', arch: 'split' });
  const coords = view.groups(acc).map(g => JSON.stringify(g.coords));
  const want = rank => [{ fmt: 'standard', rank, coin: 'any' }, { fmt: 'standard', rank, coin: 'any', cls: 'MAGE' },
    { fmt: 'standard', rank, coin: 'any', cls: 'MAGE', arch: 'Spell Mage' }, { fmt: 'standard', rank, coin: 'first', cls: 'MAGE', arch: 'Spell Mage' },
    { fmt: 'standard', rank, coin: 'any', cls: 'MAGE', arch: null }, { fmt: 'standard', rank, coin: 'coin', cls: 'MAGE', arch: null }];
  assert.deepEqual(coords, [...want('all'), ...want('gold')].map(c => JSON.stringify(c)));
  // A record without the field is in no coin part; the class holds the three records once each.
  assert.deepEqual(view.groups(acc).slice(0, 2).map(g => g.games), [3, 3]);
  // The groups pass the foundation's own check of a declaration: nothing outside the group said to hold it.
  assert.equal(stats.nest(view.groups(acc).map(group => ({ window: { patch: 'unknown', window: '30d' }, group })), view.nesting), 0);
});

test('the real archetypes deriver names the rows: each Ranked case of the B1 fixture recorded by ten installations', () => {
  const kit = recordsKit({ views: [view], derivers: [caseRecords.deck, archetypes] });
  const expected = caseRecords.add(kit, 10);
  kit.refresh();
  // Every record by all ten installations: any difference of two groups is 10 games or more of ten installations, so
  // the nesting check hides nothing and each row is 10 × the cases of its class and archetype in the golden answers of
  // derive-archetypes.test.mjs (what ArchetypeAgreementTests holds the app to).
  for (const fmt of ['standard', 'wild']) {
    const data = kit.answer('constructed-archetypes', { fmt }).data;
    const rows = Object.fromEntries(data.rows.map(r => [`${r.cls}|${r.arch}`, [r.games, r.installs]]));
    assert.deepEqual(rows, Object.fromEntries([...expected[fmt].archetypes].map(([cell, n]) => [cell, [10 * n, 10]])), fmt);
    assert.ok(data.rows.filter(r => r.arch !== null).length >= 15, `${fmt}: named archetypes`);
    assert.equal(data.suppressed, 0);
  }
});

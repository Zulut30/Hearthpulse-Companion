// The view bg-timewarp (TASK-2026-12-02-bg-overlay-redesign AC11b, contract K4; metric bg.timewarp.records): the cards of
// the Timewarped tavern's offers by mode and MMR range, for every board (ALL) and for the main tribe of the player's board
// when the offer opened. Every expectation is worked out by hand in the comments.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-timewarp.mjs';
import * as heroes from '../node/records/views/bg-heroes.mjs';
import { installations, steadyNumbers } from './records-audit.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { golden, noiseKeys, noisyReads, placeSum, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const W = n => `BG34_Giant_${String(n).padStart(3, '0')}`;
const [A, B, C, D, E] = [1, 2, 3, 4, 5].map(W);
const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };

/** A choice of the Timewarped tavern as the pool stores it, with the board's [tribe, n, size] when given. */
const tavern = (turn, offered, picked, table) => [turn, 'discover', 'BG34_BlackMarket', offered, picked, ...(table ? [table] : [])];
const game = (choices, placement, o = {}, bg = {}) => battlegrounds({ choices, placement, ...bg }, o);
const rowKey = r => `${r.card} ${r.tribe}`;

/**
 * The worked example, solo without a rating. Installations 1-10, four games each: 1, the tavern offers A, B and C on a
 * board of 4 Beasts in 6 and A is taken, place 2; 2, it offers A, B and D on a board of 2 Murlocs in 5 (MIXED: under 3)
 * and B is taken, place 6 (installs 1-5) or 8; 3, an app before the 6th element: A, C and D, A taken, place 1; 4, a
 * Discover from a minion, no tavern: not in the slice, place 5. Installation 11, one game: A and E on a board of 3 Demons
 * in 4, E taken, place 4.
 */
function soloGames(kit) {
  for (let n = 1; n <= 10; n++) {
    kit.add(n,
      game([tavern(6, [A, B, C], [A], ['BEAST', 4, 6])], 2),
      game([tavern(9, [A, B, D], [B], ['MURLOC', 2, 5])], n <= 5 ? 6 : 8),
      game([tavern(7, [A, C, D], [A])], 1),
      game([[5, 'discover', 'BG25_032', ['BG24_017', 'BG26_174', 'BG25_039'], ['BG26_174']]], 5));
  }
  kit.add(11, game([tavern(8, [A, E], [E], ['DEMON', 3, 4])], 4));
}

test('AC11b: a card counts in ALL from every tavern offer and in the tribe row of the board it was offered at', () => {
  const kit = recordsKit({ views: [view] });
  soloGames(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-timewarp', { mode: 'solo' }).data;
  // The slice is the 31 games with the tavern of 11 installations: games 4 had none. A's DEMON row, E's ALL and E's
  // DEMON rows are installation 11's alone: not listed, counted in suppressed.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [31, 11, 'ok', 3]);
  const row = (card, tribe) => d.rows.find(r => r.card === card && r.tribe === tribe);
  // A, ALL: offered in all 31 games, taken in games 1 and 3 (20 of 10 installations), places 2 ×10 and 1 ×10 (mean 1.5,
  // half-width 1.96·0.513/√20 = 0.22: rankable).
  assert.deepEqual(row(A, 'ALL'), { card: A, tribe: 'ALL', offered: 31, installs: 11, pick: rateByHand(20, 31),
    placement: placementByHand([...repeat([2], 10), ...repeat([1], 10)]), quality: 'ok' });
  assert.equal(row(A, 'ALL').placement.rankable, true);
  // A, BEAST: games 1 only (4 of 6 Beasts), taken in each, always 2nd. The record of the older app (games 3) is in no
  // tribe row: its offers and its first places stay in ALL.
  assert.deepEqual(row(A, 'BEAST'), { card: A, tribe: 'BEAST', offered: 10, installs: 10, pick: rateByHand(10, 10),
    placement: placementByHand(repeat([2], 10)), quality: 'ok' });
  // A, MIXED: games 2 (2 Murlocs of 5 is under 3), never taken there: no share, as its num would be the picks of no
  // installation, and no place.
  assert.deepEqual(row(A, 'MIXED'), { card: A, tribe: 'MIXED', offered: 10, installs: 10, pick: null, placement: null, quality: 'small_sample' });
  // B: offered in games 1 and 2, taken in games 2 (places 6 ×5 and 8 ×5, mean 7, half-width 0.65: not rankable).
  const sevens = placementByHand(repeat([6, 8], 5));
  assert.deepEqual(row(B, 'ALL'), { card: B, tribe: 'ALL', offered: 20, installs: 10, pick: rateByHand(10, 20), placement: sevens, quality: 'ok' });
  assert.deepEqual(row(B, 'BEAST'), { card: B, tribe: 'BEAST', offered: 10, installs: 10, pick: null, placement: null, quality: 'small_sample' });
  assert.deepEqual(row(B, 'MIXED'), { card: B, tribe: 'MIXED', offered: 10, installs: 10, pick: rateByHand(10, 10), placement: sevens, quality: 'ok' });
  assert.equal(sevens.rankable, false);
  // C and D: never taken.
  for (const [card, tribe, offered] of [[C, 'ALL', 20], [C, 'BEAST', 10], [D, 'ALL', 20], [D, 'MIXED', 10]]) {
    assert.deepEqual(row(card, tribe), { card, tribe, offered, installs: 10, pick: null, placement: null, quality: 'small_sample' }, `${card} ${tribe}`);
  }
  // The two rankable rows by place, then by games offering the card, then by card and tribe.
  assert.deepEqual(d.rows.map(rowKey), [`${A} ALL`, `${A} BEAST`, `${B} ALL`, `${C} ALL`, `${D} ALL`,
    `${A} MIXED`, `${B} BEAST`, `${B} MIXED`, `${C} BEAST`, `${D} MIXED`]);
});

test('a game counts once a row however many offers held the card, and in one tribe row: where it took the card', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5, two games each (places 2 and 4): the tavern opens twice, A and B on 4 Beasts of 6 (B taken), then A and
  // C on a board without tribes (A taken).
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ...[2, 4].map(placement => game([tavern(6, [A, B], [B], ['BEAST', 4, 6]), tavern(9, [A, C], [A], ['MIXED', 0, 1])], placement)));
  }
  kit.refresh();
  const d = kit.answer('bg-timewarp', { mode: 'solo' }).data;
  const row = (card, tribe) => d.rows.find(r => r.card === card && r.tribe === tribe);
  const places = placementByHand(repeat([2, 4], 5));
  // A: 10 games offered it twice, not 20; taken in each, at the board without tribes, so its games are in MIXED and not
  // in BEAST, where it was offered first.
  assert.deepEqual(row(A, 'ALL'), { card: A, tribe: 'ALL', offered: 10, installs: 5, pick: rateByHand(10, 10), placement: places, quality: 'ok' });
  assert.deepEqual(row(A, 'MIXED'), { card: A, tribe: 'MIXED', offered: 10, installs: 5, pick: rateByHand(10, 10), placement: places, quality: 'ok' });
  assert.equal(row(A, 'BEAST'), undefined);
  assert.deepEqual([row(B, 'BEAST').pick, row(C, 'MIXED').pick], [rateByHand(10, 10), null]);
  assert.deepEqual(d.rows.map(rowKey).sort(), [`${A} ALL`, `${A} MIXED`, `${B} ALL`, `${B} BEAST`, `${C} ALL`, `${C} MIXED`].sort());
});

test('a card offered at two boards and never taken is in the tribe row of its first offer with a 6th element', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5, two games each: the tavern offers A and B without the element (B taken), A and C on 4 Beasts (C
  // taken), A and D on 3 Demons (D taken). A's games are in BEAST, its first offer with a board; B's in ALL only.
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ...[3, 5].map(placement => game([tavern(6, [A, B], [B]), tavern(7, [A, C], [C], ['BEAST', 4, 6]), tavern(9, [A, D], [D], ['DEMON', 3, 7])], placement)));
  }
  kit.refresh();
  const d = kit.answer('bg-timewarp', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => [rowKey(r), r.offered]).sort(), [
    [`${A} ALL`, 10], [`${A} BEAST`, 10], [`${B} ALL`, 10], [`${C} ALL`, 10], [`${C} BEAST`, 10], [`${D} ALL`, 10], [`${D} DEMON`, 10],
  ].sort());
});

test('in Duos the places are 1 to 4, and a record placed above 4 counts nowhere', () => {
  const kit = recordsKit({ views: [view] });
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ...[1, 3].map(placement => game([tavern(6, [A, B], [A], ['MIXED', 0, 2])], placement, { mode: 'duos' })));
  }
  kit.add(6, game([tavern(6, [A, B], [A], ['MIXED', 0, 2])], 5, { mode: 'duos' }));
  kit.refresh();
  const d = kit.answer('bg-timewarp', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5]);
  assert.deepEqual(d.rows.find(r => r.card === A && r.tribe === 'ALL'), {
    card: A, tribe: 'ALL', offered: 10, installs: 5, pick: rateByHand(10, 10), placement: placementByHand(repeat([1, 3], 5), 4), quality: 'ok',
  });
  assert.deepEqual(kit.answer('bg-timewarp', { mode: 'solo' }).data, HIDDEN, 'solo and Duos are never mixed');
});

test('nesting: a tribe row is inside its card\'s ALL row, and goes when the difference is one installation\'s games', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5 at 6000: two games on 4 Beasts, A taken from A and B, places 1 and 2. Install 6 without a rating: two
  // games of an older app (no table), A taken, places 8 and 8.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 2].map(placement => game([tavern(6, [A, B], [A], ['BEAST', 4, 6])], placement, {}, { mmr: 6000 })));
  kit.add(6, ...[8, 8].map(placement => game([tavern(6, [A, B], [A])], placement)));
  kit.refresh();
  // all: 12 games of 6 installations, every row of ALL is all of them. The BEAST rows are 10 games of 5: their ALL rows
  // minus them are install 6's two games, so they are hidden and counted in suppressed, their picks with them.
  const all = kit.answer('bg-timewarp', { mode: 'solo' }).data;
  assert.deepEqual([all.games, all.installs, all.suppressed, all.rows.map(rowKey)], [12, 6, 2, [`${A} ALL`, `${B} ALL`]]);
  assert.deepEqual(all.rows[0].placement, placementByHand([1, 2, 1, 2, 1, 2, 1, 2, 1, 2, 8, 8]));
  // 6000-7999 is installs 1-5 alone: there the BEAST rows are all of their ALL rows and stand. all − 6000-7999 is a slice
  // of install 6's two games, so the range is hidden instead (the nearest holder answers, as in bg-trinkets).
  assert.deepEqual(kit.answer('bg-timewarp', { mode: 'solo', mmr: '6000-7999' }).data, HIDDEN);
});

test('a slice is the games the tavern opened in: other choices and games without the tavern are not counted', () => {
  const kit = recordsKit({ views: [view, heroes] });
  for (let n = 1; n <= 6; n++) {
    kit.add(n,
      battlegrounds({ offered: ['TB_BaconShop_HERO_01', 'TB_BaconShop_HERO_02'], picked: 'TB_BaconShop_HERO_01', placement: n, choices: [tavern(6, [A, B], [A], ['UNDEAD', 3, 3])] }),
      battlegrounds({ offered: ['TB_BaconShop_HERO_01', 'TB_BaconShop_HERO_02'], picked: 'TB_BaconShop_HERO_01', placement: n,
        choices: [[4, 'discover', 'BG24_Reward_313', [A, B], [B]], [6, 'trinket', 'BG30_MagicItem_996', ['BG30_MagicItem_401', 'BG30_MagicItem_402'], ['BG30_MagicItem_401']]] }));
  }
  kit.refresh();
  // Six installations, twelve games: the heroes count all of them, the tavern view the six with its offer. B, offered by
  // a Discover in the other six games and taken there, has no pick in the tavern.
  assert.deepEqual([kit.answer('bg-heroes', { mode: 'solo' }).data.games, kit.answer('bg-timewarp', { mode: 'solo' }).data.games], [12, 6]);
  const d = kit.answer('bg-timewarp', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => [rowKey(r), r.offered, r.pick?.num ?? null]), [[`${A} ALL`, 6, 6], [`${A} UNDEAD`, 6, 6], [`${B} ALL`, 6, null], [`${B} UNDEAD`, 6, null]]);
});

/**
 * The line of a card: installs 1-10 play two games on 4 Beasts and two on 4 Murlocs, A taken from A and B, places 1-4;
 * install 11 plays two games with A taken, places 8 and 8, either from an app before the 6th element (`table`
 * undefined) or on 3 Naga, a tribe row of one installation. Each tribe row of A is far from its ALL row (42 − 20 = 22
 * games of 11 installations), so each pair passes; ALL − BEAST − MURLOC is install 11's two games, and the line hides
 * a tribe row for it.
 */
const lineGames = table => kit => {
  for (let n = 1; n <= 10; n++) {
    kit.add(n, ...[1, 2].map(p => game([tavern(6, [A, B], [A], ['BEAST', 4, 6])], p)), ...[3, 4].map(p => game([tavern(6, [A, B], [A], ['MURLOC', 4, 6])], p)));
  }
  kit.add(11, ...[8, 8].map(p => game([tavern(6, [A, B], [A], table)], p)));
};

/** A's ALL row minus its published tribe rows, from an answer: {n, places}, or null without the ALL row and two tribe rows. */
function minusTribes(data) {
  const rows = data('bg-timewarp').rows.filter(r => r.card === A && r.placement?.dist);
  const all = rows.find(r => r.tribe === 'ALL');
  if (!all || rows.length < 3) return null;
  const parts = rows.filter(r => r.tribe !== 'ALL');
  return { n: all.placement.n - parts.reduce((t, r) => t + r.placement.n, 0),
    places: Math.round(placeSum(all.placement) - parts.reduce((t, r) => t + placeSum(r.placement), 0)) };
}

for (const [name, table] of [['the games without the 6th element', undefined], ['a tribe row hidden for its one installation', ['NAGA', 3, 5]]]) {
  test(`review C1 M1: a card's ALL row minus its published tribe rows never reads ${name}`, () => {
    const scene = lineGames(table);
    const [exact] = noisyReads([view], [null], scene, minusTribes);
    assert.equal(exact, null, 'without the noise');
    const reads = noisyReads([view], noiseKeys(), scene, minusTribes);
    assert.deepEqual(reads, reads.map(() => null), 'under every noise key');
  });
}

test('review C1 M1: without install 11 the line has nothing left and every row of A stands', () => {
  const kit = recordsKit({ views: [view] });
  for (let n = 1; n <= 10; n++) {
    kit.add(n, ...[1, 2].map(p => game([tavern(6, [A, B], [A], ['BEAST', 4, 6])], p)), ...[3, 4].map(p => game([tavern(6, [A, B], [A], ['MURLOC', 4, 6])], p)));
  }
  kit.refresh();
  const d = kit.answer('bg-timewarp', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.filter(r => r.card === A).map(r => [r.tribe, r.offered, r.placement?.n]).sort(), [['ALL', 40, 40], ['BEAST', 20, 20], ['MURLOC', 20, 20]]);
  assert.equal(d.suppressed, 0);
});

test('A6 round 4: every count moves with the noise, the installations too; only suppressed stays', () => {
  // Installs 1-20, two games each: A and B on 4 Beasts of 6, A taken by 14 of them and B by 6 (places 1-4); A and C on a
  // board without tribes, C taken by 10 and A by 10 (places 5-8). No share is 0 or 1, no row or pick sits on a bound,
  // and every pair is 10 games or more from its holder.
  const build = key => {
    const kit = recordsKit({ views: [view], noise: key });
    installations(kit, { installs: 20 }, (i, k) => (k === 0
      ? game([tavern(6, [A, B], [i < 14 ? A : B], ['BEAST', 4, 6])], 1 + (i % 4))
      : game([tavern(9, [A, C], [i < 10 ? C : A], ['MIXED', 0, 2])], 5 + (i % 4))));
    kit.refresh();
    return kit;
  };
  const byRow = data => ({ ...data, rows: Object.fromEntries(data.rows.map(r => [rowKey(r), r])) });
  assert.deepEqual(steadyNumbers(build, kit => byRow(kit.answer('bg-timewarp', { mode: 'solo' }).data)), ['suppressed']);
});

test('A6 round 4: a row\'s pick share counts its own picks, the number its places count', () => {
  for (const key of noiseKeys(8)) {
    const kit = recordsKit({ views: [view], noise: key });
    soloGames(kit);
    kit.refresh();
    for (const row of kit.answer('bg-timewarp', { mode: 'solo' }).data.rows.filter(r => r.placement)) {
      assert.equal(row.placement.n, row.pick.num, `${key.slice(0, 2)} ${rowKey(row)}`);
      assert.equal(row.offered, row.pick.den, `${key.slice(0, 2)} ${rowKey(row)}`);
    }
    kit.close();
  }
});

test('golden: the worked example as the route answers it, which OwnBgTimewarpTests reads', () => {
  const kit = recordsKit({ views: [view] });
  soloGames(kit);
  kit.refresh();
  const queries = [{ mode: 'solo' }, { mode: 'duos' }];
  assert.deepEqual(kit.answer('bg-timewarp', { mode: 'duos' }).data, HIDDEN);
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-timewarp', query) })));
});

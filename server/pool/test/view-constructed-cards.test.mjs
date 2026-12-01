// TASK-2026-11-26-pro-collection C3 (AC14): view constructed-cards - the cards of a class from game records. Every
// expectation is worked out by hand in the test. The answer of the scene is the golden file
// golden/constructed-cards.json, which OwnCardsTests reads through the client (regenerate it with HP_REGEN_GOLDEN=1
// after a deliberate change, then check the diff by hand).
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import test from 'node:test';
import * as deckProducer from '../node/records/derive/deck.mjs';
import { decodeDeck, deckKey, encodeDeck } from '../node/records/derive/deck.mjs';
import { cardIdOf } from '../node/records/derive/archetypes.mjs';
import { checkView } from '../node/records/loader.mjs';
import * as view from '../node/records/views/constructed-cards.mjs';
import * as decksView from '../node/records/views/constructed-decks.mjs';
import { archetypeRows, archetypesView, checkCounts, classesShown, publishedArchetypes, publishedC3, publishedClasses } from './constructed-lists-audit.mjs';
import { auditPool, disclosures, steadyNumbers } from './records-audit.mjs';
import { NOW, TODAY, install, ranked, recordsKit, winrateView } from './records-kit.mjs';

const GOLDEN = new URL('./golden/constructed-cards.json', import.meta.url);
const fixture = JSON.parse(readFileSync(new URL('./fixtures/deckcodes.json', import.meta.url), 'utf8'));
const caseOf = name => fixture.cases.find(c => c.name === name);
const listOf = key => new Map(key.split(',').map(entry => entry.split('x').map(Number)));

// Two Demon Hunter lists that differ by one card: A (CORE_UNG_205) is in L1 only, B in L2 only; X (CORE_YOP_001, two
// copies) and 16 more cards are in both.
const L1 = caseOf('dh-standard');
const L2 = caseOf('dh-one-card-swapped');
const X = 97377;
const A = 102227;
const B = 127067;
const SHARED = [...listOf(L1.key).keys()].filter(dbf => listOf(L2.key).has(dbf));

const PATCHES = { v: 1, lines: { constructed: [{ id: 'b255790', fromBuild: 255790, fromDay: TODAY - 10 }], battlegrounds: [], arena: [] } };
const kitOf = () => recordsKit({ views: [view], derivers: [deckProducer], patches: PATCHES });
const game = o => ranked({ fmt: 'wild', cls: 'DEMONHUNTER', build: 255790, ...o });
const QUERY = { fmt: 'wild', rank: 'gold', cls: 'DEMONHUNTER' };

/** The Wilson score interval worked out by hand (z = 1.96), rounded as published. */
function wilsonByHand(k, n) {
  const z = 1.96;
  const p = k / n;
  const denominator = 1 + (z * z) / n;
  const centre = p + (z * z) / (2 * n);
  const spread = z * Math.sqrt((p * (1 - p)) / n + (z * z) / (4 * n * n));
  // A share's interval stays within 0..1.
  return [Math.max(0, (centre - spread) / denominator), Math.min(1, (centre + spread) / denominator)];
}

const round = x => Math.round(x * 1000) / 1000;

/** RATE as published, by hand: the value and interval from minGames (10) in the denominator, rankable within 5 points. */
function rateByHand(num, den) {
  if (den < 10) return { num, den, value: null, low: null, high: null, rankable: false };
  const [low, high] = wilsonByHand(num, den);
  return { num, den, value: round(num / den), low: round(low), high: round(high), rankable: (high - low) / 2 <= 0.05 };
}

/**
 * The scene, Ranked Wild at gold of build 255790:
 * - L1: installations 1-6, five games each, won, won, won, lost, lost. A deck copy of X is played in the 1st, 2nd and
 *   4th, A in the 1st; the 3rd shows the Coin and a created copy of X (no deck copy); installation 1's 5th game lists no
 *   plays at all;
 * - L2: installations 7-11, four games each, won, lost, lost, lost - installation 11's last a tie. X is played in the
 *   1st and 2nd, and in installation 11's tie.
 */
function scene(kit) {
  for (let i = 1; i <= 6; i++) {
    for (let k = 0; k < 5; k++) {
      const plays = [];
      if (k === 0 || k === 1 || k === 3) plays.push([2, cardIdOf(X), 1, 0]);
      if (k === 0) plays.push([3, cardIdOf(A), 2, 0]);
      if (k === 2) plays.push([1, 'GAME_005', 0, 0], [4, cardIdOf(X), 1, 1]);
      kit.add(i, game({ deck: L1.code, res: k < 3 ? 'W' : 'L', ...(i === 1 && k === 4 ? {} : { plays }) }));
    }
  }
  for (let i = 7; i <= 11; i++) {
    for (let k = 0; k < 4; k++) {
      const tie = i === 11 && k === 3;
      kit.add(i, game({ deck: L2.code, res: k === 0 ? 'W' : tie ? 'T' : 'L', plays: k < 2 || tie ? [[2, cardIdOf(X), 1, 0]] : [] }));
    }
  }
}

test('the module keeps contracts K2 and K5: view constructed-cards of metric constructed.card, rules cons-card-1, the class required', () => {
  const { view: checked, reason } = checkView(view, { file: 'constructed-cards.mjs' });
  assert.equal(reason, undefined);
  assert.deepEqual([checked.key, checked.metric, checked.rules, checked.line, checked.modes], ['constructed-cards', 'constructed.card', 'cons-card-1', 'constructed', ['ranked']]);
  assert.deepEqual(checked.nesting, { cls: 'split', lists: 'overlap', card: 'overlap', in: 'overlap' });
  const kit = kitOf();
  for (const query of [{}, { fmt: 'wild' }, { fmt: 'wild', cls: 'NEUTRAL' }, { fmt: 'twist', cls: 'MAGE' }, { cls: 'MAGE', rank: 'd5' }]) {
    assert.equal(kit.request('constructed-cards', query).status, 400, JSON.stringify(query));
  }
  assert.equal(kit.request('constructed-cards', { cls: 'MAGE' }).status, 200, 'standard and every rank by default');
});

test('AC14: the cards of a class by hand - share of decks holding the card, win rate of those games, share played, win rate when played', () => {
  const kit = kitOf();
  scene(kit);
  assert.equal(kit.refresh().built, true);
  assert.deepEqual(kit.logs, []);
  const a = kit.answer('constructed-cards', QUERY);
  assert.equal(a.available, true);
  assert.deepEqual([a.data.games, a.data.installs, a.data.quality], [50, 11, 'ok']);
  assert.equal(a.data.rows.length, 19, '17 cards in both lists, A and B');
  const row = dbf => a.data.rows.find(r => r.dbf === dbf);

  // X: in all 50 games; won 3 by each of 1-6 and 1 by each of 7-11 (23), the tie out of the win rate (49). Played in
  // 3 games of each of 1-6, 2 of each of 7-11 and the tie (29), out of the 49 games that list their plays; of those,
  // won 2 by each of 1-6 and 1 by each of 7-11 (17), out of the 28 without the tie.
  assert.deepEqual(row(X), { card: 'CORE_YOP_001', dbf: X, decks: rateByHand(50, 50), deckWinrate: rateByHand(23, 49),
    played: rateByHand(29, 49), playedWinrate: rateByHand(17, 28), quality: 'ok' });
  // A: L1's 30 games, 18 won; played in the first game of each of 1-6, out of 29 that list their plays, all won.
  assert.deepEqual(row(A), { card: 'CORE_UNG_205', dbf: A, decks: rateByHand(30, 50), deckWinrate: rateByHand(18, 30),
    played: rateByHand(6, 29), playedWinrate: rateByHand(6, 6), quality: 'small_sample' });
  // B: L2's 20 games, 5 won and a tie; never played. The share played counts the games of its own group, here of no
  // installation: no share, as no win rate when played (A6 round 4).
  assert.deepEqual(row(B), { card: cardIdOf(B), dbf: B, decks: rateByHand(20, 50), deckWinrate: rateByHand(5, 19),
    played: null, playedWinrate: null, quality: 'small_sample' });
  const other = row(SHARED.find(dbf => dbf !== X));
  assert.deepEqual([other.decks, other.deckWinrate, other.played, other.playedWinrate], [rateByHand(50, 50), rateByHand(23, 49), null, null]);

  // A card in every game has the interval 0.929-1 (half-width under 5 points): rankable, so first, by dbf among equals.
  assert.equal(row(X).decks.rankable, true);
  assert.deepEqual(a.data.rows.map(r => r.dbf), [...[...SHARED].sort((p, q) => p - q), A, B]);
});

test('the games of the class hold the games of the lists counted: with 3 games of one installation besides them, the class lists no card', () => {
  const kit = kitOf();
  scene(kit);
  for (let k = 0; k < 3; k++) kit.add(12, game({ res: 'W' }));
  kit.refresh();
  // The class's 53 games minus the 50 of its counted lists (L1 and L2) are installation 12's 3 games, won: the totals
  // go, and with them every number of the class (X, in every list, would be the class minus those 3 games).
  assert.deepEqual(kit.answer('constructed-cards', QUERY).data, { games: null, installs: null, quality: 'small_sample', rows: [] });

  const shown = kitOf();
  scene(shown);
  for (let i = 12; i <= 16; i++) for (let k = 0; k < 2; k++) shown.add(i, game({ res: 'W' }));
  shown.refresh();
  const data = shown.answer('constructed-cards', QUERY).data;
  assert.deepEqual([data.games, data.installs, data.rows.length], [50, 11, 19], 'ten games of five installations without a list: the totals are the counted lists\'');
});

test('the win rate when played and the share played are hidden with their group when the games the card was not played in are one installation\'s', () => {
  const kit = kitOf();
  // L1, installations 1-5, ten games each, half won; X played in every game but the last two of installation 1.
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 10; k++) {
      kit.add(i, game({ deck: L1.code, res: k % 2 ? 'L' : 'W', plays: i === 1 && k >= 8 ? [] : [[2, cardIdOf(X), 1, 0]] }));
    }
  }
  kit.refresh();
  const x = kit.answer('constructed-cards', QUERY).data.rows.find(r => r.dbf === X);
  // Its 24 wins of 48 against the row's 25 of 50 would give installation 1's two games: the games played go, and the
  // share played, 48 of the 50 that list their plays, would be the count of those two games (review m3).
  assert.equal(x.playedWinrate, null);
  assert.equal(x.played, null);
  assert.deepEqual(x.deckWinrate, rateByHand(25, 50));
});

test('a card the card map does not know is listed by its dbf id, without the numbers of its plays', () => {
  const kit = kitOf();
  const unknown = 999_999;
  assert.equal(cardIdOf(unknown), null);
  const list = listOf(L1.key);
  list.delete(A);
  list.set(unknown, 1);
  const code = encodeDeck(list, 'DEMONHUNTER', 'wild');
  for (let i = 1; i <= 5; i++) for (let k = 0; k < 2; k++) kit.add(i, game({ deck: code, res: 'W', plays: [[2, cardIdOf(X), 1, 0]] }));
  kit.refresh();
  const row = kit.answer('constructed-cards', QUERY).data.rows.find(r => r.dbf === unknown);
  assert.deepEqual([row.card, row.decks.num, row.played, row.playedWinrate], [null, 10, null, null]);
});

test('a deck held from an earlier game gives its class no cards; another class or format answers as no games', () => {
  const kit = kitOf();
  scene(kit);
  // Two each, so that the slice minus Demon Hunter is 12 games of 6 installations and Demon Hunter stays published.
  for (let i = 21; i <= 26; i++) kit.add(i, game({ cls: 'MAGE', deck: L1.code }), game({ cls: 'MAGE', deck: L1.code }));
  kit.refresh();
  const none = { games: null, installs: null, quality: 'small_sample', rows: [] };
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, cls: 'MAGE' }).data, none, 'twelve Mage games, none with a Mage list');
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, cls: 'PRIEST' }).data, none);
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, fmt: 'standard' }).data, none);
  assert.equal(kit.answer('constructed-cards', QUERY).data.games, 50);
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, rank: 'all' }).data, kit.answer('constructed-cards', QUERY).data);
});

test('a forget withdraws both views of C3 as a whole, a slice without the installation too; the next publication counts without it', () => {
  const kit = recordsKit({ views: [decksView, view], derivers: [deckProducer], patches: PATCHES });
  scene(kit);
  // Ten games without a list of installations 12-16: the class keeps games outside the counted lists after the forget.
  for (let i = 12; i <= 16; i++) for (let k = 0; k < 2; k++) kit.add(i, game({ res: 'L' }));
  // Warrior, a slice none of installation 7's records is in: one list, two games of each of installations 21-25, won
  // and lost. It counts by itself (10 games of 5 installations, all won or lost) and is under the 50 games of a deck row.
  const warriorList = caseOf('warrior-wild-etc-zilliax');
  for (let i = 21; i <= 25; i++) for (const res of ['W', 'L']) kit.add(i, game({ cls: 'WARRIOR', deck: warriorList.code, res }));
  kit.refresh();
  const WARRIOR = { ...QUERY, cls: 'WARRIOR' };
  const warriorCards = kit.answer('constructed-cards', WARRIOR).data;
  assert.deepEqual([warriorCards.games, warriorCards.installs, warriorCards.rows.length], [10, 5, listOf(warriorList.key).size]);
  for (const r of warriorCards.rows) assert.deepEqual([r.decks, r.deckWinrate], [rateByHand(10, 10), rateByHand(5, 10)], `card ${r.dbf}`);
  const warriorDecks = kit.answer('constructed-decks', WARRIOR).data;
  assert.deepEqual(warriorDecks, { minGames: 50, suppressed: 1, rows: [] });
  assert.equal(kit.answer('constructed-cards', QUERY).data.games, 50);
  // L1 30 games of 6 installations, L2 20 of 5: both under the 50 games of a deck row.
  assert.deepEqual(kit.answer('constructed-decks', QUERY).data, { minGames: 50, suppressed: 2, rows: [] });

  kit.forget(7);
  // Installation 7 played L2 at gold: every slice of both views goes, Warrior and a format nobody played as well.
  const asks = [QUERY, { ...QUERY, rank: 'all' }, WARRIOR, { ...QUERY, fmt: 'standard' }];
  for (const key of ['constructed-cards', 'constructed-decks']) {
    for (const q of asks) {
      const a = kit.answer(key, q);
      assert.deepEqual([a.available, a.reason, a.published, a.data], [false, 'rebuilding', null, null], `${key} ${JSON.stringify(q)}`);
    }
  }
  const withdrawn = view => ({ ok: true, status: 'records_withdrawn', view, withdrawals: 1 });
  assert.deepEqual(kit.logs, [withdrawn('constructed-cards'), withdrawn('constructed-decks')], 'one line a view, in order of key');
  assert.deepEqual(kit.status().withdrawals, { 'constructed-cards': 1, 'constructed-decks': 1 });
  assert.equal(kit.refresh().built, false, 'nothing is published again in the day');

  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  const after = kit.answer('constructed-cards', QUERY).data;
  // L2 is now 16 games of four installations: no longer counted, so B, in L2 alone, is gone, and X is L1's 30 games, 18
  // of them won (3 by each of 1-6; L1 has no tie).
  assert.deepEqual([after.games, after.installs], [30, 6]);
  assert.equal(after.rows.some(r => r.dbf === B), false);
  const x = after.rows.find(r => r.dbf === X);
  assert.deepEqual([x.decks, x.deckWinrate], [rateByHand(30, 30), rateByHand(18, 30)]);
  // L1 and L2 are still under 50 games; Warrior is as it was.
  assert.deepEqual(kit.answer('constructed-decks', QUERY).data, { minGames: 50, suppressed: 2, rows: [] });
  assert.deepEqual(kit.answer('constructed-cards', WARRIOR).data, warriorCards);
  assert.deepEqual(kit.answer('constructed-decks', WARRIOR).data, warriorDecks);
});

test('no install id or record id reaches the snapshot', () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  const text = kit.db.prepare("SELECT body FROM snap WHERE mode = 'records:constructed-cards'").get().body;
  for (const i of [1, 7, 11]) assert.equal(text.includes(install(i)), false);
  assert.equal(/[0-9a-f]{32}/.test(text), false);
});

test('the golden answer is the route\'s answer for the scene (OwnCardsTests reads the same file)', () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  const answer = kit.answer('constructed-cards', QUERY);
  assert.equal(answer.published, NOW);
  if (process.env.HP_REGEN_GOLDEN === '1') writeFileSync(GOLDEN, `${JSON.stringify(answer, null, 2)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(GOLDEN, 'utf8')), answer);
});

// Round 2: what subtraction gives away (review M1, m1; QA Q1). Each scene is worked out by hand, then the whole pass of
// both C3 views and a stand-in for constructed-classes (winrateView: its slices and class rows) is audited
// (records-audit.mjs): no combination of the published numbers is the records of fewer than 5 installations.
const kitOfAll = (views = [decksView, view, winrateView()]) => recordsKit({ views, derivers: [deckProducer], patches: PATCHES });
const WILD = [{ fmt: 'wild', rank: 'gold' }, { fmt: 'wild', rank: 'all' }];
const DH = WILD.map(q => ({ ...q, cls: 'DEMONHUNTER' }));
const label = r => `i${r.iid} ${r.tag ?? 'no list'} ${r.cls} ${r.rank ?? '-'} ${r.res}`;
/** The audit of a pass: the C3 views (`counted`: the lists the card rows count, by hand) and the classes stand-in, if any. */
function audit(kit, pool, counted, queries = DH) {
  const classes = kit.modules.views.some(v => v.key === 'test-winrate') ? publishedClasses(kit, queries.map(({ fmt, rank }) => ({ fmt, rank }))) : [];
  return disclosures(pool.records, checkCounts(pool.records, [...publishedC3(kit, queries, counted), ...classes]), { label });
}
const HIDDEN_CLASS = { games: null, installs: null, quality: 'small_sample', rows: [] };
const keyOfCode = code => deckKey(decodeDeck(code).cards);

// L3: L1 with A swapped for a card in neither L1 nor L2 (the review's S7). N: L1 without X and A, with three other cards
// (QA's example).
const L3 = (() => {
  const list = listOf(L1.key);
  list.set(118411, list.get(A));
  list.delete(A);
  return encodeDeck(list, 'DEMONHUNTER', 'wild');
})();
const N = (() => {
  const list = listOf(L1.key);
  list.delete(X);
  list.delete(A);
  for (const dbf of [117317, 117544, 122779]) list.set(dbf, 1);
  return encodeDeck(list, 'DEMONHUNTER', 'wild');
})();

test('M1, S1: a card minus the published list, or minus a card of that list alone, is not one installation\'s games: rows count the lists of 5 installations', () => {
  const kit = kitOfAll();
  const pool = auditPool(kit);
  pool.spread(game, { deck: L1.code, tag: 'L1', games: 50, installs: 5, wins: 30, from: 1 });
  pool.spread(game, { deck: L2.code, tag: 'L2', games: 4, installs: 1, wins: 1, from: 6 });
  pool.spread(game, { games: 10, installs: 5, from: 7 });
  kit.refresh();
  // By hand: L1 is 50 games of installations 1-5, 30 won, a published list and counted. L2 is installation 6's 4 games, 1
  // won: no card counts it. X (in both) and A (in L1 alone) are L1's games, B (in L2 alone) is no row, so X − A and X −
  // L1 are nothing. In round 1, X was 54 games and 31 wins: either difference was installation 6's 4 games and 1 win.
  const list = kit.answer('constructed-decks', DH[0]).data.rows[0];
  assert.deepEqual([list.key, list.games, list.winrate.num, list.winrate.den], [L1.key, 50, 30, 50]);
  const data = kit.answer('constructed-cards', DH[0]).data;
  const row = dbf => data.rows.find(r => r.dbf === dbf);
  assert.deepEqual([data.games, data.installs], [50, 5], 'the counted lists: L1');
  for (const dbf of [X, A]) assert.deepEqual([row(dbf).decks, row(dbf).deckWinrate], [rateByHand(50, 50), rateByHand(30, 50)], String(dbf));
  assert.equal(row(B), undefined);
  assert.deepEqual(audit(kit, pool, new Set([L1.key])), []);
});

test('M1, S2: with no list at the deck floor, a card minus a card of one list is not one installation\'s games', () => {
  const kit = kitOfAll();
  const pool = auditPool(kit);
  pool.spread(game, { deck: L1.code, tag: 'L1', games: 30, installs: 5, wins: 15, from: 1 });
  pool.spread(game, { deck: L2.code, tag: 'L2', games: 4, installs: 1, wins: 4, from: 6 });
  pool.spread(game, { games: 10, installs: 5, from: 7 });
  kit.refresh();
  // By hand: no list reaches 50 games, so constructed-decks lists none. L1 (30 games of installations 1-5, 15 won) is
  // counted, L2 (installation 6, 4 wins of 4) is not: X and A are both L1's. In round 1, X − A was installation 6's 4
  // games and 4 wins.
  assert.deepEqual(kit.answer('constructed-decks', DH[0]).data, { minGames: 50, suppressed: 2, rows: [] });
  const rows = kit.answer('constructed-cards', DH[0]).data.rows;
  for (const dbf of [X, A]) assert.deepEqual(rows.find(r => r.dbf === dbf).deckWinrate, rateByHand(15, 30), String(dbf));
  assert.equal(rows.some(r => r.dbf === B), false);
  assert.deepEqual(audit(kit, pool, new Set([L1.key])), []);
});

test('M1, S7: three card rows, X − A − B, are not one installation\'s games either', () => {
  const kit = kitOfAll();
  const pool = auditPool(kit);
  pool.spread(game, { deck: L1.code, tag: 'L1', games: 30, installs: 5, wins: 15, from: 1 });
  pool.spread(game, { deck: L2.code, tag: 'L2', games: 30, installs: 5, wins: 15, from: 7 });
  pool.spread(game, { deck: L3, tag: 'L3', games: 4, installs: 1, wins: 4, from: 6 });
  pool.spread(game, { games: 10, installs: 5, from: 12 });
  kit.refresh();
  // By hand: X is in L1, L2 and L3; A in L1, B in L2, neither in L3 (installation 6's 4 wins of 4). Counted: L1 and L2,
  // 60 games of 10 installations. X = 60 games and 30 wins, A and B 30 and 15 each: X − A − B is nothing. A pair check
  // could not see it (round 1: installation 6's 4 games and 4 wins).
  const data = kit.answer('constructed-cards', DH[0]).data;
  const row = dbf => data.rows.find(r => r.dbf === dbf);
  assert.deepEqual([data.games, data.installs], [60, 10]);
  assert.deepEqual([row(X).decks, row(X).deckWinrate], [rateByHand(60, 60), rateByHand(30, 60)]);
  for (const dbf of [A, B]) assert.deepEqual([row(dbf).decks, row(dbf).deckWinrate], [rateByHand(30, 60), rateByHand(15, 30)], String(dbf));
  assert.equal(row(118411), undefined, 'the card of L3 alone');
  assert.deepEqual(audit(kit, pool, new Set([L1.key, L2.key])), []);
});

test('M1: a list counts only when its won or lost games pass by themselves too: ties of one installation leave it out', () => {
  const kit = kitOfAll();
  const pool = auditPool(kit);
  // L1: installations 1-5, two games each, installation 5's both ties; L2: installations 6-10, 4 games each, half won;
  // 10 games without a list of 11-15, half won.
  for (let i = 1; i <= 5; i++) pool.add(i, game({ deck: L1.code, tag: 'L1', res: i === 5 ? 'T' : 'W' }), game({ deck: L1.code, tag: 'L1', res: i === 5 ? 'T' : 'L' }));
  pool.spread(game, { deck: L2.code, tag: 'L2', games: 20, installs: 5, wins: 10, from: 6 });
  pool.spread(game, { games: 10, installs: 5, wins: 5, from: 11 });
  kit.refresh();
  // By hand: L1 is 10 games of 5 installations, but its won or lost games are 8 of 4: it counts in no card, or X − B
  // (X in both lists, B in L2 alone) would be L1's 8 won or lost games, the win rate of 4 installations. Counted: L2.
  // The class keeps 20 games of 10 installations outside it, 18 won or lost of 9.
  const data = kit.answer('constructed-cards', DH[0]).data;
  const row = dbf => data.rows.find(r => r.dbf === dbf);
  assert.deepEqual([data.games, data.installs], [20, 5]);
  assert.deepEqual([row(X).decks, row(X).deckWinrate], [rateByHand(20, 20), rateByHand(10, 20)]);
  assert.equal(row(A), undefined);
  assert.deepEqual(audit(kit, pool, new Set([L2.key])), []);
});

test('M1, QA Q1: one installation\'s variant of a published list is in no card row; without other games of the class, the class lists none', () => {
  // QA's example: L1 of installations 1-5 (10 games each, 30 won); M, L1 with A swapped for B, installation 6's 7 games
  // (2 won); N, L1 without X and A and with three other cards, installations 7-11 (4 games each, 10 won).
  const scene = pool => {
    pool.spread(game, { deck: L1.code, tag: 'L1', games: 50, installs: 5, wins: 30, from: 1 });
    pool.spread(game, { deck: L2.code, tag: 'M', games: 7, installs: 1, wins: 2, from: 6 });
    pool.spread(game, { deck: N, tag: 'N', games: 20, installs: 5, wins: 10, from: 7 });
  };
  const alone = kitOfAll();
  const lonePool = auditPool(alone);
  scene(lonePool);
  alone.refresh();
  // Counted: L1 and N (70 games of 10 installations). The class's other games are M's 7, one installation's: the
  // counted lists are hidden, and the class lists no card. In round 1, X − A and X − L1 were M's 7 games and 2 wins.
  assert.deepEqual(alone.answer('constructed-cards', DH[0]).data, HIDDEN_CLASS);
  assert.equal(alone.answer('constructed-decks', DH[0]).data.rows[0].games, 50, 'L1 stays a published list');
  assert.deepEqual(audit(alone, lonePool, new Set([L1.key, keyOfCode(N)])), []);

  const kit = kitOfAll();
  const pool = auditPool(kit);
  scene(pool);
  pool.spread(game, { games: 10, installs: 5, from: 12 });
  kit.refresh();
  // With 10 games without a list of installations 12-16 the class keeps 17 games of 6 installations outside the counted
  // lists: the cards are listed. X and A are L1's 50 games and 30 wins (N has neither, M is not counted).
  const data = kit.answer('constructed-cards', DH[0]).data;
  const row = dbf => data.rows.find(r => r.dbf === dbf);
  assert.deepEqual([data.games, data.installs], [70, 10]);
  for (const dbf of [X, A]) assert.deepEqual([row(dbf).decks, row(dbf).deckWinrate], [rateByHand(50, 70), rateByHand(30, 50)], String(dbf));
  assert.equal(row(B), undefined);
  assert.deepEqual(audit(kit, pool, new Set([L1.key, keyOfCode(N)])), []);
});

test('m1, S3: a class constructed-classes hides lists no card, though its counted lists would pass; the view alone hides it the same way', () => {
  // Demon Hunter: L1 (installations 1-5, 10 games each) and L2 (6-10, 4 each) counted, and 10 games without a list of
  // 12-16; Mage: 3 games of installation 11. The slice minus Demon Hunter is those 3 games: the classes view hides Demon
  // Hunter and its class group goes with it in the cards view (one fate); without constructed-classes, the view's own
  // slice hides it. The counted lists (70 games) are no twin of the class (80): only the class group says it is hidden.
  const scene = pool => {
    pool.spread(game, { deck: L1.code, tag: 'L1', games: 50, installs: 5, wins: 50, from: 1 });
    pool.spread(game, { deck: L2.code, tag: 'L2', games: 20, installs: 5, from: 6 });
    pool.spread(game, { games: 10, installs: 5, from: 12 });
    pool.spread(game, { cls: 'MAGE', games: 3, installs: 1, wins: 3, from: 11 });
  };
  const kit = kitOfAll();
  const pool = auditPool(kit);
  scene(pool);
  kit.refresh();
  assert.deepEqual(classesShown(kit, WILD[0]), []);
  assert.deepEqual(kit.answer('constructed-cards', DH[0]).data, HIDDEN_CLASS);
  assert.deepEqual(kit.answer('constructed-decks', DH[0]).data, { minGames: 50, suppressed: null, rows: [] });
  assert.deepEqual(audit(kit, pool, new Set([L1.key, L2.key])), []);

  const alone = kitOfAll([view]);
  scene(auditPool(alone));
  alone.refresh();
  assert.deepEqual(alone.answer('constructed-cards', DH[0]).data, HIDDEN_CLASS);
});

// The server's archetype of L1 and of L2 (one card swapped): one archetype, as the dictionary would call both. The
// stand-in for constructed-classes and constructed-archetypes counts the same records by it.
const ARCH = 'Test Demon Hunter';
const sameArchetype = { name: 'archetypes', order: 20, version: 'arch-test',
  derive: rec => { rec.d.arch = rec.d.deckKey === L1.key || rec.d.deckKey === L2.key ? ARCH : null; } };
const archKit = (views = [decksView, view, archetypesView()]) => recordsKit({ views, derivers: [deckProducer, sameArchetype], patches: PATCHES });
const archOfTag = rec => (rec.tag === 'L1' || rec.tag === 'L2' ? ARCH : null);

test('archetypes: an archetype whose games outside the counted lists are one installation\'s counts in no card; other lists still do', () => {
  const kit = archKit();
  const pool = auditPool(kit);
  pool.spread(game, { deck: L1.code, tag: 'L1', games: 50, installs: 5, wins: 25, from: 1 });
  pool.spread(game, { deck: L2.code, tag: 'L2', games: 3, installs: 1, wins: 3, from: 6 });
  pool.spread(game, { deck: L3, tag: 'L3', games: 20, installs: 5, wins: 10, from: 7 });
  pool.spread(game, { games: 10, installs: 5, from: 12 });
  kit.refresh();
  // By hand: L1 (the archetype, 50 games of installations 1-5) and L3 (no archetype, 20 of 7-11) pass by themselves;
  // L2 (the archetype too) is installation 6's 3 wins. constructed-archetypes publishes the archetype's 53 games, so A,
  // in L1 alone, would leave L2's 3 games: the archetype's lists count in no card. L3's (none) keeps the 10 games
  // without a list outside it: L3 counts. X is L3's 20 games, A and B are no rows; the decks view hides L1 the same way.
  assert.deepEqual(archetypeRows(kit, WILD[0]), ['DEMONHUNTER', `DEMONHUNTER/${ARCH}`, 'DEMONHUNTER/-']);
  const data = kit.answer('constructed-cards', DH[0]).data;
  const row = dbf => data.rows.find(r => r.dbf === dbf);
  assert.deepEqual([data.games, data.installs], [20, 5]);
  assert.deepEqual(row(X).decks, rateByHand(20, 20));
  assert.deepEqual([row(A), row(B)], [undefined, undefined]);
  assert.deepEqual(kit.answer('constructed-decks', DH[0]).data, { minGames: 50, suppressed: 3, rows: [] });
  const queries = WILD.map(({ fmt, rank }) => ({ fmt, rank }));
  assert.deepEqual(disclosures(pool.records, [...publishedC3(kit, DH, new Set([keyOfCode(L3)])), ...publishedArchetypes(kit, queries, archOfTag)], { label }), []);
});

test('m1: a class constructed-archetypes hides with an archetype of its own goes in the cards view too: its class group is theirs', () => {
  // Demon Hunter at gold: L1 (the archetype), 50 games of installations 1-5, and L2 (the archetype), 20 games of 7-11; at
  // silver: L2, 3 games of installation 6, and 20 games without a list of 12-16. The stand-in hides the archetype at gold
  // (at all it is installation 6's 3 games more) and Demon Hunter at gold with it, the same records. The cards view
  // alone keeps Demon Hunter at gold (all minus gold is 23 games of 6 installations): there it counts L1, as at all, and
  // not L2, whose games at all beyond gold are installation 6's 3 (review M2; round 2 counted L2 at gold and pinned it
  // here). With the stand-in its class group {fmt, rank, cls} is the stand-in's, one fate: no card at gold.
  const scene = pool => {
    pool.spread(game, { deck: L1.code, tag: 'L1', games: 50, installs: 5, wins: 25, from: 1 });
    pool.spread(game, { deck: L2.code, tag: 'L2', games: 20, installs: 5, wins: 10, from: 7 });
    pool.spread(game, { deck: L2.code, tag: 'L2', rank: 'silver', games: 3, installs: 1, wins: 3, from: 6 });
    pool.spread(game, { rank: 'silver', games: 20, installs: 5, wins: 10, from: 12 });
  };
  const kit = archKit([view, archetypesView()]);
  const pool = auditPool(kit);
  scene(pool);
  kit.refresh();
  assert.equal(archetypeRows(kit, WILD[0]).includes('DEMONHUNTER'), false);
  assert.deepEqual(kit.answer('constructed-cards', DH[0]).data, HIDDEN_CLASS);
  // Cards are listed at all alone, of L1 and L2.
  const queries = ['all', 'gold', 'silver'].map(rank => ({ fmt: 'wild', rank }));
  assert.deepEqual(disclosures(pool.records, checkCounts(pool.records, [...publishedC3(kit, queries.map(q => ({ ...q, cls: 'DEMONHUNTER' })), new Set([L1.key, L2.key])),
    ...publishedArchetypes(kit, queries, archOfTag)]), { label }), []);

  const alone = archKit([view]);
  scene(auditPool(alone));
  alone.refresh();
  const gold = alone.answer('constructed-cards', DH[0]).data;
  assert.deepEqual([gold.games, gold.installs], [50, 5], 'without the archetypes view: L1 at gold');
  assert.deepEqual(gold.rows.find(r => r.dbf === X).decks, rateByHand(50, 50));
  assert.equal(gold.rows.some(r => r.dbf === B), false, 'B is in L2 alone');
  assert.equal(alone.answer('constructed-cards', DH[1]).data.games, 73, 'at all: L1 and L2');
});

test('m1, S6: in each rank bucket the C3 views list a class only where constructed-classes does', () => {
  // L1 at gold: 60 games of installations 1-6; at legend: 60 of 7-12; Mage at silver: 3 games of installation 13. All
  // minus gold minus legend is the Mage games, so one of the two leagues goes, with its class and list (twins); the
  // views decide together, or the classes view's slice minus one league and C3's list of the other would be the Mage
  // games (round 1: the gold list was published while constructed-classes hid gold).
  const kit = kitOfAll();
  const pool = auditPool(kit);
  pool.spread(game, { deck: L1.code, tag: 'L1', rank: 'gold', games: 60, installs: 6, wins: 30, from: 1 });
  pool.spread(game, { deck: L1.code, tag: 'L1', rank: 'legend', games: 60, installs: 6, wins: 30, from: 7 });
  pool.spread(game, { cls: 'MAGE', rank: 'silver', games: 3, installs: 1, wins: 3, from: 13 });
  kit.refresh();
  const ranks = ['all', 'silver', 'gold', 'legend', 'd4-legend'];
  const shown = ranks.filter(rank => classesShown(kit, { fmt: 'wild', rank }).includes('DEMONHUNTER'));
  assert.equal(shown.includes('gold') && shown.includes('legend'), false, 'one league goes');
  for (const rank of ranks) {
    const q = { fmt: 'wild', rank, cls: 'DEMONHUNTER' };
    assert.equal(kit.answer('constructed-decks', q).data.rows.length > 0, shown.includes(rank), `decks ${rank}`);
    assert.equal(kit.answer('constructed-cards', q).data.games !== null, shown.includes(rank), `cards ${rank}`);
  }
  const queries = ranks.map(rank => ({ fmt: 'wild', rank, cls: 'DEMONHUNTER' }));
  assert.deepEqual(audit(kit, pool, new Set([L1.key]), queries), []);
});

test('m5: the snapshot keeps each number as [num, den]; the route makes the same RATE objects again', () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  const body = JSON.parse(kit.db.prepare("SELECT body FROM snap WHERE mode = 'records:constructed-cards'").get().body);
  const patch = body.windows.find(w => w.window === 'patch').body;
  assert.equal(patch.minGames, 10);
  const rows = patch.slices['wild|gold|DEMONHUNTER'].rows;
  // The AC14 numbers of X and B (see above): B was never played, so it has no share played and no win rate when played.
  assert.deepEqual(rows.find(r => r[0] === X), [X, [50, 50], [23, 49], [29, 49], [17, 28]]);
  assert.deepEqual(rows.find(r => r[0] === B), [B, [20, 50], [5, 19], null, null]);
  const answer = kit.answer('constructed-cards', QUERY).data.rows.find(r => r.dbf === X);
  assert.deepEqual(answer, { card: 'CORE_YOP_001', dbf: X, decks: rateByHand(50, 50), deckWinrate: rateByHand(23, 49), played: rateByHand(29, 49),
    playedWinrate: rateByHand(17, 28), quality: 'ok' });
});

// Round 3: the lists are chosen down the rank buckets and the windows of a patch (review M2 of round 2, its probes P1,
// P2 and R), with the archetypes of the stand-in for constructed-classes and constructed-archetypes, as above.
const keysOf = (...codes) => new Set(codes.map(keyOfCode));

test('M2, P1: a list all leaves out counts at gold neither: the counted lists of gold are inside those of all, and the view is published', () => {
  // Gold: L1 (the archetype), 20 games of installations 1-5, 10 won. Silver: L2 (the archetype), 3 games of installation
  // 6, won; L3 (none), 15 games of 7-11, 8 won; 10 games without a list of 12-16. At all the archetype's games outside L1
  // are L2's 3: L1 counts in no card there, so at gold neither, though the archetype has no other games at gold. Round 2
  // counted L1 at gold and L3 at all: the counted lists of gold were not inside those of all, and the nesting check
  // failed the whole view, alone and beside the decks view and the stand-in.
  for (const views of [[view], [decksView, view, archetypesView()]]) {
    const name = views.map(v => v.key).join(', ');
    const kit = archKit(views);
    const pool = auditPool(kit);
    pool.spread(game, { deck: L1.code, tag: 'L1', games: 20, installs: 5, wins: 10, from: 1 });
    pool.spread(game, { deck: L2.code, tag: 'L2', rank: 'silver', games: 3, installs: 1, wins: 3, from: 6 });
    pool.spread(game, { deck: L3, tag: 'L3', rank: 'silver', games: 15, installs: 5, wins: 8, from: 7 });
    pool.spread(game, { rank: 'silver', games: 10, installs: 5, from: 12 });
    assert.deepEqual(kit.refresh().failed, [], name);
    assert.deepEqual(kit.logs, [], name);
    assert.deepEqual(kit.answer('constructed-cards', DH[0]).data, HIDDEN_CLASS, name);
    // At all, L3 alone: 15 games of 7-11, 8 won. X is in it, A is not, and 118411 is in L3 alone.
    const all = kit.answer('constructed-cards', DH[1]).data;
    const row = dbf => all.rows.find(r => r.dbf === dbf);
    assert.deepEqual([all.games, all.installs], [15, 5], name);
    assert.deepEqual([row(X).decks, row(X).deckWinrate], [rateByHand(15, 15), rateByHand(8, 15)], name);
    assert.deepEqual([row(A), row(118411).decks.num], [undefined, 15], name);
    const queries = ['all', 'gold', 'silver'].map(rank => ({ fmt: 'wild', rank }));
    const groups = [...publishedC3(kit, queries.map(q => ({ ...q, cls: 'DEMONHUNTER' })), keysOf(L3)),
      ...(views.length > 1 ? publishedArchetypes(kit, queries, archOfTag) : [])];
    assert.deepEqual(disclosures(pool.records, checkCounts(pool.records, groups), { label }), [], name);
  }
});

/**
 * P2 of the review: today L1 (the archetype) of installations 1-5 and L3 (none) of 7-11, 20 games each, half won; 9
 * days ago L2 (the archetype), 3 games of installation 6, won, and L3, 20 games of 12-16, half won.
 */
const sceneP2 = pool => {
  pool.spread(game, { deck: L1.code, tag: 'L1', games: 20, installs: 5, wins: 10, from: 1 });
  pool.spread(game, { deck: L3, tag: 'L3', games: 20, installs: 5, wins: 10, from: 7 });
  pool.spread(game, { deck: L2.code, tag: 'L2', day: TODAY - 9, games: 3, installs: 1, wins: 3, from: 6 });
  pool.spread(game, { deck: L3, tag: 'L3', day: TODAY - 9, games: 20, installs: 5, wins: 10, from: 12 });
};

test('M2, P2: a list 30 days leave out counts in 7 days neither: no card of 7 days is an archetype constructed-archetypes hides', () => {
  // In 30 days (and the patch) the archetype's games outside L1 are L2's 3: L1 counts in no window. Round 2 counted it in
  // 7 days, where the archetype has no other games: A of 7 days was L1's 20 games, the archetype's of 7 days, which the
  // stand-in hides, and its 23 games of 30 days minus A were installation 6's 3 games and 3 wins.
  const kit = archKit();
  const pool = auditPool(kit);
  sceneP2(pool);
  assert.deepEqual(kit.refresh().failed, []);
  // By hand: 7 days, L3's 20 games of today (7-11), 10 won: the stand-in's archetype "none" of 7 days, which it hides with
  // the archetype. One set of records, one fate (A6 round 4): the class lists no card in 7 days (round 3 listed L3's).
  assert.deepEqual(kit.answer('constructed-cards', { ...DH[0], window: '7d' }).data, HIDDEN_CLASS);
  // 30 days and the patch, L3's 40 (7-16), 20 won. A is L1's alone.
  for (const [window, games, installs, wins] of [['30d', 40, 10, 20], ['patch', 40, 10, 20]]) {
    const data = kit.answer('constructed-cards', { ...DH[0], window }).data;
    const row = dbf => data.rows.find(r => r.dbf === dbf);
    assert.deepEqual([data.games, data.installs], [games, installs], window);
    assert.deepEqual([row(X).decks, row(X).deckWinrate], [rateByHand(games, games), rateByHand(wins, games)], window);
    assert.equal(row(A), undefined, window);
  }
  // The review's pair, an archetype row minus a card row: with every C3 group and the archetype rows, nothing is given.
  const groups = [...publishedC3(kit, DH, keysOf(L3)), ...publishedArchetypes(kit, WILD, archOfTag, { classes: false })];
  assert.deepEqual(disclosures(pool.records, checkCounts(pool.records, groups), { label }), []);
});

// R of the review: Y, a card of L1 besides X and A; L4, L1 with Y swapped (X and A, not Y); L2p, L1 with A swapped for B
// and Y for another card (X, neither A nor Y). Only L1 is of the archetype.
const Y = SHARED.find(dbf => dbf !== X);
const swapped = pairs => {
  const list = listOf(L1.key);
  for (const [out, into] of pairs) {
    list.set(into, list.get(out));
    list.delete(out);
  }
  return encodeDeck(list, 'DEMONHUNTER', 'wild');
};
const L4 = swapped([[Y, 117544]]);
const L2p = swapped([[A, B], [Y, 117317]]);
/** R: L1 today, 50 games of installations 1-5, and 9 days ago, 3 of installation 6, won; L4 9 days ago, 12 games of 7-11; L2p today, 12 of 12-16. */
const sceneR = pool => {
  pool.spread(game, { deck: L1.code, tag: 'L1', games: 50, installs: 5, wins: 25, from: 1 });
  pool.spread(game, { deck: L1.code, tag: 'L1', day: TODAY - 9, games: 3, installs: 1, wins: 3, from: 6 });
  pool.spread(game, { deck: L4, tag: 'L4', day: TODAY - 9, games: 12, installs: 5, wins: 6, from: 7 });
  pool.spread(game, { deck: L2p, tag: 'L2p', games: 12, installs: 5, wins: 6, from: 12 });
};
/** The lists the card rows of R count, by hand: L2p in 7 days, all three in 30 days and the patch. */
const countedR = w => (w.window === '7d' ? keysOf(L2p) : new Set([L1.key, keyOfCode(L4), keyOfCode(L2p)]));

test('M2, R: a list counts in 7 days only while its games of 30 days beyond them stand apart: no card of 7 days is one list\'s games', () => {
  // L1 passes in every window, and its archetype has no other games; but its 30 days beyond its 7 are installation 6's 3
  // games. Round 2 counted it in 7 days: A of 7 days was L1's 50 games, and L1's list of 30 days (constructed-decks) or
  // its archetype of 30 days (the stand-in) minus A were installation 6's 3 games and 3 wins. The cards view's own pair
  // passed: A of 30 days holds L4 too.
  const kit = archKit();
  const pool = auditPool(kit);
  sceneR(pool);
  assert.deepEqual(kit.refresh().failed, []);
  const at = window => kit.answer('constructed-cards', { ...DH[0], window }).data;
  const row = (data, dbf) => data.rows.find(r => r.dbf === dbf);
  // 7 days: L2p alone, 12 games of 12-16, 6 won: the stand-in's archetype "none" of 7 days, which it hides with the
  // archetype. One set of records, one fate (A6 round 4): the class lists no card in 7 days (round 3 listed L2p's).
  assert.deepEqual(at('7d'), HIDDEN_CLASS);
  // 30 days: L1 (53 games, 28 won), L4 (12, 6 won) and L2p (12, 6 won); A is L1 and L4, Y is L1.
  const month = at('30d');
  assert.deepEqual([month.games, month.installs], [77, 16]);
  assert.deepEqual([row(month, A).decks, row(month, A).deckWinrate], [rateByHand(65, 77), rateByHand(34, 65)]);
  assert.deepEqual([row(month, Y).decks, row(month, Y).deckWinrate], [rateByHand(53, 77), rateByHand(28, 53)]);
  // constructed-decks lists L1 in 30 days and hides it in 7 (its 30 days beyond its 7 are installation 6's).
  assert.deepEqual(kit.answer('constructed-decks', { ...DH[0], window: '30d' }).data.rows.map(r => [r.key, r.games]), [[L1.key, 53]]);
  assert.deepEqual(kit.answer('constructed-decks', { ...DH[0], window: '7d' }).data.rows, []);
  const groups = [...publishedC3(kit, DH, countedR), ...publishedArchetypes(kit, WILD, archOfTag, { classes: false })];
  assert.deepEqual(disclosures(pool.records, checkCounts(pool.records, groups), { label }), []);
});

/** The audit of a scene of M2 with every group of the C3 views and of the stand-in, its class rows and slices too. */
function auditAll(scene, counted) {
  const kit = archKit();
  const pool = auditPool(kit);
  scene(pool);
  kit.refresh();
  const groups = [...publishedC3(kit, DH, counted), ...publishedArchetypes(kit, WILD, archOfTag)];
  const found = disclosures(pool.records, checkCounts(pool.records, groups), { label });
  kit.close();
  return found;
}

test('M2, the rest, P2: the archetype of 30 days minus the class of 7 days plus the counted lists of 7 days gives nothing', () => {
  // The counted lists of 7 days are L3's games of today: the stand-in's archetype "none" of 7 days, which it hides with
  // the archetype. Round 3 published them, and the three groups gave installation 6's 3 games; now they share the
  // archetype's fate (A6 round 4), and nothing else gives anything.
  assert.deepEqual(auditAll(sceneP2, keysOf(L3)), []);
});

test('M2, the rest, R: card rows of the patch minus the slice of 7 days', {
  todo: 'docs/analytics-records.md, Known limits: a combination of four groups across views and windows',
}, () => {
  // The three groups of P2 give nothing here either: the counted lists of 7 days (L2p's games of today) go with the
  // archetype "none" of 7 days. But L2p is the counted lists of the patch minus the card A (L1 and L4), and all its games
  // are of today: so the slice of 7 days minus them is L1's games of today, and the list L1 of the patch (or the card
  // Y, in L1 alone) minus those is installation 6's 3 games. Four groups of three views and two windows; no pair, line or
  // table of the nesting check holds the rest. With noise the four counts read installation 6's games only roughly.
  assert.deepEqual(auditAll(sceneR, countedR), []);
});

test('A6 round 6: the cards view alone publishes scene R, where a list counted in 30 days is not counted in 7 days; the corner under 0 hides 7 days', () => {
  // L1 counts in 30 days (53 games) and not in 7 days, where it has 50 games: its 30 days beyond them are installation
  // 6's 3. The table of the counted lists of 7 days (L2p, 12), of 30 days (77), and the class's games of 7 days (62) and
  // 30 days (77) has the corner 77 − 77 − 62 + 12 = −50: the tables read q − pa − pb + g as the records of q in neither
  // pa nor pb, which holds only when g is pa ∩ pb. The counted lists of a cell are chosen in it, so g is less. On A6
  // round 4 the check refused the whole view for it (nesting_outside); since round 6 a corner under 0 hides g, the
  // counted lists of 7 days, and the class lists no card there. 30 days and the patch are L1, L4 and L2p.
  const kit = archKit([view]);
  const pool = auditPool(kit);
  sceneR(pool);
  assert.deepEqual(kit.refresh().failed, []);
  assert.deepEqual(kit.logs, []);
  const at = window => kit.answer('constructed-cards', { ...DH[0], window }).data;
  assert.deepEqual(at('7d'), HIDDEN_CLASS);
  for (const window of ['30d', 'patch']) assert.deepEqual([at(window).games, at(window).installs], [77, 16], window);
  assert.deepEqual(disclosures(pool.records, checkCounts(pool.records, publishedC3(kit, DH, countedR)), { label }), []);
});

// A6 round 4 (handover-A6, section 14): a share stands on the groups of its num and den, and the noise on published counts.
test('A6 round 4: a card played in the games of fewer than 5 installations has no share played: its count would be theirs', () => {
  // L1, installations 1-5, six games each, every one listing its plays; installation 1 played a deck copy of A in three.
  // A's other games that list their plays are 27 of the 5 installations, so the check keeps the group of the three;
  // round 3 published its count as the share's num (3 of 30): installation 1's games.
  const kit = kitOf();
  const pool = auditPool(kit);
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 6; k++) pool.add(i, game({ deck: L1.code, tag: 'L1', res: k % 2 ? 'L' : 'W', plays: i === 1 && k < 3 ? [[2, cardIdOf(A), 1, 0]] : [] }));
  }
  kit.refresh();
  const row = kit.answer('constructed-cards', QUERY).data.rows.find(r => r.dbf === A);
  assert.deepEqual([row.decks, row.played, row.playedWinrate], [rateByHand(30, 30), null, null]);
  assert.deepEqual(disclosures(pool.records, checkCounts(pool.records, publishedC3(kit, DH, new Set([L1.key]))), { label }), []);
});

/** L1, installations 1-5, 12 games each, half won, A played in 8 of them; L2, installations 6-10, 6 games each, lost. */
function sceneNoise(kit) {
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 12; k++) kit.add(i, game({ deck: L1.code, res: k % 2 ? 'L' : 'W', plays: k < 8 ? [[2, cardIdOf(A), 1, 0]] : [] }));
  }
  for (let i = 6; i <= 10; i++) for (let k = 0; k < 6; k++) kit.add(i, game({ deck: L2.code, res: 'L', plays: [] }));
}

test('A6 round 4: under noise the shares of a card count its own groups, as constructed-decks counts the same records', () => {
  // A is in L1 alone: its games are the list's of constructed-decks, the same records, so the same published count. The
  // games A was played in are all won or lost: the share played and the win rate when played count the same records
  // too. A num counted as games of the slice took the slice's shift, a second reading of those records (round 3).
  const build = key => {
    const kit = recordsKit({ views: [decksView, view], derivers: [deckProducer], patches: PATCHES, noise: key });
    sceneNoise(kit);
    kit.refresh();
    return kit;
  };
  for (let k = 1; k <= 8; k++) {
    const kit = build(`${k}`.repeat(64));
    const list = kit.answer('constructed-decks', QUERY).data.rows.find(r => r.key === L1.key);
    const a = kit.answer('constructed-cards', QUERY).data.rows.find(r => r.dbf === A);
    assert.deepEqual([a.decks.num, a.played.num], [list.games, a.playedWinrate.den], `key ${k}`);
    kit.close();
  }
  // The rest moves too, the slice's installations as well since A6 round 5: only the card ids and the share of a card in
  // every list (its games are the slice's, so num and den are one count) stay. The rows are compared by card, not by
  // place: they are sorted by published counts (handover-A6, section 16).
  assert.deepEqual(steadyNumbers(build, kit => [byCard(kit.answer('constructed-cards', QUERY).data)]),
    ['*.rows.*.dbf', '*.rows.*.decks.high', '*.rows.*.decks.value']);
});

/** The rows of an answer by their card. */
const byCard = data => ({ ...data, rows: Object.fromEntries(data.rows.map(r => [r.dbf, r])) });

// A6 round 5 (handover-A6, section 16): the groups of the card rows, made after the pass, carry their records' hash
// (review m9).
test('A6 round 5, review m9: cards of two lists of the same games per installation count their own lists\' games', () => {
  // Installations 1-5 play 12 games of L1 and 12 of L2 each, half won, A (L1 alone) or B (L2 alone) played in the first
  // 8: A's and B's groups have the same counts per installation. Without the records' hash the check took them for the
  // same records and both for the first such group it met, list L1 of constructed-decks: B counted L1's games and its
  // share played A's.
  const build = key => {
    const kit = recordsKit({ views: [decksView, view], derivers: [deckProducer], patches: PATCHES, noise: key });
    for (let i = 1; i <= 5; i++) {
      for (const [list, card] of [[L1, A], [L2, B]]) {
        for (let k = 0; k < 12; k++) kit.add(i, game({ deck: list.code, res: k % 2 ? 'L' : 'W', plays: k < 8 ? [[2, cardIdOf(card), 1, 0]] : [] }));
      }
    }
    kit.refresh();
    return kit;
  };
  const seen = [];
  for (let k = 1; k <= 8; k++) {
    const kit = build(`${k}`.repeat(64));
    const lists = kit.answer('constructed-decks', QUERY).data.rows;
    const games = code => lists.find(r => r.key === code.key).games;
    const { rows } = byCard(kit.answer('constructed-cards', QUERY).data);
    assert.deepEqual([rows[A].decks.num, rows[B].decks.num], [games(L1), games(L2)], `key ${k}`);
    seen.push([games(L1), games(L2), rows[A].played.num, rows[B].played.num]);
    kit.close();
  }
  // Both lists, and A's and B's games played, are told apart: their counts differ under some keys.
  assert.ok(seen.some(([l1, l2]) => l1 !== l2) && seen.some(([, , a, b]) => a !== b), JSON.stringify(seen));
});

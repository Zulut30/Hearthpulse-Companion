// TASK-2026-11-26-pro-collection C3 (AC14): view constructed-cards - the cards of a class from game records. Every
// expectation is worked out by hand in the test. The answer of the scene is the golden file
// golden/constructed-cards.json, which OwnCardsTests reads through the client (regenerate it with HP_REGEN_GOLDEN=1
// after a deliberate change, then check the diff by hand).
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import test from 'node:test';
import * as deckProducer from '../node/records/derive/deck.mjs';
import { encodeDeck } from '../node/records/derive/deck.mjs';
import { cardIdOf } from '../node/records/derive/archetypes.mjs';
import { REBUILD_AFTER_DELETION } from '../node/records/index.mjs';
import { checkView } from '../node/records/loader.mjs';
import * as view from '../node/records/views/constructed-cards.mjs';
import { NOW, TODAY, install, ranked, recordsKit } from './records-kit.mjs';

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
  assert.deepEqual(checked.nesting, { card: 'overlap', played: 'split' });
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
  // B: L2's 20 games, 5 won and a tie; never played.
  assert.deepEqual(row(B), { card: cardIdOf(B), dbf: B, decks: rateByHand(20, 50), deckWinrate: rateByHand(5, 19),
    played: rateByHand(0, 20), playedWinrate: null, quality: 'small_sample' });
  const other = row(SHARED.find(dbf => dbf !== X));
  assert.deepEqual([other.decks, other.deckWinrate, other.played, other.playedWinrate], [rateByHand(50, 50), rateByHand(23, 49), rateByHand(0, 49), null]);

  // A card in every game has the interval 0.929-1 (half-width under 5 points): rankable, so first, by dbf among equals.
  assert.equal(row(X).decks.rankable, true);
  assert.deepEqual(a.data.rows.map(r => r.dbf), [...[...SHARED].sort((p, q) => p - q), A, B]);
});

test('the games of the class hold the card rows: a card in every list is hidden while the games without a list are one installation\'s', () => {
  const kit = kitOf();
  scene(kit);
  for (let k = 0; k < 3; k++) kit.add(12, game({ res: 'W' }));
  kit.refresh();
  const hidden = kit.answer('constructed-cards', QUERY).data;
  assert.deepEqual([hidden.games, hidden.installs], [50, 11], 'the slice counts the games with a list');
  assert.deepEqual(hidden.rows.map(r => r.dbf), [A, B], 'every card of both lists minus the class is 3 games of installation 12');

  const shown = kitOf();
  scene(shown);
  for (let i = 12; i <= 16; i++) for (let k = 0; k < 2; k++) shown.add(i, game({ res: 'W' }));
  shown.refresh();
  assert.equal(shown.answer('constructed-cards', QUERY).data.rows.length, 19, 'ten games of five installations without a list');
});

test('the win rate when played is hidden when the games the card was not played in are one installation\'s; the share played stays', () => {
  const kit = kitOf();
  // L1, installations 1-5, ten games each, half won; X played in every game but the last two of installation 1.
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 10; k++) {
      kit.add(i, game({ deck: L1.code, res: k % 2 ? 'L' : 'W', plays: i === 1 && k >= 8 ? [] : [[2, cardIdOf(X), 1, 0]] }));
    }
  }
  kit.refresh();
  const x = kit.answer('constructed-cards', QUERY).data.rows.find(r => r.dbf === X);
  assert.deepEqual(x.played, rateByHand(48, 50));
  assert.equal(x.playedWinrate, null, 'its 24 wins of 48 against the row\'s 25 of 50 would give installation 1\'s two games');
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
  for (let i = 21; i <= 26; i++) kit.add(i, game({ cls: 'MAGE', deck: L1.code }));
  kit.refresh();
  const none = { games: null, installs: null, quality: 'small_sample', rows: [] };
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, cls: 'MAGE' }).data, none, 'six Mage games, none with a Mage list');
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, cls: 'PRIEST' }).data, none);
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, fmt: 'standard' }).data, none);
  assert.equal(kit.answer('constructed-cards', QUERY).data.games, 50);
  assert.deepEqual(kit.answer('constructed-cards', { ...QUERY, rank: 'all' }).data, kit.answer('constructed-cards', QUERY).data);
});

test('a forget withdraws the view; the pass 10 minutes on counts without the installation', async () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  await kit.forget(7);
  assert.equal(kit.answer('constructed-cards', QUERY).reason, 'rebuilding');
  kit.advance(REBUILD_AFTER_DELETION);
  assert.equal(kit.refresh().built, true);
  const after = kit.answer('constructed-cards', QUERY).data;
  assert.deepEqual([after.games, after.installs], [46, 10]);
  // B is in L2 alone, now 16 games of four installations: not listed.
  assert.equal(after.rows.some(r => r.dbf === B), false);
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

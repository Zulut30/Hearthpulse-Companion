// The mulligan guide per card, view constructed-mulligan (TASK-2026-11-26-pro-collection C1, AC12; metric mulligan.card,
// rules mull-card-1). Thirty Ranked Standard MAGE games of six installations in five rounds; every number is worked out
// by hand in the comments. The answers are golden/constructed-mulligan.json, which the .NET test OwnMulliganTests reads
// back through the app's client. After a change of the view or of these games, remake it:
//   HP_REGEN_MULLIGAN=1 node --test server/pool/test/view-constructed-mulligan.test.mjs
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import test from 'node:test';
import * as deck from '../node/records/derive/deck.mjs';
import { REBUILD_AFTER_DELETION } from '../node/records/index.mjs';
import * as view from '../node/records/views/constructed-mulligan.mjs';
import { TODAY, install, ranked, recordsKit } from './records-kit.mjs';

const GOLDEN = new URL('./golden/constructed-mulligan.json', import.meta.url);
const KEY = 'constructed-mulligan';
const X = 'Spell Mage';
const DX = deck.encodeDeck(new Map(Array.from({ length: 15 }, (_, i) => [40001 + i, 2])), 'MAGE', 'standard');
const DY = deck.encodeDeck(new Map(Array.from({ length: 15 }, (_, i) => [50001 + i, 2])), 'MAGE', 'standard');
/** The archetype deriver of these tests: deck DX is archetype X, any other deck none. */
const archetypes = { name: 'archetypes', order: 20, version: 'arch-test', derive: rec => { rec.d.arch = rec.body.deck === DX ? X : null; } };
const HIDDEN = { games: null, installs: null, quality: 'small_sample', base: null, suppressed: null, cards: [] };

const kitOf = () => recordsKit({ views: [view], derivers: [deck, archetypes] });

/** The Wilson score interval worked out by hand, apart from the code under test (z = 1.96). */
function wilsonByHand(k, n) {
  const z = 1.96;
  const p = k / n;
  const denominator = 1 + (z * z) / n;
  const centre = p + (z * z) / (2 * n);
  const spread = z * Math.sqrt((p * (1 - p)) / n + (z * z) / (4 * n * n));
  return [(centre - spread) / denominator, (centre + spread) / denominator];
}
/** Mean ± 1.96·s/√n by hand. */
function meanByHand(values) {
  const n = values.length;
  const m = values.reduce((a, b) => a + b, 0) / n;
  const s = Math.sqrt(values.reduce((a, b) => a + (b - m) ** 2, 0) / (n - 1));
  return [m - (1.96 * s) / Math.sqrt(n), m + (1.96 * s) / Math.sqrt(n)];
}
const near = (got, [low, high]) => assert.ok(Math.abs(got.low - low) < 0.001 && Math.abs(got.high - high) < 0.001, JSON.stringify(got));
const rate = (num, den, value, low, high) => ({ num, den, value, low, high, rankable: false });
const mean = (n, m, low, high) => ({ n, mean: m, low, high, rankable: false });
const times = (k, ...values) => Array.from({ length: k }, () => values).flat();

/**
 * The thirty games: round r (0..4) of install n (1..6). A round's mulligan, draws and plays are the same for every
 * installation; `res` gives each installation's result. Rounds 0, 2 and 4 go first, 1 and 3 on the coin; rounds 0 and
 * 1 play deck DX (archetype X), the rest DY. Round 4 of install 5 is a tie.
 *
 * Cards: A (both decks), S (drawn on turn 1 of every game), X1 (only DX), Y1 (only DY), E (in DY; generated, created
 * = 1, in DX games), G (generated in every game it shows), R (drawn by installs 1-4 only), Q1-Q5 (the rest of the hand).
 */
const ROUNDS = [
  // A: 2 offered, 1 kept, in the opening hand; copies come at 0 and 2, played at 3 and 5: held 3 and 3; first play 3.
  {
    first: true, deck: DX, res: 'WWWLLW', mull: { o: ['CARD_A', 'CARD_A', 'CARD_X1'], k: ['CARD_A', 'CARD_X1'], r: ['CARD_A'], n: ['CARD_Q1'] },
    draws: [[1, 'CARD_S', 0], [2, 'CARD_A', 0], [3, 'CARD_G', 1], [3, 'CARD_E', 1]],
    plays: [[2, 'CARD_X1', 2, 0], [3, 'CARD_A', 3, 0], [4, 'CARD_E', 4, 1], [5, 'CARD_A', 3, 0], [5, 'CARD_G', 1, 1]],
  },
  // A: 1 offered and replaced, a copy received in its place (opening hand, turn 0) and one drawn at 3; not played.
  {
    first: false, deck: DX, res: 'WLLWLL', mull: { o: ['CARD_A', 'CARD_Q2', 'CARD_Q3', 'CARD_X1'], k: ['CARD_Q2'], r: ['CARD_A', 'CARD_Q3', 'CARD_X1'], n: ['CARD_A', 'CARD_Q4', 'CARD_Q5'] },
    draws: [[1, 'CARD_S', 0], [2, 'CARD_X1', 0], [3, 'CARD_A', 0]],
    plays: [[3, 'CARD_X1', 3, 0]],
  },
  // A: not offered; copies come at 2 and 3, one played at 4: first in, first out, held 4 - 2 = 2; first play 4.
  {
    first: true, deck: DY, res: 'WWLWWL', mull: { o: ['CARD_Y1', 'CARD_Q1', 'CARD_Q2'], k: ['CARD_Y1', 'CARD_Q1', 'CARD_Q2'], r: [], n: [] },
    draws: [[1, 'CARD_S', 0], [2, 'CARD_A', 0], [3, 'CARD_A', 0], [4, 'CARD_E', 0]],
    plays: [[2, 'CARD_Y1', 2, 0], [4, 'CARD_A', 3, 0], [4, 'CARD_E', 4, 0]],
    extra: n => (n <= 4 ? [[5, 'CARD_R', 0]] : []),
  },
  // A: 2 offered, both kept (turn 0, 0); played at 2, 6 and 7: held 2 and 6, the third play has no arrival; first play 2.
  {
    first: false, deck: DY, res: 'LWLWLL', mull: { o: ['CARD_A', 'CARD_A', 'CARD_Y1', 'CARD_Q3'], k: ['CARD_A', 'CARD_A'], r: ['CARD_Y1', 'CARD_Q3'], n: ['CARD_Q4', 'CARD_Q5'] },
    draws: [[1, 'CARD_S', 0]],
    plays: [[2, 'CARD_A', 2, 0], [6, 'CARD_A', 3, 0], [7, 'CARD_A', 3, 0]],
  },
  // A: not offered; drawn at 3, not played.
  {
    first: true, deck: DY, res: 'WLWLTW', mull: { o: ['CARD_Q1', 'CARD_Q2', 'CARD_Q3'], k: ['CARD_Q1'], r: ['CARD_Q2', 'CARD_Q3'], n: ['CARD_Q4', 'CARD_Q5'] },
    draws: [[1, 'CARD_S', 0], [3, 'CARD_A', 0]],
    plays: [[2, 'CARD_Q1', 2, 0]],
  },
];

function addGames(kit) {
  ROUNDS.forEach(round => {
    for (let n = 1; n <= 6; n++) {
      kit.add(n, ranked({ cls: 'MAGE', rank: 'gold', first: round.first, deck: round.deck, res: round.res[n - 1], mull: round.mull,
        draws: [...round.draws, ...(round.extra?.(n) ?? [])], plays: round.plays }));
    }
  });
}

/** The kit with the thirty games, built. */
function built() {
  const kit = kitOf();
  addGames(kit);
  assert.equal(kit.refresh().built, true);
  return kit;
}

const card = (data, id) => data.cards.find(c => c.card === id);

// Results by round (W/L/T): 4/2, 2/4, 4/2, 2/4, 3/2/1. Over the class: 30 games, 29 of them won or lost, 15 won.
test('AC12: card A of the class slice - kept, the three win rates, turns held, turn played and the deltas, by hand', () => {
  const kit = built();
  const a = kit.answer(KEY, { cls: 'MAGE' });
  assert.equal(a.available, true);
  const data = a.data;
  assert.deepEqual([data.games, data.installs, data.quality], [30, 6, 'ok']);
  // base: 15 of the 29 games won or lost; the tie counts in games only.
  assert.deepEqual(data.base, rate(15, 29, 0.517, 0.344, 0.686));
  near(data.base, wilsonByHand(15, 29));

  const A = card(data, 'CARD_A');
  assert.equal(A.installs, 6);
  // kept, copies one by one: offered 2 + 1 + 2 a game in rounds 0, 1, 3 (x6) = 30, kept 1 + 0 + 2 (x6) = 18.
  assert.deepEqual(A.kept, rate(18, 30, 0.6, 0.423, 0.754));
  near(A.kept, wilsonByHand(18, 30));
  // opening: in the hand after the mulligan in rounds 0 (kept), 1 (received), 3 (kept) = 18 games, won 4 + 2 + 2 = 8.
  assert.deepEqual(A.opening, rate(8, 18, 0.444, 0.246, 0.663));
  // drawn: a deck copy came into the hand in every game, the opening hand included: 29, won 15.
  assert.deepEqual(A.drawn, rate(15, 29, 0.517, 0.344, 0.686));
  // played: rounds 0, 2, 3 = 18 games, won 4 + 4 + 2 = 10.
  assert.deepEqual(A.played, rate(10, 18, 0.556, 0.337, 0.754));
  near(A.played, wilsonByHand(10, 18));
  // turnsHeld, played copies first in, first out: round 0: 3, 3; round 2: 2; round 3: 2, 6 (the third play has no
  // arrival) - each x6: 30 copies, mean 96 / 30 = 3.2.
  const held = [...times(6, 3, 3), ...times(6, 2), ...times(6, 2, 6)];
  assert.equal(held.length, 30);
  assert.deepEqual(A.turnsHeld, mean(30, 3.2, 2.665, 3.735));
  near(A.turnsHeld, meanByHand(held));
  // turnPlayed, the first play of each game: 3, 4, 2 (x6): 54 / 18 = 3.
  assert.deepEqual(A.turnPlayed, mean(18, 3, 2.612, 3.388));
  near(A.turnPlayed, meanByHand([...times(6, 3), ...times(6, 4), ...times(6, 2)]));
  // delta = value - base.value: 0.444 - 0.517, 0.517 - 0.517, 0.556 - 0.517.
  assert.deepEqual(A.delta, { opening: -0.073, drawn: 0, played: 0.039 });
  assert.equal(A.quality, 'ok');

  // Created cards are never deck copies: E counts only in round 2 (DY, created = 0), not in round 0 (created = 1).
  const E = card(data, 'CARD_E');
  assert.deepEqual([E.drawn, E.played], [rate(4, 6, null, null, null), rate(4, 6, null, null, null)]);
  assert.deepEqual([E.kept, E.opening, E.turnsHeld, E.turnPlayed], [null, null, mean(6, null, null, null), mean(6, null, null, null)]);
  assert.equal(E.quality, 'small_sample');
  // G is created wherever it shows: no row at all.
  assert.equal(card(data, 'CARD_G'), undefined);
  // S came into the hand in every game and was never offered or played.
  assert.deepEqual([card(data, 'CARD_S').drawn, card(data, 'CARD_S').kept, card(data, 'CARD_S').played], [rate(15, 29, 0.517, 0.344, 0.686), null, null]);
  // Nothing can be ranked at 29 games: by the row's games (A, S 29; Q1-Q5 17; X1, Y1 12; E 6), then by card.
  assert.deepEqual(data.cards.map(c => c.card), ['CARD_A', 'CARD_S', 'CARD_Q1', 'CARD_Q2', 'CARD_Q3', 'CARD_Q4', 'CARD_Q5', 'CARD_X1', 'CARD_Y1', 'CARD_E']);
  assert.equal(JSON.stringify(a).includes(install(1)), false, 'no install id in the answer');
});

test('AC12: the archetype slice holds only the games of X, a card of X only is the same in both slices', () => {
  const kit = built();
  const x = kit.answer(KEY, { cls: 'MAGE', arch: X }).data;
  // Rounds 0 and 1: 12 games of 6 installations, 6 won.
  assert.deepEqual([x.games, x.installs, x.quality, x.suppressed], [12, 6, 'ok', 0]);
  assert.deepEqual(x.base, rate(6, 12, 0.5, 0.254, 0.746));
  // Y1, E and R never came into the hand of an X game.
  assert.deepEqual(x.cards.map(c => c.card).sort(), ['CARD_A', 'CARD_Q1', 'CARD_Q2', 'CARD_Q3', 'CARD_Q4', 'CARD_Q5', 'CARD_S', 'CARD_X1']);

  // X1 is only in DX: kept 1 of 1 in round 0, 0 of 1 in round 1; drawn and played in both; held 2 and 1, first play
  // 2 and 3. The same numbers in the class's slice; the deltas differ by base (0.5 against 0.517).
  const inX = card(x, 'CARD_X1');
  const inClass = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_X1');
  assert.deepEqual(inX.kept, rate(6, 12, 0.5, 0.254, 0.746));
  assert.deepEqual([inX.drawn, inX.played], [rate(6, 12, 0.5, 0.254, 0.746), rate(6, 12, 0.5, 0.254, 0.746)]);
  assert.deepEqual(inX.turnsHeld, mean(12, 1.5, 1.205, 1.795));
  near(inX.turnsHeld, meanByHand([...times(6, 2), ...times(6, 1)]));
  assert.deepEqual(inX.turnPlayed, mean(12, 2.5, 2.205, 2.795));
  for (const number of ['kept', 'drawn', 'played', 'turnsHeld', 'turnPlayed']) assert.deepEqual(inClass[number], inX[number], number);
  assert.deepEqual(inX.delta, { opening: null, drawn: 0, played: 0 });
  assert.deepEqual(inClass.delta, { opening: null, drawn: -0.017, played: -0.017 });
  // A's draws of X games: rounds 0 and 1, 12 games, 6 won.
  assert.deepEqual(card(x, 'CARD_A').drawn, rate(6, 12, 0.5, 0.254, 0.746));
});

test('AC12: going first and on the coin are slices of their own', () => {
  const kit = built();
  const first = kit.answer(KEY, { cls: 'MAGE', coin: 'first' }).data;
  const coin = kit.answer(KEY, { cls: 'MAGE', coin: 'coin' }).data;
  // First: rounds 0, 2, 4 = 18 games (the tie among them), won 4 + 4 + 3 = 11 of 17. Coin: rounds 1, 3 = 12, won 4.
  assert.deepEqual([first.games, first.installs, first.base], [18, 6, rate(11, 17, 0.647, 0.413, 0.827)]);
  assert.deepEqual([coin.games, coin.installs, coin.base], [12, 6, rate(4, 12, 0.333, 0.138, 0.609)]);
  // A kept: going first 1 of 2 in round 0 (x6); on the coin 0 of 1 and 2 of 2 in rounds 1 and 3 (x6).
  assert.deepEqual(card(first, 'CARD_A').kept, rate(6, 12, 0.5, 0.254, 0.746));
  assert.deepEqual(card(coin, 'CARD_A').kept, rate(12, 18, 0.667, 0.437, 0.837));
  // S, drawn in every game: the slice's own games.
  assert.deepEqual(card(first, 'CARD_S').drawn, rate(11, 17, 0.647, 0.413, 0.827));
  assert.deepEqual(card(coin, 'CARD_S').drawn, rate(4, 12, 0.333, 0.138, 0.609));
  // Nesting, `any` holding both: a card's row going first goes when its other games, on the coin, are under 10 (Q2, X1,
  // Y1: 6), and on the coin when those going first are (Q3, Q4, Q5: 5; X1, Y1: 6). R has 4 installations. The rows
  // left, by their games: first A, Q1, S 17, E 6, Q3-Q5 5; coin A, S 12, Q2 6.
  assert.deepEqual(first.cards.map(c => c.card), ['CARD_A', 'CARD_Q1', 'CARD_S', 'CARD_E', 'CARD_Q3', 'CARD_Q4', 'CARD_Q5']);
  assert.deepEqual(coin.cards.map(c => c.card), ['CARD_A', 'CARD_S', 'CARD_Q2']);
  assert.deepEqual([first.suppressed, coin.suppressed], [4, 5]);
});

test('AC12: under the thresholds a number is null - counts without a value, hidden by nesting, a row of 4 installations, a slice nobody played', () => {
  const kit = built();
  const all = kit.answer(KEY, { cls: 'MAGE' }).data;
  // R came into the hands of installations 1-4 only: not a row, counted in suppressed.
  assert.equal(card(all, 'CARD_R'), undefined);
  assert.equal(all.suppressed, 1);
  // Under 10 games a number keeps its counts without a value: X1 in the opening hand in round 0 only (6 games, 4 won).
  assert.deepEqual(card(all, 'CARD_X1').opening, rate(4, 6, null, null, null));

  // Nesting: X's games with A in the opening hand (rounds 0, 1) minus the class's (rounds 0, 1, 3) would be round 3's
  // 6 games; A played in X games (round 0) leaves X's other 6 games. Both are hidden, A's draws in X stay.
  const x = kit.answer(KEY, { cls: 'MAGE', arch: X }).data;
  assert.deepEqual([card(x, 'CARD_A').opening, card(x, 'CARD_A').played, card(x, 'CARD_A').turnPlayed], [null, null, null]);
  assert.notEqual(card(x, 'CARD_A').drawn, null);
  // X going first (round 0) is X minus its 6 games on the coin: hidden whole, answered as a slice nobody played.
  assert.deepEqual(kit.answer(KEY, { cls: 'MAGE', arch: X, coin: 'first' }).data, HIDDEN);
  // Nobody played silver, another class, Wild or another archetype.
  for (const q of [{ rank: 'silver' }, { cls: 'PRIEST' }, { fmt: 'wild' }, { arch: 'Big Spell Mage' }]) {
    assert.deepEqual(kit.answer(KEY, { cls: 'MAGE', ...q }).data, HIDDEN, JSON.stringify(q));
  }
});

const GOLDEN_QUERIES = [
  { cls: 'MAGE' },
  { cls: 'MAGE', coin: 'first' },
  { cls: 'MAGE', coin: 'coin' },
  { cls: 'MAGE', arch: X },
  { cls: 'MAGE', arch: X, coin: 'first' },
];

test('AC12: the answers are golden/constructed-mulligan.json, which the app reads back (OwnMulliganTests)', () => {
  const kit = built();
  const answers = GOLDEN_QUERIES.map(query => ({ query, answer: kit.answer(KEY, query) }));
  const golden = { v: 1, view: KEY, rules: view.rules, about: 'view-constructed-mulligan.test.mjs: thirty Ranked Standard MAGE games of six installations', answers };
  if (process.env.HP_REGEN_MULLIGAN === '1') writeFileSync(GOLDEN, JSON.stringify(golden, null, 2) + '\n');
  assert.deepEqual(JSON.parse(readFileSync(GOLDEN, 'utf8')), golden, 'remake the golden file (HP_REGEN_MULLIGAN=1) after a change');
});

test('draws and plays count only with a deck code the deck deriver reads; a game keeps at most what it offered; other games are no units', () => {
  const kit = kitOf();
  for (let n = 1; n <= 5; n++) {
    const game = { cls: 'MAGE', mull: { o: ['CARD_A'], k: ['CARD_A'] }, draws: [[2, 'CARD_A', 0]], plays: [[3, 'CARD_A', 2, 0]] };
    // Two won games with DY and two lost without a code; one of these keeps two copies of the one offered.
    kit.add(n, ranked({ ...game, deck: DY }), ranked({ ...game, deck: DY }),
      ranked({ ...game, res: 'L' }), ranked({ ...game, res: 'L', mull: { o: ['CARD_A'], k: ['CARD_A', 'CARD_A'] } }));
    // Not units of the view: Classic, no class, no mulligan, an offer list that is empty.
    kit.add(n, ranked({ ...game, fmt: 'classic', deck: DY }), ranked({ ...game, cls: undefined, deck: DY }),
      ranked({ ...game, mull: undefined, deck: DY }), ranked({ ...game, mull: { o: [], k: ['CARD_A'] }, deck: DY }));
  }
  assert.equal(kit.refresh().built, true);
  const data = kit.answer(KEY, { cls: 'MAGE' }).data;
  assert.deepEqual([data.games, data.installs, data.base], [20, 5, rate(10, 20, 0.5, 0.299, 0.701)]);
  const A = card(data, 'CARD_A');
  // Every game offered and kept one copy, with a code or without: 20 of 20, never 25 of 20.
  assert.deepEqual(A.kept, rate(20, 20, 1, 0.839, 1));
  assert.deepEqual(A.opening, rate(10, 20, 0.5, 0.299, 0.701));
  // Only the ten games with a code: drawn (the kept copy and the draw), played, held 3 - 0 = 3, first play 3.
  assert.deepEqual([A.drawn, A.played], [rate(10, 10, 1, 0.722, 1), rate(10, 10, 1, 0.722, 1)]);
  assert.deepEqual([A.turnsHeld, A.turnPlayed], [mean(10, 3, 3, 3), mean(10, 3, 3, 3)]);
  assert.deepEqual(A.delta, { opening: 0, drawn: 0.5, played: 0.5 });
  assert.deepEqual(kit.answer(KEY, { cls: 'MAGE', fmt: 'wild' }).data, HIDDEN);
});

test('nesting inside a slice: a win rate whose games are nearly the slice\'s is hidden, the card and its other numbers stay', () => {
  const kit = kitOf();
  // 20 games of 5 installations, all with D in the opening hand; D came into the hand in 15 of them (a code), the other
  // 5 have no code. base - drawn would be those 5 games: drawn is hidden; opening is the slice's games exactly: shown.
  for (let n = 1; n <= 5; n++) {
    const game = { cls: 'MAGE', mull: { o: ['CARD_D'], k: ['CARD_D'] } };
    kit.add(n, ranked({ ...game, deck: DY }), ranked({ ...game, deck: DY, res: 'L' }), ranked({ ...game, deck: DY }), ranked({ ...game, res: 'L' }));
  }
  assert.equal(kit.refresh().built, true);
  const D = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_D');
  assert.equal(D.drawn, null);
  assert.deepEqual(D.opening, rate(10, 20, 0.5, 0.299, 0.701));
  assert.deepEqual(D.kept, rate(20, 20, 1, 0.839, 1));
  assert.equal(D.installs, 5);
});

test('the query: a class is required, an archetype within it; anything else of another shape is invalid_query', () => {
  const kit = built();
  for (const q of [{}, { arch: X }, { cls: 'mage' }, { cls: 'MAGE', arch: 'Spell|Mage' }, { cls: 'MAGE', arch: 'S' },
    { cls: 'MAGE', fmt: 'classic' }, { cls: 'MAGE', coin: 'heads' }, { cls: 'MAGE', rank: 'top' }, { cls: 'MAGE', opponent: 'PRIEST' }]) {
    const a = kit.request(KEY, q);
    assert.deepEqual([a.status, a.body.error], [400, 'invalid_query'], JSON.stringify(q));
  }
  // The defaults: Standard, every rank, any coin.
  assert.deepEqual(kit.answer(KEY, { cls: 'MAGE' }).data, kit.answer(KEY, { cls: 'MAGE', fmt: 'standard', rank: 'all', coin: 'any' }).data);
  // Every game is gold: the gold slice is the class's slice (their difference is empty).
  assert.deepEqual(kit.answer(KEY, { cls: 'MAGE', rank: 'gold' }).data, kit.answer(KEY, { cls: 'MAGE' }).data);
  assert.equal(kit.answer(KEY, { cls: 'MAGE' }).period.fromDay, TODAY - 29);
});

test('a forget withdraws the guide; the next pass counts without that installation', () => {
  const kit = built();
  kit.forget(6);
  assert.equal(kit.answer(KEY, { cls: 'MAGE' }).reason, 'rebuilding');
  kit.advance(REBUILD_AFTER_DELETION);
  assert.equal(kit.refresh().built, true);
  const data = kit.answer(KEY, { cls: 'MAGE' }).data;
  // Install 6 won rounds 0 and 4 and lost 1, 2, 3: 25 games left, the tie among them; 15 - 2 won of 29 - 5 decided.
  assert.deepEqual([data.games, data.installs, data.base.num, data.base.den], [25, 5, 13, 24]);
});

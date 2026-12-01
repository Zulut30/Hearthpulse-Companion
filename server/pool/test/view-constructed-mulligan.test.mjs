// The mulligan guide per card, view constructed-mulligan (TASK-2026-11-26-pro-collection C1, AC12; metric mulligan.card,
// rules mull-card-1). Sixty Ranked Standard MAGE games of six installations in five rounds, each round played twice by
// every installation (thirty games would leave every coin and archetype slice hidden: any two of them differ by one
// round's six games, under the 10 games a difference needs); every number is worked out by hand in the comments. The
// answers are golden/constructed-mulligan.json, which the .NET test OwnMulliganTests reads back through the app's
// client. After a change of the view or of these games, remake it:
//   HP_REGEN_MULLIGAN=1 node --test server/pool/test/view-constructed-mulligan.test.mjs
// The audits (records-audit.mjs) read every group whose records a reader can count: the slice, its games won or lost
// (base), and each card's games of kept (offered), opening, drawn, played and turns held (a played copy of known
// arrival). The row publishes only its installations.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import test from 'node:test';
import { COIN, RANKS } from '../node/records/buckets.mjs';
import * as deck from '../node/records/derive/deck.mjs';
import * as view from '../node/records/views/constructed-mulligan.mjs';
import { auditPool, disclosures, steadyNumbers } from './records-audit.mjs';
import { TODAY, install, ranked, recordsKit } from './records-kit.mjs';

const GOLDEN = new URL('./golden/constructed-mulligan.json', import.meta.url);
const KEY = 'constructed-mulligan';
const X = 'Spell Mage';
const DX = deck.encodeDeck(new Map(Array.from({ length: 15 }, (_, i) => [40001 + i, 2])), 'MAGE', 'standard');
const DY = deck.encodeDeck(new Map(Array.from({ length: 15 }, (_, i) => [50001 + i, 2])), 'MAGE', 'standard');
/** A Warrior's deck: in a MAGE record it is the deck of an earlier game the client still held (a reconnect). */
const DW = deck.encodeDeck(new Map(Array.from({ length: 15 }, (_, i) => [60001 + i, 2])), 'WARRIOR', 'standard');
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
const rate = (num, den, value, low, high, rankable = false) => ({ num, den, value, low, high, rankable });
const mean = (n, m, low, high) => ({ n, mean: m, low, high, rankable: false });
const times = (k, ...values) => Array.from({ length: k }, () => values).flat();
const card = (data, id) => data.cards.find(c => c.card === id);
const byName = (a, b) => (a.card < b.card ? -1 : a.card > b.card ? 1 : 0);

/**
 * The games: round r (0..4) of install n (1..6), each played twice. A round's mulligan, draws and plays are the same for
 * every installation; `res` gives each installation's result. Rounds 0, 2 and 4 go first, 1 and 3 on the coin; rounds 0
 * and 1 play deck DX (archetype X), the rest DY. Round 4 of install 5 is a tie (two games).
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

/** The sixty games through `add` (the kit's own, or an audit pool's), each round twice per installation. */
function addGames(add) {
  ROUNDS.forEach((round, r) => {
    for (let n = 1; n <= 6; n++) {
      for (let twice = 0; twice < 2; twice++) {
        add(n, ranked({ cls: 'MAGE', rank: 'gold', first: round.first, deck: round.deck, res: round.res[n - 1], mull: round.mull,
          draws: [...round.draws, ...(round.extra?.(n) ?? [])], plays: round.plays, round: r }));
      }
    }
  });
}

/** The kit with the sixty games, built. */
function built() {
  const kit = kitOf();
  addGames((n, ...games) => kit.add(n, ...games));
  assert.equal(kit.refresh().built, true);
  return kit;
}

// --- The audit: what the published groups give away, from the records' own fields, apart from the view. ---

const MAGE_CODES = new Set([DX, DY]);
const decided = r => r.res === 'W' || r.res === 'L';
/** In the opening hand: kept from the offer, or received in exchange. */
const opens = (r, c) => (r.mull.o.includes(c) && (r.mull.k ?? []).includes(c)) || (r.mull.n ?? []).includes(c);
const playsCopy = (r, c) => (r.plays ?? []).some(p => p[1] === c && p[3] === 0);
const drawsCopy = (r, c) => opens(r, c) || (r.draws ?? []).some(d => d[1] === c && d[2] === 0) || playsCopy(r, c);
const mulliganed = r => decided(r) && r.mull?.o?.length > 0;
/** A card's win rates and turns need a won or lost game with a mulligan and the list of a MAGE deck. */
const counted = r => mulliganed(r) && r.cls === 'MAGE' && MAGE_CODES.has(r.deck);
/** A played copy whose arrival is known: the n-th play of the card at or after the n-th copy that came into the hand. */
function heldIn(r, c) {
  const came = [...Array(r.mull.o.filter(x => x === c).length > 0 && (r.mull.k ?? []).includes(c) ? Math.min(r.mull.o.filter(x => x === c).length, r.mull.k.filter(x => x === c).length) : 0).fill(0),
    ...Array((r.mull.n ?? []).filter(x => x === c).length).fill(0), ...(r.draws ?? []).filter(d => d[1] === c && d[2] === 0).map(d => d[0])];
  const went = (r.plays ?? []).filter(p => p[1] === c && p[3] === 0).map(p => p[0]);
  return went.some((turn, i) => i < came.length && turn >= came[i]);
}
const inSlice = (r, q) => r.mode === 'ranked' && r.fmt === 'standard' && r.cls === q.cls && r.ranks.includes(q.rank) && r.coins.includes(q.coin)
  && (q.arch === undefined || (r.deck === DX ? X : null) === q.arch);

/**
 * The groups the view published in its window, for every rank bucket, coin, and the class and its archetypes: each
 * slice whose totals it shows, its base when shown, and each card's groups of the numbers it shows; with `counts`
 * false, only those that publish results (win rates), without kept and turns held.
 */
function published(kit, { counts = true, cls = 'MAGE', archs = [X] } = {}) {
  const out = [];
  const group = (name, has) => out.push({ name, has });
  for (const rank of RANKS) {
    for (const coin of COIN) {
      for (const arch of [undefined, ...archs]) {
        const q = { cls, rank, coin, ...(arch === undefined ? {} : { arch }) };
        const data = kit.answer(KEY, q).data;
        if (data.games === null) continue;
        group(JSON.stringify(q), r => inSlice(r, q));
        if (data.base !== null) group(`${JSON.stringify(q)} base`, r => inSlice(r, q) && decided(r));
        for (const c of data.cards) {
          if (counts && c.kept !== null) group(`${JSON.stringify(q)} kept ${c.card}`, r => inSlice(r, q) && mulliganed(r) && r.mull.o.includes(c.card));
          if (counts && c.turnsHeld !== null) group(`${JSON.stringify(q)} held ${c.card}`, r => inSlice(r, q) && counted(r) && heldIn(r, c.card));
          if (c.drawn !== null) group(`${JSON.stringify(q)} drawn ${c.card}`, r => inSlice(r, q) && counted(r) && drawsCopy(r, c.card));
          if (c.opening !== null) group(`${JSON.stringify(q)} opening ${c.card}`, r => inSlice(r, q) && counted(r) && opens(r, c.card));
          if (c.played !== null) group(`${JSON.stringify(q)} played ${c.card}`, r => inSlice(r, q) && counted(r) && playsCopy(r, c.card));
        }
      }
    }
  }
  return out;
}

const label = r => `i${r.iid} ${r.round ?? '-'} ${r.res}`;
const audit = (pool, kit, options) => disclosures(pool.records, published(kit, options), { label });

// Results by round (W/L/T), twice each: 8/4, 4/8, 8/4, 4/8, 6/4/2. Over the class: 60 games, 58 of them won or lost,
// 30 won.
test('AC12: card A of the class slice - kept, the three win rates, turns held, turn played and the deltas, by hand', () => {
  const kit = built();
  const a = kit.answer(KEY, { cls: 'MAGE' });
  assert.equal(a.available, true);
  const data = a.data;
  assert.deepEqual([data.games, data.installs, data.quality], [60, 6, 'ok']);
  // base: 30 of the 58 games won or lost; the two ties count in games only.
  assert.deepEqual(data.base, rate(30, 58, 0.517, 0.392, 0.641));
  near(data.base, wilsonByHand(30, 58));

  const A = card(data, 'CARD_A');
  assert.equal(A.installs, 6);
  // kept, copies one by one: offered 2 + 1 + 2 a game in rounds 0, 1, 3 (x12) = 60, kept 1 + 0 + 2 (x12) = 36.
  assert.deepEqual(A.kept, rate(36, 60, 0.6, 0.474, 0.714));
  near(A.kept, wilsonByHand(36, 60));
  // opening: in the hand after the mulligan in rounds 0 (kept), 1 (received), 3 (kept) = 36 games, won 8 + 4 + 4 = 16.
  assert.deepEqual(A.opening, rate(16, 36, 0.444, 0.295, 0.604));
  // drawn: a deck copy came into the hand in every game, the opening hand included: 58, won 30.
  assert.deepEqual(A.drawn, rate(30, 58, 0.517, 0.392, 0.641));
  // played: rounds 0, 2, 3 = 36 games, won 8 + 8 + 4 = 20.
  assert.deepEqual(A.played, rate(20, 36, 0.556, 0.396, 0.705));
  near(A.played, wilsonByHand(20, 36));
  // turnsHeld, played copies first in, first out: round 0: 3, 3; round 2: 2; round 3: 2, 6 (the third play has no
  // arrival) - each x12: 60 copies, mean 192 / 60 = 3.2.
  const held = [...times(12, 3, 3), ...times(12, 2), ...times(12, 2, 6)];
  assert.equal(held.length, 60);
  assert.deepEqual(A.turnsHeld, mean(60, 3.2, 2.825, 3.575));
  near(A.turnsHeld, meanByHand(held));
  // turnPlayed, the first play of each game: 3, 4, 2 (x12): 108 / 36 = 3.
  assert.deepEqual(A.turnPlayed, mean(36, 3, 2.729, 3.271));
  near(A.turnPlayed, meanByHand([...times(12, 3), ...times(12, 4), ...times(12, 2)]));
  // delta = value - base.value: 0.444 - 0.517, 0.517 - 0.517, 0.556 - 0.517.
  assert.deepEqual(A.delta, { opening: -0.073, drawn: 0, played: 0.039 });
  assert.equal(A.quality, 'ok');

  // Created cards are never deck copies: E counts only in round 2 (DY, created = 0), not in round 0 (created = 1). It
  // comes at 4 and is played at 4: held 0, first play 4; won 4 of 6 a pass.
  const E = card(data, 'CARD_E');
  assert.deepEqual([E.drawn, E.played], [rate(8, 12, 0.667, 0.391, 0.862), rate(8, 12, 0.667, 0.391, 0.862)]);
  assert.deepEqual([E.kept, E.opening, E.turnsHeld, E.turnPlayed], [null, null, mean(12, 0, 0, 0), mean(12, 4, 4, 4)]);
  assert.equal(E.quality, 'small_sample');
  // G is created wherever it shows: no row at all.
  assert.equal(card(data, 'CARD_G'), undefined);
  // S came into the hand in every game and was never offered or played.
  assert.deepEqual([card(data, 'CARD_S').drawn, card(data, 'CARD_S').kept, card(data, 'CARD_S').played], [rate(30, 58, 0.517, 0.392, 0.641), null, null]);
  // Nothing can be ranked at 58 games: by the row's games (A, S 58; Q1-Q5 34; X1, Y1 24; E 12), then by card.
  assert.deepEqual(data.cards.map(c => c.card), ['CARD_A', 'CARD_S', 'CARD_Q1', 'CARD_Q2', 'CARD_Q3', 'CARD_Q4', 'CARD_Q5', 'CARD_X1', 'CARD_Y1', 'CARD_E']);
  assert.equal(JSON.stringify(a).includes(install(1)), false, 'no install id in the answer');
});

test('AC12: the archetype slice holds only the games of X, a card of X only is the same in both slices', () => {
  const kit = built();
  const x = kit.answer(KEY, { cls: 'MAGE', arch: X }).data;
  // Rounds 0 and 1: 24 games of 6 installations, 12 won.
  assert.deepEqual([x.games, x.installs, x.quality, x.suppressed], [24, 6, 'ok', 0]);
  assert.deepEqual(x.base, rate(12, 24, 0.5, 0.314, 0.686));
  // Y1, E and R never came into the hand of an X game. By the row's games: A, S, X1 24; Q1-Q5 12.
  assert.deepEqual(x.cards.map(c => c.card), ['CARD_A', 'CARD_S', 'CARD_X1', 'CARD_Q1', 'CARD_Q2', 'CARD_Q3', 'CARD_Q4', 'CARD_Q5']);

  // X1 is only in DX: kept 1 of 1 in round 0, 0 of 1 in round 1; in the opening hand in round 0 (won 8 of 12); drawn
  // and played in both; held 2 and 1, first play 2 and 3. The same numbers in the class's slice; the deltas differ by
  // base (0.5 against 0.517).
  const inX = card(x, 'CARD_X1');
  const inClass = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_X1');
  assert.deepEqual(inX.kept, rate(12, 24, 0.5, 0.314, 0.686));
  assert.deepEqual(inX.opening, rate(8, 12, 0.667, 0.391, 0.862));
  assert.deepEqual([inX.drawn, inX.played], [rate(12, 24, 0.5, 0.314, 0.686), rate(12, 24, 0.5, 0.314, 0.686)]);
  assert.deepEqual(inX.turnsHeld, mean(24, 1.5, 1.296, 1.704));
  near(inX.turnsHeld, meanByHand([...times(12, 2), ...times(12, 1)]));
  assert.deepEqual(inX.turnPlayed, mean(24, 2.5, 2.296, 2.704));
  for (const number of ['kept', 'opening', 'drawn', 'played', 'turnsHeld', 'turnPlayed']) assert.deepEqual(inClass[number], inX[number], number);
  assert.deepEqual(inX.delta, { opening: 0.167, drawn: 0, played: 0 });
  assert.deepEqual(inClass.delta, { opening: 0.15, drawn: -0.017, played: -0.017 });
  // A in X games: in the opening hand and drawn in all 24 (12 won), played in round 0 only (8 of 12).
  assert.deepEqual([card(x, 'CARD_A').opening, card(x, 'CARD_A').drawn], [rate(12, 24, 0.5, 0.314, 0.686), rate(12, 24, 0.5, 0.314, 0.686)]);
  assert.deepEqual(card(x, 'CARD_A').played, rate(8, 12, 0.667, 0.391, 0.862));
});

test('AC12: going first and on the coin are slices of their own', () => {
  const kit = built();
  const first = kit.answer(KEY, { cls: 'MAGE', coin: 'first' }).data;
  const coin = kit.answer(KEY, { cls: 'MAGE', coin: 'coin' }).data;
  // First: rounds 0, 2, 4 = 36 games (the two ties among them), won 8 + 8 + 6 = 22 of 34. Coin: rounds 1, 3 = 24, won 8.
  assert.deepEqual([first.games, first.installs, first.base], [36, 6, rate(22, 34, 0.647, 0.479, 0.785)]);
  assert.deepEqual([coin.games, coin.installs, coin.base], [24, 6, rate(8, 24, 0.333, 0.18, 0.533)]);
  // A kept: going first 1 of 2 in round 0 (x12); on the coin 0 of 1 and 2 of 2 in rounds 1 and 3 (x12).
  assert.deepEqual(card(first, 'CARD_A').kept, rate(12, 24, 0.5, 0.314, 0.686));
  assert.deepEqual(card(coin, 'CARD_A').kept, rate(24, 36, 0.667, 0.503, 0.798));
  // S, drawn in every game: the slice's own games.
  assert.deepEqual(card(first, 'CARD_S').drawn, rate(22, 34, 0.647, 0.479, 0.785));
  assert.deepEqual(card(coin, 'CARD_S').drawn, rate(8, 24, 0.333, 0.18, 0.533));
  // Rows by their games. First: A, Q1, S 34; Q2 22; E, X1, Y1 12; Q3-Q5 10 (round 4 without install 5's ties: 5
  // installations); R has 4 installations. Coin: A, Q3, Q4, Q5, S 24; Q2, X1, Y1 12.
  assert.deepEqual(first.cards.map(c => c.card), ['CARD_A', 'CARD_Q1', 'CARD_S', 'CARD_Q2', 'CARD_E', 'CARD_X1', 'CARD_Y1', 'CARD_Q3', 'CARD_Q4', 'CARD_Q5']);
  assert.deepEqual(coin.cards.map(c => c.card), ['CARD_A', 'CARD_Q3', 'CARD_Q4', 'CARD_Q5', 'CARD_S', 'CARD_Q2', 'CARD_X1', 'CARD_Y1']);
  assert.deepEqual([first.suppressed, coin.suppressed], [1, 0]);
});

test('AC12: the audit of the sixty games: only the two ties of one installation, games minus base (a known limit)', () => {
  const kit = kitOf();
  const pool = auditPool(kit);
  addGames((n, ...games) => pool.add(n, ...games));
  assert.equal(kit.refresh().built, true);
  // Every slice, base and win rate of a card is a union of whole rounds of 5 or 6 installations, except the slice's
  // games without its base: install 5's two ties of round 4 (a known limit: docs/analytics-metrics.md, `mulligan.card`).
  assert.deepEqual(audit(pool, kit), [{ records: 2, installs: 1, atoms: ['i5 4 T'] }]);
});

test('AC12: under the thresholds a number is null - counts without a value, a row of 4 installations, a slice nobody played', () => {
  const kit = kitOf();
  // Five installations, three games each with deck DY: D in the opening hand of one of them (won by installs 1-3); R
  // drawn in one game of installs 1-4 only.
  for (let n = 1; n <= 5; n++) {
    kit.add(n,
      ranked({ cls: 'MAGE', deck: DY, res: n <= 3 ? 'W' : 'L', mull: { o: ['CARD_D', 'CARD_Q1'], k: ['CARD_D', 'CARD_Q1'] } }),
      ranked({ cls: 'MAGE', deck: DY, res: 'L', mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] }, draws: n <= 4 ? [[3, 'CARD_R', 0]] : [] }),
      ranked({ cls: 'MAGE', deck: DY, res: 'W', mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] } }));
  }
  assert.equal(kit.refresh().built, true);
  const all = kit.answer(KEY, { cls: 'MAGE' }).data;
  assert.deepEqual([all.games, all.installs, all.base], [15, 5, rate(8, 15, 0.533, 0.301, 0.752)]);
  // D: 5 games of 5 installations, 3 won: counts without a value; the slice's other 10 games pass, so nothing is hidden.
  const D = card(all, 'CARD_D');
  assert.deepEqual([D.kept, D.opening, D.drawn], [rate(5, 5, null, null, null), rate(3, 5, null, null, null), rate(3, 5, null, null, null)]);
  assert.deepEqual([D.played, D.turnsHeld, D.turnPlayed, D.quality], [null, null, null, 'small_sample']);
  // R came into the hands of installations 1-4 only: not a row, counted in suppressed.
  assert.equal(card(all, 'CARD_R'), undefined);
  assert.equal(all.suppressed, 1);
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
  { cls: 'MAGE', rank: 'silver' },
];

test('AC12: the answers are golden/constructed-mulligan.json, which the app reads back (OwnMulliganTests)', () => {
  const kit = built();
  const answers = GOLDEN_QUERIES.map(query => ({ query, answer: kit.answer(KEY, query) }));
  const golden = { v: 1, view: KEY, rules: view.rules, about: 'view-constructed-mulligan.test.mjs: sixty Ranked Standard MAGE games of six installations', answers };
  if (process.env.HP_REGEN_MULLIGAN === '1') writeFileSync(GOLDEN, JSON.stringify(golden, null, 2) + '\n');
  assert.deepEqual(JSON.parse(readFileSync(GOLDEN, 'utf8')), golden, 'remake the golden file (HP_REGEN_MULLIGAN=1) after a change');
});

test('the snapshot keeps the numbers as arrays, a third of the objects, and the route answers the same objects', () => {
  const kit = built();
  const stored = kit.db.prepare('SELECT body FROM snap WHERE mode = ?').get(`records:${KEY}`).body;
  const { windows } = JSON.parse(stored);
  const body = windows[0].body;
  const [games, installs, ok, base, suppressed, cards] = body.slices['standard|all|any|MAGE'];
  assert.deepEqual([games, installs, ok, base, suppressed], [60, 6, 1, [30, 58, 0.517, 0.392, 0.641, 0], 1]);
  assert.deepEqual(cards[0].slice(0, 4), ['CARD_A', 6, [36, 60, 0.6, 0.474, 0.714, 0], [16, 36, 0.444, 0.295, 0.604, 0]]);
  assert.deepEqual(cards[0][6], [60, 3.2, 2.825, 3.575, 0]);
  // The objects the route makes of every slice of the window weigh about three times the arrays.
  const objects = Object.keys(body.slices).map(name => {
    const [fmt, rank, coin, cls, arch] = name.split('|');
    return view.slice(body, { fmt, rank, coin, cls, arch: arch ?? null });
  });
  const ratio = JSON.stringify(objects).length / JSON.stringify(body).length;
  assert.ok(ratio > 2.5, `objects / arrays = ${ratio.toFixed(2)}`);
});

test('every record of the class counts in the slice; the win rates and turns need a deck code of its class, kept does not', () => {
  const kit = kitOf();
  const game = { cls: 'MAGE', mull: { o: ['CARD_A'], k: ['CARD_A'] }, draws: [[2, 'CARD_A', 0]], plays: [[3, 'CARD_A', 2, 0]] };
  for (let n = 1; n <= 5; n++) {
    // Two won games with DY; two lost without a code, one of which keeps two copies of the one offered; one lost with
    // DW, a Warrior's deck the client held from an earlier game.
    kit.add(n, ranked({ ...game, deck: DY }), ranked({ ...game, deck: DY }), ranked({ ...game, res: 'L' }),
      ranked({ ...game, res: 'L', mull: { o: ['CARD_A'], k: ['CARD_A', 'CARD_A'] } }), ranked({ ...game, res: 'L', deck: DW }));
    // Units of the slice, not of the cards: no mulligan, an offer list that is empty (both won).
    kit.add(n, ranked({ ...game, mull: undefined, deck: DY }), ranked({ ...game, mull: { o: [], k: ['CARD_A'] }, deck: DY }));
    // Not units at all: Classic, no class.
    kit.add(n, ranked({ ...game, fmt: 'classic', deck: DY }), ranked({ ...game, cls: undefined, deck: DY }));
  }
  assert.equal(kit.refresh().built, true);
  const data = kit.answer(KEY, { cls: 'MAGE' }).data;
  // Seven games an installation in the slice, 4 won: 35 of 5 installations, 20 of 35.
  assert.deepEqual([data.games, data.installs, data.base], [35, 5, rate(20, 35, 0.571, 0.409, 0.72)]);
  const A = card(data, 'CARD_A');
  // Kept in the five games with a mulligan, with a code or without, its own deck or not: 25 of 25, never 30 of 25.
  assert.deepEqual(A.kept, rate(25, 25, 1, 0.867, 1));
  // Only the ten games with DY: in the opening hand, drawn, played, held 3 - 0 = 3, first play 3.
  assert.deepEqual([A.opening, A.drawn, A.played], [rate(10, 10, 1, 0.722, 1), rate(10, 10, 1, 0.722, 1), rate(10, 10, 1, 0.722, 1)]);
  assert.deepEqual([A.turnsHeld, A.turnPlayed], [mean(10, 3, 3, 3), mean(10, 3, 3, 3)]);
  assert.deepEqual(A.delta, { opening: 0.429, drawn: 0.429, played: 0.429 });
  assert.deepEqual(kit.answer(KEY, { cls: 'MAGE', fmt: 'wild' }).data, HIDDEN);
});

test('base holds the drawn games: a card drawn in nearly all of them is hidden with its twins, its kept stays', () => {
  const kit = kitOf();
  // 20 games of 5 installations, all with D in the opening hand; 15 of them with a code. base - drawn would be the 5
  // games without a code, one an installation: drawn is hidden, and opening, the same 15 games, with it.
  for (let n = 1; n <= 5; n++) {
    const game = { cls: 'MAGE', mull: { o: ['CARD_D'], k: ['CARD_D'] } };
    kit.add(n, ranked({ ...game, deck: DY }), ranked({ ...game, deck: DY, res: 'L' }), ranked({ ...game, deck: DY }), ranked({ ...game, res: 'L' }));
  }
  assert.equal(kit.refresh().built, true);
  const D = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_D');
  assert.deepEqual([D.drawn, D.opening, D.played], [null, null, null]);
  assert.deepEqual(D.kept, rate(20, 20, 1, 0.839, 1));
  assert.equal(D.installs, 5);
});

test('base holds the kept games too: a card offered in all but five games of five installations has no kept', () => {
  const kit = kitOf();
  // Four games of each of 5 installations, D drawn in all: kept from the offer in three, drawn on turn 3 in the fourth.
  // base - kept is the five fourth games: kept is hidden; drawn is base's own games (a twin) and stays.
  for (let n = 1; n <= 5; n++) {
    const offered = { cls: 'MAGE', deck: DY, mull: { o: ['CARD_D', 'CARD_Q'], k: ['CARD_D', 'CARD_Q'] } };
    kit.add(n, ranked({ ...offered }), ranked({ ...offered, res: 'L' }), ranked({ ...offered }),
      ranked({ cls: 'MAGE', deck: DY, res: 'L', mull: { o: ['CARD_Q'], k: ['CARD_Q'] }, draws: [[3, 'CARD_D', 0]] }));
  }
  assert.equal(kit.refresh().built, true);
  const D = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_D');
  assert.deepEqual([D.kept, D.drawn], [null, rate(10, 20, 0.5, 0.299, 0.701)]);
});

/** Review M1's probes: installs 1-5 with two games of D (`withD`) and three without it (won, lost, lost); install 6. */
function reviewProbe(pool, withD, sixth) {
  const q = { o: ['CARD_Q'], k: ['CARD_Q'] };
  for (let n = 1; n <= 5; n++) {
    pool.add(n, ranked({ cls: 'MAGE', deck: DY, mull: q, ...withD, res: 'W' }), ranked({ cls: 'MAGE', deck: DY, mull: q, ...withD, res: 'L' }),
      ...['W', 'L', 'L'].map(res => ranked({ cls: 'MAGE', deck: DY, mull: q, res })));
  }
  pool.add(6, ...sixth.map(([res, o]) => ranked({ cls: 'MAGE', deck: DY, mull: q, res, ...o })));
}

test("review M1, probe 1: drawn minus opening would be one installation's two games won: opening is hidden, kept with it, drawn stays", () => {
  const kit = kitOf();
  const pool = auditPool(kit);
  // D kept in the opening hand of two games of installs 1-5; install 6 draws it on turn 4 in two games, both won.
  const later = { draws: [[4, 'CARD_D', 0]] };
  reviewProbe(pool, { mull: { o: ['CARD_D', 'CARD_Q'], k: ['CARD_D', 'CARD_Q'] } }, [['W', later], ['W', later], ['L', {}]]);
  assert.equal(kit.refresh().built, true);
  // By hand: drawn 7 of 12 (6 installations), opening 5 of 10 (5): their difference is install 6's two games, both
  // won, so opening is hidden; base - drawn is the 16 games without D of all six: drawn passes. Kept counts the same
  // ten games as opening, two in each of installs 1-5: the same records, one fate (A6 round 4), so kept goes with it,
  // and drawn - kept, install 6's two games as a count, is no longer published.
  const D = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_D');
  assert.deepEqual([D.drawn, D.opening, D.kept], [rate(7, 12, 0.583, 0.32, 0.807), null, null]);
  assert.deepEqual(audit(pool, kit), []);
});

test("review M1, probe 2: drawn minus played would be one installation's two games lost: played, turnPlayed and turns held are hidden", () => {
  const kit = kitOf();
  const pool = auditPool(kit);
  // D drawn on turn 2 and played on turn 3 in two games of installs 1-5; install 6 draws it and never plays it, twice, lost.
  const drawn = { draws: [[2, 'CARD_D', 0]] };
  reviewProbe(pool, { ...drawn, plays: [[3, 'CARD_D', 2, 0]] }, [['L', drawn], ['L', drawn], ['W', {}]]);
  assert.equal(kit.refresh().built, true);
  // By hand: played 5 of 10 (5 installations), drawn 5 of 12 (6): the difference is install 6's two lost games. Turns
  // held (the same 10 games) go with played: past hidden played their holder is drawn, two games more.
  const D = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_D');
  assert.deepEqual([D.drawn, D.played, D.turnPlayed, D.turnsHeld], [rate(5, 12, 0.417, 0.193, 0.68), null, null, null]);
  assert.deepEqual(audit(pool, kit), []);
});

test('QA Q1, probe D: one game drawn and not played beside 48 played: played is hidden, drawn and base stay', () => {
  const kit = kitOf();
  const pool = auditPool(kit);
  const withD = { mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] }, draws: [[2, 'CARD_D', 0]], plays: [[3, 'CARD_D', 2, 0]] };
  for (let n = 1; n <= 6; n++) {
    for (let k = 0; k < 8; k++) pool.add(n, ranked({ cls: 'MAGE', deck: DY, res: k < 4 ? 'W' : 'L', ...withD }));
    for (let k = 0; k < 3; k++) pool.add(n, ranked({ cls: 'MAGE', deck: DY, res: 'L', mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] } }));
  }
  pool.add(1, ranked({ cls: 'MAGE', deck: DY, res: 'W', mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] }, draws: [[2, 'CARD_D', 0]] }));
  assert.equal(kit.refresh().built, true);
  // By hand: base 25 of 67; drawn 25 of 49, played 24 of 48: drawn - played is install 1's one game, won. Turns held
  // (the 48 games) go with played.
  const data = kit.answer(KEY, { cls: 'MAGE' }).data;
  const D = card(data, 'CARD_D');
  assert.deepEqual(data.base, rate(25, 67, 0.373, 0.267, 0.493));
  assert.deepEqual([D.drawn, D.played, D.turnPlayed, D.turnsHeld], [rate(25, 49, 0.51, 0.375, 0.644), null, null, null]);
  assert.deepEqual(audit(pool, kit), []);
});

/**
 * Review M2's probes, opening and played nested in the data: installs 1-5 with two games of D kept and played on turn 2
 * and two of D drawn on turn 3 and not played (each won, lost); installs 1-6 with two games without D (won, lost);
 * install 6's `sixth`.
 */
function siblingProbe(pool, sixth) {
  const game = (res, o) => ranked({ cls: 'MAGE', deck: DY, res, mull: { o: ['CARD_Q'], k: ['CARD_Q'] }, ...o });
  const openingPlayed = { mull: { o: ['CARD_D', 'CARD_Q'], k: ['CARD_D', 'CARD_Q'] }, plays: [[2, 'CARD_D', 1, 0]] };
  const later = { draws: [[3, 'CARD_D', 0]] };
  for (let n = 1; n <= 5; n++) pool.add(n, game('W', openingPlayed), game('L', openingPlayed), game('W', later), game('L', later));
  for (let n = 1; n <= 6; n++) pool.add(n, game('W'), game('L'));
  pool.add(6, ...sixth.map(([res, o]) => game(res, o)));
}

test("review M2, probe A: played minus opening would be one installation's two games won: opening is hidden, kept with it, played stays", () => {
  const kit = kitOf();
  const pool = auditPool(kit);
  // Every game with D in the opening hand played it (opening inside played); install 6 draws D on turn 3 and plays it on
  // turn 4 in two games, both won.
  const laterPlayed = { draws: [[3, 'CARD_D', 0]], plays: [[4, 'CARD_D', 1, 0]] };
  siblingProbe(pool, [['W', laterPlayed], ['W', laterPlayed]]);
  assert.equal(kit.refresh().built, true);
  // By hand: base 18 of 34; drawn 12 of 22 (6 installations), played 7 of 12 (6), opening 5 of 10 (5). As two values of
  // one coordinate opening and played were never compared, and played - opening was install 6's two games won. Both,
  // the games in opening and in played, are opening's records, one fate, and played - both is those two games: opening
  // is hidden, kept (the same ten games) with it. drawn - played is the ten games of D drawn on turn 3: played stays,
  // with its turns (held: 10 copies 2 turns, 2 copies 1 turn; first play on turn 2 in 10 games, on turn 4 in 2).
  const data = kit.answer(KEY, { cls: 'MAGE' }).data;
  const D = card(data, 'CARD_D');
  assert.deepEqual(data.base, rate(18, 34, 0.529, 0.367, 0.685));
  assert.deepEqual([D.kept, D.opening, D.drawn, D.played], [null, null, rate(12, 22, 0.545, 0.347, 0.731), rate(7, 12, 0.583, 0.32, 0.807)]);
  assert.deepEqual([D.turnsHeld, D.turnPlayed], [mean(12, 1.833, 1.613, 2.054), mean(12, 2.333, 1.893, 2.774)]);
  assert.deepEqual(audit(pool, kit), []);
});

test("review M2, probe B: opening minus played would be one installation's two games lost: played and its turns are hidden, opening stays", () => {
  const kit = kitOf();
  const pool = auditPool(kit);
  // Every played copy of D was in the opening hand (played inside opening); install 6 keeps D in two games and never
  // plays it, both lost.
  const keptOnly = { mull: { o: ['CARD_D', 'CARD_Q'], k: ['CARD_D', 'CARD_Q'] } };
  siblingProbe(pool, [['L', keptOnly], ['L', keptOnly]]);
  assert.equal(kit.refresh().built, true);
  // By hand: base 16 of 34; opening 5 of 12 (6 installations), drawn 10 of 22 (6), played 5 of 10 (5): opening - played
  // was install 6's two games lost. Both is played's records, and opening - both is those two games: played is hidden,
  // turns held and turn played (the same ten games) with it. Kept, 12 copies offered and kept in the 12 games of
  // opening, and opening stay: drawn - opening is the ten games of D drawn on turn 3.
  const data = kit.answer(KEY, { cls: 'MAGE' }).data;
  const D = card(data, 'CARD_D');
  assert.deepEqual(data.base, rate(16, 34, 0.471, 0.315, 0.633));
  assert.deepEqual([D.kept, D.opening, D.drawn], [rate(12, 12, 1, 0.757, 1), rate(5, 12, 0.417, 0.193, 0.68), rate(10, 22, 0.455, 0.269, 0.653)]);
  assert.deepEqual([D.played, D.turnsHeld, D.turnPlayed], [null, null, null]);
  assert.deepEqual(audit(pool, kit), []);
});

test('a play without an arrival is a game the card was drawn in: one such record does not take the view down', () => {
  const kit = kitOf();
  // Ten games of 5 installations with D drawn at 2 and played at 3, and one in which D is played at 3 and never came
  // into the hand (a list cut at the server's limit): it counts in drawn and played, not in turns held, which that one
  // game would then give away (played - turns held): turns held are hidden.
  const withD = { mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] }, draws: [[2, 'CARD_D', 0]], plays: [[3, 'CARD_D', 2, 0]] };
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ranked({ cls: 'MAGE', deck: DY, ...withD }), ranked({ cls: 'MAGE', deck: DY, res: 'L', ...withD }),
      ...Array.from({ length: 2 }, () => ranked({ cls: 'MAGE', deck: DY, res: 'L', mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] } })));
  }
  kit.add(1, ranked({ cls: 'MAGE', deck: DY, mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] }, plays: [[3, 'CARD_D', 2, 0]] }));
  const result = kit.refresh();
  assert.deepEqual([result.built, result.failed], [true, []]);
  assert.equal(kit.logs.some(l => l.error === 'records_view_failed'), false);
  const D = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_D');
  assert.deepEqual([D.drawn.den, D.played.den, D.turnsHeld], [11, 11, null]);
});

test('QA Q2: cards with a rankable opening win rate come first, highest first; the others below them by games', () => {
  const kit = kitOf();
  // 420 games of 6 installations, R in every opening hand: 300 won, 120 lost. T is in 210 of the won ones (210 of 210,
  // rankable: half-width 0.009); U in 150 won and all 120 lost (150 of 270, half-width 0.059: not rankable, though it
  // has more games than T). By hand: T 1.0, R 0.714 (half-width 0.043), then U.
  for (let i = 0; i < 420; i++) {
    const won = i < 300;
    const hand = ['CARD_R', ...(i < 210 ? ['CARD_T'] : []), ...((won && i >= 150) || !won ? ['CARD_U'] : [])];
    kit.add(1 + (i % 6), ranked({ cls: 'MAGE', deck: DY, res: won ? 'W' : 'L', mull: { o: hand, k: hand } }));
  }
  assert.equal(kit.refresh().built, true);
  const cards = kit.answer(KEY, { cls: 'MAGE' }).data.cards;
  assert.deepEqual(cards.map(c => [c.card, c.opening.num, c.opening.den, c.opening.rankable]),
    [['CARD_T', 210, 210, true], ['CARD_R', 300, 420, true], ['CARD_U', 150, 270, false]]);
});

/** Eight noise keys, as steadyNumbers makes them: eight readings of the same records. */
const KEYS = Array.from({ length: 8 }, (_, k) => `${(k + 1).toString(16)}`.repeat(64).slice(0, 64));

test('A6 r.4: cards without a rankable opening win rate follow their published games, never the true ones', () => {
  // Five installations, twelve games each with Q1 kept: P drawn on turn 2 in six games of each (30), R in the same six
  // and one more of install 1 (31). Neither is in an opening hand, and every game of a card drew it: its row and drawn
  // games are the same records, so drawn.den is the row's published count. Truly R comes before P; under a key whose
  // shifts turn the two round, the list follows the published counts, so the order gives away no true count.
  let turned = 0;
  for (const noise of KEYS) {
    const kit = recordsKit({ views: [view], derivers: [deck, archetypes], noise });
    for (let n = 1; n <= 5; n++) {
      for (let g = 0; g < 12; g++) {
        const draws = [...(g < 6 ? [[2, 'CARD_P', 0]] : []), ...(g < 6 || (n === 1 && g === 6) ? [[3, 'CARD_R', 0]] : [])];
        kit.add(n, ranked({ cls: 'MAGE', deck: DY, res: g % 2 === 0 ? 'W' : 'L', mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] }, draws }));
      }
    }
    assert.equal(kit.refresh().built, true);
    const cards = kit.answer(KEY, { cls: 'MAGE' }).data.cards;
    const shown = JSON.stringify(cards.map(c => [c.card, c.drawn.den]));
    assert.deepEqual(cards.map(c => c.card).sort(), ['CARD_P', 'CARD_Q1', 'CARD_R']);
    for (let i = 1; i < cards.length; i++) {
      const [a, b] = [cards[i - 1], cards[i]];
      assert.equal(a.opening?.rankable ?? false, false);
      assert.ok(a.drawn.den > b.drawn.den || (a.drawn.den === b.drawn.den && a.card < b.card), shown);
    }
    if (cards.findIndex(c => c.card === 'CARD_P') < cards.findIndex(c => c.card === 'CARD_R')) turned++;
    kit.close();
  }
  assert.ok(turned > 0, 'some key turns P and R round');
});

test('A6 r.5: under the noise only suppressed stays put: every count and every installations count goes through a helper', () => {
  const build = noise => {
    const kit = recordsKit({ views: [view], derivers: [deck, archetypes], noise });
    addGames((n, ...games) => kit.add(n, ...games));
    kit.refresh();
    return kit;
  };
  // Cards by name: the noise may reorder cards of close games, and a path names a card by its place. Only the counts:
  // a value, an interval or a delta is no count, and here some are whole under every key (Q1's kept, every copy
  // offered kept: 1; E held 0 turns in every game: a mean of 0; A drawn in every game won or lost: base's records, a
  // delta of 0).
  const notCounts = new Set(['value', 'low', 'high', 'mean', 'delta']);
  const ask = kit => GOLDEN_QUERIES.map(q => {
    const data = kit.answer(KEY, q).data;
    return JSON.parse(JSON.stringify({ ...data, cards: [...data.cards].sort(byName) }, (k, v) => (notCounts.has(k) ? undefined : v)));
  });
  assert.deepEqual(steadyNumbers(build, ask), ['*.suppressed']);
});

test("A6 r.5, review m9: a card of other records with the same counts per installation keeps its numbers when another's go", () => {
  // Five installations, ten games each with a code of the class, Q1 kept in every one, won and lost in turn. P is kept
  // from the offer in games 0-3 of each (20 games) and drawn on turn 2 in games 8 and 9 of install 1; R is kept in games
  // 4-7 of each (20). By hand: P drawn 22 of 5 installations, opening 20; their difference is install 1's two games, so
  // P's opening is hidden, and its kept (the same twenty records) with it. R's row, kept, opening and drawn are twenty
  // other records with the same counts per installation as P's opening, four each: the hashes of the records the view
  // summed tell them apart, so R keeps its row and numbers; known only by their counts, R would go with P.
  const kit = kitOf();
  for (let n = 1; n <= 5; n++) {
    for (let g = 0; g < 10; g++) {
      const hand = ['CARD_Q1', ...(g < 4 ? ['CARD_P'] : g < 8 ? ['CARD_R'] : [])];
      kit.add(n, ranked({ cls: 'MAGE', deck: DY, res: g % 2 === 0 ? 'W' : 'L', mull: { o: hand, k: hand }, draws: n === 1 && g >= 8 ? [[2, 'CARD_P', 0]] : [] }));
    }
  }
  assert.equal(kit.refresh().built, true);
  const data = kit.answer(KEY, { cls: 'MAGE' }).data;
  const [P, R] = [card(data, 'CARD_P'), card(data, 'CARD_R')];
  assert.deepEqual([P.kept, P.opening, P.drawn.num, P.drawn.den], [null, null, 11, 22]);
  assert.ok(R, JSON.stringify(data.cards.map(c => c.card)));
  // R won in games 4 and 6 of each installation: 10 of 20.
  assert.deepEqual([R.installs, R.kept, R.opening, R.drawn], [5, rate(20, 20, 1, 0.839, 1), rate(10, 20, 0.5, 0.299, 0.701), rate(10, 20, 0.5, 0.299, 0.701)]);
  assert.equal(data.suppressed, 0);
});

test('QA Q3: a play before its copy came has no known arrival: no negative turns held', () => {
  const kit = kitOf();
  // 12 games of 6 installations: A drawn at 5 and played at 3 (first in, first out: 3 - 5 < 0), won 6.
  for (let n = 1; n <= 6; n++) {
    kit.add(n, ...['W', 'L'].map(res => ranked({ cls: 'MAGE', deck: DY, res, mull: { o: ['CARD_Q1'], k: ['CARD_Q1'] },
      draws: [[5, 'CARD_A', 0]], plays: [[3, 'CARD_A', 1, 0]] })));
  }
  assert.equal(kit.refresh().built, true);
  const A = card(kit.answer(KEY, { cls: 'MAGE' }).data, 'CARD_A');
  assert.deepEqual([A.drawn, A.played, A.turnPlayed, A.turnsHeld], [rate(6, 12, 0.5, 0.254, 0.746), rate(6, 12, 0.5, 0.254, 0.746), mean(12, 3, 3, 3), null]);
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

test('A6 r.8: a forget withdraws the whole guide, the slices without the installation\'s records too; the next publication counts without it', () => {
  // Besides the sixty MAGE games, PRIEST games of installs 11-15, one won and one lost each: a published slice that holds
  // no record of install 6, as the empty silver and Wild slices do not either.
  const kit = kitOf();
  addGames((n, ...games) => kit.add(n, ...games));
  for (let n = 11; n <= 15; n++) kit.add(n, ranked({ cls: 'PRIEST', res: 'W' }), ranked({ cls: 'PRIEST', res: 'L' }));
  assert.equal(kit.refresh().built, true);
  const slices = [{ cls: 'MAGE' }, { cls: 'MAGE', arch: X }, { cls: 'MAGE', coin: 'coin' }, { cls: 'PRIEST' }, { cls: 'MAGE', rank: 'silver' }, { cls: 'MAGE', fmt: 'wild' }];
  for (const q of slices) assert.equal(kit.answer(KEY, q).available, true, JSON.stringify(q));
  // PRIEST: 10 games, 5 won of 10.
  const priest = [10, 5, rate(5, 10, 0.5, 0.237, 0.763)];
  const priestOf = data => [data.games, data.installs, data.base];
  assert.deepEqual(priestOf(kit.answer(KEY, { cls: 'PRIEST' }).data), priest);

  kit.forget(6);
  for (const q of slices) {
    const a = kit.answer(KEY, q);
    assert.deepEqual([a.available, a.reason, a.published, a.data], [false, 'rebuilding', null, null], JSON.stringify(q));
  }
  assert.deepEqual(kit.logs, [{ ok: true, status: 'records_withdrawn', view: KEY, withdrawals: 1 }]);
  assert.deepEqual(kit.status().withdrawals, { [KEY]: 1 });

  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  for (const q of slices) assert.equal(kit.answer(KEY, q).available, true, JSON.stringify(q));
  const mage = kit.answer(KEY, { cls: 'MAGE' }).data;
  // Install 6 won rounds 0 and 4 and lost 1, 2, 3, twice each: 50 games left, the ties among them; 30 - 4 won of 58 - 10.
  assert.deepEqual([mage.games, mage.installs, mage.base.num, mage.base.den], [50, 5, 26, 48]);
  assert.deepEqual(priestOf(kit.answer(KEY, { cls: 'PRIEST' }).data), priest, 'install 6 played no PRIEST game');
  assert.deepEqual(kit.status().withdrawals, {});
});

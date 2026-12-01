// TASK-2026-11-26-pro-collection C3 (AC14): view constructed-decks - popular deck lists from game records. Every
// expectation is worked out by hand in the test, apart from the code under test. The answer of the AC14 scene is the
// golden file golden/constructed-decks.json, which OwnDecksTests reads through the client (regenerate it with
// HP_REGEN_GOLDEN=1 after a deliberate change, then check the diff by hand).
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import test from 'node:test';
import * as deckProducer from '../node/records/derive/deck.mjs';
import { decodeDeck, deckKey, encodeDeck } from '../node/records/derive/deck.mjs';
import { deckFits } from '../node/records/derive/archetypes.mjs';
import { checkView } from '../node/records/loader.mjs';
import * as cardsView from '../node/records/views/constructed-cards.mjs';
import * as view from '../node/records/views/constructed-decks.mjs';
import { CLASSES, canonicalCode, sideboardOf } from '../node/records/views/constructed-decks.mjs';
import { archetypeRows, archetypesView, publishedArchetypes, publishedC3 } from './constructed-lists-audit.mjs';
import { auditPool, disclosures, steadyNumbers } from './records-audit.mjs';
import { NOISE_KEY, NOW, TODAY, install, ranked, recordsKit } from './records-kit.mjs';

const GOLDEN = new URL('./golden/constructed-decks.json', import.meta.url);
const fixture = JSON.parse(readFileSync(new URL('./fixtures/deckcodes.json', import.meta.url), 'utf8'));
const caseOf = name => fixture.cases.find(c => c.name === name);
/** "<dbf>x<copies>,..." -> Map. */
const listOf = key => new Map(key.split(',').map(entry => entry.split('x').map(Number)));

// One list in seven codes: other card orders, a hero skin (HERO_10a), the Wild format byte, no tail, copies written
// apart. A list is its key, so they are one row.
const L1_CODES = ['dh-standard', 'dh-reordered', 'dh-hero-skin', 'dh-wild-byte', 'dh-no-tail', 'dh-x2-in-xn', 'dh-x2-as-two-x1']
  .map(name => caseOf(name).code);
const L1 = caseOf('dh-standard').key;
const L2 = caseOf('dh-one-card-swapped');
const L3 = caseOf('dh-copies-moved');
const WARRIOR = caseOf('warrior-wild-etc-zilliax');
const OTHER_BAND = caseOf('warrior-other-band');

/** One balance patch from build 255790, ten days old: the records of today are in its patch, 7d and 30d windows. */
const PATCHES = { v: 1, lines: { constructed: [{ id: 'b255790', fromBuild: 255790, fromDay: TODAY - 10 }], battlegrounds: [], arena: [] } };
/** The archetype deriver's part, fixed for the test: the dictionary's own answers are B1's to test. */
const archetypes = { name: 'archetypes', order: 20, version: 'arch-test',
  derive: rec => { rec.d.arch = rec.d.deckKey === L1 ? 'Test Demon Hunter' : null; } };

const kitOf = () => recordsKit({ views: [view], derivers: [deckProducer, archetypes], patches: PATCHES });
const game = o => ranked({ fmt: 'wild', cls: 'DEMONHUNTER', build: 255790, ...o });

/** The Wilson score interval worked out by hand (z = 1.96), rounded as published. */
function wilsonByHand(k, n) {
  const z = 1.96;
  const p = k / n;
  const denominator = 1 + (z * z) / n;
  const centre = p + (z * z) / (2 * n);
  const spread = z * Math.sqrt((p * (1 - p)) / n + (z * z) / (4 * n * n));
  return [(centre - spread) / denominator, (centre + spread) / denominator].map(x => Math.round(x * 1000) / 1000);
}

/** mean ± 1.96·s/√n worked out by hand, rounded as published. */
function meanByHand(values) {
  const n = values.length;
  const mean = values.reduce((a, b) => a + b, 0) / n;
  const s = Math.sqrt(values.reduce((a, x) => a + (x - mean) ** 2, 0) / (n - 1));
  const half = (1.96 * s) / Math.sqrt(n);
  return [mean, mean - half, mean + half].map(x => Math.round(x * 1000) / 1000);
}

/**
 * The AC14 scene, all Ranked Wild at gold of build 255790. Demon Hunter:
 * - L1: installations 1-5, ten games each, in the seven codes of one list. Each plays 4 against PRIEST (2 won), 1
 *   against ROGUE (won by 1-3), and 5 against WARRIOR (3 won, installations 1-4) or HUNTER (4 won and a tie,
 *   installation 5). Lengths 300, 330 ... 570 seconds and 6-10 turns twice over, for every installation;
 * - L2: 49 games of installations 6-10 (10, 10, 10, 10, 9), lost to PRIEST;
 * - L3: 60 games of installations 11-14, won against MAGE.
 * Warrior: one list of 58 games, 3 each of installations 21-26 with E.T.C.'s band and Zilliax's modules of the
 * fixture, 40 of installation 27 with another band; won and lost by turns against DRUID.
 * Returns the lengths of L1's games.
 */
function scene(kit) {
  const secs = [];
  const turns = [];
  for (let i = 1; i <= 5; i++) {
    const games = [];
    for (let k = 0; k < 4; k++) games.push({ ocls: 'PRIEST', res: k < 2 ? 'W' : 'L' });
    games.push({ ocls: 'ROGUE', res: i <= 3 ? 'W' : 'L' });
    for (let k = 0; k < 5; k++) games.push(i <= 4 ? { ocls: 'WARRIOR', res: k < 3 ? 'W' : 'L' } : { ocls: 'HUNTER', res: k < 4 ? 'W' : 'T' });
    games.forEach((g, k) => {
      secs.push(300 + 30 * k);
      turns.push(6 + (k % 5));
      kit.add(i, game({ ...g, deck: L1_CODES[(i + k) % L1_CODES.length], secs: 300 + 30 * k, turns: 6 + (k % 5) }));
    });
  }
  for (let i = 6; i <= 10; i++) for (let k = 0; k < (i === 10 ? 9 : 10); k++) kit.add(i, game({ ocls: 'PRIEST', res: 'L', deck: L2.code, secs: 400, turns: 7 }));
  for (let i = 11; i <= 14; i++) for (let k = 0; k < 15; k++) kit.add(i, game({ ocls: 'MAGE', res: 'W', deck: L3.code, secs: 500, turns: 9 }));
  const warrior = o => game({ cls: 'WARRIOR', ocls: 'DRUID', secs: 600, turns: 10, ...o });
  for (let i = 21; i <= 26; i++) for (let k = 0; k < 3; k++) kit.add(i, warrior({ res: k % 2 ? 'L' : 'W', deck: WARRIOR.code }));
  for (let k = 0; k < 40; k++) kit.add(27, warrior({ res: k % 2 ? 'L' : 'W', deck: OTHER_BAND.code }));
  return { secs, turns };
}

test('the module keeps contracts K2 and K5: view constructed-decks of metric constructed.deck, rules cons-deck-1', () => {
  const { view: checked, reason } = checkView(view, { file: 'constructed-decks.mjs' });
  assert.equal(reason, undefined);
  assert.deepEqual([checked.key, checked.metric, checked.rules, checked.line, checked.modes], ['constructed-decks', 'constructed.deck', 'cons-deck-1', 'constructed', ['ranked']]);
  assert.deepEqual(checked.nesting, { cls: 'split', arch: 'split', deck: 'split', ocls: 'split' });
  assert.deepEqual(CLASSES, ['DEATHKNIGHT', 'DEMONHUNTER', 'DRUID', 'HUNTER', 'MAGE', 'PALADIN', 'PRIEST', 'ROGUE', 'SHAMAN', 'WARLOCK', 'WARRIOR']);
});

test('AC14: of three lists - 50 games of 5 installations, 49 of 5, 60 of 4 - only the first is published, with its code, win rate, lengths and win rates against each class', () => {
  const kit = kitOf();
  const lengths = scene(kit);
  assert.equal(kit.refresh().built, true);
  assert.deepEqual(kit.logs, [], 'nothing failed');

  const a = kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'DEMONHUNTER' });
  assert.equal(a.available, true);
  assert.deepEqual([a.period.patch, a.period.window, a.period.builds], ['b255790', 'patch', [255790, 255790]]);
  assert.equal(a.data.minGames, 50);
  assert.equal(a.data.suppressed, 2, 'L2 under 50 games and L3 under 5 installations');
  assert.equal(a.data.rows.length, 1);
  const [row] = a.data.rows;

  assert.deepEqual([row.key, row.cls, row.arch, row.games, row.installs, row.quality], [L1, 'DEMONHUNTER', 'Test Demon Hunter', 50, 5, 'ok']);
  // The code: the list with the class's default hero (HERO_10, 56550) and the record's format, no sideboard.
  assert.equal(row.code, encodeDeck(listOf(L1), 'DEMONHUNTER', 'wild'));
  const read = decodeDeck(row.code);
  assert.deepEqual([read.heroes, read.fmt, deckKey(read.cards), read.sideboard.size], [[56550], 'wild', L1, 0]);

  // Won: 2 of 4 against PRIEST by each of 5, 3 against ROGUE, 3 of 5 against WARRIOR by each of 4, 4 against HUNTER:
  // 10 + 3 + 12 + 4 = 29. The tie is one of the 50 games, not of the 49 the win rate counts.
  assert.deepEqual(row.winrate, { num: 29, den: 49, value: 0.592, low: wilsonByHand(29, 49)[0], high: wilsonByHand(29, 49)[1], rankable: false });
  const [secs, secsLow, secsHigh] = meanByHand(lengths.secs);
  assert.equal(secs, 435);
  assert.deepEqual(row.secs, { n: 50, mean: secs, low: secsLow, high: secsHigh, rankable: false });
  const [turns, turnsLow, turnsHigh] = meanByHand(lengths.turns);
  assert.equal(turns, 8);
  assert.deepEqual(row.turns, { n: 50, mean: turns, low: turnsLow, high: turnsHigh, rankable: false });

  // Each opponent class by its own thresholds: PRIEST 20 games of 5 installations has a value; ROGUE 5 of 5 keeps its
  // counts only; WARRIOR (4 installations) and HUNTER (one) are null, as is every class never met.
  const [low, high] = wilsonByHand(10, 20);
  assert.deepEqual(Object.keys(row.vsClass), CLASSES);
  assert.deepEqual(row.vsClass.PRIEST, { num: 10, den: 20, value: 0.5, low, high, rankable: false });
  assert.deepEqual(row.vsClass.ROGUE, { num: 3, den: 5, value: null, low: null, high: null, rankable: false });
  for (const cls of CLASSES.filter(c => c !== 'PRIEST' && c !== 'ROGUE')) assert.equal(row.vsClass[cls], null, cls);

  // Every window of the patch holds the same games; the unknown build has none.
  for (const window of ['7d', '30d']) assert.deepEqual(kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'DEMONHUNTER', window }).data, a.data, window);
  assert.deepEqual(kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', patch: 'unknown' }).data, { minGames: 50, suppressed: null, rows: [] });
});

test('AC14: every class at once; one class; a class nobody played and a format nobody played answer as no games', () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  const all = kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold' }).data;
  // Unrankable rows by games: the Warrior list (58) before L1 (50).
  assert.deepEqual(all.rows.map(r => [r.cls, r.games]), [['WARRIOR', 58], ['DEMONHUNTER', 50]]);
  assert.equal(all.suppressed, 2);
  assert.deepEqual(kit.answer('constructed-decks', { fmt: 'wild', rank: 'all' }).data, all, 'every record is at gold');
  const warrior = kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'WARRIOR' }).data;
  assert.deepEqual([warrior.suppressed, warrior.rows.map(r => r.cls)], [0, ['WARRIOR']]);
  // Won by turns: W L W for each of 21-26 (12 of 18), 20 of 40 for 27.
  assert.deepEqual([warrior.rows[0].winrate.num, warrior.rows[0].winrate.den, warrior.rows[0].vsClass.DRUID.num], [32, 58, 32]);
  const none = { minGames: 50, suppressed: null, rows: [] };
  assert.deepEqual(kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'MAGE' }).data, none);
  assert.deepEqual(kit.answer('constructed-decks', { fmt: 'wild', rank: 'legend' }).data, none);
  assert.deepEqual(kit.answer('constructed-decks', { rank: 'gold' }).data, none, 'standard by default');
  for (const query of [{ fmt: 'classic' }, { cls: 'NEUTRAL' }, { cls: 'mage' }, { rank: 'd5' }]) {
    assert.equal(kit.request('constructed-decks', query).status, 400, JSON.stringify(query));
  }
});

test('the code carries the sideboard most installations played, from 5 of them: the band and modules of installations 21-26, not of 27 with more games', () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  const [row] = kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'WARRIOR' }).data.rows;
  const read = decodeDeck(row.code);
  assert.deepEqual([read.heroes, read.fmt, deckKey(read.cards)], [[7], 'wild', WARRIOR.key]);
  assert.equal(deckKey(read.sideboard), WARRIOR.sideboard, 'the sideboard of installations 21-26');
  assert.notEqual(WARRIOR.sideboard, OTHER_BAND.sideboard);
  const cards = listOf(WARRIOR.key);
  assert.equal(sideboardOf(row.code, cards).key, sideboardOf(WARRIOR.code, cards).key, 'owners kept');
});

test('a sideboard fewer than 5 installations played is not published: the code carries none, so it is the list alone', () => {
  const kit = kitOf();
  // 50 games of 7 installations: the fixture's sideboard by 1-4, another band by 5-7, so neither reaches 5.
  for (let i = 1; i <= 7; i++) {
    for (let k = 0; k < (i <= 4 ? 8 : 6); k++) kit.add(i, game({ cls: 'WARRIOR', deck: i <= 4 ? WARRIOR.code : OTHER_BAND.code, res: 'W' }));
  }
  kit.refresh();
  const [row] = kit.answer('constructed-decks', { fmt: 'wild', cls: 'WARRIOR' }).data.rows;
  assert.equal(row.games, 50);
  assert.equal(row.code, WARRIOR.canonical.code, 'the canonical code of B2: default hero, no sideboard');
  assert.equal(decodeDeck(row.code).sideboard.size, 0);
});

test('a sideboard that does not read gives no vote; a list played without a sideboard by most installations has none', () => {
  const kit = kitOf();
  // 60 games of 6 installations: 1-5 without a sideboard, 6 with the fixture's band in 20 games, 3 cut short and 2
  // with flag 2 (unread): none is played by the most installations.
  for (let i = 1; i <= 5; i++) for (let k = 0; k < 7; k++) kit.add(i, game({ cls: 'WARRIOR', deck: caseOf('warrior-no-sideboard').code }));
  for (let k = 0; k < 20; k++) kit.add(6, game({ cls: 'WARRIOR', deck: WARRIOR.code }));
  for (let k = 0; k < 5; k++) kit.add(k + 1, game({ cls: 'WARRIOR', deck: caseOf(k < 3 ? 'warrior-sideboard-cut-short' : 'warrior-sideboard-flag-2').code }));
  kit.refresh();
  const [row] = kit.answer('constructed-decks', { fmt: 'wild', cls: 'WARRIOR' }).data.rows;
  assert.equal(row.games, 60);
  assert.equal(row.code, WARRIOR.canonical.code);
});

test('sideboardOf reads the owner of every sideboard card; canonicalCode writes it back, and the deck reader agrees', () => {
  const cards = listOf(WARRIOR.key);
  const side = sideboardOf(WARRIOR.code, cards);
  assert.equal(side.entries.length, 6);
  assert.equal(new Set(side.entries.map(e => e.owner)).size, 2, "E.T.C.'s band and Zilliax's modules");
  assert.ok(side.entries.every(e => cards.has(e.owner)));
  assert.equal(deckKey(new Map(side.entries.map(e => [e.dbf, e.copies]))), WARRIOR.sideboard);
  const code = canonicalCode(cards, 'WARRIOR', 'wild', side);
  const read = decodeDeck(code);
  assert.deepEqual([read.heroes, read.fmt, deckKey(read.cards), deckKey(read.sideboard)], [[7], 'wild', WARRIOR.key, WARRIOR.sideboard]);
  assert.equal(sideboardOf(code, cards).key, side.key);
  assert.equal(canonicalCode(cards, 'WARRIOR', 'wild', null), WARRIOR.canonical.code);
  assert.equal(canonicalCode(cards, 'WARRIOR', 'wild', sideboardOf(caseOf('warrior-no-sideboard').code, cards)), WARRIOR.canonical.code);

  assert.equal(sideboardOf(caseOf('warrior-no-sideboard').code, cards).key, '');
  assert.equal(sideboardOf(caseOf('dh-no-tail').code, listOf(L1)).key, '');
  assert.equal(sideboardOf(caseOf('warrior-sideboard-cut-short').code, cards), null);
  assert.equal(sideboardOf(caseOf('warrior-sideboard-flag-2').code, cards), null);
  // An owner the main deck does not hold is no sideboard of this list.
  assert.equal(sideboardOf(WARRIOR.code, listOf(L1)), null);
  for (const bad of ['', 'not base64', 'AAEBAQ==']) assert.equal(sideboardOf(bad, cards), null, bad);
});

test("a code naming a hero of another class is a deck held from an earlier game: the game counts in its class, not as that list", () => {
  const kit = kitOf();
  scene(kit);
  // Five Mage games of five installations with L1's code (a Demon Hunter hero): no Mage list, and L1 keeps 50 games.
  for (let i = 31; i <= 35; i++) kit.add(i, game({ cls: 'MAGE', deck: caseOf('dh-standard').code }));
  assert.equal(deckFits({ heroes: new Map([[56550, 'DEMONHUNTER']]) }, caseOf('dh-standard').code, 'MAGE'), false);
  kit.refresh();
  const mage = kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'MAGE' }).data;
  assert.deepEqual(mage, { minGames: 50, suppressed: 0, rows: [] }, 'the class is published (5 installations) and has no list');
  const dh = kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'DEMONHUNTER' }).data;
  assert.deepEqual([dh.rows[0].games, dh.suppressed], [50, 2]);
});

test('a number needs 5 installations among its own games: one installation\'s ties leave the win rate of 4 null, the list stays', () => {
  const kit = kitOf();
  // 50 games of installations 1-5: 1-4 win and lose by turns, 5 ties all ten. The list and its lengths are of five
  // installations; its won or lost games are of four.
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 10; k++) kit.add(i, game({ deck: L1_CODES[k % 7], res: i === 5 ? 'T' : k % 2 ? 'L' : 'W', secs: 600, turns: 9 }));
  }
  kit.refresh();
  const [row] = kit.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data.rows;
  assert.deepEqual([row.games, row.installs, row.winrate, row.quality], [50, 5, null, 'small_sample']);
  assert.deepEqual([row.secs.n, row.secs.mean, row.turns.mean], [50, 600, 9]);
});

test('the games of a class minus its published lists cannot single out a few games: the list is hidden', () => {
  const kit = kitOf();
  // L1 alone: 50 games of installations 1-5. With 5 more games of installation 6 (L2), the class minus L1 is one
  // installation's 5 games: L1 is hidden and counts in suppressed. With 5 more of installations 7-10 the rest is
  // 10 games of 5 installations, and L1 is listed.
  const l1 = (kitNow) => { for (let i = 1; i <= 5; i++) for (let k = 0; k < 10; k++) kitNow.add(i, game({ deck: L1_CODES[k % 7], res: 'W' })); };
  const hidden = kitOf();
  l1(hidden);
  for (let k = 0; k < 5; k++) hidden.add(6, game({ deck: L2.code, res: 'L' }));
  hidden.refresh();
  assert.deepEqual(hidden.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data, { minGames: 50, suppressed: 2, rows: [] });

  l1(kit);
  for (let k = 0; k < 5; k++) kit.add(6, game({ deck: L2.code, res: 'L' }));
  for (let i = 7; i <= 10; i++) kit.add(i, game({ deck: L3.code, res: 'L' }), game({ res: 'L' }));
  kit.refresh();
  const shown = kit.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data;
  assert.deepEqual([shown.rows.map(r => r.games), shown.suppressed], [[50], 2], 'L1 listed; L2 and L3 counted, the games without a code are no list');
});

test('a class whose games the nesting check hides lists nothing, though its list would pass by itself', () => {
  const kit = kitOf();
  // Demon Hunter: L1 in 50 games of installations 1-5 and L2 in 20 of installations 6-10; Mage: 3 games of
  // installation 11. The slice minus Demon Hunter, its only published class, is those 3 games: the class is hidden.
  // L1 alone would pass (the slice minus L1 is 23 games of 6 installations), but a hidden class lists nothing.
  for (let i = 1; i <= 5; i++) for (let k = 0; k < 10; k++) kit.add(i, game({ deck: L1_CODES[k % 7], res: 'W' }));
  for (let i = 6; i <= 10; i++) for (let k = 0; k < 4; k++) kit.add(i, game({ deck: L2.code, res: 'L' }));
  for (let k = 0; k < 3; k++) kit.add(11, game({ cls: 'MAGE', res: 'W' }));
  kit.refresh();
  assert.deepEqual(kit.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data, { minGames: 50, suppressed: null, rows: [] });
  // The slice is published (73 games of 11 installations); it counts the lists of the classes it shows: none.
  assert.deepEqual(kit.answer('constructed-decks', { fmt: 'wild' }).data, { minGames: 50, suppressed: 0, rows: [] });
});

test('a win rate against a class is hidden when the list minus its published cells would be one installation\'s games', () => {
  const kit = kitOf();
  // 50 games of installations 1-5, 49 against PRIEST and installation 5's last one against ROGUE: the list minus
  // PRIEST's cell is that one game, so the cell is hidden. Every other number of the row stays.
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 9; k++) kit.add(i, game({ deck: L1_CODES[k % 7], ocls: 'PRIEST', res: k % 2 ? 'L' : 'W' }));
    kit.add(i, game({ deck: L1_CODES[0], ocls: i === 5 ? 'ROGUE' : 'PRIEST', res: 'W' }));
  }
  kit.refresh();
  let [row] = kit.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data.rows;
  assert.equal(row.vsClass.PRIEST, null);
  assert.equal(row.vsClass.ROGUE, null);
  assert.deepEqual([row.winrate.num, row.winrate.den], [30, 50]);

  // Each of 1-5 plays its tenth game against ROGUE and installation 6 plays the list 5 times against ROGUE: the list
  // minus PRIEST's cell is 10 games of 6 installations, and both cells show.
  const kit2 = kitOf();
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 9; k++) kit2.add(i, game({ deck: L1_CODES[k % 7], ocls: 'PRIEST', res: k % 2 ? 'L' : 'W' }));
    kit2.add(i, game({ deck: L1_CODES[0], ocls: 'ROGUE', res: 'W' }));
  }
  for (let k = 0; k < 5; k++) kit2.add(6, game({ deck: L1_CODES[1], ocls: 'ROGUE', res: 'L' }));
  kit2.refresh();
  [row] = kit2.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data.rows;
  assert.equal(row.games, 55);
  assert.deepEqual([row.vsClass.PRIEST.num, row.vsClass.PRIEST.den], [25, 45]);
  assert.deepEqual([row.vsClass.ROGUE.num, row.vsClass.ROGUE.den], [5, 10]);
});

test('rankable lists come first, by win rate; the rest below them, by games', () => {
  const kit = kitOf();
  // L1: 400 games of 8 installations, 200 won (half-width 0.049: rankable). L2: 60 games of 6, 48 won (0.8, not
  // rankable). L3: 70 games of 7, 7 won. The class's games minus the lists is none.
  for (let k = 0; k < 400; k++) kit.add(1 + (k % 8), game({ deck: L1_CODES[k % 7], res: k % 2 ? 'L' : 'W' }));
  for (let k = 0; k < 60; k++) kit.add(11 + (k % 6), game({ deck: L2.code, res: k < 48 ? 'W' : 'L' }));
  for (let k = 0; k < 70; k++) kit.add(21 + (k % 7), game({ deck: L3.code, res: k < 7 ? 'W' : 'L' }));
  kit.refresh();
  const rows = kit.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data.rows;
  assert.deepEqual(rows.map(r => [r.key, r.winrate.value, r.winrate.rankable]), [[L1, 0.5, true], [L3.key, 0.1, false], [L2.key, 0.8, false]]);
});

test('a forget withdraws both views of C3 as a whole, Warrior without the installation too; the next publication counts without it, and its list drops under 50 games', () => {
  const kit = recordsKit({ views: [view, cardsView], derivers: [deckProducer, archetypes], patches: PATCHES });
  scene(kit);
  kit.refresh();
  const DH = { fmt: 'wild', cls: 'DEMONHUNTER' };
  const WARRIOR_GOLD = { fmt: 'wild', rank: 'gold', cls: 'WARRIOR' };
  assert.equal(kit.answer('constructed-decks', DH).data.rows.length, 1);
  // The cards count L1 alone: L2 passes by itself, but its archetype (none) is L3 besides, 60 games of 4 installations.
  const cards = kit.answer('constructed-cards', DH).data;
  assert.deepEqual([cards.games, cards.installs], [50, 5]);
  const warrior = { decks: kit.answer('constructed-decks', WARRIOR_GOLD).data, cards: kit.answer('constructed-cards', WARRIOR_GOLD).data };
  assert.deepEqual(warrior.decks.rows.map(r => [r.key, r.games, r.installs]), [[WARRIOR.key, 58, 7]]);
  assert.deepEqual([warrior.cards.games, warrior.cards.installs], [58, 7]);

  kit.forget(1);
  // Installation 1 played L1, a Demon Hunter list, at gold: every slice of both views goes, Warrior and a Standard class
  // nobody played too.
  for (const key of ['constructed-decks', 'constructed-cards']) {
    for (const q of [DH, { ...DH, rank: 'gold' }, WARRIOR_GOLD, { cls: 'MAGE' }]) {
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
  const after = kit.answer('constructed-decks', DH).data;
  assert.deepEqual([after.rows.length, after.suppressed], [0, 3], 'L1 has 40 games of 4 installations');
  // No Demon Hunter list counts for the cards now: L1 is of 4 installations, L2's archetype still has L3 besides.
  assert.deepEqual(kit.answer('constructed-cards', DH).data, { games: null, installs: null, quality: 'small_sample', rows: [] });
  assert.deepEqual({ decks: kit.answer('constructed-decks', WARRIOR_GOLD).data, cards: kit.answer('constructed-cards', WARRIOR_GOLD).data }, warrior,
    'Warrior as it was');
});

test('no code a player sent with a hero skin, no install id and no record id reaches the snapshot', () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  const text = kit.db.prepare("SELECT body FROM snap WHERE mode = 'records:constructed-decks'").get().body;
  assert.equal(text.includes(caseOf('dh-hero-skin').code), false);
  for (const i of [1, 5, 21, 27]) assert.equal(text.includes(install(i)), false);
  assert.equal(/[0-9a-f]{32}/.test(text), false);
});

test('the golden answer is the route\'s answer for the AC14 scene (OwnDecksTests reads the same file)', () => {
  const kit = kitOf();
  scene(kit);
  kit.refresh();
  const answer = kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold' });
  assert.equal(answer.published, NOW);
  if (process.env.HP_REGEN_GOLDEN === '1') writeFileSync(GOLDEN, `${JSON.stringify(answer, null, 2)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(GOLDEN, 'utf8')), answer);
});

// Round 2 (review m2, QA Q3 and Q4): every number on a group of its own records, worked out by hand and audited
// (records-audit.mjs) where a subtraction is at stake.
const label = r => `i${r.iid} ${r.rank ?? '-'} ${r.res} ${r.ocls ?? '-'}`;
/**
 * The audit of what the win rates stand on: the won or lost games of each list and cell. A list's games and its won or
 * lost games differ by its ties, a count without a result that no check compares (`n` is no nesting coordinate; the
 * smallSample rule of constructed.deck in docs/analytics-metrics.json says so), so this audit leaves the rows' games out.
 */
const auditResults = (kit, pool, queries) => disclosures(pool.records, publishedC3(kit, queries, new Set()).filter(g => /won or lost| vs /.test(g.name)), { label });

test('m2: a list\'s won or lost games are a group of their own: all − gold cannot give one installation\'s wins through ties', () => {
  const kit = kitOf();
  const pool = auditPool(kit);
  pool.spread(game, { deck: L1_CODES[0], rank: 'gold', games: 50, installs: 5, wins: 25, from: 1 });
  pool.spread(game, { deck: L1_CODES[0], rank: 'silver', res: 'T', games: 10, installs: 5, from: 6 });
  pool.spread(game, { deck: L1_CODES[0], rank: 'silver', games: 2, installs: 1, wins: 2, from: 11 });
  pool.spread(game, { rank: 'gold', games: 10, installs: 5, from: 12 });
  kit.refresh();
  // By hand: L1 at all is 62 games of installations 1-11, at gold 50 of 1-5; all − gold is 12 games of 6 installations
  // (the class keeps 10 games of 12-16 without a list at gold). Their win rates count 52 and 50 won or lost games: all −
  // gold is installation 11's 2 wins of 2. The gold row's won or lost games go, as do the class's at gold (60 against 62
  // at all) that constructed-classes would publish (review m2: in round 1 the gold row had 25 of 50). No game at gold is
  // a tie, so the row's games and the class's are those same records, and they go too, the gold slice whole (A6 round 4:
  // one set of records, one fate; round 3 listed the gold row without a win rate).
  const answer = rank => kit.answer('constructed-decks', { fmt: 'wild', rank, cls: 'DEMONHUNTER' }).data;
  const all = answer('all').rows[0];
  assert.deepEqual([all.games, all.winrate.num, all.winrate.den], [62, 27, 52]);
  assert.deepEqual(answer('gold'), { minGames: 50, suppressed: null, rows: [] });
  const queries = ['all', 'gold', 'silver'].map(rank => ({ fmt: 'wild', rank, cls: 'DEMONHUNTER' }));
  assert.deepEqual(auditResults(kit, pool, queries), []);
});

test('archetypes: a list is hidden when the other games of its archetype, which constructed-archetypes publishes, are one installation\'s', () => {
  // L1 and L2 (one card swapped) are one archetype here, as the dictionary would call both; the stand-in for
  // constructed-classes and constructed-archetypes counts the same records by it.
  const ARCH = 'Test Demon Hunter';
  const sameArchetype = { name: 'archetypes', order: 20, version: 'arch-test',
    derive: rec => { rec.d.arch = rec.d.deckKey === L1 || rec.d.deckKey === L2.key ? ARCH : null; } };
  const kit = recordsKit({ views: [view, archetypesView()], derivers: [deckProducer, sameArchetype], patches: PATCHES });
  const pool = auditPool(kit);
  pool.spread(game, { deck: L1_CODES[0], tag: 'L1', games: 50, installs: 5, wins: 25, from: 1 });
  pool.spread(game, { deck: L2.code, tag: 'L2', games: 3, installs: 1, wins: 3, from: 6 });
  pool.spread(game, { games: 10, installs: 5, from: 7 });
  kit.refresh();
  // By hand: the archetype is L1's 50 games and L2's 3 of installation 6, the class 63 games of 11 installations. The
  // class minus L1 is 13 games of 6 installations, but the archetype minus L1 is installation 6's 3 wins: L1 is hidden
  // by the view's archetype group {fmt, rank, cls, arch}, the stand-in's (round 1 listed it).
  const gold = { fmt: 'wild', rank: 'gold' };
  assert.deepEqual(archetypeRows(kit, gold), ['DEMONHUNTER', `DEMONHUNTER/${ARCH}`, 'DEMONHUNTER/-']);
  assert.deepEqual(kit.answer('constructed-decks', { ...gold, cls: 'DEMONHUNTER' }).data, { minGames: 50, suppressed: 2, rows: [] });
  const queries = [gold, { fmt: 'wild', rank: 'all' }];
  const archOf = rec => (rec.tag === 'L1' || rec.tag === 'L2' ? ARCH : null);
  assert.deepEqual(disclosures(pool.records, [...publishedC3(kit, queries.map(q => ({ ...q, cls: 'DEMONHUNTER' })), new Set()),
    ...publishedArchetypes(kit, queries, archOf)], { label }), []);
});

test('m2, S4: a tie is no part of the cells against each class: they split the won or lost games, and one tie hides none', () => {
  const kit = kitOf();
  const opponents = ['PRIEST', 'ROGUE', 'WARRIOR', 'HUNTER', 'MAGE', 'DRUID'];
  // Ten installations, each 5 games against PRIEST, ROGUE, WARRIOR and HUNTER and one against MAGE and DRUID (220 won
  // or lost, every cell of 10 installations), one tie of installation 1 against PRIEST, and 10 games without a list.
  for (let i = 1; i <= 10; i++) {
    opponents.forEach((ocls, j) => { for (let k = 0; k < (j < 4 ? 5 : 1); k++) kit.add(i, game({ deck: L1_CODES[0], ocls, res: (i + k) % 2 ? 'L' : 'W' })); });
  }
  kit.add(1, game({ deck: L1_CODES[0], ocls: 'PRIEST', res: 'T' }));
  for (let i = 11; i <= 15; i++) kit.add(i, game({ res: 'L' }), game({ res: 'L' }));
  kit.refresh();
  // The cells add up to the 220 won or lost games exactly. In round 1 they split the list's 221 games, the rest was the
  // tie, one game, and the smallest cell (MAGE or DRUID, 10 games) was hidden.
  const [row] = kit.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data.rows;
  assert.deepEqual([row.games, row.winrate.den], [221, 220]);
  assert.deepEqual(opponents.map(ocls => row.vsClass[ocls]?.den ?? null), [50, 50, 50, 50, 10, 10]);
});

test('QA Q3: a mean needs 5 installations among the games with its field: without installation 5\'s seconds, secs is null and turns is not', () => {
  const kit = kitOf();
  for (let i = 1; i <= 5; i++) {
    for (let k = 0; k < 10; k++) kit.add(i, game({ deck: L1_CODES[k % 7], res: k % 2 ? 'L' : 'W', turns: 9, ...(i === 5 ? {} : { secs: 600 }) }));
  }
  kit.refresh();
  // The list is 50 games of 5 installations; its seconds are 40 games of installations 1-4.
  const [row] = kit.answer('constructed-decks', { fmt: 'wild', cls: 'DEMONHUNTER' }).data.rows;
  assert.deepEqual([row.games, row.secs, row.turns.n, row.turns.mean, row.quality], [50, null, 50, 9, 'small_sample']);
});

test('QA Q4: while a slice\'s totals are hidden its answer of every class is a slice nobody played; a class still shown keeps its own', () => {
  const kit = kitOf();
  // Today (7 days): L1, 50 games of installations 1-5, and Priest, 20 games of 6-10; ten days ago (30 days, not 7):
  // Mage, 3 games of installation 11. 30d − 7d is those 3 games: the 7-day slice goes. Its classes then make all of it,
  // so the smaller, Priest, goes too (and its 30-day twin); Demon Hunter stays in both windows.
  for (let i = 1; i <= 5; i++) for (let k = 0; k < 10; k++) kit.add(i, game({ deck: L1_CODES[k % 7], res: 'W' }));
  for (let i = 6; i <= 10; i++) for (let k = 0; k < 4; k++) kit.add(i, game({ cls: 'PRIEST', res: 'L' }));
  for (let k = 0; k < 3; k++) kit.add(11, game({ cls: 'MAGE', day: TODAY - 10 }));
  kit.refresh();
  const answer = (window, cls) => kit.answer('constructed-decks', { fmt: 'wild', window, ...(cls ? { cls } : {}) }).data;
  assert.deepEqual(answer('7d'), { minGames: 50, suppressed: null, rows: [] });
  assert.deepEqual(answer('7d', 'DEMONHUNTER').rows.map(r => [r.key, r.games]), [[L1, 50]]);
  assert.deepEqual(answer('7d', 'PRIEST'), { minGames: 50, suppressed: null, rows: [] });
  assert.deepEqual([answer('30d').suppressed, answer('30d').rows.map(r => r.games)], [0, [50]]);
});

// A6 round 4: the noise on published counts (docs/analytics-records.md, "Noise").
const QUERIES = [{ fmt: 'wild', rank: 'gold' }, ...['DEMONHUNTER', 'WARRIOR'].map(cls => ({ fmt: 'wild', rank: 'gold', cls }))];
const noisyKit = (key, first = () => {}) => {
  const kit = recordsKit({ views: [view], derivers: [deckProducer, archetypes], patches: PATCHES, noise: key });
  first(kit);
  scene(kit);
  kit.refresh();
  return kit;
};

/** The rows of an answer by their list, not their place: the rows are sorted by published counts (handover-A6, §16). */
const LIST_NAMES = new Map([[L1, 'L1'], [L2.key, 'L2'], [WARRIOR.key, 'WARRIOR']]);
const byList = data => ({ ...data, rows: Object.fromEntries(data.rows.map(r => [LIST_NAMES.get(r.key) ?? r.key, r])) });

test('A6 round 5: every count of a list moves with the noise, its installations too; suppressed and the threshold stay', () => {
  // A list's games were published as they are on round 3 (games: row.games), and its installations until round 5
  // (installs: row.installs.size), so a reader subtracted them exactly.
  assert.deepEqual(steadyNumbers(key => noisyKit(key), kit => QUERIES.map(q => byList(kit.answer('constructed-decks', q).data))),
    ['*.minGames', '*.suppressed']);
});

test('A6 round 4: the noise of a list does not hang on the order the pass meets the installations', () => {
  // One Standard game of another installation, read before the scene: no Wild group holds it. Numbering the
  // installations by the order the pass met them gave every Wild group another key, and its counts other shifts.
  const plain = noisyKit(NOISE_KEY);
  const after = noisyKit(NOISE_KEY, kit => kit.add(99, game({ fmt: 'standard', deck: L1_CODES[0] })));
  for (const q of QUERIES.slice(1)) assert.deepEqual(after.answer('constructed-decks', q).data, plain.answer('constructed-decks', q).data, q.cls);
  [plain, after].forEach(kit => kit.close());
});

// A6 round 5 (handover-A6, section 16): the groups of a list made after the pass carry their records' hash (review m9).
test('A6 round 5, review m9: two lists of the same games per installation keep their own won or lost games and lengths', () => {
  // Installations 1-5 play 12 games of L1 and 12 of L2 each, half won, with lengths: the lists' won or lost games and
  // games with seconds and turns, filled after the pass, have the same counts per installation in both lists. Without
  // the records' hash the check took L2's for L1's records (the same records publish the same numbers): L2's win rate
  // and lengths counted L1's games.
  const build = key => {
    const kit = recordsKit({ views: [view], derivers: [deckProducer, archetypes], patches: PATCHES, noise: key });
    for (let i = 1; i <= 5; i++) {
      for (const deck of [L1_CODES[0], L2.code]) {
        for (let k = 0; k < 12; k++) kit.add(i, game({ deck, res: k % 2 ? 'L' : 'W', secs: 300 + 10 * k, turns: 5 + (k % 4) }));
      }
    }
    kit.refresh();
    return kit;
  };
  const games = [];
  for (let k = 1; k <= 8; k++) {
    const kit = build(`${k}`.repeat(64));
    const rows = byList(kit.answer('constructed-decks', { fmt: 'wild', rank: 'gold', cls: 'DEMONHUNTER' }).data).rows;
    for (const r of [rows.L1, rows.L2]) assert.deepEqual([r.winrate.den, r.secs.n, r.turns.n], [r.games, r.games, r.games], `key ${k}`);
    games.push([rows.L1.games, rows.L2.games]);
    kit.close();
  }
  // The two lists are told apart: their counts differ under some keys.
  assert.ok(games.some(([a, b]) => a !== b), JSON.stringify(games));
});

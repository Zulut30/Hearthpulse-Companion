// The records of AC13 (TASK-2026-11-26-pro-collection C2) for the tests of constructed-archetypes, -classes and
// -matchups, with an archetypes deriver of the test, so that every number is worked out by hand from `scenario`.
// golden/<view>.json holds the pass's answers; OwnConstructedMetaTests reads them. After a change of a view:
//   HP_REGEN_GOLDEN=1 node --test server/pool/test/view-constructed-*.test.mjs
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import * as archetypes from '../node/records/views/constructed-archetypes.mjs';
import * as classes from '../node/records/views/constructed-classes.mjs';
import * as matchups from '../node/records/views/constructed-matchups.mjs';
import { TODAY, ranked, recordsKit } from './records-kit.mjs';

export const BUILD = 255790;
/** One balance patch, 10 days old: the windows 34.2.0 patch, 7d and 30d, and the unknown build's 30 days. */
export const PATCHES = Object.freeze({ v: 1, lines: { constructed: [{ id: '34.2.0', fromBuild: BUILD, fromDay: TODAY - 10 }] } });

/** Deck codes of the test (any text the record's deck pattern takes) and the archetype each is. */
export const DECKS = Object.freeze({
  spell: 'SPELLMAGE0001', oddMage: 'ODDMAGE00001', control: 'CONTROLPRIEST01', big: 'BIGPRIEST0001', shadow: 'SHADOWPRIEST01', rogue: 'ROGUEDECK0001',
});
const OWN = new Map([[DECKS.spell, 'Spell Mage'], [DECKS.control, 'Control Priest'], [DECKS.big, 'Big Priest'], [DECKS.shadow, 'Shadow Priest']]);
/** The first card an opponent showed and the archetype it names; TEST_VAGUE names none. */
const SEEN = new Map([['TEST_AGGRO', 'Aggro Paladin'], ['TEST_WALL', 'Control Warrior']]);

/**
 * The archetypes deriver of these tests: rec.d.arch from the deck code, rec.d.oarch from the first card of oplays.
 * Like the real one it never reads the client's `oarch`.
 */
export const archetypesByHand = Object.freeze({
  name: 'archetypes', order: 20, version: 'arch-test-1',
  derive(rec) {
    rec.d.arch = OWN.get(rec.body.deck) ?? null;
    rec.d.oarch = SEEN.get(rec.body.oplays?.[0]?.[1]) ?? null;
  },
});

/**
 * A kit with the three Constructed views, as the pool's pass runs them (the nesting check ties their groups), and an
 * archetypes deriver: this file's by default.
 */
export const constructedKit = (deriver = archetypesByHand) => recordsKit({ views: [classes, archetypes, matchups], derivers: [deriver], patches: PATCHES });

/** A Ranked Standard gold game of the patch, with the client's own guess of the opponent's archetype, which no view reads. */
const game = (cls, deck, [first, res], [ocls, card]) => ranked({ cls, deck, first, res, ocls, oplays: [[1, card]], oarch: 'Aggro Paladin', build: BUILD });

/**
 * Stores the records of AC13 in a records kit. Per installation:
 *
 * | install | class, deck | games: going first (F) or with the Coin (C), result, opponent's class and card |
 * |---|---|---|
 * | 1-5 | MAGE, Spell Mage | F W PALADIN aggro · F L PALADIN aggro · C W WARRIOR wall · C W WARRIOR vague |
 * | 1-5 | MAGE, unrecognised | F W PALADIN aggro · F L PALADIN aggro · C L PALADIN aggro · C L PALADIN aggro |
 * | 6-10 | PRIEST, Control Priest | F W PALADIN aggro · F W WARRIOR wall · C L PALADIN aggro · C T WARRIOR wall |
 * | 11-15 | ROGUE, unrecognised | F W PALADIN vague · C L WARRIOR vague (11 and 12: DRUID) |
 *
 * 70 games of 15 installations. Besides them, records no view counts in this slice: three Wild MAGE games of
 * installations 1-3 (a Wild slice of three installations publishes nothing), five Classic games, five Casual games and
 * five Ranked Standard games without a class, of installations 1-5.
 */
export function scenario(kit) {
  for (let n = 1; n <= 5; n++) {
    kit.add(n,
      game('MAGE', DECKS.spell, [true, 'W'], ['PALADIN', 'TEST_AGGRO']), game('MAGE', DECKS.spell, [true, 'L'], ['PALADIN', 'TEST_AGGRO']),
      game('MAGE', DECKS.spell, [false, 'W'], ['WARRIOR', 'TEST_WALL']), game('MAGE', DECKS.spell, [false, 'W'], ['WARRIOR', 'TEST_VAGUE']),
      game('MAGE', DECKS.oddMage, [true, 'W'], ['PALADIN', 'TEST_AGGRO']), game('MAGE', DECKS.oddMage, [true, 'L'], ['PALADIN', 'TEST_AGGRO']),
      game('MAGE', DECKS.oddMage, [false, 'L'], ['PALADIN', 'TEST_AGGRO']), game('MAGE', DECKS.oddMage, [false, 'L'], ['PALADIN', 'TEST_AGGRO']));
  }
  for (let n = 6; n <= 10; n++) {
    kit.add(n,
      game('PRIEST', DECKS.control, [true, 'W'], ['PALADIN', 'TEST_AGGRO']), game('PRIEST', DECKS.control, [true, 'W'], ['WARRIOR', 'TEST_WALL']),
      game('PRIEST', DECKS.control, [false, 'L'], ['PALADIN', 'TEST_AGGRO']), game('PRIEST', DECKS.control, [false, 'T'], ['WARRIOR', 'TEST_WALL']));
  }
  for (let n = 11; n <= 15; n++) {
    kit.add(n, game('ROGUE', DECKS.rogue, [true, 'W'], ['PALADIN', 'TEST_VAGUE']),
      game('ROGUE', DECKS.rogue, [false, 'L'], [n <= 12 ? 'DRUID' : 'WARRIOR', 'TEST_VAGUE']));
  }
  for (let n = 1; n <= 3; n++) kit.add(n, { ...game('MAGE', DECKS.spell, [true, 'W'], ['PALADIN', 'TEST_AGGRO']), fmt: 'wild' });
  for (let n = 1; n <= 5; n++) {
    kit.add(n, { ...game('MAGE', DECKS.spell, [true, 'W'], ['PALADIN', 'TEST_AGGRO']), fmt: 'classic' },
      { ...game('MAGE', DECKS.spell, [true, 'W'], ['PALADIN', 'TEST_AGGRO']), mode: 'casual' },
      { ...game('MAGE', DECKS.spell, [true, 'W'], ['PALADIN', 'TEST_AGGRO']), cls: undefined });
  }
}

const CASES = new URL('./fixtures/archetype-cases.json', import.meta.url);
const CASE_ANSWERS = new URL('./golden/archetypes-agreement.json', import.meta.url);
let cases = null;
/**
 * The B1 agreement cases with the archetypes their golden answers name ({mode, fmt, cls, cards, deck, ocls, oplays,
 * arch, oarch}), and the cards of each deck code.
 */
function casesOf() {
  if (cases) return cases;
  const answers = JSON.parse(readFileSync(CASE_ANSWERS, 'utf8')).answers;
  const records = JSON.parse(readFileSync(CASES, 'utf8')).records.map((r, i) => ({ ...r, arch: answers[i][0], oarch: answers[i][1] }));
  cases = { records, cards: new Map(records.filter(r => typeof r.deck === 'string').map(r => [r.deck, r.cards])) };
  return cases;
}
const bump = (map, key) => map.set(key, (map.get(key) ?? 0) + 1);

/**
 * The B1 agreement cases (fixtures/archetype-cases.json) as Ranked records for the real archetypes deriver. Their decks
 * are partial lists that the deck deriver's rules refuse, so `deck` gives the deriver the cards the fixture lists for a
 * code, as derive-archetypes.test.mjs does; derive/archetypes.mjs then names both archetypes as in the golden answers.
 */
export const caseRecords = Object.freeze({
  deck: Object.freeze({
    name: 'deck', order: 10, version: 'deck-cases',
    derive(rec) {
      const listed = casesOf().cards.get(rec.body.deck);
      rec.d.cards = listed ? new Map(listed) : null;
      rec.d.deckKey = null;
    },
  }),
  /**
   * Adds every Ranked Standard and Wild case once per installation 1..copies (a gold game going first, won) and returns
   * what each format should count, by the golden answers: {archetypes: 'CLS|arch' -> cases, classes: 'CLS' -> cases,
   * classPairs: 'CLS|OCLS' -> cases, archetypePairs: 'arch|oarch' -> cases (both named)}.
   */
  add(kit, copies) {
    const expected = {};
    for (const r of casesOf().records) {
      if (r.mode !== 'ranked' || (r.fmt !== 'standard' && r.fmt !== 'wild')) continue;
      for (let n = 1; n <= copies; n++) kit.add(n, ranked({ fmt: r.fmt, cls: r.cls, ocls: r.ocls, deck: r.deck, oplays: r.oplays }));
      if (typeof r.cls !== 'string') continue;
      const t = expected[r.fmt] ??= { archetypes: new Map(), classes: new Map(), classPairs: new Map(), archetypePairs: new Map() };
      bump(t.archetypes, `${r.cls}|${r.arch}`);
      bump(t.classes, r.cls);
      if (typeof r.ocls !== 'string') continue;
      bump(t.classPairs, `${r.cls}|${r.ocls}`);
      if (r.arch !== null && r.oarch !== null) bump(t.archetypePairs, `${r.arch}|${r.oarch}`);
    }
    return expected;
  },
});

/** The Wilson score interval worked out apart from the code under test (z = 1.96). */
export function wilsonByHand(k, n) {
  const z = 1.96;
  const p = k / n;
  const denominator = 1 + (z * z) / n;
  const centre = p + (z * z) / (2 * n);
  const spread = z * Math.sqrt((p * (1 - p)) / n + (z * z) / (4 * n * n));
  return [Math.max(0, (centre - spread) / denominator), Math.min(1, (centre + spread) / denominator)];
}

const r3 = x => Math.round(x * 1000) / 1000;

/** RATE of K4 for k of n by hand: from 10 games a value, its interval and whether a half-width of 5 points or less ranks it. */
export function rateByHand(k, n) {
  if (n < 10) return { num: k, den: n, value: null, low: null, high: null, rankable: false };
  const [low, high] = wilsonByHand(k, n);
  return { num: k, den: n, value: r3(k / n), low: r3(low), high: r3(high), rankable: (high - low) / 2 <= 0.05 + 1e-9 };
}

/**
 * The golden file of a view: {v, view, answers: [{query, answer}]}, each answer the route's K4 envelope for its query.
 * Compared with the file, or written to it under HP_REGEN_GOLDEN=1.
 */
export function golden(view, answers) {
  const file = new URL(`./golden/${view}.json`, import.meta.url);
  const value = { v: 1, view, made: 'server/pool/test/constructed-records.mjs (AC13 records), view-' + view + '.test.mjs', answers };
  if (process.env.HP_REGEN_GOLDEN === '1') writeFileSync(file, JSON.stringify(value, null, 2) + '\n');
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), value, `golden/${view}.json is the pass's answer (HP_REGEN_GOLDEN=1 remakes it)`);
}

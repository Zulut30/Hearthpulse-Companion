// The view constructed-choices (metric constructed.choice, rules choice-1; TASK-2026-11-26-pro-collection C4, AC15):
// choices from a source card in Ranked records, per format and rank bucket. Every expectation is worked out by hand in
// the comments; intervals by a Wilson formula written out here, not taken from the code under test. The golden answer
// (golden/constructed-choices.json) is also read by the app's parser test (OwnChoicesTests); remake it with
// HP_REGEN_CHOICES=1 after a deliberate change.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import test from 'node:test';
import * as choicesView from '../node/records/views/constructed-choices.mjs';
import { checkView } from '../node/records/loader.mjs';
import { steadyNumbers } from './records-audit.mjs';
import { ranked, recordsKit } from './records-kit.mjs';

const VIEW = 'constructed-choices';
const GOLDEN = new URL('./golden/constructed-choices.json', import.meta.url);
const NONE = { sources: [] };

/** A choice row as the app sends it: [turn, kind, source, offered, picked]. */
const choice = (source, offered, picked, kind = 'discover', turn = 3) => [turn, kind, source, offered, picked];

const r3 = x => Math.round(x * 1000) / 1000;
/** RATE by hand: counts always; value and Wilson interval (z = 1.96) from 10 in the denominator; rankable within ±5 points. */
function RATE(num, den) {
  if (den < 10) return { num, den, value: null, low: null, high: null, rankable: false };
  const z2 = 1.96 * 1.96;
  const p = num / den;
  const centre = (p + z2 / (2 * den)) / (1 + z2 / den);
  const half = 1.96 * Math.sqrt(p * (1 - p) / den + z2 / (4 * den * den)) / (1 + z2 / den);
  const low = Math.max(0, centre - half);
  const high = Math.min(1, centre + half);
  return { num, den, value: r3(p), low: r3(low), high: r3(high), rankable: (high - low) / 2 <= 0.05 + 1e-9 };
}
const option = (card, offered, picked, winrate) => ({
  card, offered, picked, winrate,
  quality: picked?.value !== null && picked?.value !== undefined && winrate?.value !== null && winrate?.value !== undefined ? 'ok' : 'small_sample',
});

/**
 * The records of AC15. Installations 1-10 play two Ranked Standard gold games each:
 * - α, won: SRC_1 offers A B C, A taken; two choices without a source (one a Discover, one of kind "choice");
 * - β, lost: SRC_1 offers A B D, B taken, then SRC_1 again offers A C D, A taken; SRC_2 (kind "choice", with its
 *   source) offers E F (installations 1-4 also Y), E taken.
 * Installation 11 plays one tied game: SRC_1 offers A B C, C taken. Installations 12-15 (four) take G from SRC_3.
 * Installations 1-5 play two won Wild games: SRC_1 offers A B, B taken. Not counted: the same choices in a Casual
 * game and in a Ranked Classic game of installations 1-10.
 */
function ac15(kit) {
  for (let n = 1; n <= 10; n++) {
    const nulls = [choice(null, ['NUL_X', 'NUL_Y'], ['NUL_X']), choice(null, ['NUL_X', 'NUL_Z'], ['NUL_Z'], 'choice')];
    const src1 = choice('SRC_1', ['OPT_A', 'OPT_B', 'OPT_C'], ['OPT_A']);
    kit.add(n,
      ranked({ res: 'W', choices: [src1, ...nulls] }),
      ranked({ res: 'L', choices: [
        choice('SRC_1', ['OPT_A', 'OPT_B', 'OPT_D'], ['OPT_B']),
        choice('SRC_1', ['OPT_A', 'OPT_C', 'OPT_D'], ['OPT_A'], 'discover', 5),
        choice('SRC_2', n <= 4 ? ['OPT_E', 'OPT_F', 'OPT_Y'] : ['OPT_E', 'OPT_F'], ['OPT_E'], 'choice', 6),
      ] }),
      ranked({ mode: 'casual', choices: [src1] }),
      ranked({ fmt: 'classic', choices: [src1] }));
  }
  kit.add(11, ranked({ res: 'T', choices: [choice('SRC_1', ['OPT_A', 'OPT_B', 'OPT_C'], ['OPT_C'])] }));
  for (let n = 12; n <= 15; n++) kit.add(n, ranked({ choices: [choice('SRC_3', ['OPT_G', 'OPT_H'], ['OPT_G'])] }));
  for (let n = 1; n <= 5; n++) {
    for (let g = 0; g < 2; g++) kit.add(n, ranked({ fmt: 'wild', res: 'W', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_B'])] }));
  }
}

/**
 * Standard gold (and all: every record is gold) of AC15, by hand.
 * SRC_1: α 10 + β 10 + the tie 1 = 21 games of installations 1-11; choices: α 10, β 20 (two each), tie 1 = 31.
 * - A: offered in every SRC_1 choice, 31; taken in α (10) and in β's second choice (10) = 20. Taken in 20 decided
 *   games (α won, β lost): 10 of 20 won.
 * - B: offered α 10 + β's first 10 + tie 1 = 21; taken in β's first, 10; those 10 games were lost: 0 of 10.
 * - C: offered α 10 + β's second 10 + tie 1 = 21; taken once, in the tie: no decided game, so no win rate.
 * - D: offered in both β choices, 20; never taken.
 * None of these shares is within ±5 points, so the options go by offers: A 31, B 21, C 21 (B before C), D 20.
 * SRC_2 (kind "choice"): β 10 games and choices, installations 1-10. E offered 10 and taken 10, in lost games: 0 of 10.
 * F offered 10, never taken. Y offered by installations 1-4 only: not listed. SRC_3 (four installations): not listed.
 * The choices without a source, the Casual and the Classic games count nowhere.
 */
const STANDARD = {
  sources: [
    { source: 'SRC_1', kind: 'discover', offers: 31, installs: 11, options: [
      option('OPT_A', 31, RATE(20, 31), RATE(10, 20)),
      option('OPT_B', 21, RATE(10, 21), RATE(0, 10)),
      option('OPT_C', 21, RATE(1, 21), null),
      option('OPT_D', 20, RATE(0, 20), null),
    ] },
    { source: 'SRC_2', kind: 'choice', offers: 10, installs: 10, options: [
      option('OPT_E', 10, RATE(10, 10), RATE(0, 10)),
      option('OPT_F', 10, RATE(0, 10), null),
    ] },
  ],
};

/** Wild gold of AC15: SRC_1, 10 games of installations 1-5, A B offered each time, B taken in won games: 10 of 10. */
const WILD = {
  sources: [
    { source: 'SRC_1', kind: 'discover', offers: 10, installs: 5, options: [
      option('OPT_A', 10, RATE(0, 10), null),
      option('OPT_B', 10, RATE(10, 10), RATE(10, 10)),
    ] },
  ],
};

const kitOf = () => recordsKit({ views: [choicesView] });

test('the view keeps the loader\'s contract: overlapping sources and options, the picked games nested by bucket and window only', () => {
  const { view, reason } = checkView(choicesView);
  assert.equal(reason, undefined);
  assert.deepEqual(view.nesting, { source: 'overlap', card: 'overlap' });
  assert.deepEqual(Object.keys(view.query), ['fmt', 'rank']);
});

test('AC15: offered, picked and the win rate when picked are the hand counts; a choice without a source counts nowhere', () => {
  const kit = kitOf();
  ac15(kit);
  assert.equal(kit.refresh().built, true);

  for (const rank of ['gold', 'all']) assert.deepEqual(kit.answer(VIEW, { fmt: 'standard', rank }).data, STANDARD, rank);
  for (const rank of ['gold', 'all']) assert.deepEqual(kit.answer(VIEW, { fmt: 'wild', rank }).data, WILD, rank);
  // A bucket nobody played answers as a slice under the threshold: no sources.
  assert.deepEqual(kit.answer(VIEW, { fmt: 'standard', rank: 'silver' }).data, NONE);
  // The defaults are Standard and every rank.
  assert.deepEqual(kit.answer(VIEW).data, STANDARD);
  const text = JSON.stringify(kit.answer(VIEW, { fmt: 'standard', rank: 'all' }));
  for (const absent of ['NUL_X', 'NUL_Y', 'NUL_Z', 'OPT_Y', 'SRC_3', 'OPT_G']) assert.ok(!text.includes(absent), absent);
  assert.equal(kit.request(VIEW, { fmt: 'classic' }).status, 400);
  assert.equal(kit.request(VIEW, { cls: 'MAGE' }).status, 400);
});

test('the golden answer: AC15, Standard gold, the whole envelope', () => {
  const kit = kitOf();
  ac15(kit);
  kit.refresh();
  const answer = kit.answer(VIEW, { fmt: 'standard', rank: 'gold' });
  if (process.env.HP_REGEN_CHOICES === '1') writeFileSync(GOLDEN, JSON.stringify(answer, null, 2) + '\n');
  assert.deepEqual(answer, JSON.parse(readFileSync(GOLDEN, 'utf8')), 'remake the golden with HP_REGEN_CHOICES=1 after a deliberate change');
  assert.equal(answer.available, true);
  assert.deepEqual(answer.data, STANDARD);
});

test('a game counts once in the win rate, however many of its choices took the option', () => {
  const kit = kitOf();
  // Installations 1-5, two won games each; each game takes A from SRC_1 twice.
  for (let n = 1; n <= 5; n++) {
    for (let g = 0; g < 2; g++) {
      kit.add(n, ranked({ choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A']), choice('SRC_1', ['OPT_A', 'OPT_C'], ['OPT_A'], 'discover', 7)] }));
    }
  }
  kit.refresh();
  // By hand: 10 games, 20 choices. A offered 20, taken 20; the games that took it: 10, all won. B and C offered 10
  // each in 10 games of five installations, never taken.
  const [src] = kit.answer(VIEW, { rank: 'gold' }).data.sources;
  assert.deepEqual([src.offers, src.installs], [20, 5]);
  assert.deepEqual(src.options, [
    option('OPT_A', 20, RATE(20, 20), RATE(10, 10)),
    option('OPT_B', 10, RATE(0, 10), null),
    option('OPT_C', 10, RATE(0, 10), null),
  ]);
});

test('a tie counts in offered and picked, not in the win rate; the kind is the one most of the source\'s choices had', () => {
  const kit = kitOf();
  // Installations 1-5: a won, a lost and a tied game, each taking A from SRC_1 offering A B; the won game's choice is
  // of kind dredge, the other two adapt.
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ranked({ res: 'W', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A'], 'dredge')] }),
      ranked({ res: 'L', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A'], 'adapt')] }),
      ranked({ res: 'T', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A'], 'adapt')] }));
  }
  kit.refresh();
  // By hand: 15 games, 15 choices (10 adapt, 5 dredge). A offered 15, taken 15; the decided games that took it: 10, 5
  // won. B offered 15, never taken.
  const [src] = kit.answer(VIEW, { rank: 'gold' }).data.sources;
  assert.deepEqual([src.kind, src.offers, src.installs], ['adapt', 15, 5]);
  assert.deepEqual(src.options, [option('OPT_A', 15, RATE(15, 15), RATE(5, 10)), option('OPT_B', 15, RATE(0, 15), null)]);
});

test('a tie of kinds goes to the first name, not to the kind the records had first', () => {
  const kit = kitOf();
  // Installations 1-5, two won games each taking A from SRC_1 offering A B: the first game's choice of kind discover,
  // the second's adapt.
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ranked({ res: 'W', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A'], 'discover')] }),
      ranked({ res: 'W', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A'], 'adapt')] }));
  }
  kit.refresh();
  // By hand: 10 choices, 5 discover and 5 adapt: adapt comes first by name.
  const [src] = kit.answer(VIEW, { rank: 'gold' }).data.sources;
  assert.deepEqual([src.kind, src.offers, src.installs], ['adapt', 10, 5]);
});

test('options whose picked share may order them come first, by that share; the rest below, by offers', () => {
  const kit = kitOf();
  // 430 won games of installations 1-5, one SRC_1 choice each:
  // 240 × X Y Z → X, 120 × X Y Z → Y, 40 × X Y Z → Z, 15 × W V → W, 5 × W V → V, 10 × V X → X.
  const plan = [[240, ['OPT_X', 'OPT_Y', 'OPT_Z'], 'OPT_X'], [120, ['OPT_X', 'OPT_Y', 'OPT_Z'], 'OPT_Y'], [40, ['OPT_X', 'OPT_Y', 'OPT_Z'], 'OPT_Z'],
    [15, ['OPT_W', 'OPT_V'], 'OPT_W'], [5, ['OPT_W', 'OPT_V'], 'OPT_V'], [10, ['OPT_V', 'OPT_X'], 'OPT_X']];
  let i = 0;
  for (const [count, offered, taken] of plan) {
    for (let g = 0; g < count; g++) kit.add(1 + (i++ % 5), ranked({ choices: [choice('SRC_1', offered, [taken])] }));
  }
  kit.refresh();
  // By hand: X offered 410, taken 250 (0.610 ± 0.047), Y 400 → 120 (0.300 ± 0.045), Z 400 → 40 (0.100 ± 0.030): all
  // within ±5 points, in that order. W offered 20, taken 15 (0.75 but ± 0.18), V offered 30, taken 5: below, by offers.
  const [src] = kit.answer(VIEW, { rank: 'gold' }).data.sources;
  assert.deepEqual(src.options.map(o => [o.card, o.offered, o.picked.num, o.picked.rankable]), [
    ['OPT_X', 410, 250, true], ['OPT_Y', 400, 120, true], ['OPT_Z', 400, 40, true], ['OPT_V', 30, 5, false], ['OPT_W', 20, 15, false],
  ]);
  assert.deepEqual(src.options[0].picked, RATE(250, 410));
  assert.deepEqual(src.options[4].picked, RATE(15, 20));
});

test('m6: d4-legend − d4-1 would be one installation\'s picks at legend; d4-1 and diamond publish nothing', () => {
  const kit = kitOf();
  // Installations 1-5 at diamond 4-1: a won game taking A and a lost game taking B, from SRC_1 offering A B.
  // Installation 6 at legend: three won games taking A.
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ranked({ rank: 'diamond', band: 'd4-1', res: 'W', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A'])] }),
      ranked({ rank: 'diamond', band: 'd4-1', res: 'L', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_B'])] }));
  }
  for (let g = 0; g < 3; g++) kit.add(6, ranked({ rank: 'legend', res: 'W', choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_A'])] }));
  kit.refresh();
  // By hand: all = d4-legend = 13 games of 6 installations; diamond = d4-1 = 10 of 5; legend = 3 of 1 (under 5).
  // all − diamond and d4-legend − d4-1 are legend's 3 games of one installation: the inner groups go. all − d4-legend
  // is empty: both stay. A offered 13, taken 8 (5 + 3), in 8 won games of 6 installations (under 10: no value);
  // B offered 13, taken 5, in 5 lost games of 5 installations.
  for (const rank of ['d4-1', 'diamond', 'legend']) assert.deepEqual(kit.answer(VIEW, { rank }).data, NONE, rank);
  for (const rank of ['all', 'd4-legend']) {
    assert.deepEqual(kit.answer(VIEW, { rank }).data, { sources: [{ source: 'SRC_1', kind: 'discover', offers: 13, installs: 6, options: [
      option('OPT_A', 13, RATE(8, 13), RATE(8, 8)),
      option('OPT_B', 13, RATE(5, 13), RATE(0, 5)),
    ] }] }, rank);
  }
});

/**
 * SRC_1 offers A B in every game. Installations 1-5 at diamond 4-1: two won games taking A, and with `lost` two lost
 * games taking B. Installations 6-10 at legend: two lost games taking B; installation 6 also one won game taking A.
 */
function bucketsOfTaken(kit, { lost }) {
  const ab = taken => [choice('SRC_1', ['OPT_A', 'OPT_B'], [taken])];
  for (let n = 1; n <= 5; n++) {
    for (let g = 0; g < 2; g++) kit.add(n, ranked({ rank: 'diamond', band: 'd4-1', res: 'W', choices: ab('OPT_A') }));
    for (let g = 0; g < (lost ? 2 : 0); g++) kit.add(n, ranked({ rank: 'diamond', band: 'd4-1', res: 'L', choices: ab('OPT_B') }));
  }
  for (let n = 6; n <= 10; n++) for (let g = 0; g < 2; g++) kit.add(n, ranked({ rank: 'legend', res: 'L', choices: ab('OPT_B') }));
  kit.add(6, ranked({ rank: 'legend', res: 'W', choices: ab('OPT_A') }));
}

test('m6 for the win rate: the games that took an option in a bucket are checked against those of the wider bucket', () => {
  const kit = kitOf();
  bucketsOfTaken(kit, { lost: true });
  kit.refresh();
  // By hand: the source and both options hold every game: all and d4-legend 31 games of 10 installations, diamond and
  // d4-1 20 of 5, legend 11 of 5; every difference is 11 or 20 games of 5 installations, so all of them are listed.
  // The games that took A: all and d4-legend 11 of 6 installations, diamond and d4-1 10 of 5, legend 1 of 1; all −
  // diamond is installation 6's one won game at legend, so A's win rate goes at diamond and d4-1: 11 of 11 less 10 of
  // 10 would be that game. The games that took B: all and d4-legend 20 of 10 installations, diamond, d4-1 and legend
  // 10 of 5 each; every difference is 10 games of 5 installations, so B's win rate is listed everywhere.
  for (const rank of ['d4-1', 'diamond']) {
    assert.deepEqual(kit.answer(VIEW, { rank }).data, { sources: [{ source: 'SRC_1', kind: 'discover', offers: 20, installs: 5, options: [
      option('OPT_A', 20, RATE(10, 20), null),
      option('OPT_B', 20, RATE(10, 20), RATE(0, 10)),
    ] }] }, rank);
  }
  assert.deepEqual(kit.answer(VIEW, { rank: 'legend' }).data, { sources: [{ source: 'SRC_1', kind: 'discover', offers: 11, installs: 5, options: [
    option('OPT_A', 11, RATE(1, 11), null),
    option('OPT_B', 11, RATE(10, 11), RATE(0, 10)),
  ] }] });
  for (const rank of ['all', 'd4-legend']) {
    assert.deepEqual(kit.answer(VIEW, { rank }).data, { sources: [{ source: 'SRC_1', kind: 'discover', offers: 31, installs: 10, options: [
      option('OPT_A', 31, RATE(11, 31), RATE(11, 11)),
      option('OPT_B', 31, RATE(20, 31), RATE(0, 20)),
    ] }] }, rank);
  }
});

test('a source whose games are all the games that took an option is those games: it goes when they go (A6 round 4)', () => {
  const kit = kitOf();
  bucketsOfTaken(kit, { lost: false });
  kit.refresh();
  // By hand: at diamond and d4-1 the source, both options and the games that took A are the same 10 won games of
  // installations 1-5, so they share one fate ("Twins", docs/analytics-records.md). The games that took A go there
  // (all − diamond would be installation 6's one game at legend), and the source goes with them: nothing is listed.
  // Before A6 round 4 the source stayed with A's win rate hidden. all and d4-legend: 21 games of 10 installations; A
  // taken in 11 won games of 6 installations, B in 10 lost games of 5 (all at legend, nothing to subtract).
  for (const rank of ['d4-1', 'diamond']) assert.deepEqual(kit.answer(VIEW, { rank }).data, NONE, rank);
  for (const rank of ['all', 'd4-legend']) {
    assert.deepEqual(kit.answer(VIEW, { rank }).data, { sources: [{ source: 'SRC_1', kind: 'discover', offers: 21, installs: 10, options: [
      option('OPT_A', 21, RATE(11, 21), RATE(11, 11)),
      option('OPT_B', 21, RATE(10, 21), RATE(0, 10)),
    ] }] }, rank);
  }
});

test('an option missing from a few installations\' choices of its source is hidden: the source minus the option would show them', () => {
  const kit = kitOf();
  // SRC_1: installations 1-10 play a won game offering A B, B taken; installations 1-3 also a won game offering A C,
  // C taken.
  for (let n = 1; n <= 10; n++) kit.add(n, ranked({ choices: [choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_B'])] }));
  for (let n = 1; n <= 3; n++) kit.add(n, ranked({ choices: [choice('SRC_1', ['OPT_A', 'OPT_C'], ['OPT_C'])] }));
  kit.refresh();
  // By hand: SRC_1 13 games of 10 installations; A in all 13 (the same games: nothing to subtract); B in 10 games of
  // 10 installations, so SRC_1 − B is the 3 games of installations 1-3 offering A C: under 10 games, B goes. C has
  // three installations: never listed.
  const [src] = kit.answer(VIEW, { rank: 'gold' }).data.sources;
  assert.deepEqual([src.offers, src.installs], [13, 10]);
  assert.deepEqual(src.options, [option('OPT_A', 13, RATE(0, 13), null)]);
});

test('A6 r.8: a forget withdraws the whole view, the slices without the installation\'s records too; the next publication counts without it', () => {
  // AC15 and, in platinum, SRC_4 of installations 21-25, two games each (P taken in the won one, Q in the lost one): a
  // slice with numbers that holds no record of installation 1, as an empty rank does not either.
  const kit = kitOf();
  ac15(kit);
  for (let n = 21; n <= 25; n++) {
    kit.add(n, ranked({ rank: 'platinum', res: 'W', choices: [choice('SRC_4', ['OPT_P', 'OPT_Q'], ['OPT_P'])] }),
      ranked({ rank: 'platinum', res: 'L', choices: [choice('SRC_4', ['OPT_P', 'OPT_Q'], ['OPT_Q'])] }));
  }
  assert.equal(kit.refresh().built, true);
  const asks = [{}, { rank: 'gold' }, { fmt: 'wild' }, { rank: 'platinum' }, { rank: 'silver' }];
  for (const q of asks) assert.equal(kit.answer(VIEW, q).available, true, JSON.stringify(q));
  assert.deepEqual(kit.answer(VIEW, { rank: 'gold' }).data, STANDARD);
  // Platinum: SRC_4, 10 games and choices of 5 installations, P and Q offered in each.
  const platinum = () => kit.answer(VIEW, { rank: 'platinum' }).data.sources.map(s => [s.source, s.offers, s.installs, s.options.map(o => [o.card, o.offered])]);
  const PLATINUM = [['SRC_4', 10, 5, [['OPT_P', 10], ['OPT_Q', 10]]]];
  assert.deepEqual(platinum(), PLATINUM);

  kit.forget(1);
  for (const q of asks) {
    const a = kit.answer(VIEW, q);
    assert.deepEqual([a.available, a.reason, a.published, a.data], [false, 'rebuilding', null, null], JSON.stringify(q));
  }
  assert.deepEqual(kit.logs, [{ ok: true, status: 'records_withdrawn', view: VIEW, withdrawals: 1 }]);
  assert.deepEqual(kit.status().withdrawals, { [VIEW]: 1 });
  assert.equal(kit.refresh().built, false, 'nothing is rebuilt before the next publication');

  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  // By hand, without installation 1 (one α and one β game): SRC_1 19 games of 10 installations, 28 choices. A offered
  // 31 − 3 = 28, taken 20 − 2 = 18, in 18 decided games, 9 won. E: 9 games of 9 installations, taken in each, all lost.
  const [src1, src2] = kit.answer(VIEW, { rank: 'gold' }).data.sources;
  assert.deepEqual([src1.offers, src1.installs], [28, 10]);
  assert.deepEqual(src1.options[0], option('OPT_A', 28, RATE(18, 28), RATE(9, 18)));
  assert.deepEqual([src2.source, src2.offers, src2.installs], ['SRC_2', 9, 9]);
  assert.deepEqual(src2.options[0], option('OPT_E', 9, RATE(9, 9), RATE(0, 9)));
  // Wild: installations 2-5, four, so the slice publishes nothing. Platinum as it was: installation 1 played none of it.
  assert.deepEqual(kit.answer(VIEW, { fmt: 'wild' }).data, NONE);
  assert.deepEqual(platinum(), PLATINUM);
  assert.deepEqual(kit.status().withdrawals, {});
});

/** Eight noise keys as steadyNumbers makes them, and four more. */
const KEYS = Array.from({ length: 12 }, (_, k) => (k + 1).toString(16).repeat(64));

/** A kit of the view with records filled by `fill`, its pass run with the noise key `key` (null: no noise). */
const noisyOf = fill => key => {
  const kit = recordsKit({ views: [choicesView], noise: key });
  fill(kit);
  kit.refresh();
  return kit;
};

/**
 * Installations 1-8 play four won or lost Standard games each. Every game offers A B C from SRC_1 and takes one of
 * them in turn; each installation's first game has a second SRC_1 choice, so SRC_1 has more choices than games. Their
 * last two games also offer E F from SRC_2, once a game, taking one in turn. No share is 0 or 1 without noise.
 */
function mixed(kit) {
  const abc = ['OPT_A', 'OPT_B', 'OPT_C'];
  for (let n = 1; n <= 8; n++) {
    for (let g = 0; g < 4; g++) {
      const choices = [choice('SRC_1', abc, [abc[(n + g) % 3]])];
      if (g === 0) choices.push(choice('SRC_1', abc, [abc[(n + 1) % 3]], 'discover', 5));
      if (g >= 2) choices.push(choice('SRC_2', ['OPT_E', 'OPT_F'], [(n + g) % 2 === 0 ? 'OPT_E' : 'OPT_F'], 'choice', 6));
      kit.add(n, ranked({ res: (n + 2 * g) % 3 === 0 ? 'L' : 'W', choices }));
    }
  }
}

test('under noise every count moves, the installations too: nothing stays put (steadyNumbers, A6 round 5)', () => {
  // Without noise every count of the answer is there: two sources, each option with both shares.
  const exact = noisyOf(mixed)(null);
  const { sources } = exact.answer(VIEW).data;
  exact.close();
  assert.deepEqual(sources.map(s => [s.source, s.offers, s.options.length]), [['SRC_1', 40, 3], ['SRC_2', 16, 2]]);
  assert.ok(sources.every(s => s.options.every(o => o.picked !== null && o.winrate !== null)));
  // offers, installs, offered and the counts of both shares move under some key: published through ctx.stats. Sources
  // and options by name: their order follows the published counts, and a path names a row by its place.
  const byName = (a, b) => ((a.source ?? a.card) < (b.source ?? b.card) ? -1 : 1);
  const ask = kit => ['all', 'gold'].map(rank => kit.answer(VIEW, { rank }).data.sources
    .map(s => ({ ...s, options: [...s.options].sort(byName) })).sort(byName));
  assert.deepEqual(steadyNumbers(noisyOf(mixed), ask), []);
});

/**
 * Installations 1-5. SRC_1: 1-3 play two games, 4-5 one; each offers A B, the first game of each installation takes A
 * and is won, the second takes B and is lost; the first games of 1 and 2 add a choice offering A C, taking C. SRC_2,
 * in games of its own: 1-2 play two games, 3-5 one, each offering E F, the first taking E and won, the second F and
 * lost; the first games of 1 and 2 add a choice offering E G, taking G.
 */
function nearTen(kit) {
  for (let n = 1; n <= 5; n++) {
    for (let g = 0; g < (n <= 3 ? 2 : 1); g++) {
      const choices = [choice('SRC_1', ['OPT_A', 'OPT_B'], [g === 0 ? 'OPT_A' : 'OPT_B'])];
      if (g === 0 && n <= 2) choices.push(choice('SRC_1', ['OPT_A', 'OPT_C'], ['OPT_C'], 'discover', 5));
      kit.add(n, ranked({ res: g === 0 ? 'W' : 'L', choices }));
    }
    for (let g = 0; g < (n <= 2 ? 2 : 1); g++) {
      const choices = [choice('SRC_2', ['OPT_E', 'OPT_F'], [g === 0 ? 'OPT_E' : 'OPT_F'], 'choice')];
      if (g === 0 && n <= 2) choices.push(choice('SRC_2', ['OPT_E', 'OPT_G'], ['OPT_G'], 'choice', 5));
      kit.add(n, ranked({ res: g === 0 ? 'W' : 'L', choices }));
    }
  }
}

test('offered is its share\'s published denominator: under noise it stays on the side of 10 the share was decided on', () => {
  // By hand, without noise: SRC_1 8 games of 5 installations, 10 choices. A offered 10 times in 8 games, taken in the
  // 5 first games, all won: 5 of 10, a value. B offered in the 8 games, taken in 3: no value. C has 2 installations.
  // SRC_2 7 games of 5 installations, 9 choices. E offered 9 times in 7 games, taken in the 5 first games: 5 of 9, no
  // value. F offered 7 times, taken twice. G has 2 installations. The taken games of B and F have under 5.
  const exact = noisyOf(nearTen)(null);
  assert.deepEqual(exact.answer(VIEW).data, { sources: [
    { source: 'SRC_1', kind: 'discover', offers: 10, installs: 5, options: [option('OPT_A', 10, RATE(5, 10), RATE(5, 5)), option('OPT_B', 8, RATE(3, 8), null)] },
    { source: 'SRC_2', kind: 'choice', offers: 9, installs: 5, options: [option('OPT_E', 9, RATE(5, 9), RATE(5, 5)), option('OPT_F', 7, RATE(2, 7), null)] },
  ] });
  exact.close();
  // A count of 10 or 9 moves by up to 4 (A6 round 5: a steady and a cell shift) and keeps its side: A shows 10 to 14
  // with its share, E 5 to 9 without one, and offered is the share's den under every key: one count of the option.
  for (const key of KEYS) {
    const kit = noisyOf(nearTen)(key);
    const options = new Map(kit.answer(VIEW).data.sources.flatMap(s => s.options.map(o => [o.card, o])));
    kit.close();
    for (const o of options.values()) assert.equal(o.offered, o.picked.den, `${o.card}, key ${key[0]}`);
    const [a, e] = [options.get('OPT_A'), options.get('OPT_E')];
    assert.ok(a.offered >= 10 && a.offered <= 14 && a.picked.value !== null, `A, key ${key[0]}: ${JSON.stringify(a)}`);
    assert.ok(e.offered >= 5 && e.offered <= 9 && e.picked.value === null, `E, key ${key[0]}: ${JSON.stringify(e)}`);
  }
});

test('review m6: an option offered in every choice of its source is its records: offers and offered are one number', () => {
  // A Choose One source: SRC_1 offers A and B in every choice, so the source and both options hold the same records
  // and share one fate and one shift. Installations 1-5: in the 10-choice case 1-4 play two games and 5 one (9 games),
  // the first game of installation 1 a second choice; in the 9-choice case 1-3 play two games and 4-5 one (8 games).
  // A is taken in the first choice of a game, B in the second and in the second games. By hand, without noise: offers
  // and offered are 10 (or 9) and stay on that side of 10; with the share's den they are one count under every key.
  const chooseOne = (games, twice) => kit => {
    for (let n = 1; n <= 5; n++) {
      for (let g = 0; g < games(n); g++) {
        const choices = [choice('SRC_1', ['OPT_A', 'OPT_B'], [g === 0 ? 'OPT_A' : 'OPT_B'], 'choice')];
        if (g === 0 && n <= twice) choices.push(choice('SRC_1', ['OPT_A', 'OPT_B'], ['OPT_B'], 'choice', 5));
        kit.add(n, ranked({ res: g === 0 ? 'W' : 'L', choices }));
      }
    }
  };
  for (const [offers, fill] of [[10, chooseOne(n => (n <= 4 ? 2 : 1), 1)], [9, chooseOne(n => (n <= 3 ? 2 : 1), 1)]]) {
    const exact = noisyOf(fill)(null);
    const [plain] = exact.answer(VIEW).data.sources;
    exact.close();
    assert.deepEqual([plain.offers, ...plain.options.map(o => o.offered)], [offers, offers, offers]);
    for (const key of KEYS) {
      const kit = noisyOf(fill)(key);
      const [src] = kit.answer(VIEW).data.sources;
      kit.close();
      const shown = `${offers}, key ${key[0]}: ${JSON.stringify(src)}`;
      assert.deepEqual(src.options.map(o => [o.offered, o.picked.den]), [[src.offers, src.offers], [src.offers, src.offers]], shown);
      assert.ok(offers >= 10 ? src.offers >= 10 : src.offers <= 9, shown);
    }
  }
});

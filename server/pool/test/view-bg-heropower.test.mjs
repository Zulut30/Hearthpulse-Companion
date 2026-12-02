// The view bg-heropower (TASK-2026-12-02-bg-overlay-redesign AC13b; metric bg.heropower.records): for each hero played,
// how often and on which turns its player pressed the hero power, and the place of its games, by mode and MMR range,
// over the records with bg.hp. Every expectation is worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-heropower.mjs';
import * as heroes from '../node/records/views/bg-heroes.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, meanByHand, noiseKeys, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const H = n => `TB_BaconShop_HERO_0${n}`;
const P = n => `TB_BaconShop_HP_00${n}`;
const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };
/** Fights on turns 1 to `last`, all won: the game was still playing on each of them. */
const fights = last => Array.from({ length: last }, (_, i) => [i + 1, 'W', 0, 3]);
/** A RATE under 10 games in its denominator: the counts, no value (contract K3). */
const counts = (num, den) => ({ num, den, value: null, low: null, high: null, rankable: false });
/** The twelve turns of a row from [num, den] pairs, null where no game played that turn. */
const turnsOf = pairs => Array.from({ length: 12 }, (_, i) => (pairs[i] ? (pairs[i][1] >= 10 ? rateByHand(...pairs[i]) : counts(...pairs[i])) : null));

/**
 * The worked example, solo. H1: installations 1-10, two games each: A presses on turns 2, 4, 4 and 7 (AC13a's example),
 * fights to turn 8 and places 2nd; B never presses, fights to turn 3 and places 7th. H2: installations 1-5, two games each
 * pressing once on turn 1, fighting to turn 12, 1st. Installations 1-10 also played one game of H1 each from an app
 * without the field (no hp), 8th: counted nowhere here. Duos: installations 1-5, two games each pressing on turn 3, to turn
 * 5, at places 1 and 4, and a sixth installation's game placed 5.
 */
function games(kit) {
  for (let n = 1; n <= 10; n++) {
    kit.add(n,
      battlegrounds({ picked: H(1), offered: [H(1), H(2)], hp: [[2, P(1)], [4, P(1)], [4, P(1)], [7, P(1)]], combats: fights(8), placement: 2 }),
      battlegrounds({ picked: H(1), offered: [H(1), H(2)], hp: [], combats: fights(3), placement: 7 }),
      battlegrounds({ picked: H(1), offered: [H(1), H(2)], combats: fights(5), placement: 8 }));
  }
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 1].map(placement => battlegrounds({ picked: H(2), hp: [[1, P(2)]], combats: fights(12), placement })));
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 4].map(placement => battlegrounds({ picked: H(3), hp: [[3, P(3)]], combats: fights(5), placement }, { mode: 'duos' })));
  kit.add(6, battlegrounds({ picked: H(3), hp: [[3, P(3)]], combats: fights(5), placement: 5 }, { mode: 'duos' }));
}

test('AC13b: per hero, the games that pressed, presses a game, the first press, each turn of the games still playing, the places', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-heropower', { mode: 'solo' }).data;
  // The slice is the 30 games with hp of 10 installations; the 10 without it count nowhere.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [30, 10, 'ok', 0]);
  // H2 first: always 1st, a place without spread ranks.
  assert.deepEqual(d.rows.map(r => r.hero), [H(2), H(1)]);
  assert.deepEqual(d.rows[1], {
    hero: H(1), games: 20, installs: 10,
    // 10 of the 20 games pressed; 4 presses in each of those, 0 in the others; the first on turn 2.
    used: rateByHand(10, 20), uses: meanByHand(repeat([4, 0], 10)), first: meanByHand(repeat([2], 10)),
    // Turns 1-3: all 20 games still played, the presses of turn 2 in 10. Turns 4-8: only the 10 games A; presses on 4
    // and 7. Turns 9-12: no game played on.
    turns: turnsOf([[0, 20], [10, 20], [0, 20], [10, 10], [0, 10], [0, 10], [10, 10], [0, 10]]),
    placement: placementByHand(repeat([2, 7], 10)), quality: 'ok',
  });
  assert.deepEqual(d.rows[0], {
    hero: H(2), games: 10, installs: 5, used: rateByHand(10, 10), uses: meanByHand(repeat([1], 10)), first: meanByHand(repeat([1], 10)),
    turns: turnsOf([[10, 10], ...repeat([[0, 10]], 11)]), placement: placementByHand(repeat([1], 10)), quality: 'ok',
  });
  assert.deepEqual([d.rows[1].uses.mean, d.rows[1].first, d.rows[0].placement.rankable], [2, { n: 10, mean: 2, low: 2, high: 2, rankable: false }, true]);
});

test('AC13b: in Duos the places are 1 to 4, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  const d = kit.answer('bg-heropower', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5], 'the game placed 5 counts nowhere');
  assert.deepEqual(d.rows, [{
    hero: H(3), games: 10, installs: 5, used: rateByHand(10, 10), uses: meanByHand(repeat([1], 10)), first: meanByHand(repeat([3], 10)),
    turns: turnsOf([[0, 10], [0, 10], [10, 10], [0, 10], [0, 10]]), placement: placementByHand(repeat([1, 4], 5), 4), quality: 'ok',
  }]);
});

test('a turn counts the games still playing on it: a press of a game that ended before that turn\'s fight is not in it', () => {
  const kit = recordsKit({ views: [view] });
  // Installations 1-10, two games each pressing on turns 1 and 5: game A fights to turn 6; game B fights to turn 4 (left
  // in the tavern of turn 5 before its fight). Turn 5 is game A's 10 games, 10 presses; B's press on 5 is in uses only.
  for (let n = 1; n <= 10; n++) {
    kit.add(n, battlegrounds({ picked: H(1), hp: [[1, P(1)], [5, P(1)]], combats: fights(6), placement: 3 }),
      battlegrounds({ picked: H(1), hp: [[1, P(1)], [5, P(1)]], combats: fights(4), placement: 6 }));
  }
  kit.refresh();
  const row = kit.answer('bg-heropower', { mode: 'solo' }).data.rows[0];
  assert.deepEqual(row.turns, turnsOf([[20, 20], [0, 20], [0, 20], [0, 20], [10, 10], [0, 10]]));
  assert.deepEqual([row.used, row.uses], [rateByHand(20, 20), meanByHand(repeat([2], 20))]);
});

test('a passive hero power: used is 0 of the games and first has no games; first needs 5 installations among the games that pressed', () => {
  const kit = recordsKit({ views: [view] });
  // H1 (a passive power): installations 1-10, two games each, never pressed. H2: installations 1-10, two games each;
  // installations 1-4 press on turn 6 in both, the others never.
  for (let n = 1; n <= 10; n++) {
    kit.add(n, ...[3, 5].map(placement => battlegrounds({ picked: H(1), hp: [], combats: fights(9), placement })));
    kit.add(n, ...[2, 6].map(placement => battlegrounds({ picked: H(2), hp: n <= 4 ? [[6, P(2)]] : [], combats: fights(9), placement })));
  }
  kit.refresh();
  const rows = Object.fromEntries(kit.answer('bg-heropower', { mode: 'solo' }).data.rows.map(r => [r.hero, r]));
  assert.deepEqual([rows[H(1)].used, rows[H(1)].uses, rows[H(1)].first], [rateByHand(0, 20), meanByHand(repeat([0], 20)), null]);
  assert.deepEqual(rows[H(1)].turns, turnsOf(repeat([[0, 20]], 9)));
  // H2: 8 of 20 games pressed, from 4 installations: the share is a count of the hero's games, `first` is null.
  assert.deepEqual([rows[H(2)].used, rows[H(2)].first], [rateByHand(8, 20), null]);
  assert.deepEqual(rows[H(2)].turns[5], rateByHand(8, 20));
  assert.equal(rows[H(2)].quality, 'ok', 'quality reads used, uses and placement');
});

test('nesting: a turn whose games differ from the hero\'s by a few is hidden; so is first when a few games did not press', () => {
  const kit = recordsKit({ views: [view] });
  // Installations 1-10, two games each pressing on turn 2, fighting to turn 7, places 1 and 4; installation 10's second
  // game ends at turn 3 and never presses. Turns 4-7 are the hero's games without that one game of one installation: each
  // would give its turn's presses and the hero's minus it that game; hidden. `first` (19 games that pressed) likewise.
  for (let n = 1; n <= 10; n++) {
    kit.add(n, battlegrounds({ picked: H(1), hp: [[2, P(1)]], combats: fights(7), placement: 1 }),
      n === 10 ? battlegrounds({ picked: H(1), hp: [], combats: fights(3), placement: 4 }) : battlegrounds({ picked: H(1), hp: [[2, P(1)]], combats: fights(7), placement: 4 }));
  }
  kit.refresh();
  const row = kit.answer('bg-heropower', { mode: 'solo' }).data.rows[0];
  assert.deepEqual(row.turns, turnsOf([[0, 20], [19, 20], [0, 20]]));
  assert.deepEqual([row.used, row.first], [rateByHand(19, 20), null]);
  assert.deepEqual(row.placement, placementByHand(repeat([1, 4], 10)));
});

test('the slice is the records with hp, under a coordinate of its own: what it hides does not hide the other views\' slices', () => {
  const kit = recordsKit({ views: [view, heroes] });
  // With hp: installations 1-10 at 6000, two games each; installation 11 one game at 3500. Without it (an older app):
  // installations 12-21 at 3500, two games each, and installation 22 one game at 6000. Here the 6000 slice is every game
  // of every rating but one of one installation: hidden. In bg-heroes it is 21 of 42 games, other records than this
  // view's (else one fate by the records, as twins). Under the same coordinates the two would share a fate.
  const game = (placement, mmr, hp) => battlegrounds({ picked: H(1), offered: [H(1), H(2)], mmr, placement, ...(hp ? { hp: [], combats: fights(6) } : {}) });
  for (let n = 1; n <= 10; n++) kit.add(n, game(2, 6000, true), game(6, 6000, true));
  kit.add(11, game(3, 3500, true));
  for (let n = 12; n <= 21; n++) kit.add(n, game(4, 3500, false), game(5, 3500, false));
  kit.add(22, game(7, 6000, false));
  kit.refresh();
  const total = (key, mmr) => { const d = kit.answer(key, { mode: 'solo', mmr }).data; return [d.games, d.installs]; };
  assert.deepEqual([total('bg-heropower', 'all'), total('bg-heropower', '6000-7999')], [[21, 11], [null, null]]);
  assert.deepEqual([total('bg-heroes', 'all'), total('bg-heroes', '6000-7999')], [[42, 22], [21, 11]]);
});

/**
 * Review M1's scene: installations 1-6 play H1 twice with hp, at their own place (1-6); installation 9, from an app without
 * the field, plays H1 twice at 8th; installations 12-16, without it too, play H2 twice (4th, 5th), and installations 17-21
 * play H2 twice with hp (3rd, 6th). bg-heroes publishes H1's picks with their places. Round 1 published H1 here as well,
 * under a coordinate of its own: the two places differed by installation 9's two 8th places, with no check between them.
 */
function olderApps(add) {
  for (let n = 1; n <= 6; n++) add(n, ...[n, n].map(placement => battlegrounds({ picked: H(1), offered: [H(1), H(2)], hp: [], combats: fights(4), placement })));
  add(9, ...[8, 8].map(placement => battlegrounds({ picked: H(1), offered: [H(1), H(2)], combats: fights(4), placement })));
  for (let n = 12; n <= 16; n++) add(n, ...[4, 5].map(placement => battlegrounds({ picked: H(2), offered: [H(2), H(1)], combats: fights(4), placement })));
  for (let n = 17; n <= 21; n++) add(n, ...[3, 6].map(placement => battlegrounds({ picked: H(2), offered: [H(2), H(1)], hp: [], combats: fights(4), placement })));
}

test("review M1: a hero's games with hp are checked against its picks in every record, so bg-heroes minus this view is no installation's places", () => {
  const kit = recordsKit({ views: [heroes, view] });
  olderApps((n, ...games) => kit.add(n, ...games));
  kit.refresh();
  // The slice with hp (22 games of 11 installations) leaves 12 games of 6 installations in every record: published. H1
  // with hp leaves installation 9's two games of H1's 14: hidden, and bg-heroes keeps H1. H2 goes with it: the slice
  // minus H2 would be H1 again.
  const d = kit.answer('bg-heropower', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs, d.suppressed, d.rows], [22, 11, 2, []]);
  const h1 = kit.answer('bg-heroes', { mode: 'solo' }).data.rows.find(r => r.hero === H(1));
  assert.deepEqual(h1.placement.dist, [2, 2, 2, 2, 2, 2, 0, 2]);
});

test("review M1: with part of the records without hp, no combination of bg-heroes' and this view's numbers with places is fewer than 5 installations", () => {
  const kit = recordsKit({ views: [heroes, view] });
  const pool = bgAuditPool(kit);
  olderApps(pool.add);
  kit.refresh();
  const groups = bgPublished(kit, ['bg-heroes', 'bg-heropower'], [{ mode: 'solo', mmr: 'all' }]).filter(g => g.places);
  assert.deepEqual(bgAudit(pool, groups), []);
});

test('review m1: the games that pressed are one number, used.num and first.n, under every noise key', () => {
  const pairs = noiseKeys(8).flatMap(key => {
    const kit = recordsKit({ views: [view], noise: key });
    games(kit);
    kit.refresh();
    const rows = ['solo', 'duos'].flatMap(mode => kit.answer('bg-heropower', { mode }).data.rows);
    kit.close();
    return rows.filter(r => r.used !== null && r.first !== null).map(r => [r.used.num, r.first.n]);
  });
  assert.ok(pairs.length >= 16);
  assert.deepEqual(pairs.filter(([a, b]) => a !== b), []);
});

test('golden: the worked example as the route answers it, which OwnBgHeroPowerTests reads', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  assert.deepEqual(kit.answer('bg-heropower', { mode: 'solo', mmr: '8000+' }).data, HIDDEN);
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '8000+' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-heropower', query) })));
});

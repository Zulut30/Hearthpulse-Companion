// The view bg-tierups (TASK-2026-11-26-pro-collection D1, AC16; metric bg.tierup.records): the turn each tavern tier is
// reached and the place of the games that reached it, by mode and MMR range. Every expectation is worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { golden, meanByHand, repeat } from './bg-records-kit.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', rows: [] };
/** A tier row by hand: its games, installations, mean turn (never rankable) and mean place (rankable within 0.3). */
const tier = (t, games, installs, turns, places) => ({ tier: t, games, installs, turn: meanByHand(turns), placement: meanByHand(places, 0.3), quality: 'ok' });

/**
 * The worked example, solo: ten installations, four games each. 1: tiers 2-6 on turns 2, 4, 6, 8, 10, place 1. 2: tiers 2-4 on turns 3, 5, 7, place 5 (installs 6-10: 7). 3: an empty list (never left tier 1).
 * 4: no list (a game recovered after a restart). Duos: installs 1-5, two games each reaching tier 3 (turns 2 and 5) at
 * places 1 and 4, and a sixth installation's game placed 5.
 */
function games(kit) {
  for (let n = 1; n <= 10; n++) {
    const low = n <= 5;
    kit.add(n,
      battlegrounds({ tierups: [[2, 2], [4, 3], [6, 4], [8, 5], [10, 6]], placement: 1 }),
      battlegrounds({ tierups: [[3, 2], [5, 3], [7, 4]], placement: low ? 5 : 7 }),
      battlegrounds({ tierups: [], placement: 8 }),
      battlegrounds({ placement: 8 }));
  }
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 4].map(placement => battlegrounds({ tierups: [[2, 2], [5, 3]], placement }, { mode: 'duos' })));
  kit.add(6, battlegrounds({ tierups: [[2, 2], [5, 3]], placement: 5 }, { mode: 'duos' }));
}

test('AC16: each tier\'s mean first turn and the mean place of the games that reached it', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-tierups', { mode: 'solo' }).data;
  // Games 1 and 2 of each installation: 20 of 10; games 3 and 4 count nowhere. No suppressed count (contract K5).
  assert.deepEqual([d.games, d.installs, d.quality, 'suppressed' in d], [20, 10, 'ok', false]);
  const places = [...repeat([1], 10), ...repeat([5, 7], 5)];
  assert.deepEqual(d.rows, [
    // Tiers 2-4: both games, turns 2 and 3, 4 and 5, 6 and 7, ten times each; places 1 ten times, 5 and 7 five times (3.5).
    tier(2, 20, 10, repeat([2, 3], 10), places),
    tier(3, 20, 10, repeat([4, 5], 10), places),
    tier(4, 20, 10, repeat([6, 7], 10), places),
    // Tiers 5 and 6: game 1 only, turns 8 and 10, always first: a place without spread ranks, a turn never does.
    tier(5, 10, 10, repeat([8], 10), repeat([1], 10)),
    tier(6, 10, 10, repeat([10], 10), repeat([1], 10)),
  ]);
  assert.deepEqual([d.rows[0].turn.mean, d.rows[0].turn.low, d.rows[0].turn.high, d.rows[0].placement.mean], [2.5, 2.275, 2.725, 3.5]);
  assert.deepEqual([d.rows[3].turn, d.rows[3].placement], [{ n: 10, mean: 8, low: 8, high: 8, rankable: false }, { n: 10, mean: 1, low: 1, high: 1, rankable: true }]);
});

test('a turn is a round, 0 before the first shop; a tier the tavern passed over counts with the turn of the tier above', () => {
  const kit = recordsKit({ views: [view] });
  // Tier 2 before the first shop (turn 0), tier 3 on turn 3, then tier 5 on turn 7 without tier 4.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[3, 6].map(placement => battlegrounds({ tierups: [[0, 2], [3, 3], [7, 5]], placement })));
  kit.refresh();
  const d = kit.answer('bg-tierups', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => [r.tier, r.games, r.turn.mean]), [[2, 10, 0], [3, 10, 3], [4, 10, 7], [5, 10, 7]]);
});

test('AC16: in Duos the places are 1 to 4, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  const d = kit.answer('bg-tierups', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5], 'the game placed 5 counts nowhere');
  assert.deepEqual(d.rows, [tier(2, 10, 5, repeat([2], 10), repeat([1, 4], 5)), tier(3, 10, 5, repeat([5], 10), repeat([1, 4], 5))]);
});

test('nesting: a tier row is inside the row below it, so a row that would tell the places of a few games is hidden', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5 reach tier 4 twice each, places 1 and 2; install 6 stops at tier 3 once, place 8.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 2].map(placement => battlegrounds({ tierups: [[2, 2], [4, 3], [6, 4]], placement })));
  kit.add(6, battlegrounds({ tierups: [[2, 2], [5, 3]], placement: 8 }));
  kit.refresh();
  // Tier 3: 11 games of 6 installations, mean place 23/11. Tier 4: 10 of 5, mean 1.5. Published together they would give
  // 11 × 23/11 − 10 × 1.5 = 8, install 6's place: the difference is one game of one installation, so tier 4 is hidden.
  const d = kit.answer('bg-tierups', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => r.tier), [2, 3]);
  assert.deepEqual(d.rows[1], tier(3, 11, 6, [...repeat([4], 10), 5], [...repeat([1, 2], 5), 8]));
  assert.equal(d.rows[1].placement.mean, 2.091);
});

test('golden: the worked example as the route answers it, which OwnBattlegroundsTests reads', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  assert.deepEqual(kit.answer('bg-tierups', { mode: 'solo', mmr: '8000+' }).data, HIDDEN);
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '8000+' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-tierups', query) })));
});

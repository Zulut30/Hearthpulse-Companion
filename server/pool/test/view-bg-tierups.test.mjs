// The view bg-tierups (TASK-2026-11-26-pro-collection D1, AC16; metric bg.tierup.records): the turn each tavern tier is
// reached and the place of the games that reached it, by mode and MMR range. Every expectation is worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, meanByHand, noiseKeys, repeat } from './bg-records-kit.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', rows: [] };
/**
 * A tier row by hand: its games, installations, mean turn (never rankable) and mean place (rankable within 0.3), held
 * with its interval in 1..last (8 solo, 4 in Duos).
 */
const tier = (t, games, installs, turns, places, last = 8) => ({ tier: t, games, installs, turn: meanByHand(turns),
  placement: meanByHand(places, 0.3, [1, last]), quality: 'ok' });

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
  // The slice is every game, 40 of 10 installations; games 3 and 4 count in the totals only, in no row. No suppressed
  // count (contract K5).
  assert.deepEqual([d.games, d.installs, d.quality, 'suppressed' in d], [40, 10, 'ok', false]);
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

test('a turn is a round, 0 before the first shop', () => {
  const kit = recordsKit({ views: [view] });
  // Tier 2 before the first shop (turn 0), tier 3 on turn 3, tier 4 on turn 5.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[3, 6].map(placement => battlegrounds({ tierups: [[0, 2], [3, 3], [5, 4]], placement })));
  kit.refresh();
  const d = kit.answer('bg-tierups', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => [r.tier, r.games, r.turn.mean]), [[2, 10, 0], [3, 10, 3], [4, 10, 5]]);
});

test('QA Q1: only a whole list counts, tier 2, 3, ... in a row; a list after a reconnect or with a skipped tier is in no row', () => {
  const kit = recordsKit({ views: [view] });
  // Whole lists: installs 1-10, two games each reaching tier 5 on turns 2, 4, 6, 8, places 1 and 2 (installs 6-10: 3
  // and 4). Not whole: installs 1-5 twice [[10, 5]] (back after a reconnect at tier 4), place 5; installs 6-10 once
  // [[7, 3], [9, 4]] (back at tier 2), place 6, and once [[2, 2], [6, 4]] (tier 3 skipped), place 7.
  for (let n = 1; n <= 10; n++) {
    kit.add(n, ...(n <= 5 ? [1, 2] : [3, 4]).map(placement => battlegrounds({ tierups: [[2, 2], [4, 3], [6, 4], [8, 5]], placement })));
  }
  for (let n = 1; n <= 5; n++) kit.add(n, ...[5, 5].map(placement => battlegrounds({ tierups: [[10, 5]], placement })));
  for (let n = 6; n <= 10; n++) kit.add(n, battlegrounds({ tierups: [[7, 3], [9, 4]], placement: 6 }), battlegrounds({ tierups: [[2, 2], [6, 4]], placement: 7 }));
  kit.refresh();
  // The slice is all 40 games of 10 installations; each tier row is the 20 whole games, turns 2, 4, 6 and 8 exactly.
  // Read as "tier t or higher" (round 1), [[10, 5]] put turn 10 on tiers 2-4 too: 4.625, 6.125, 7.375 and 8.667.
  const d = kit.answer('bg-tierups', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs], [40, 10]);
  const places = [...repeat([1, 2], 5), ...repeat([3, 4], 5)];
  assert.deepEqual(d.rows, [2, 4, 6, 8].map((turn, i) => tier(i + 2, 20, 10, repeat([turn], 20), places)));
});

test('review m4: a tier row of an MMR range is no line\'s only hidden part (the path B of review A6 M1, in Battlegrounds)', () => {
  const kit = recordsKit({ views: [view] });
  const pool = bgAuditPool(kit);
  // At 6000: installs 1-5 reach tier 3 twice (places 1, 3); install 6 stops at tier 2 three times (8, 8, 7). At 9000:
  // installs 7-11 reach tier 3 twice (2, 4); installs 12-16 stop at tier 2 twice (5, 6).
  for (let n = 1; n <= 5; n++) pool.add(n, ...[1, 3].map(placement => battlegrounds({ placement, mmr: 6000, tierups: [[2, 2], [4, 3]] })));
  pool.add(6, ...[8, 8, 7].map(placement => battlegrounds({ placement, mmr: 6000, tierups: [[2, 2]] })));
  for (let n = 7; n <= 11; n++) pool.add(n, ...[2, 4].map(placement => battlegrounds({ placement, mmr: 9000, tierups: [[2, 2], [4, 3]] })));
  for (let n = 12; n <= 16; n++) pool.add(n, ...[5, 6].map(placement => battlegrounds({ placement, mmr: 9000, tierups: [[2, 2]] })));
  kit.refresh();
  // Tier 3 at 6000 is tier 2 there without install 6's three games: hidden. Tier 3 of all is that hidden row and tier 3
  // at 8000+ exactly, so 8000+'s goes too; else all − 8000+ would give 6000's back, and tier 2 at 6000 minus it install
  // 6's places, 23 (review: open on the foundation before A6 round 2). Left: tier 2 everywhere, tier 3 of all.
  const rows = mmr => kit.answer('bg-tierups', { mode: 'solo', mmr }).data.rows.map(r => [r.tier, r.games, r.installs]);
  assert.deepEqual([rows('all'), rows('6000-7999'), rows('8000+')], [[[2, 33, 16], [3, 20, 10]], [[2, 13, 6]], [[2, 20, 10]]]);
  const queries = ['all', '6000-7999', '8000+'].map(mmr => ({ mode: 'solo', mmr }));
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-tierups'], queries)), []);
});

test('AC16: in Duos the places are 1 to 4, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  const d = kit.answer('bg-tierups', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5], 'the game placed 5 counts nowhere');
  assert.deepEqual(d.rows, [tier(2, 10, 5, repeat([2], 10), repeat([1, 4], 5), 4), tier(3, 10, 5, repeat([5], 10), repeat([1, 4], 5), 4)]);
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
  // The interval of the mean place, 2.091 ± 1.195, starts at place 1, not at 0.896 (A6 round 5, QA Q11).
  assert.deepEqual([d.rows[1].placement.mean, d.rows[1].placement.low, d.rows[1].placement.high], [2.091, 1, 3.286]);
});

test('A6 round 5, QA Q11: the mean place of a tier and its interval stay within place 1 and the last place', () => {
  // Solo: installs 1 and 2 reach tier 2 three times each, places 1, 1 and 2; installs 3-5 twice each, place 1. The mean
  // place 14/12 = 1.167 ± 0.220 would start at 0.946. Duos: the same games at places 4, 4, 3 and 4, 4: 3.833 ± 0.220
  // would end at 4.054.
  const fill = kit => {
    for (const [mode, places] of [['bg', [1, 1, 2]], ['duos', [4, 4, 3]]]) {
      for (let n = 1; n <= 5; n++) {
        kit.add(n, ...places.slice(0, n <= 2 ? 3 : 2).map(placement => battlegrounds({ tierups: [[3, 2]], placement }, { mode })));
      }
    }
  };
  const kit = recordsKit({ views: [view] });
  fill(kit);
  kit.refresh();
  const place = mode => kit.answer('bg-tierups', { mode }).data.rows[0].placement;
  assert.deepEqual([place('solo'), place('duos')], [
    { n: 12, mean: 1.167, low: 1, high: 1.387, rankable: true },
    { n: 12, mean: 3.833, low: 3.613, high: 4, rankable: true },
  ]);
  kit.close();
  // Under the noise the sum of the places moves too: the mean and both ends still never leave 1..last.
  for (const key of noiseKeys()) {
    const noisy = recordsKit({ views: [view], noise: key });
    fill(noisy);
    noisy.refresh();
    for (const [mode, last] of [['solo', 8], ['duos', 4]]) {
      const { mean, low, high } = noisy.answer('bg-tierups', { mode }).data.rows[0].placement;
      assert.ok([mean, low, high].every(x => x >= 1 && x <= last), `${key.slice(0, 2)} ${mode}: ${[mean, low, high]}`);
    }
    noisy.close();
  }
});

test('golden: the worked example as the route answers it, which OwnBattlegroundsTests reads', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  assert.deepEqual(kit.answer('bg-tierups', { mode: 'solo', mmr: '8000+' }).data, HIDDEN);
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '8000+' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-tierups', query) })));
});

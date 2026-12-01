// The view bg-comps (TASK-2026-11-26-pro-collection D1, AC16; metric bg.comp.records): Battlegrounds final comps from
// game records by mode and MMR range. Every expectation is worked out by hand in the comments.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-comps.mjs';
import { TODAY, battlegrounds, recordsKit } from './records-kit.mjs';
import { golden, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };

/**
 * The worked example, solo: MURLOC, installs 1-5, three games each at places 1, 2 and 5; MECH, installs 6-10, two games
 * each at place 4; MIXED, installs 1-10, one game each at place 3 (installs 6-10: 7); installs 1-3, one game each
 * without a comp. Duos: BEAST, installs 1-5, two games each at places 1 and 3, and a sixth installation's game placed 7.
 */
function games(kit) {
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 2, 5].map(placement => battlegrounds({ comp: 'MURLOC', placement })));
  for (let n = 6; n <= 10; n++) kit.add(n, ...[4, 4].map(placement => battlegrounds({ comp: 'MECH', placement })));
  for (let n = 1; n <= 10; n++) kit.add(n, battlegrounds({ comp: 'MIXED', placement: n <= 5 ? 3 : 7 }));
  for (let n = 1; n <= 3; n++) kit.add(n, battlegrounds({ placement: 2 }));
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 3].map(placement => battlegrounds({ comp: 'BEAST', placement }, { mode: 'duos' })));
  kit.add(6, battlegrounds({ comp: 'BEAST', placement: 7 }, { mode: 'duos' }));
}

test('AC16: a comp\'s share is of the slice\'s games with a comp, its place, top and first of its own games', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-comps', { mode: 'solo' }).data;
  // 15 + 10 + 10 games with a comp, of 10 installations; the three games without one count nowhere.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [35, 10, 'ok', 0]);
  const row = comp => d.rows.find(r => r.comp === comp);
  // MECH: 10 of 35, always 4th: no spread, rankable, first in the order.
  assert.deepEqual(row('MECH'), {
    comp: 'MECH', games: 10, installs: 5, share: rateByHand(10, 35), placement: placementByHand(repeat([4], 10)),
    top: rateByHand(10, 10), first: rateByHand(0, 10), quality: 'ok',
  });
  // MURLOC: 15 of 35; places 1, 2, 5 five times each, mean 40/15 = 2.667; top 4: 10; first: 5.
  assert.deepEqual(row('MURLOC'), {
    comp: 'MURLOC', games: 15, installs: 5, share: rateByHand(15, 35), placement: placementByHand(repeat([1, 2, 5], 5)),
    top: rateByHand(10, 15), first: rateByHand(5, 15), quality: 'ok',
  });
  assert.deepEqual([row('MURLOC').share.value, row('MURLOC').placement.mean, row('MURLOC').placement.dist], [0.429, 2.667, [5, 5, 0, 0, 5, 0, 0, 0]]);
  // MIXED: 10 of 35 from ten installations; places 3 ×5 and 7 ×5.
  assert.deepEqual(row('MIXED'), {
    comp: 'MIXED', games: 10, installs: 10, share: rateByHand(10, 35), placement: placementByHand(repeat([3, 7], 5)),
    top: rateByHand(5, 10), first: rateByHand(0, 10), quality: 'ok',
  });
  assert.deepEqual(d.rows.map(r => r.comp), ['MECH', 'MURLOC', 'MIXED'], 'the rankable place first, then by games');
});

test('AC16: in Duos the top is the top 2, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  const d = kit.answer('bg-comps', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5], 'the game placed 7 counts nowhere');
  assert.deepEqual(d.rows, [{
    comp: 'BEAST', games: 10, installs: 5, share: rateByHand(10, 10), placement: placementByHand(repeat([1, 3], 5), 4),
    top: rateByHand(5, 10), first: rateByHand(5, 10), quality: 'ok',
  }]);
});

test('nesting: the comps split the slice, so the rest after the published ones passes the thresholds or the smallest goes', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.add(11, battlegrounds({ comp: 'DEMON', placement: 8 }));
  kit.refresh();
  // 36 games of 11 installations. DEMON is one game of one installation: under the threshold. With MECH, MURLOC and
  // MIXED published the rest of the slice would be that game and its place 8; MECH, the smallest (10 games of 5
  // installations against MIXED's 10 of 10), goes too, and the rest is 11 games of 6 installations.
  const d = kit.answer('bg-comps', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs, d.suppressed], [36, 11, 2]);
  assert.deepEqual(d.rows.map(r => [r.comp, r.share]), [['MURLOC', rateByHand(15, 36)], ['MIXED', rateByHand(10, 36)]]);
});

test('every window of the line: the last 7 days inside the last 30 inside the patch, and the unknown build apart', () => {
  const patches = { v: 1, lines: { battlegrounds: [{ id: 'p1', fromBuild: 100, fromDay: TODAY - 40 }] } };
  const kit = recordsKit({ views: [view], patches });
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 1].map(placement => battlegrounds({ comp: 'MURLOC', placement }, { build: 100 })));
  for (let n = 6; n <= 10; n++) kit.add(n, ...[8, 8].map(placement => battlegrounds({ comp: 'MECH', placement }, { build: 100, day: TODAY - 20 })));
  for (let n = 11; n <= 15; n++) kit.add(n, ...[4, 4].map(placement => battlegrounds({ comp: 'PIRATE', placement }, { day: TODAY - 3 })));
  kit.refresh();
  const comps = query => kit.answer('bg-comps', query).data.rows.map(r => [r.comp, r.games]);
  // patch = 30d = 20 games of 10 installations; 7d = MURLOC's 10 of 5: 30d − 7d is MECH's 10 of 5, so 7d is published.
  assert.deepEqual(comps({}), [['MURLOC', 10], ['MECH', 10]]);
  assert.deepEqual(comps({ window: '30d' }), [['MURLOC', 10], ['MECH', 10]]);
  assert.deepEqual(comps({ window: '7d' }), [['MURLOC', 10]]);
  assert.deepEqual(comps({ patch: 'unknown' }), [['PIRATE', 10]]);
  const a = kit.answer('bg-comps', { window: '7d' });
  assert.deepEqual([a.period.patch, a.period.window, a.period.builds, a.period.fromDay], ['p1', '7d', [100, 100], TODAY - 6]);
  assert.equal(kit.answer('bg-comps', { patch: 'unknown' }).period.builds, null);
});

test('golden: the worked example as the route answers it, which OwnBattlegroundsTests reads', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  assert.deepEqual(kit.answer('bg-comps', { mode: 'solo', mmr: '0-3999' }).data, HIDDEN, 'nobody played with a rating');
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '0-3999' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-comps', query) })));
});

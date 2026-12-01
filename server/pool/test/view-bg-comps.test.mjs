// The view bg-comps (TASK-2026-11-26-pro-collection D1, AC16; metric bg.comp.records): Battlegrounds final comps from
// game records by mode and MMR range. Every expectation is worked out by hand in the comments.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-comps.mjs';
import * as heroes from '../node/records/views/bg-heroes.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import * as trinkets from '../node/records/views/bg-trinkets.mjs';
import { TODAY, battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };
const VIEWS = [heroes, trinkets, view, tierups];
const KEYS = VIEWS.map(v => v.key);
const ALL = [{ mode: 'solo', mmr: 'all' }];

/**
 * The worked example, solo: MURLOC, installs 1-5, three games each at places 1, 2 and 5; MECH, installs 6-10, two games
 * each at place 4; MIXED, installs 1-10, one game each at place 3 (installs 6-10: 7); installs 1-5, two games each
 * without a comp (places 2 and 6). Duos: BEAST, installs 1-5, two games each at places 1 and 3, and a sixth
 * installation's game placed 7.
 */
function games(kit) {
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 2, 5].map(placement => battlegrounds({ comp: 'MURLOC', placement })));
  for (let n = 6; n <= 10; n++) kit.add(n, ...[4, 4].map(placement => battlegrounds({ comp: 'MECH', placement })));
  for (let n = 1; n <= 10; n++) kit.add(n, battlegrounds({ comp: 'MIXED', placement: n <= 5 ? 3 : 7 }));
  for (let n = 1; n <= 5; n++) kit.add(n, ...[2, 6].map(placement => battlegrounds({ placement })));
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 3].map(placement => battlegrounds({ comp: 'BEAST', placement }, { mode: 'duos' })));
  kit.add(6, battlegrounds({ comp: 'BEAST', placement: 7 }, { mode: 'duos' }));
}

test('AC16: a comp\'s share is of the slice\'s games with a comp, its place, top and first of its own games', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-comps', { mode: 'solo' }).data;
  // The slice: every game, 45 of 10 installations. 15 + 10 + 10 have a comp; the 10 without one (of 5 installations)
  // count in the totals only, and leave the games with a comp published, the share's denominator, 35.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [45, 10, 'ok', 0]);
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

test('nesting: the comps split the games with a comp, so the rest after the published ones passes the thresholds or the smallest goes', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.add(11, battlegrounds({ comp: 'DEMON', placement: 8 }));
  kit.refresh();
  // The slice 46 games of 11 installations, 36 with a comp. DEMON is one game of one installation: under the
  // threshold. With MECH, MURLOC and MIXED published the rest of the games with a comp would be that game and its place
  // 8; MECH, the smallest (10 games of 5 installations against MIXED's 10 of 10), goes too, and the rest is 11 games
  // of 6 installations.
  const d = kit.answer('bg-comps', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs, d.suppressed], [46, 11, 2]);
  assert.deepEqual(d.rows.map(r => [r.comp, r.share]), [['MURLOC', rateByHand(15, 36)], ['MIXED', rateByHand(10, 36)]]);
});

/**
 * Review M1's probe: installs 1-6, ten games each, five MURLOC at places 1-5 and five DEMON at 4-8; install 7, an app
 * without bg.comp, three games at places 8, 8 and 7. Every game picks H1 from H1 and H2 and reaches tier 3.
 */
function laggard(pool) {
  const common = { offered: ['TB_BaconShop_HERO_01', 'TB_BaconShop_HERO_02'], picked: 'TB_BaconShop_HERO_01', tierups: [[2, 2], [4, 3]] };
  for (let n = 1; n <= 6; n++) {
    for (let i = 0; i < 5; i++) {
      pool.add(n, battlegrounds({ ...common, comp: 'MURLOC', placement: 1 + i }), battlegrounds({ ...common, comp: 'DEMON', placement: 4 + i }));
    }
  }
  for (const placement of [8, 8, 7]) pool.add(7, battlegrounds({ ...common, placement }));
}

test('review M1: one slice of every Battlegrounds record in all four views, so no view minus another is a lagging app\'s games', () => {
  const kit = recordsKit({ views: VIEWS });
  const pool = bgAuditPool(kit);
  laggard(pool);
  kit.refresh();
  const data = key => kit.answer(key, { mode: 'solo' }).data;
  // Every view's slice is the 63 games of 7 installations (round 1: the comps' slice was the 60 games with a comp, so
  // the tier-2 row 63 minus the comps 60 was install 7's 3 games and their places, 23).
  assert.deepEqual(KEYS.map(key => [data(key).games, data(key).installs]), KEYS.map(() => [63, 7]));
  // The games with a comp, 60 of 6, are inside the slice with install 7's 3 games as the rest: hidden, and every share
  // with them. Their published comps would make all of them, so one more goes (MURLOC and DEMON are 30 games of 6: the
  // first met, MURLOC).
  const comps = data('bg-comps');
  assert.deepEqual([comps.suppressed, comps.rows.map(r => [r.comp, r.share, r.placement.dist])], [1, [['DEMON', null, [0, 0, 0, 6, 6, 6, 6, 6]]]]);
  // The timings and H1's places are every game's, as the slice is.
  assert.deepEqual(data('bg-tierups').rows.map(r => [r.tier, r.games, r.placement.mean]), [[2, 63, 4.651], [3, 63, 4.651]]);
  assert.deepEqual(data('bg-heroes').rows[0].placement.dist, [6, 6, 6, 12, 12, 6, 7, 8]);
  // Neither the tier-2 row minus the comps nor H1's places minus the comps' leave fewer than 5 installations.
  assert.deepEqual(bgAudit(pool, bgPublished(kit, KEYS, ALL)), []);
});

test('known limit: the timings minus the comps, when the games without either are 5 installations\' and every game with a comp has a whole list', {
  todo: 'docs/analytics-metrics.md, bg.comp.records: a combination of the bases of two views (the slice, the games with a comp, the games with a whole tier list)',
}, () => {
  const kit = recordsKit({ views: VIEWS });
  const pool = bgAuditPool(kit);
  laggard(pool);
  // Installs 8-12 leave twice each before their tavern leaves tier 1, with an empty board (no comp): places 8 and 7.
  for (let n = 8; n <= 12; n++) {
    pool.add(n, ...[8, 7].map(placement => battlegrounds({ offered: ['TB_BaconShop_HERO_01', 'TB_BaconShop_HERO_02'], picked: 'TB_BaconShop_HERO_01', placement, tierups: [] })));
  }
  kit.refresh();
  // The slice 73 games of 12 installations; the games with a comp 60 of 6 and those with a whole list 63 of 7 are each
  // 10 games of 5 installations short of it (installs 8-12, plus install 7 for the comps): both pairs pass, all
  // published. The tier-2 row minus the comps is install 7's three games, and every game with a comp is in the row.
  assert.deepEqual(bgAudit(pool, bgPublished(kit, KEYS, ALL)), []);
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

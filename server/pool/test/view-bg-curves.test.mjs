// The view bg-curves (TASK-2026-12-02-bg-overlay-redesign AC13c; metric bg.curve.records): on which turn the tavern
// reached each tier, with the share of the games that reached the tier and the place of each, by mode and MMR range.
// The pool does not publish it (review M2 of C2, round 4): the module waits in records/withheld/, which the loader does
// not read. Its tests stay for the package that returns it; every expectation is worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import { loadModules } from '../node/records/loader.mjs';
import * as view from '../node/records/withheld/bg-curves.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, tiers: [], curves: [] };
/** A row by hand: its games and installations, its share of `of` games and the places of its games (8 solo, 4 Duos). */
const row = (games, installs, of, places, last = 8) => ({ games, installs, share: rateByHand(games, of), placement: placementByHand(places, last), quality: 'ok' });
const tierRow = (tier, turn, ...rest) => ({ tier, turn, ...row(...rest) });

/**
 * The worked example, solo: installations 1-10, two games each. A: tiers 2-5 on turns 2, 3, 5 and 7, 2nd. B: tiers 2-4 on
 * turns 2, 4 and 6, 6th. Each installation also has a game that never left tier 1 (8th), and installations 1-5 one back
 * from a reconnect ([[10, 5]], 4th): both count in the slice's totals only. Duos: installations 1-5, two games each,
 * tiers 2-4 on turns 2, 3 and 5, at places 1 and 4, and a sixth installation's game placed 5.
 */
function games(kit) {
  for (let n = 1; n <= 10; n++) {
    kit.add(n,
      battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4], [7, 5]], placement: 2 }),
      battlegrounds({ tierups: [[2, 2], [4, 3], [6, 4]], placement: 6 }),
      battlegrounds({ tierups: [], placement: 8 }));
  }
  for (let n = 1; n <= 5; n++) kit.add(n, battlegrounds({ tierups: [[10, 5]], placement: 4 }));
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 4].map(placement => battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4]], placement }, { mode: 'duos' })));
  kit.add(6, battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4]], placement: 5 }, { mode: 'duos' }));
}

test('AC13c: each tier\'s turns with their share of the games that reached it and their places; no curves', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  // The slice is every game, 35 of 10 installations; only the 20 with a whole list are in rows.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [35, 10, 'ok', 0]);
  const a = repeat([2], 10);
  const b = repeat([6], 10);
  assert.deepEqual(d.tiers, [
    // Tier 2 on turn 2: all 20. Tier 3: A on turn 3 ("3 on 3") and B on 4, half each. Tier 4: A on 5, B on 6. Tier 5:
    // A alone, on turn 7: all the games that reached it. Tier 6: none.
    tierRow(2, 2, 20, 10, 20, repeat([2, 6], 10)),
    tierRow(3, 3, 10, 10, 20, a), tierRow(3, 4, 10, 10, 20, b),
    tierRow(4, 5, 10, 10, 20, a), tierRow(4, 6, 10, 10, 20, b),
    tierRow(5, 7, 10, 10, 10, a),
  ]);
  // 2-3-5 and 2-4-6 would each be 10 games of 10 installations: not published.
  assert.deepEqual(d.curves, []);
  assert.deepEqual(d.tiers.find(r => r.tier === 3 && r.turn === 3).share, { num: 10, den: 20, value: 0.5, low: 0.299, high: 0.701, rankable: false });
});

test('AC13c: in Duos the places are 1 to 4, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'duos' }).data;
  assert.deepEqual([d.games, d.installs], [10, 5], 'the game placed 5 counts nowhere');
  const places = repeat([1, 4], 5);
  assert.deepEqual(d.tiers, [tierRow(2, 2, 10, 5, 10, places, 4), tierRow(3, 3, 10, 5, 10, places, 4), tierRow(4, 5, 10, 5, 10, places, 4)]);
  assert.deepEqual(d.curves, []);
});

test('a whole list to tier 7 counts on tiers 2-6; one with a skipped tier or after a reconnect in no row', () => {
  const kit = recordsKit({ views: [view] });
  // Installations 1-5, two games each through tier 7 (turns 1, 3, 5, 7, 9, 11), 1st. Installations 6-10: once a list
  // without tier 3 ([[2, 2], [5, 4]]), once one after a reconnect at tier 3 ([[6, 3], [8, 4]]), both 7th.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 1].map(placement => battlegrounds({ tierups: [[1, 2], [3, 3], [5, 4], [7, 5], [9, 6], [11, 7]], placement })));
  for (let n = 6; n <= 10; n++) kit.add(n, battlegrounds({ tierups: [[2, 2], [5, 4]], placement: 7 }), battlegrounds({ tierups: [[6, 3], [8, 4]], placement: 7 }));
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs], [20, 10]);
  const firsts = repeat([1], 10);
  assert.deepEqual(d.tiers, [[2, 1], [3, 3], [4, 5], [5, 7], [6, 9]].map(([tier, turn]) => tierRow(tier, turn, 10, 5, 10, firsts)));
  assert.deepEqual(d.curves, []);
});

test('nesting: a turn of a few games hides one more turn of its tier', () => {
  const kit = recordsKit({ views: [view] });
  // Installations 1-6, two games each: 2-3-5, 3rd. Installation 7, one game: 2-4-5, 8th. Installations 8-12, two games
  // each: 2-3-6, 5th. Tier 3 on turn 4 is one game of one installation: tier 3 on turn 3 would give it (and its place) as
  // the games that reached tier 3 minus it, so it goes too.
  for (let n = 1; n <= 6; n++) kit.add(n, ...[3, 3].map(placement => battlegrounds({ tierups: [[2, 2], [3, 3], [5, 4]], placement })));
  kit.add(7, battlegrounds({ tierups: [[2, 2], [4, 3], [5, 4]], placement: 8 }));
  for (let n = 8; n <= 12; n++) kit.add(n, ...[5, 5].map(placement => battlegrounds({ tierups: [[2, 2], [3, 3], [6, 4]], placement })));
  kit.refresh();
  const d = kit.answer('bg-curves', { mode: 'solo' }).data;
  const all = [...repeat([3], 12), 8, ...repeat([5], 10)];
  assert.deepEqual(d.tiers, [
    tierRow(2, 2, 23, 12, 23, all),
    tierRow(4, 5, 13, 7, 23, [...repeat([3], 12), 8]),
    tierRow(4, 6, 10, 5, 23, repeat([5], 10)),
  ]);
  assert.deepEqual(d.curves, []);
  assert.equal(d.suppressed, 2, 'tier 3 on turns 3 and 4');
});

/** Two games each of installations from..to with this list of tier-ups and place. */
const adder = pool => (from, to, tierups, placement) => {
  for (let n = from; n <= to; n++) pool.add(n, ...[placement, placement].map(p => battlegrounds({ tierups, placement: p })));
};

/**
 * Review M2 and round 3, point 4: installation 9 reached tier 3 on turn 4 and stopped there, two games at 8th. 1-6:
 * 2-4-6, 3rd; 11-16: 3-4-6, 5th. In `curves` (21-36 give tier 4 on turn 6 games of other turns of tier 3) the row
 * (3, 4) minus the curves 2-4-6 and 3-4-6 gave installation 9's places; in `tiers` (no 21-36: every game of (4, 6)
 * came through (3, 4)) the row (3, 4) minus (4, 6) gives them.
 */
function stoppedAtThree(pool, { curves }) {
  const add = adder(pool);
  add(1, 6, [[2, 2], [4, 3], [6, 4]], 3);
  add(11, 16, [[3, 2], [4, 3], [6, 4]], 5);
  add(9, 9, [[2, 2], [4, 3]], 8);
  if (curves) {
    add(21, 26, [[2, 2], [3, 3], [6, 4]], 2);
    add(21, 26, [[2, 2], [3, 3]], 7);
    add(31, 36, [[2, 2], [5, 3]], 6);
    add(31, 36, [[2, 2], [5, 3], [6, 4]], 4);
  } else {
    add(21, 26, [[2, 2], [3, 3], [5, 4]], 2);
    add(21, 26, [[2, 2], [3, 3]], 7);
  }
}

const MMRS = ['all', '0-3999', '4000-5999', '6000-7999', '8000+'];
/** The Battlegrounds views the pool loads (with the checkout's catalogue), as the kit takes a module. */
const loadedBg = async () => (await loadModules({ log: () => {} })).views.filter(v => v.line === 'battlegrounds')
  .map(v => ({ ...v, unsupported: v.unsupported ?? undefined }));

test('round 4: the pool loads no bg-curves, with the catalogue or without it, and answers unknown_view in every window and range', async () => {
  for (const catalog of [undefined, null]) {
    const loaded = await loadModules({ catalog, log: () => {} });
    assert.deepEqual(loaded.rejected, [], 'nothing rejected: the module is not in views/');
    assert.ok(!loaded.views.some(v => v.key === 'bg-curves' || v.metric === 'bg.curve.records'), `catalog ${catalog}`);
  }
  const bgViews = await loadedBg();
  const kit = recordsKit({ views: bgViews });
  const pool = bgAuditPool(kit);
  stoppedAtThree(pool, { curves: true });
  kit.add(40, battlegrounds({ tierups: [[2, 2]], placement: 1 }, { mode: 'duos' }));
  assert.equal(kit.refresh().built, true);
  assert.equal(kit.status().views, bgViews.length, 'no row of bg-curves in the snapshot');
  for (const w of kit.answer('bg-tierups', { mode: 'solo' }).windows) {
    for (const mode of ['solo', 'duos']) {
      for (const mmr of MMRS) {
        const reply = kit.request('bg-curves', { mode, mmr, patch: w.patch, window: w.window });
        assert.deepEqual(reply, { status: 404, body: { ok: false, error: 'unknown_view' } }, `${w.patch}/${w.window} ${mode}/${mmr}`);
      }
    }
  }
});

test('review M2 and round 3: what the pool publishes gives no set; the withheld view still would', async () => {
  const bgViews = await loadedBg();
  const keys = bgViews.map(v => v.key);
  const queries = MMRS.map(mmr => ({ mode: 'solo', mmr }));
  for (const curves of [true, false]) {
    const kit = recordsKit({ views: bgViews });
    const pool = bgAuditPool(kit);
    stoppedAtThree(pool, { curves });
    kit.refresh();
    assert.deepEqual(bgAudit(pool, bgPublished(kit, keys, queries)), [], `curves ${curves}`);

    // The reason it is withheld: the same records through the module as it stands.
    const withheld = recordsKit({ views: [view, tierups] });
    const again = bgAuditPool(withheld);
    stoppedAtThree(again, { curves });
    withheld.refresh();
    assert.deepEqual(withheld.answer('bg-curves', { mode: 'solo' }).data.curves, [], 'curves stay empty');
    const found = bgAudit(again, bgPublished(withheld, ['bg-curves', 'bg-tierups'], [{ mode: 'solo', mmr: 'all' }]).filter(g => g.places));
    assert.deepEqual(found.map(f => [f.installs, f.records]), curves ? [] : [[1, 2]], `curves ${curves}: ${JSON.stringify(found)}`);
  }
});

test('golden: the worked example as the route answers it, which OwnBgCurvesTests reads', () => {
  const kit = recordsKit({ views: [view] });
  games(kit);
  kit.refresh();
  assert.deepEqual(kit.answer('bg-curves', { mode: 'solo', mmr: '8000+' }).data, HIDDEN);
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '8000+' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-curves', query) })));
});

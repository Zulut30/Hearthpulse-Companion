// A forget and the Battlegrounds views (TASK-2026-11-26-pro-collection D1; A6 round 8, docs/analytics-records.md
// "Deletion"): the forget of an installation whose records a view took withdraws that view as a whole until the next
// publication. The views take every record of both modes (bg-heropower those with hp, every record of this scene), so a
// forget of a Battlegrounds installation takes all of them, in every mode and MMR range; the next publication counts
// without it. Every expectation is worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as comps from '../node/records/views/bg-comps.mjs';
import * as curves from '../node/records/views/bg-curves.mjs';
import * as heroes from '../node/records/views/bg-heroes.mjs';
import * as heropower from '../node/records/views/bg-heropower.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import * as timewarp from '../node/records/views/bg-timewarp.mjs';
import * as trinkets from '../node/records/views/bg-trinkets.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { meanByHand, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const H = n => `TB_BaconShop_HERO_0${n}`;
const T = n => `BG30_MagicItem_40${n}`;
const KEYS = ['bg-comps', 'bg-curves', 'bg-heroes', 'bg-heropower', 'bg-tierups', 'bg-timewarp', 'bg-trinkets'];
// Every game presses its hero power on turn 2 and fights on turns 1 and 2, so bg-heropower takes every record too.
const PRESSES = { hp: [[2, 'TB_BaconShop_HP_001']], combats: [[1, 'W', 0, 3], [2, 'L', 3, 0]] };
// Every game of the scene opens the Timewarped tavern once: W1 and W2 on 3 Murlocs of 5, W1 taken (bg-timewarp).
const W = n => `BG34_Giant_00${n}`;
const TAVERN = Object.freeze({ choices: [[5, 'discover', 'BG34_BlackMarket', [W(1), W(2)], [W(1)], ['MURLOC', 3, 5]]] });

/**
 * Solo without a rating: installations 1-6, two games each at the installation's number as place, H1 picked from H1 and
 * H2, MURLOC, tier 2 on turn 2 and tier 3 on turn 4, T1 picked from T1 and T2. Solo at 6000: installations 21-25, two
 * games each at places 5 and 7, H5 picked from H5 and H6, DEMON, never past tier 1, no trinket. Duos: installations
 * 11-15, two games each at places 1 and 4, H3 picked from H3 and H4, DEMON, tier 2 on turn 2.
 */
function scene(kit) {
  for (let n = 1; n <= 6; n++) {
    const game = () => battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement: n, comp: 'MURLOC', tierups: [[2, 2], [4, 3]],
      trinkets: { o: [T(1), T(2)], p: [T(1)] }, ...PRESSES, ...TAVERN });
    kit.add(n, game(), game());
  }
  for (let n = 21; n <= 25; n++) {
    kit.add(n, ...[5, 7].map(placement => battlegrounds({ offered: [H(5), H(6)], picked: H(5), placement, comp: 'DEMON', tierups: [], mmr: 6000, ...PRESSES, ...TAVERN })));
  }
  for (let n = 11; n <= 15; n++) {
    kit.add(n, ...[1, 4].map(placement => battlegrounds({ offered: [H(3), H(4)], picked: H(3), placement, comp: 'DEMON', tierups: [[2, 2]], ...PRESSES, ...TAVERN }, { mode: 'duos' })));
  }
}

test('a forget of a Battlegrounds installation withdraws every Battlegrounds view in every mode and MMR range; the next publication counts without it', () => {
  const kit = recordsKit({ views: [heroes, trinkets, comps, tierups, heropower, curves, timewarp] });
  scene(kit);
  assert.equal(kit.refresh().built, true);
  const SOLO = { mode: 'solo' };
  const RANGE = { mode: 'solo', mmr: '6000-7999' };
  const DUOS = { mode: 'duos' };
  // Solo of every range: 22 games of 11 installations in each view.
  for (const key of KEYS) assert.deepEqual([kit.answer(key, SOLO).data.games, kit.answer(key, SOLO).data.installs], [22, 11], key);
  // The slices installation 1 has no record in: published, with numbers.
  const others = () => Object.fromEntries(KEYS.flatMap(key => [RANGE, DUOS].map(q => [`${key} ${q.mode}/${q.mmr ?? 'all'}`, kit.answer(key, q).data])));
  const before = others();
  for (const [name, data] of Object.entries(before)) assert.deepEqual([data.games, data.installs], [10, 5], name);

  kit.forget(1);
  // Its slice, a range and a mode it never played in, and a range nobody played in: every view goes.
  for (const key of KEYS) {
    for (const q of [SOLO, RANGE, DUOS, { mode: 'duos', mmr: '0-3999' }]) {
      const a = kit.answer(key, q);
      assert.deepEqual([a.available, a.reason, a.published, a.data], [false, 'rebuilding', null, null], `${key} ${JSON.stringify(q)}`);
    }
  }
  assert.deepEqual(kit.logs, KEYS.map(view => ({ ok: true, status: 'records_withdrawn', view, withdrawals: 1 })), 'one line a view, in order of key');
  assert.deepEqual(kit.status().withdrawals, Object.fromEntries(KEYS.map(key => [key, 1])));
  assert.equal(kit.refresh().built, false, 'nothing is published again in the day');

  kit.nextPublication();
  assert.equal(kit.refresh().built, true);
  // Solo of every range: 20 games of 10 installations. Installations 2-6 placed 2, 2, 3, 3 ... 6, 6 (mean 4, six in the
  // top 4, none first), installation 1's two firsts gone.
  const places = [2, 2, 3, 3, 4, 4, 5, 5, 6, 6];
  const solo = Object.fromEntries(KEYS.map(key => [key, kit.answer(key, SOLO).data]));
  for (const key of KEYS) assert.deepEqual([solo[key].games, solo[key].installs], [20, 10], key);
  // H1: offered in its 10 games and picked in all of them; H2 offered there, never picked.
  const hero = n => solo['bg-heroes'].rows.find(r => r.hero === H(n));
  assert.deepEqual(hero(1), { hero: H(1), offered: 10, installs: 5, pick: rateByHand(10, 10), placement: placementByHand(places),
    top: rateByHand(6, 10), first: rateByHand(0, 10), quality: 'ok' });
  assert.deepEqual(hero(2), { hero: H(2), offered: 10, installs: 5, pick: rateByHand(0, 10), placement: null, top: null, first: null, quality: 'small_sample' });
  assert.equal(solo['bg-heroes'].suppressed, 0);
  // MURLOC: 10 of the 20 games with a comp; DEMON the other 10, at 5 and 7.
  const comp = name => solo['bg-comps'].rows.find(r => r.comp === name);
  assert.deepEqual(comp('MURLOC'), { comp: 'MURLOC', games: 10, installs: 5, share: rateByHand(10, 20), placement: placementByHand(places),
    top: rateByHand(6, 10), first: rateByHand(0, 10), quality: 'ok' });
  assert.deepEqual([comp('DEMON').games, comp('DEMON').share, comp('DEMON').placement], [10, rateByHand(10, 20), placementByHand(repeat([5, 7], 5))]);
  // T1: offered in the 10 games and picked in all of them; T2 offered there, never picked: no share, as its num would be
  // the picks of no installation.
  const trinket = n => solo['bg-trinkets'].rows.find(r => r.trinket === T(n));
  assert.deepEqual(trinket(1), { trinket: T(1), offered: 10, pick: rateByHand(10, 10), placement: placementByHand(places), top: rateByHand(6, 10), quality: 'ok' });
  assert.deepEqual(trinket(2), { trinket: T(2), offered: 10, pick: null, placement: null, top: null, quality: 'small_sample' });
  // Tiers 2 and 3: the same 10 games, turns 2 and 4; the mean place held in 1..8.
  const tier = (t, turn) => ({ tier: t, games: 10, installs: 5, turn: meanByHand(repeat([turn], 10)), placement: meanByHand(places, 0.3, [1, 8]), quality: 'ok' });
  assert.deepEqual(solo['bg-tierups'].rows, [tier(2, 2), tier(3, 4)]);
  // H1's hero power: pressed on turn 2 in each of its 10 games, which fought on turns 1 and 2. The tiers of the same 10
  // games: tier 2 on turn 2 and tier 3 on turn 4, every game that reached each; none reached tier 4, so no curve.
  const h1 = solo['bg-heropower'].rows.find(r => r.hero === H(1));
  assert.deepEqual([h1.games, h1.installs, h1.used, h1.first, h1.turns.slice(0, 3), h1.placement],
    [10, 5, rateByHand(10, 10), meanByHand(repeat([2], 10)), [rateByHand(0, 10), rateByHand(10, 10), null], placementByHand(places)]);
  const reached = (t, turn) => ({ tier: t, turn, games: 10, installs: 5, share: rateByHand(10, 10), placement: placementByHand(places), quality: 'ok' });
  assert.deepEqual([solo['bg-curves'].tiers, solo['bg-curves'].curves], [[reached(2, 2), reached(3, 4)], []]);
  // W1: every game's tavern offered it and took it, at 3 Murlocs: the ALL and MURLOC rows are those 20 games, places
  // 2-6 twice and installations 21-25's 5 and 7; W2 offered there, never taken.
  const tw = [...places, ...repeat([5, 7], 5)];
  const taken = tribe => ({ card: W(1), tribe, offered: 20, installs: 10, pick: rateByHand(20, 20), placement: placementByHand(tw), quality: 'ok' });
  const left = tribe => ({ card: W(2), tribe, offered: 20, installs: 10, pick: null, placement: null, quality: 'small_sample' });
  assert.deepEqual(solo['bg-timewarp'].rows, [taken('ALL'), taken('MURLOC'), left('ALL'), left('MURLOC')]);
  assert.deepEqual(others(), before, 'the slices without installation 1 as they were');
});

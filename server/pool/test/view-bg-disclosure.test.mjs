// What the Battlegrounds views publish together (TASK-2026-11-26-pro-collection D1 round 2, review M1): on random
// small pools no combination of their numbers with places is the places of fewer than 5 installations. The audit is
// exact (records-audit.mjs): the reader is not told which cells are empty.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as comps from '../node/records/views/bg-comps.mjs';
import * as curves from '../node/records/views/bg-curves.mjs';
import * as heroes from '../node/records/views/bg-heroes.mjs';
import * as heropower from '../node/records/views/bg-heropower.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import * as timewarp from '../node/records/views/bg-timewarp.mjs';
import * as trinkets from '../node/records/views/bg-trinkets.mjs';
import { exactDisclosures, steadyNumbers } from './records-audit.mjs';
import { battlegrounds, recordsKit } from './records-kit.mjs';
import { bgAuditPool, bgCells, bgPublished, tierReached } from './bg-records-kit.mjs';

const VIEWS = [heroes, trinkets, comps, tierups, heropower, curves, timewarp];
const KEYS = VIEWS.map(v => v.key);
const QUERIES = ['all', '0-3999', '6000-7999'].map(mmr => ({ mode: 'solo', mmr }));
const HEROES = [1, 2, 3, 4].map(n => `TB_BaconShop_HERO_0${n}`);
const TRINKETS = [1, 2, 3].map(n => `BG30_MagicItem_40${n}`);
const COMPS = ['MURLOC', 'DEMON'];
// Two curves (2-4-6 and 3-5-7), each stopping at tier 4, 5 or 6: rows 5 and 6 of bg-tierups cut across them (review M1
// of bg-rec-curve-2).
const LISTS = [[], [[2, 2]], [[2, 2], [4, 3]], ...[[[2, 2], [4, 3], [6, 4]], [[3, 2], [5, 3], [7, 4]]].flatMap(curve =>
  [curve, [...curve, [8, 5]], [...curve, [8, 5], [9, 6]]])];

/** A seeded generator (mulberry32): the same pools on every run. */
function random(seed) {
  let a = seed;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const label = r => `i${r.iid} ${r.mmr.at(-1)} ${r.bg.picked} ${r.bg.comp ?? '-'} tier ${tierReached(r.bg.tierups)} place ${r.bg.placement}`;

test('random small pools: no combination of the views\' numbers with places is fewer than 5 installations', () => {
  // Pools of 8 to 18 installations, 1 to 4 games each: no rating, 3500 or 6000; a pick of two offered of H1-H4; a comp
  // (none for an older app, 15 %); a whole list of LISTS or, one game in ten, one after a reconnect; a trinket picked
  // of two offered (70 %). Counts without a place (a share's complement among them) and a trinket's picks (the todo test
  // of view-bg-trinkets.test.mjs) are left out. Round 1 gave such a set in 56 pools of 300. Every game and cell has an
  // empty list of hero power presses (bg-heropower: its heroes' games are then the picks of bg-heroes).
  const kit0 = recordsKit({ views: [] });
  const cells = bgCells(kit0, { mmrs: [undefined, 3500, 6000], heroes: HEROES, comps: COMPS, lists: LISTS, trinkets: TRINKETS })
    .map(cell => ({ ...cell, bg: { ...cell.bg, hp: [] } }));
  kit0.close();
  let curveRows = 0;
  let middle = 0;
  for (let seed = 1; seed <= 150; seed++) {
    const next = random(seed);
    const pick = list => list[Math.floor(next() * list.length)];
    const kit = recordsKit({ views: VIEWS });
    const pool = bgAuditPool(kit);
    const installs = 8 + Math.floor(next() * 11);
    for (let n = 1; n <= installs; n++) {
      const mmr = pick([undefined, 3500, 6000]);
      const older = next() < 0.15;
      for (let g = 1 + Math.floor(next() * 4); g > 0; g--) {
        const picked = pick(HEROES);
        const list = pick([LISTS[0], LISTS[1], LISTS[2], LISTS[2], ...LISTS.slice(3)]);
        const trinket = pick(TRINKETS);
        pool.add(n, battlegrounds({
          offered: [picked, pick(HEROES)], picked, placement: 1 + Math.floor(next() * 8), mmr, hp: [],
          tierups: next() < 0.1 ? [[9, Math.max(3, list.length + 1)]] : list,
          ...(older ? {} : { comp: pick(COMPS) }),
          ...(next() < 0.7 ? { trinkets: { o: [trinket, pick(TRINKETS)], p: [trinket] } } : {}),
        }));
      }
    }
    kit.refresh();
    const groups = bgPublished(kit, KEYS, QUERIES).filter(g => g.places && !g.name.startsWith('bg-trinkets'));
    assert.deepEqual(exactDisclosures(pool.records, cells, groups, { label }), [], `seed ${seed}`);
    for (const q of QUERIES) {
      curveRows += kit.answer('bg-curves', q).data.curves.length;
      const tiers = kit.answer('bg-tierups', q).data.rows.map(r => r.tier);
      if (!tiers.includes(5) && tiers.includes(6)) middle++;
    }
    kit.close();
  }
  assert.ok(curveRows >= 20, `curves published: ${curveRows}`);
  assert.ok(middle >= 25, `ranges with row 5 hidden under a shown row 6: ${middle}`);
});

/**
 * The rows of an answer by what they are of (hero, trinket, comp, tier, curve), not by their place: rows sort by published
 * numbers.
 */
const byWhat = rows => Object.fromEntries(rows.map(r => [r.hero ?? r.trinket ?? r.comp ?? r.curve ?? r.tier, r]));
const byRow = data => ({ ...data, ...(data.rows ? { rows: byWhat(data.rows) } : { curves: byWhat(data.curves) }) });

test('A6 round 5: every count of the views moves with the noise, the installations too; suppressed and the tiers stay', () => {
  // Installs 1-6, ten games each with whole lists to tier 3, H1 picked from H1 and H2: five MURLOC at places 1-5 with T1
  // picked from T1 and T2, five DEMON at 4-8 with T2; installs 7-11 leave at the hero pick twice (H2; 8, 7). Every
  // view lists rows. Round 2 published a comp's and a tier's games and a hero's and a trinket's offered as they are,
  // and the rows' installations until round 5: the noise did not reach them, and a reader subtracted them exactly.
  // Installs 1-6 fight on turns 1 and 2; their MURLOC games press the hero power on turn 2 and reach tiers 2, 3 and 4
  // on turns 2, 4 and 6 (curve 2-4-6), the DEMON ones never press and reach them on 3, 5 and 7 (no share of all: a
  // count published twice is one number, and all of the games publish 1 exactly). Installs 7-11 send no presses.
  const build = key => {
    const kit = recordsKit({ views: VIEWS, noise: key });
    const H = n => HEROES[n - 1];
    const T = n => TRINKETS[n - 1];
    for (let n = 1; n <= 6; n++) {
      for (let i = 0; i < 5; i++) {
        const c = { offered: [H(1), H(2)], picked: H(1), combats: [[1, 'W', 0, 3], [2, 'L', 3, 0]] };
        kit.add(n, battlegrounds({ ...c, comp: 'MURLOC', placement: 1 + i, trinkets: { o: [T(1), T(2)], p: [T(1)] }, tierups: [[2, 2], [4, 3], [6, 4]], hp: [[2, 'TB_BaconShop_HP_001']] }),
          battlegrounds({ ...c, comp: 'DEMON', placement: 4 + i, trinkets: { o: [T(1), T(2)], p: [T(2)] }, tierups: [[3, 2], [5, 3], [7, 4]], hp: [] }));
      }
    }
    for (let n = 7; n <= 11; n++) kit.add(n, ...[8, 7].map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(2), placement, tierups: [] })));
    kit.refresh();
    return kit;
  };
  assert.deepEqual(steadyNumbers(build, kit => KEYS.map(key => byRow(kit.answer(key, { mode: 'solo' }).data))),
    ['*.rows.*.tier', '*.suppressed']);
});

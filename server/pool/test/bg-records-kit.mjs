// Helpers of the tests of the Battlegrounds record views (TASK-2026-11-26-pro-collection D1, AC16): the numbers by
// hand from the formulas of contract K3, not from stats.mjs; the golden file of each view, which the .NET test
// OwnBattlegroundsTests reads; the audit of what the four views publish together (records-audit.mjs).
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { validateEvent } from '../src/events.js';
import { mmrOf } from '../node/records/buckets.mjs';
import { patchOf, windowsOf } from '../node/records/periods.mjs';
import { disclosures } from './records-audit.mjs';
import { recordsKit } from './records-kit.mjs';

const Z = 1.96;
const round = x => Math.round(x * 1000) / 1000;

/** The Wilson interval of num of den (z = 1.96), unrounded. */
export function wilsonByHand(num, den) {
  const p = num / den;
  const z2 = Z * Z;
  const centre = (p + z2 / (2 * den)) / (1 + z2 / den);
  const half = (Z * Math.sqrt((p * (1 - p)) / den + z2 / (4 * den * den))) / (1 + z2 / den);
  return [Math.max(0, centre - half), Math.min(1, centre + half)];
}

/** RATE of num of den with a value (10 games or more, 5 installations): value, interval, rankable at 5 points. */
export function rateByHand(num, den) {
  const [low, high] = wilsonByHand(num, den);
  return { num, den, value: round(num / den), low: round(low), high: round(high), rankable: (high - low) / 2 <= 0.05 + 1e-9 };
}

/**
 * Mean ± 1.96·s/√n of values (10 or more), s the sample standard deviation; rankable within `limit` (null: never). With
 * `within` [low, high] the mean and its interval are held in the values' range (A6 round 5, QA Q11).
 */
export function meanByHand(values, limit = null, within = null) {
  const n = values.length;
  const mean = values.reduce((a, b) => a + b, 0) / n;
  const s = Math.sqrt(values.reduce((a, x) => a + (x - mean) ** 2, 0) / (n - 1));
  const half = (Z * s) / Math.sqrt(n);
  const hold = x => (within === null ? x : Math.min(Math.max(x, within[0]), within[1]));
  return { n, mean: round(hold(mean)), low: round(hold(mean - half)), high: round(hold(mean + half)), rankable: limit !== null && half <= limit + 1e-9 };
}

/** PLACEMENT of places 1..last (10 or more): the mean place with its interval (rankable within 0.3) and each place's count. */
export function placementByHand(places, last = 8) {
  const { n, mean, low, high, rankable } = meanByHand(places, 0.3, [1, last]);
  const dist = Array.from({ length: last }, (_, i) => places.filter(p => p === i + 1).length);
  return { n, mean, low, high, dist, rankable };
}

/** Keys of the noise on published counts (A6 round 4) for the tests that read under it: '0101…', '0202…', … */
export const noiseKeys = (count = 16) => Array.from({ length: count }, (_, k) => (k + 1).toString(16).padStart(2, '0').repeat(32));

/** The sum of the places of a MEAN or PLACEMENT as a reader takes it from the answer: n times the mean. */
export const placeSum = m => m.n * m.mean;

/**
 * The readings of a subtraction under noise: for each key `build(kit)` fills a kit of `views` with that key, and
 * `read(data)` subtracts its published numbers (data(view) is the solo slice of all ranges); null where a number of
 * the subtraction is not published.
 */
export function noisyReads(views, keys, build, read) {
  return keys.map(key => {
    const kit = recordsKit({ views, noise: key });
    build(kit);
    kit.refresh();
    const r = read(view => kit.answer(view, { mode: 'solo' }).data);
    kit.close();
    return r;
  });
}

/** `count` copies of each value, in order: repeat([1, 5], 2) is [1, 1, 5, 5]. */
export const repeat = (values, count) => values.flatMap(v => Array(count).fill(v));

const file = name => new URL(`./golden/${name}.json`, import.meta.url);

/** JSON with every object or list that fits in 110 characters on one line, so a number object reads as one. */
function pretty(x, indent = '') {
  const flat = JSON.stringify(x);
  if (x === null || typeof x !== 'object' || flat.length <= 110) return flat;
  const inner = indent + '  ';
  const items = Array.isArray(x) ? x.map(v => inner + pretty(v, inner)) : Object.entries(x).map(([k, v]) => `${inner}${JSON.stringify(k)}: ${pretty(v, inner)}`);
  return Array.isArray(x) ? `[\n${items.join(',\n')}\n${indent}]` : `{\n${items.join(',\n')}\n${indent}}`;
}

/**
 * The golden file of a view: {v, view, rules, answers: [{query, answer}]}, the envelopes the route gave for the view's
 * worked example. The test compares them with the file; HP_REGEN_GOLDEN=1 writes the file instead (read its diff).
 */
export function golden(view, answers) {
  const content = { v: 1, view: view.key, rules: view.rules, answers };
  if (process.env.HP_REGEN_GOLDEN === '1') writeFileSync(file(view.key), pretty(content) + '\n');
  assert.deepEqual(JSON.parse(readFileSync(file(view.key), 'utf8')), content, `golden/${view.key}.json differs: HP_REGEN_GOLDEN=1 rewrites it`);
}

const MODE = Object.freeze({ bg: 'solo', duos: 'duos' });
const LAST = Object.freeze({ bg: 8, duos: 4 });

/** The highest tier a whole tier-up list reached (one step a tier from 2, in order); 1 without a whole list. */
export function tierReached(list) {
  let tier = 1;
  for (const step of list ?? []) {
    if (step[1] !== tier + 1) return 1;
    tier++;
  }
  return tier;
}

/**
 * Battlegrounds records of a records-kit as the audit reads them: `add(n, ...games)` stores them through the kit and
 * keeps each one a view counts (a Duos place above 4 counts nowhere) with its installation, day, patch, mode (solo or
 * duos), MMR ranges and its bg fields as the pool stored them.
 */
export function bgAuditPool(kit) {
  const records = [];
  return {
    records,
    add(n, ...games) {
      kit.add(n, ...games);
      for (const g of games) {
        const stored = JSON.parse(validateEvent(g, kit.today).body);
        if (!(stored.bg.placement <= LAST[g.mode])) continue;
        records.push({ iid: n, day: g.day ?? kit.today, patch: patchOf(kit.patches, 'battlegrounds', g.build ?? null), mode: MODE[g.mode],
          mmr: mmrOf(g.mode, stored), bg: stored.bg });
      }
    },
  };
}

const offersOf = bg => new Set([...(bg.trinkets?.o ?? []), ...(bg.trinkets?.p ?? [])]);

/** The turns of a whole tier-up list (tier 2, 3, ... in a row), tier 2 first; empty for any other list. */
export function wholeTurns(list) {
  const turns = [];
  for (const step of list ?? []) {
    if (step[1] !== turns.length + 2) return [];
    turns.push(step[0]);
  }
  return turns;
}

/**
 * The curve of a tier-up list as bg.curve.records defines it, null without a whole list to tier 4: the turns of tiers 2,
 * 3 and 4 joined by hyphens, a turn from 4, 7 and 9 on written "4+", "7+" and "9+".
 */
export function curveByHand(list) {
  const turns = wholeTurns(list);
  if (turns.length < 3) return null;
  return [[turns[0], 4], [turns[1], 7], [turns[2], 9]].map(([turn, late]) => (turn >= late ? `${late}+` : `${turn}`)).join('-');
}

/** The turn of a record's last fight, 0 without one. */
const lastFight = bg => Math.max(0, ...(bg.combats ?? []).map(c => c[0]));

/**
 * The sets of records whose numbers the views `keys` published in every window and query ({mode, mmr}), from the answers
 * and the record fields, not from the views; `places`: their places are published too (a hero's or a trinket's picks, a
 * comp, a tier row, a hero's games with hp, a curve), not only their count (a slice, offers, the games
 * with a comp, a hero's games that pressed or still played on a turn, the games that reached a tier).
 */
export function bgPublished(kit, keys, queries) {
  const out = [];
  const windows = windowsOf(kit.patches, 'battlegrounds', kit.today);
  for (const key of keys) {
    for (const w of kit.answer(key).windows) {
      const win = windows.find(x => x.patch === w.patch && x.window === w.window);
      for (const q of queries) {
        const data = kit.answer(key, { ...q, patch: w.patch, window: w.window }).data;
        if (data.games === null) continue;
        const add = (name, has, places = false) => out.push({ name: `${key} ${w.patch}/${w.window} ${q.mode}/${q.mmr} ${name}`, places,
          has: r => win.has(r) && r.mode === q.mode && r.mmr.includes(q.mmr) && has(r) });
        if (key === 'bg-heropower') {
          add('slice', r => Array.isArray(r.bg.hp));
          for (const row of data.rows) {
            const hero = r => Array.isArray(r.bg.hp) && r.bg.picked === row.hero;
            add(`hero ${row.hero}`, hero, row.placement !== null);
            if (row.first !== null) add(`pressed ${row.hero}`, r => hero(r) && r.bg.hp.length > 0);
            row.turns.forEach((turn, i) => { if (turn !== null) add(`turn ${i + 1} ${row.hero}`, r => hero(r) && lastFight(r.bg) >= i + 1); });
          }
          continue;
        }
        add('slice', () => true);
        if (key === 'bg-curves') {
          if (data.curves.some(row => row.share !== null)) add('reached 4', r => wholeTurns(r.bg.tierups).length >= 3);
          for (const row of data.curves) add(`curve ${row.curve}`, r => curveByHand(r.bg.tierups) === row.curve, true);
          continue;
        }
        if (key === 'bg-comps' && data.rows.some(row => row.share !== null)) add('with a comp', r => typeof r.bg.comp === 'string');
        for (const row of data.rows) {
          if (key === 'bg-heroes') {
            if (row.offered !== null) add(`offered ${row.hero}`, r => (r.bg.offered ?? []).includes(row.hero));
            if (row.placement !== null) add(`picked ${row.hero}`, r => r.bg.picked === row.hero, true);
          } else if (key === 'bg-trinkets') {
            add(`offered ${row.trinket}`, r => offersOf(r.bg).has(row.trinket));
            if (row.placement !== null) add(`picked ${row.trinket}`, r => (r.bg.trinkets?.p ?? []).includes(row.trinket), true);
          } else if (key === 'bg-comps') {
            add(`comp ${row.comp}`, r => r.bg.comp === row.comp, true);
          } else {
            add(`tier ${row.tier}`, r => tierReached(r.bg.tierups) >= row.tier, true);
          }
        }
      }
    }
  }
  return out;
}

/**
 * One audit record per cell a reader cannot rule out (exactDisclosures), solo on the kit's day: each rating of `mmrs`,
 * picked hero and second hero offered, comp of `comps` or none, list of `lists`, and no trinkets or two of `trinkets`
 * offered with the first picked.
 */
export function bgCells(kit, { mmrs, heroes, comps, lists, trinkets }) {
  const offers = [undefined, ...trinkets.flatMap(p => trinkets.map(o => ({ o: [...new Set([p, o])], p: [p] })))];
  const out = [];
  for (const mmr of mmrs) for (const picked of heroes) for (const second of heroes) for (const comp of [...comps, undefined]) {
    for (const tierups of lists) {
      for (const t of offers) {
        const bg = { placement: 1, picked, offered: [...new Set([picked, second])], tierups, ...(mmr === undefined ? {} : { mmr }),
          ...(comp === undefined ? {} : { comp }), ...(t === undefined ? {} : { trinkets: t }) };
        out.push({ iid: null, day: kit.today, patch: null, mode: 'solo', mmr: mmrOf('bg', { bg }), bg });
      }
    }
  }
  return out;
}

const label = r => `i${r.iid} ${r.mode}/${r.mmr.at(-1)} d${r.day} place ${r.bg.placement} ${r.bg.picked ?? '-'} ${r.bg.comp ?? '-'} tier ${tierReached(r.bg.tierups)}`;

/** The audit of a pass (records-audit.mjs, strict): sets of records of 1 to 4 installations the published groups give. */
export const bgAudit = (pool, groups) => disclosures(pool.records, groups, { label });

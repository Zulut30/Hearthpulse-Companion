// Helpers of the tests of the Battlegrounds record views (TASK-2026-11-26-pro-collection D1, AC16): the numbers by
// hand, written from the formulas of contract K3 and not from stats.mjs, and the golden file of each view, which the
// .NET test OwnBattlegroundsTests reads as the app's parser gets it.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';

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

/** Mean ± 1.96·s/√n of values (10 or more), s the sample standard deviation; rankable within `limit` (null: never). */
export function meanByHand(values, limit = null) {
  const n = values.length;
  const mean = values.reduce((a, b) => a + b, 0) / n;
  const s = Math.sqrt(values.reduce((a, x) => a + (x - mean) ** 2, 0) / (n - 1));
  const half = (Z * s) / Math.sqrt(n);
  return { n, mean: round(mean), low: round(mean - half), high: round(mean + half), rankable: limit !== null && half <= limit + 1e-9 };
}

/** PLACEMENT of places 1..last (10 or more): the mean place with its interval (rankable within 0.3) and each place's count. */
export function placementByHand(places, last = 8) {
  const { n, mean, low, high, rankable } = meanByHand(places, 0.3);
  const dist = Array.from({ length: last }, (_, i) => places.filter(p => p === i + 1).length);
  return { n, mean, low, high, dist, rankable };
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

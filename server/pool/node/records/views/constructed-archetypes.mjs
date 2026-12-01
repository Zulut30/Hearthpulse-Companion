// The archetype tier list of the Constructed meta page (TASK-2026-11-26-pro-collection C2, contract K5; metric
// constructed.archetype). The archetype is the server's (rec.d.arch). Groups on the lattice of constructed-classes.mjs;
// the class's coin buckets are here too, as the class table publishes their win rates beside the archetypes'.
import { RANKS, oneOf, param } from '../buckets.mjs';
import { Group } from '../stats.mjs';

export const key = 'constructed-archetypes';
export const metric = 'constructed.archetype';
export const rules = 'cons-arch-1';
export const line = 'constructed';
export const modes = ['ranked'];

/** The formats the Constructed views count: Classic and Twist are played differently and are left out. */
const FORMATS = Object.freeze(['standard', 'wild']);
const SLICES = new Map(FORMATS.map(fmt => [fmt, new Map(RANKS.map(rank => [rank, `${fmt}|${rank}`]))]));

export const query = { fmt: oneOf(FORMATS, 'standard'), rank: param.rank };
/** The lattice of the three Constructed views, declared alike in each. */
export const nesting = { cls: 'split', arch: 'split', ocls: 'split', oarch: 'split' };

/** A slice whose totals are hidden, and one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

// Installations as numbers of the pass, as in constructed-classes.mjs: the same number in every window.
const passes = new WeakMap();
let lastStats = null;
let lastIid = null;
let lastInstall = 0;
function installOf(rec, stats) {
  if (rec.iid === lastIid && stats === lastStats) return lastInstall;
  let installs = passes.get(stats);
  if (!installs) passes.set(stats, installs = new Map());
  let n = installs.get(rec.iid);
  if (n === undefined) installs.set(rec.iid, n = installs.size);
  [lastStats, lastIid, lastInstall] = [stats, rec.iid, n];
  return n;
}

/** A group with fields of its own and its decided games (W or L), the group of its win rate (constructed-classes.mjs). */
const node = (coords, own = {}) => Object.assign(new Group(coords), own, { decided: Object.assign(new Group({ ...coords, n: 'wl' }), { wins: 0 }) });

/** The group under `key` in `map`, made by `make` the first time. */
function child(map, key, make) {
  let g = map.get(key);
  if (!g) map.set(key, g = make());
  return g;
}

function count(g, install, res) {
  g.add(install);
  if (res !== 'W' && res !== 'L') return;
  g.decided.add(install);
  if (res === 'W') g.decided.wins++;
}

/** W of W + L on the decided games of `g`; null without `g` or when the nesting check hid them. */
const winrate = (stats, g) => (g ? stats.rate(g.decided.wins, g.decided.games, g.decided) : null);

export function start() {
  return new Map();
}

export function add(acc, rec, ctx) {
  const cls = rec.body.cls;
  const slices = SLICES.get(rec.fmt);
  if (!slices || typeof cls !== 'string') return;
  const install = installOf(rec, ctx.stats);
  const arch = typeof rec.d?.arch === 'string' ? rec.d.arch : null;
  const { res } = rec.body;
  const coin = rec.coin[1];
  const fmt = rec.fmt;
  for (const rank of rec.ranks) {
    const at = slices.get(rank);
    const slice = child(acc, at, () => node({ fmt, rank }, { classes: new Map(), named: new Map() }));
    count(slice, install, res);
    const klass = child(slice.classes, cls, () => node({ fmt, rank, cls }, { rows: new Map(), parts: {} }));
    count(klass, install, res);
    const row = child(klass.rows, arch, () => node({ fmt, rank, cls, arch }, { cls, arch, klass, parts: {} }));
    count(row, install, res);
    // A named archetype is of one class: without it, the row splits the slice directly, and the slice minus the
    // listed archetypes is checked even when their class is hidden.
    if (arch !== null) count(child(slice.named, arch, () => node({ fmt, rank, arch })), install, res);
    if (!coin) continue;
    count(klass.parts[coin] ??= node({ fmt, rank, coin, cls }), install, res);
    count(row.parts[coin] ??= node({ fmt, rank, coin, cls, arch }), install, res);
  }
}

/** A group and its coin buckets, each with its decided games. */
const withParts = g => [g, ...Object.values(g.parts)].flatMap(x => [x, x.decided]);

export function groups(acc) {
  return [...acc.values()].flatMap(slice => [slice, slice.decided, ...[...slice.classes.values()].flatMap(klass =>
    [...withParts(klass), ...[...klass.rows.values()].flatMap(withParts)]), ...[...slice.named.values()].flatMap(g => [g, g.decided])]);
}

const compareNames = (a, b) => (a === b ? 0 : a === null ? 1 : b === null ? -1 : a < b ? -1 : 1);

/** Rankable win rates first, highest first; then by games; then by class and archetype (unrecognised last). */
function order(stats, rows) {
  const ranked = r => stats.rankable(r.winrate);
  return stats.rankFirst(rows, ranked, (a, b) => (ranked(a) && ranked(b) ? b.winrate.value - a.winrate.value : 0)
    || b.games - a.games || compareNames(a.cls, b.cls) || compareNames(a.arch, b.arch));
}

export function finish(acc, { stats }) {
  const body = {};
  for (const [at, slice] of acc) {
    const totals = stats.totals(slice);
    if (totals.games === null) continue;
    const cells = [...slice.classes.values()].flatMap(klass => [...klass.rows.values()]);
    const { rows, suppressed } = stats.rows(cells, row => {
      const numbers = { winrate: winrate(stats, row), shareClass: stats.rate(row.games, row.klass.games, row.klass),
        shareAll: stats.rate(row.games, slice.games, slice), first: winrate(stats, row.parts.first), coin: winrate(stats, row.parts.coin) };
      return { arch: row.arch, cls: row.cls, games: row.games, installs: row.installs.size, ...numbers, quality: stats.quality(...Object.values(numbers)) };
    });
    body[at] = { ...totals, suppressed, rows: order(stats, rows) };
  }
  return body;
}

export function slice(body, p) {
  return body[`${p.fmt}|${p.rank}`] ?? HIDDEN;
}

// Classes of the Constructed meta page (TASK-2026-11-26-pro-collection C2, contract K5; metric constructed.class in
// docs/analytics-metrics.md). The three Constructed views put their groups on one lattice, {cls, arch, ocls, oarch}, a
// coordinate left out meaning any value, so the nesting check compares and ties their numbers (C2 round 2, review M1).
import { RANKS, oneOf, param } from '../buckets.mjs';
import { Group } from '../stats.mjs';

export const key = 'constructed-classes';
export const metric = 'constructed.class';
export const rules = 'cons-class-1';
export const line = 'constructed';
export const modes = ['ranked'];

/** The formats the Constructed views count: Classic and Twist are played differently and are left out. */
const FORMATS = Object.freeze(['standard', 'wild']);
const SLICES = new Map(FORMATS.map(fmt => [fmt, new Map(RANKS.map(rank => [rank, `${fmt}|${rank}`]))]));

export const query = { fmt: oneOf(FORMATS, 'standard'), rank: param.rank };
/** The lattice of the three Constructed views, declared alike in each. */
export const nesting = { cls: 'split', arch: 'split', ocls: 'split', oarch: 'split' };

/** A slice whose totals are hidden, and one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', rows: Object.freeze([]) });

// Installations as numbers of the pass: keyed by the 32-character id, Group.add took 2.6 s of a pass over 100,000
// records, by a number 0.14 s (handover-C2). Every window of a pass shares ctx.stats; the shortcut keeps an id, not a
// record (review n1).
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

/**
 * A group with fields of its own and, beside it, its decided games (W or L), the group of its win rate. The check
 * never compares the two (a tie must not hide a win rate); both sets are declared alike, slice and coin buckets too, so
 * a group without ties shares the fate of its decided games instead of giving them back (review m1).
 */
const node = (coords, own = {}) => Object.assign(new Group(coords), own, { decided: Object.assign(new Group({ ...coords, n: 'wl' }), { wins: 0 }) });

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
  const { res } = rec.body;
  const coin = rec.coin[1];
  const fmt = rec.fmt;
  for (const rank of rec.ranks) {
    const at = slices.get(rank);
    let slice = acc.get(at);
    if (!slice) acc.set(at, slice = node({ fmt, rank }, { rows: new Map() }));
    count(slice, install, res);
    let row = slice.rows.get(cls);
    if (!row) slice.rows.set(cls, row = node({ fmt, rank, cls }, { cls, parts: {} }));
    count(row, install, res);
    if (coin) count(row.parts[coin] ??= node({ fmt, rank, coin, cls }), install, res);
  }
}

const own = g => [g, g.decided];

export function groups(acc) {
  return [...acc.values()].flatMap(slice => [...own(slice), ...[...slice.rows.values()].flatMap(row => [row, ...Object.values(row.parts)].flatMap(own))]);
}

/** Rankable win rates first, highest first; then by games; then by class, so the order never depends on insertion. */
function order(stats, rows) {
  const ranked = r => stats.rankable(r.winrate);
  return stats.rankFirst(rows, ranked, (a, b) => (ranked(a) && ranked(b) ? b.winrate.value - a.winrate.value : 0)
    || b.games - a.games || (a.cls < b.cls ? -1 : a.cls > b.cls ? 1 : 0));
}

export function finish(acc, { stats }) {
  const body = {};
  for (const [at, slice] of acc) {
    const totals = stats.totals(slice);
    if (totals.games === null) continue;
    const { rows } = stats.rows(slice.rows.values(), row => {
      const numbers = { winrate: winrate(stats, row), share: stats.rate(row.games, slice.games, slice),
        first: winrate(stats, row.parts.first), coin: winrate(stats, row.parts.coin) };
      return { cls: row.cls, games: row.games, installs: row.installs.size, ...numbers, quality: stats.quality(...Object.values(numbers)) };
    });
    body[at] = { ...totals, rows: order(stats, rows) };
  }
  return body;
}

export function slice(body, p) {
  return body[`${p.fmt}|${p.rank}`] ?? HIDDEN;
}

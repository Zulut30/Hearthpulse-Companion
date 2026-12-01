// Classes of the Constructed meta page (TASK-2026-11-26-pro-collection C2, contract K5; rules of the metric
// constructed.class in docs/analytics-metrics.md). The row's games going first and with the Coin are groups of the
// nesting check too: otherwise the win rate minus the win rate going first would give the Coin games of any few
// installations.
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
export const nesting = { cls: 'split' };

/** A slice whose totals are hidden, and one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', rows: Object.freeze([]) });

// Installations as numbers of the pass: keyed by the 32-character id, Group.add took 2.6 s of a pass over 100,000
// records, by a number 0.14 s (handover-C2). Every window gets the same ctx.stats, so a number holds across windows.
const passes = new WeakMap();
let lastRec = null;
let lastInstall = 0;
function installOf(rec, stats) {
  if (rec === lastRec) return lastInstall;
  let installs = passes.get(stats);
  if (!installs) passes.set(stats, installs = new Map());
  lastInstall = installs.get(rec.iid);
  if (lastInstall === undefined) installs.set(rec.iid, lastInstall = installs.size);
  lastRec = rec;
  return lastInstall;
}

/** Records of a row or of its games going first or with the Coin, and their decided games: the win rate's own. */
function tally(coords) {
  return Object.assign(new Group(coords), { wins: 0, decided: 0, deciders: new Set() });
}

function count(t, install, res) {
  t.add(install);
  if (res !== 'W' && res !== 'L') return;
  t.decided++;
  t.deciders.add(install);
  if (res === 'W') t.wins++;
}

/** W of W + L, from the installations of the decided games; null for a tally the nesting check hid, or none. */
const winrate = (stats, t) => (t ? stats.rate(t.wins, t.decided, stats.shown(t) ? t.deciders : 0) : null);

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
  for (const rank of rec.ranks) {
    const at = slices.get(rank);
    let slice = acc.get(at);
    if (!slice) acc.set(at, slice = Object.assign(new Group({ fmt: rec.fmt, rank, coin: 'any' }), { rows: new Map() }));
    slice.add(install);
    let row = slice.rows.get(cls);
    if (!row) slice.rows.set(cls, row = Object.assign(tally({ fmt: rec.fmt, rank, coin: 'any', cls }), { cls, parts: {} }));
    count(row, install, res);
    if (coin) count(row.parts[coin] ??= tally({ fmt: rec.fmt, rank, coin, cls }), install, res);
  }
}

export function groups(acc) {
  return [...acc.values()].flatMap(slice => [slice, ...[...slice.rows.values()].flatMap(row => [row, ...Object.values(row.parts)])]);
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
      const rate = winrate(stats, row);
      return {
        cls: row.cls, games: row.games, installs: row.installs.size, winrate: rate, share: stats.rate(row.games, slice.games, slice),
        first: winrate(stats, row.parts.first), coin: winrate(stats, row.parts.coin), quality: stats.quality(rate),
      };
    });
    body[at] = { ...totals, rows: order(stats, rows) };
  }
  return body;
}

export function slice(body, p) {
  return body[`${p.fmt}|${p.rank}`] ?? HIDDEN;
}

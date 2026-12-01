// The archetype tier list of the Constructed meta page (TASK-2026-11-26-pro-collection C2, contract K5; rules of the
// metric constructed.archetype in docs/analytics-metrics.md). The archetype is the server's (rec.d.arch); a row carries
// its class, so the class, a group of this view as the denominator of `shareClass`, holds it in the nesting check.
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
export const nesting = { cls: 'split', arch: 'split' };

/** A slice whose totals are hidden, and one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

// Installations as numbers of the pass, as in constructed-classes.mjs: the same number in every window.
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
  const arch = typeof rec.d?.arch === 'string' ? rec.d.arch : null;
  const { res } = rec.body;
  const coin = rec.coin[1];
  for (const rank of rec.ranks) {
    const at = slices.get(rank);
    let slice = acc.get(at);
    if (!slice) acc.set(at, slice = Object.assign(new Group({ fmt: rec.fmt, rank, coin: 'any' }), { classes: new Map() }));
    slice.add(install);
    let klass = slice.classes.get(cls);
    if (!klass) slice.classes.set(cls, klass = Object.assign(new Group({ fmt: rec.fmt, rank, coin: 'any', cls }), { rows: new Map() }));
    klass.add(install);
    let row = klass.rows.get(arch);
    if (!row) klass.rows.set(arch, row = Object.assign(tally({ fmt: rec.fmt, rank, coin: 'any', cls, arch }), { cls, arch, klass, parts: {} }));
    count(row, install, res);
    if (coin) count(row.parts[coin] ??= tally({ fmt: rec.fmt, rank, coin, cls, arch }), install, res);
  }
}

export function groups(acc) {
  return [...acc.values()].flatMap(slice => [slice, ...[...slice.classes.values()].flatMap(klass =>
    [klass, ...[...klass.rows.values()].flatMap(row => [row, ...Object.values(row.parts)])])]);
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
      const rate = winrate(stats, row);
      return {
        arch: row.arch, cls: row.cls, games: row.games, installs: row.installs.size, winrate: rate,
        shareClass: stats.rate(row.games, row.klass.games, row.klass), shareAll: stats.rate(row.games, slice.games, slice),
        first: winrate(stats, row.parts.first), coin: winrate(stats, row.parts.coin), quality: stats.quality(rate),
      };
    });
    body[at] = { ...totals, suppressed, rows: order(stats, rows) };
  }
  return body;
}

export function slice(body, p) {
  return body[`${p.fmt}|${p.rank}`] ?? HIDDEN;
}

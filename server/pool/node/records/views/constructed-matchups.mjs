// Matchups of the Constructed meta page (TASK-2026-11-26-pro-collection C2, contract K5; rules of the metric
// constructed.matchup in docs/analytics-metrics.md). Both archetypes are the server's (rec.d.arch, rec.d.oarch): the
// client's `oarch` is never read. The view has no totals: a matrix's records only decide whether it publishes at all.
import { RANKS, oneOf, param } from '../buckets.mjs';
import { Group } from '../stats.mjs';

export const key = 'constructed-matchups';
export const metric = 'constructed.matchup';
export const rules = 'cons-matchup-1';
export const line = 'constructed';
export const modes = ['ranked'];

/** The formats the Constructed views count: Classic and Twist are played differently and are left out. */
const FORMATS = Object.freeze(['standard', 'wild']);
const SLICES = new Map(FORMATS.map(fmt => [fmt, new Map(RANKS.map(rank => [rank, `${fmt}|${rank}`]))]));
const BY = Object.freeze(['archetype', 'class']);

export const query = { fmt: oneOf(FORMATS, 'standard'), rank: param.rank, by: oneOf(BY, 'archetype') };
export const nesting = { pair: 'split' };

/** A slice under 5 installations, and one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ suppressed: null, rows: Object.freeze([]) });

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

/** Records of a cell and its decided games: the win rate's own. */
function tally(coords, a, b) {
  return Object.assign(new Group(coords), { a, b, wins: 0, decided: 0, deciders: new Set() });
}

function count(t, install, res) {
  t.add(install);
  if (res !== 'W' && res !== 'L') return;
  t.decided++;
  t.deciders.add(install);
  if (res === 'W') t.wins++;
}

/** The value of `inner` under `outer` in a Map of Maps, made by `make` the first time. */
function cellOf(map, outer, inner, make) {
  let byInner = map.get(outer);
  if (!byInner) map.set(outer, byInner = new Map());
  let cell = byInner.get(inner);
  if (!cell) byInner.set(inner, cell = make());
  return cell;
}

const cellsOf = map => [...map.values()].flatMap(byInner => [...byInner.values()]);

export function start() {
  return new Map();
}

export function add(acc, rec, ctx) {
  const { cls, ocls, res } = rec.body;
  const slices = SLICES.get(rec.fmt);
  if (!slices || typeof cls !== 'string' || typeof ocls !== 'string') return;
  const install = installOf(rec, ctx.stats);
  const arch = typeof rec.d?.arch === 'string' ? rec.d.arch : null;
  const oarch = typeof rec.d?.oarch === 'string' ? rec.d.oarch : null;
  for (const rank of rec.ranks) {
    const at = slices.get(rank);
    let slice = acc.get(at);
    if (!slice) acc.set(at, slice = { classes: new Group(), archetypes: new Group(), cells: new Map() });
    slice.classes.add(install);
    const cell = cellOf(slice.cells, cls, ocls, () => Object.assign(tally({ fmt: rec.fmt, rank, cls, ocls }, cls, ocls), { pairs: new Map() }));
    count(cell, install, res);
    if (arch === null || oarch === null) continue;
    slice.archetypes.add(install);
    // One coordinate for both archetypes: the rest of a class cell is checked along it (A6).
    count(cellOf(cell.pairs, arch, oarch, () => tally({ fmt: rec.fmt, rank, cls, ocls, pair: JSON.stringify([arch, oarch]) }, arch, oarch)), install, res);
  }
}

export function groups(acc) {
  return [...acc.values()].flatMap(slice => cellsOf(slice.cells).flatMap(cell => [cell, ...cellsOf(cell.pairs)]));
}

const compareNames = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

/** One matrix of a slice: its published cells in (a, b) order, the others in `suppressed`; null under 5 installations. */
function matrix(stats, records, cells) {
  if (!stats.enough(records)) return null;
  const { rows, suppressed } = stats.rows(cells, cell => {
    const winrate = stats.rate(cell.wins, cell.decided, cell.deciders);
    return { a: cell.a, b: cell.b, games: cell.games, installs: cell.installs.size, winrate, quality: stats.quality(winrate) };
  });
  return { suppressed, rows: rows.sort((x, y) => compareNames(x.a, y.a) || compareNames(x.b, y.b)) };
}

export function finish(acc, { stats }) {
  const body = {};
  for (const [at, slice] of acc) {
    const cells = cellsOf(slice.cells);
    const byClass = matrix(stats, slice.classes, cells);
    if (byClass) body[`${at}|class`] = byClass;
    const byArchetype = matrix(stats, slice.archetypes, cells.flatMap(cell => cellsOf(cell.pairs)));
    if (byArchetype) body[`${at}|archetype`] = byArchetype;
  }
  return body;
}

export function slice(body, p) {
  return body[`${p.fmt}|${p.rank}|${p.by}`] ?? HIDDEN;
}

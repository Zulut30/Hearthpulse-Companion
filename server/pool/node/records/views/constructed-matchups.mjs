// Matchups of the Constructed meta page (TASK-2026-11-26-pro-collection C2, contract K5; metric constructed.matchup).
// Both archetypes are the server's (rec.d.arch, rec.d.oarch), never the client's `oarch`. A class cell is {cls, ocls},
// an archetype cell {cls, arch, ocls, oarch}, on the lattice of constructed-classes.mjs. No totals: a matrix's records
// only decide whether it publishes, and they are a group too, {fmt, rank, n: '<kind>-matrix'}.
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
/** The lattice of the three Constructed views, declared alike in each. */
export const nesting = { cls: 'split', arch: 'split', ocls: 'split', oarch: 'split' };

/** A slice under 5 installations, and one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ suppressed: null, rows: Object.freeze([]) });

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

const named = name => (typeof name === 'string' ? name : null);

export function start() {
  return new Map();
}

export function add(acc, rec, ctx) {
  const { cls, ocls, res } = rec.body;
  const slices = SLICES.get(rec.fmt);
  if (!slices || typeof cls !== 'string') return;
  const install = installOf(rec, ctx.stats);
  const arch = named(rec.d?.arch);
  const vs = named(ocls);
  // The opponent's archetype is one of its class's (derive/archetypes.mjs): without that class it is unknown.
  const oarch = vs === null ? null : named(rec.d?.oarch);
  const fmt = rec.fmt;
  for (const rank of rec.ranks) {
    const at = slices.get(rank);
    let slice = acc.get(at);
    if (!slice) acc.set(at, slice = node({ fmt, rank }, { classes: new Map(), classMatrix: null, archetypeMatrix: null }));
    count(slice, install, res);
    // The slice, the class and the archetype rows, unrecognised too: the other views publish them, and the cells split them.
    const klass = child(slice.classes, cls, () => node({ fmt, rank, cls }, { cells: new Map(), rows: new Map() }));
    count(klass, install, res);
    const row = child(klass.rows, arch, () => node({ fmt, rank, cls, arch }, { vs: new Map(), opp: new Map() }));
    count(row, install, res);
    if (vs === null) continue;
    (slice.classMatrix ??= new Group({ fmt, rank, n: 'class-matrix' })).add(install);
    const cell = child(klass.cells, vs, () => node({ fmt, rank, cls, ocls: vs }, { a: cls, b: vs, opp: new Map() }));
    count(cell, install, res);
    // Between a class cell and its archetype cells along each coordinate: {cls, arch, ocls} and {cls, ocls, oarch}.
    const within = child(row.vs, vs, () => node({ fmt, rank, cls, arch, ocls: vs }, { pairs: new Map() }));
    count(within, install, res);
    if (oarch === null) continue;
    count(child(cell.opp, oarch, () => node({ fmt, rank, cls, ocls: vs, oarch })), install, res);
    if (arch === null) continue;
    (slice.archetypeMatrix ??= new Group({ fmt, rank, n: 'archetype-matrix' })).add(install);
    // The archetype cell's records one coordinate below the archetype row: the row minus its cells is one line.
    count(child(row.opp, oarch, () => node({ fmt, rank, cls, arch, oarch })), install, res);
    count(child(within.pairs, oarch, () => node({ fmt, rank, cls, arch, ocls: vs, oarch }, { a: arch, b: oarch })), install, res);
  }
}

const own = g => [g, g.decided];

export function groups(acc) {
  const out = [];
  for (const slice of acc.values()) {
    for (const gate of [slice.classMatrix, slice.archetypeMatrix]) if (gate) out.push(gate);
    out.push(...own(slice));
    for (const klass of slice.classes.values()) {
      out.push(...own(klass));
      for (const cell of klass.cells.values()) out.push(...own(cell), ...[...cell.opp.values()].flatMap(own));
      for (const row of klass.rows.values()) {
        out.push(...own(row));
        for (const within of row.vs.values()) out.push(...own(within), ...[...within.pairs.values()].flatMap(own));
        out.push(...[...row.opp.values()].flatMap(own));
      }
    }
  }
  return out;
}

const compareNames = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

/** One matrix of a slice: its published cells in (a, b) order, the others in `suppressed`; null under 5 installations. */
function matrix(stats, gate, cells) {
  if (gate === null || !stats.enough(gate)) return null;
  const { rows, suppressed } = stats.rows(cells, cell => {
    const d = cell.decided;
    const winrate = stats.rate(d.wins, d.games, d);
    return { a: cell.a, b: cell.b, games: cell.games, installs: cell.installs.size, winrate, quality: stats.quality(winrate) };
  });
  return { suppressed, rows: rows.sort((x, y) => compareNames(x.a, y.a) || compareNames(x.b, y.b)) };
}

export function finish(acc, { stats }) {
  const body = {};
  for (const [at, slice] of acc) {
    const classes = [...slice.classes.values()];
    const byClass = matrix(stats, slice.classMatrix, classes.flatMap(klass => [...klass.cells.values()]));
    if (byClass) body[`${at}|class`] = byClass;
    const pairs = classes.flatMap(klass => [...klass.rows.values()].flatMap(row => [...row.vs.values()].flatMap(within => [...within.pairs.values()])));
    const byArchetype = matrix(stats, slice.archetypeMatrix, pairs);
    if (byArchetype) body[`${at}|archetype`] = byArchetype;
  }
  return body;
}

export function slice(body, p) {
  return body[`${p.fmt}|${p.rank}|${p.by}`] ?? HIDDEN;
}

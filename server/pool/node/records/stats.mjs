// Numbers of the record views (contract K3/K4, docs/analytics-records.md): shares with a Wilson interval, means with
// ±1.96·s/√n, placements with their distribution, the publication thresholds and the ranking rule. Every number needs
// minInstalls distinct installations among its own observations, else it is null; above that, a denominator under
// minGames keeps its counts and hides the value. A number is `rankable` when its interval is narrow enough to order
// rows by it. Views take every threshold from here (ctx.stats), never as a literal of their own.
//
// The nesting check (A6, docs/analytics-records.md "Nested groups"): published groups nest, and their differences and
// the rests of their splits are groups too, so `nestViews` hides, before any view finishes, what subtraction would
// reveal under the thresholds; the helpers below treat a hidden group as one under the thresholds, and once the check
// has run they take only groups it was given.
//
// The noise ("Noise"): in a pass with a noise key the helpers publish every count with a shift of a few, made of two
// parts: a steady one, picked by where the group is published (view, window, patch, coordinates) and the count's name,
// which holds for a whole patch, and one picked by the group's records and the count's value, which changes with them.
// Reading every daily publication averages the second away, never the first (save the increments of "Known limits").
// Every decision (thresholds, the check, the sides of a bound, `rankable`) reads the true counts.
import { createHmac, hash } from 'node:crypto';
import { wilson } from '../analytics.mjs';
import { COIN, COVERS, MMR, RANKS } from './buckets.mjs';
import { UNKNOWN, WINDOWS, WINDOW_PARTS } from './periods.mjs';

/**
 * The thresholds of contract K3: installations behind every number, games behind a value, games behind a deck row (a
 * deck code is published from minDeckGames games, as ConstructedMeta.MinDeckGames of the external lists). They are the
 * floors too: a setting may raise them, never lower them (index.mjs, recordThresholds).
 */
export const THRESHOLDS = Object.freeze({ minInstalls: 5, minGames: 10, minDeckGames: 50 });

/** Largest interval half-width a rankable number may have: 5 points of a share, 0.3 of a place, 0.3 of a win. */
export const LIMITS = Object.freeze({ rate: 0.05, place: 0.3, wins: 0.3 });
const Z = 1.96;
// Floating-point slack so that a half-width of exactly the limit counts as within it.
const EPSILON = 1e-9;

const round = x => (x === null || !Number.isFinite(x) ? null : Math.round(x * 1000) / 1000);
const size = installs => (installs instanceof Set || installs instanceof Map ? installs.size : Number.isSafeInteger(installs) ? installs : 0);

/** Running count, mean and sum of squared deviations (Welford): a mean without keeping every value. */
export class Moments {
  n = 0;
  mean = 0;
  m2 = 0;
  add(x) {
    this.n++;
    const d = x - this.mean;
    this.mean += d / this.n;
    this.m2 += d * (x - this.mean);
    return this;
  }
}

// Marks of the nesting check, kept on the objects themselves (a WeakSet of two million groups costs more than the
// check): which pass's check was given a group, which one hid it, the group of a group's installs, the hashes of a
// group's records (to tell groups apart), its cell key (the noise's records part), and for a group that may publish
// numbers the view and window the check met it in, its steady key and the names of its counts. Symbols, so JSON never
// meets them.
const SEEN = Symbol('seen');
const HIDDEN = Symbol('hidden');
const OWNER = Symbol('owner');
const RECORDS = Symbol('records');
const CELL = Symbol('cell');
const META = Symbol('meta');
// Which pass's numbers stood on a group (a helper read it after the check): its records are in what its slice published.
const USED = Symbol('used');

/** The hash and the installation of the record the pass is handing to its views (stats.record), else null. */
let current = null;
let currentIid;

/** A group's records per installation; it knows its group, so a cell that carries a group's installs is that group. */
class Installs extends Map {
  [OWNER] = null;
}

/**
 * The records of a slice or row and how many each installation made. `coords`: the slice's query values and the row's
 * own (class, archetype, card); `floor`: games needed besides the installations (a deck row: ctx.stats.minDeckGames).
 */
export class Group {
  games = 0;
  installs = new Installs();
  constructor(coords = {}, floor = 0) {
    this.coords = Object.freeze({ ...coords });
    this.floor = floor;
    this[SEEN] = null;
    this[HIDDEN] = null;
    // The sum of its records' hashes while every add came with its records' hash; null once one came without: then
    // only its records per installation tell two groups apart.
    this[RECORDS] = 0;
    this[CELL] = null;
    this[META] = null;
    this[USED] = null;
    this.installs[OWNER] = this;
  }

  /**
   * n records of installation `iid`. In the pass's `add` they are the record the pass hands over now, counted by its
   * id; a group filled later (from counters per installation) passes `hash`, the sum mod 2^32 of
   * Math.imul(stats.hashOf(rec), copies) over the records it adds (review m9), else its records are unknown.
   */
  add(iid, n = 1, hash = undefined) {
    this.games += n;
    this.installs.set(iid, (this.installs.get(iid) ?? 0) + n);
    const records = this[RECORDS];
    if (records !== null) {
      if (hash !== undefined) this[RECORDS] = Number.isInteger(hash) && hash >= 0 && hash < TWO32 ? (records + hash) >>> 0 : null;
      else this[RECORDS] = current === null || currentIid !== iid ? null : (records + Math.imul(current, n)) >>> 0;
    }
    return this;
  }
}

const TWO32 = 2 ** 32;
/** A table of shifts: each with its weight; `at` holds the 32-bit cut points that pick them. */
function shiftTable(shifts, weights) {
  const total = weights.reduce((a, b) => a + b, 0);
  let sum = 0;
  const at = weights.slice(0, -1).map(w => Math.floor(((sum += w) / total) * TWO32));
  return Object.freeze({ shifts: Object.freeze(shifts), weights: Object.freeze(weights), at: Object.freeze(at) });
}

/**
 * The noise on published counts (owner, 2026-12-01; docs/analytics-records.md, "Noise"): a count moves by a steady
 * shift plus a cell shift, each one of `shifts` with these weights out of 9 (mean 0, variance 4/3 each): the steady
 * one picked by where its group is published and the count's name, the cell one by the group's records and the
 * count's value.
 */
export const NOISE = Object.freeze({
  version: 'hybrid-1',
  steady: shiftTable([-2, -1, 0, 1, 2], [1, 2, 3, 2, 1]),
  cell: shiftTable([-2, -1, 0, 1, 2], [1, 2, 3, 2, 1]),
});
const bits = new DataView(new ArrayBuffer(8));
/** The salt word of each lane of the cell part: counts, sums, spreads, installations. */
const LANES = Object.freeze([2, 3, 4, 8]);

/**
 * The secret of the pass's noise from its key (the pool's own, index.mjs; a fixed one in tests): HMAC(key,
 * "records-noise") as text and, with HMAC(key, "records-noise-2"), sixteen 32-bit words.
 */
function saltOf(key) {
  const digest = createHmac('sha256', key).update('records-noise').digest();
  const more = createHmac('sha256', key).update('records-noise-2').digest();
  const words = Array.from({ length: 16 }, (_, i) => (i < 8 ? digest : more).readUInt32LE((i % 8) * 4));
  return Object.freeze({ words: Object.freeze(words), text: digest.toString('hex') });
}

/** A text's 32-bit hash (FNV-1a, mixed): names and record ids, never a secret by itself. */
function textHash(text) {
  let h = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 0x01000193);
  return mix32(h >>> 0);
}

/** A record's 32-bit hash by its id: it only tells groups of different records apart (Group.add, stats.hashOf). */
const recordHash = rec => textHash(String(rec?.body?.id ?? rec?.id ?? ''));

/** The shift of a table that 32 bits pick. */
function pick(table, h) {
  let i = 0;
  while (i < table.at.length && h >= table.at[i]) i++;
  return table.shifts[i];
}

/** The row kinds a view declares in `nesting`; rank, coin and mmr are the foundation's buckets and nest by COVERS. */
export const NESTING_KINDS = Object.freeze(['split', 'overlap']);
export const BUCKET_DIMS = Object.freeze(Object.keys(COVERS));
/** The first bucket of each: a group without the coordinate is not limited by it, so it is that bucket (review M2). */
const FIRST = Object.freeze({ rank: RANKS[0], coin: COIN[0], mmr: MMR[0] });

/**
 * The windows in the order places sort them, the whole patch first: groups of the same records share the place that
 * sorts first, and a patch's `patch` window outlives its 30 and 7 days (it is the previous patch's window after the
 * next one starts), so the same records keep their place across the start of a patch (review m15).
 */
const WINDOW_ORDER = Object.freeze({ patch: '0', '30d': '1', '7d': '2' });

/**
 * Where a group is published, as the steady part of the noise is keyed: the view and window the nesting check was
 * given it in (line, patch, window; the unknown build with the line's newest patch, so it too changes once a patch)
 * and its coordinates, a missing bucket as its first value. Empty parts for a group the check never met.
 */
function placeOf(group, meta) {
  const w = meta.window;
  const coords = group.coords;
  const dims = Object.keys(coords).filter(dim => coords[dim] !== undefined);
  for (const dim of BUCKET_DIMS) if (!dims.includes(dim)) dims.push(dim);
  dims.sort();
  const patch = w === null ? '' : w.patch === UNKNOWN ? `${UNKNOWN}@${w.latest ?? ''}` : String(w.patch);
  const parts = dims.map(dim => `${dim}=${JSON.stringify(coords[dim] === undefined ? FIRST[dim] : coords[dim])}`);
  return [meta.view ?? '', w?.line ?? '', patch, WINDOW_ORDER[w?.window] ?? w?.window ?? '', ...parts].join('\u0000');
}

/**
 * How the values of one coordinate nest, from its covers ({whole: [[part, ...], ...]}): the wholes holding each value
 * directly (the first value holds every value no cover names) and `height`, how many values hold it, itself included,
 * so that a group holding another is lower in one coordinate at least and higher in none.
 */
function ladder(values, covers) {
  const wholes = new Map(values.map(value => [value, []]));
  for (const [whole, list] of Object.entries(covers)) {
    for (const parts of list) for (const part of parts) if (!wholes.get(part).includes(whole)) wholes.get(part).push(whole);
  }
  for (const value of values.slice(1)) if (wholes.get(value).length === 0) wholes.get(value).push(values[0]);
  const height = new Map(values.map(value => {
    const found = new Set([value]);
    for (const v of found) for (const w of wholes.get(v)) found.add(w);
    return [value, found.size];
  }));
  return Object.freeze({ covers, wholes, height });
}
const LADDERS = Object.freeze({ rank: ladder(RANKS, COVERS.rank), coin: ladder(COIN, COVERS.coin), mmr: ladder(MMR, COVERS.mmr) });
const WINDOW_LADDER = ladder(WINDOWS, Object.fromEntries(Object.entries(WINDOW_PARTS).map(([whole, parts]) => [whole, [parts]])));

/**
 * A group the nesting check cannot trust: not a Group, a repeated one, one outside the group said to hold it, or one a
 * view publishes without having declared it.
 */
export class NestingError extends Error {}
const broken = reason => new NestingError(`nesting_${reason}`);

const scalar = v => v === null || typeof v === 'string' || typeof v === 'boolean' || Number.isFinite(v);
// How a walk up the groups of a view treats a holder: go on past it, not past it, or end the walk.
const UP = 0;
const STOP = 1;
const DONE = 2;
// What the corner of a table says (`corner`): it passes, it does not, or its counts are under 0.
const PASSES = 0;
const FAILS = 1;
const UNDER_0 = 2;

/** The index of one coordinate's value in a key (0: the group has none). Both divisions are exact for a safe key. */
const digit = (key, d) => ((key - (key % d.weight)) / d.weight) % d.base;

/**
 * Whether `need` installations still have records in `whole` (a Map of records per installation, or a Set) once the
 * records of `parts` (inside it) are taken out; it stops counting at `need`. With Sets an installation in a part may or
 * may not keep records, so only those in no part are counted: never more than the truth. An installation seen with
 * more records in the parts than in the whole is a broken nesting.
 */
function enoughLeft(whole, parts, need) {
  if (whole instanceof Map && parts.every(p => p instanceof Map)) {
    if (parts.length === 1) {
      const [part] = parts;
      let left = whole.size - part.size;
      if (left >= need) return true;
      for (const [iid, n] of part) {
        const kept = whole.get(iid);
        if (kept === undefined || kept < n) throw broken('outside');
        if (kept > n && ++left >= need) return true;
      }
      return false;
    }
    let left = 0;
    for (const [iid, n] of whole) {
      let taken = 0;
      for (const part of parts) taken += part.get(iid) ?? 0;
      if (taken > n) throw broken('outside');
      if (taken < n && ++left >= need) return true;
    }
    return false;
  }
  let left = 0;
  for (const iid of whole.keys()) if (!parts.some(part => part.has(iid)) && ++left >= need) return true;
  return false;
}

/** A 32-bit mix of a 32-bit number (the finalizer of MurmurHash3). */
function mix32(x) {
  x = Math.imul(x ^ (x >>> 16), 0x85ebca6b);
  x = Math.imul(x ^ (x >>> 13), 0xc2b2ae35);
  return (x ^ (x >>> 16)) >>> 0;
}

/** FNV-1a of an installation id (a string or a number), kept in `cache` for the pass. */
function iidHash(iid, cache) {
  let h = cache.get(iid);
  if (h !== undefined) return h;
  const text = String(iid);
  h = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 0x01000193);
  cache.set(iid, h >>> 0);
  return h >>> 0;
}

/** The same number for the same records per installation, whatever the order of the entries (a Set: installations). */
function fingerprint(installs, cache) {
  let sum = 0;
  if (installs instanceof Map) for (const [iid, n] of installs) sum = (sum + mix32(iidHash(iid, cache) ^ mix32(n))) >>> 0;
  else for (const iid of installs) sum = (sum + mix32(iidHash(iid, cache))) >>> 0;
  return sum;
}

/** Whether two groups have the same records in every installation (with a Set, the same installations). */
function sameRecords(a, b) {
  if (a.size !== b.size) return false;
  if (a instanceof Map && b instanceof Map) {
    for (const [iid, n] of a) if (b.get(iid) !== n) return false;
    return true;
  }
  for (const iid of a.keys()) if (!b.has(iid)) return false;
  return true;
}

/** The numbers of one pass, bound to its thresholds (ctx.stats of a view); a threshold not given is THRESHOLDS'. */
export function createStats({ minInstalls = THRESHOLDS.minInstalls, minGames = THRESHOLDS.minGames, minDeckGames = THRESHOLDS.minDeckGames,
  noise = null } = {}) {
  /** This pass, as the marks of its nesting check name it. */
  const pass = {};
  // Once the check has run, a number stands only on a group it was given (review m1): a group a view forgot to declare,
  // or one it rebuilt for `groups`, would be published unchecked.
  let armed = false;
  const groupOf = installs => (installs instanceof Group ? installs : installs instanceof Installs ? installs[OWNER] ?? undefined : undefined);
  /**
   * A group's marks of this pass: where the check met it (view, window), its own place and that place's hash (once a
   * pass, placeOf builds a string), its steady key, the names of its counts.
   */
  const metaOf = group => {
    let meta = group[META];
    if (meta === null || meta.pass !== pass) group[META] = meta = { pass, view: null, window: null, place: null, placeHash: null, steady: null, names: null };
    return meta;
  };
  const ownPlace = group => {
    const meta = metaOf(group);
    return meta.place ??= placeOf(group, meta);
  };
  /**
   * Installations behind a number: a Group's own (none once hidden), or a Set, a Map or a count; a group's `installs`
   * stand for the group. After the check anything but a group it was given is nesting_undeclared.
   */
  const behind = installs => {
    const group = groupOf(installs);
    if (group !== undefined && (!armed || group[SEEN] === pass)) {
      if (armed) group[USED] = pass;
      return group[HIDDEN] === pass ? 0 : group.installs;
    }
    if (armed) throw broken('undeclared');
    return installs;
  };
  const enough = installs => size(behind(installs)) >= minInstalls;

  /** Whether the nesting check left a group (a Group, or its installs) published; after the check, one it was given. */
  const shown = group => {
    behind(group);
    return groupOf(group)?.[HIDDEN] !== pass;
  };

  /**
   * Whether a helper read the group after the check in this pass: a number of its slice stood on it, or it counted in
   * a `suppressed` (index.mjs: the slices a forget withdraws).
   */
  const used = group => group[USED] === pass;

  // The noise ("Noise"): off without a key, so a count is published as it is.
  const salt = noise === null || noise === undefined ? null : saltOf(noise);
  const idKeys = new Map();
  /** The secret 32-bit word of an installation id, once a pass. */
  const idKey = iid => {
    let k = idKeys.get(iid);
    if (k === undefined) idKeys.set(iid, k = hash('sha256', `${salt.text}:${iid}`, 'buffer').readUInt32LE(0));
    return k;
  };
  /** A group's cell key: its records per installation under the secret, so the same records give the same key. */
  const cellKey = group => {
    const memo = group[CELL];
    if (memo !== null && memo.pass === pass && memo.games === group.games) return memo.key;
    let key = salt.words[0];
    if (group.installs instanceof Map) {
      for (const [iid, n] of group.installs) key = (key + mix32((idKey(iid) ^ mix32((n ^ salt.words[1]) >>> 0)) >>> 0)) >>> 0;
    } else for (const iid of group.installs) key = (key + mix32((idKey(iid) ^ salt.words[1]) >>> 0)) >>> 0;
    group[CELL] = { pass, games: group.games, key };
    return key;
  };
  /** 32 pseudo-random bits from a key and a value's two words (lane 0 counts, 1 sums, 2 spreads, 3 installations). */
  const draw = (key, lo, hi, lane) => mix32((mix32((mix32((key ^ salt.words[LANES[lane]]) >>> 0) ^ lo) >>> 0) ^ hi ^ salt.words[5]) >>> 0);
  /**
   * A group's steady key: two secret words of where it is published, once a pass. Groups of the same records share the
   * place of one of them (nestViews), so they publish the same numbers.
   */
  const steadyOf = group => {
    const meta = metaOf(group);
    let s = meta.steady;
    if (s === null) meta.steady = s = { place: ownPlace(group), groups: null, a: -1, b: 0, lent: null };
    if (s.place === null) for (const g of s.groups) { const place = ownPlace(g); if (s.place === null || place < s.place) s.place = place; }
    if (s.a < 0) {
      const digest = hash('sha256', `${salt.text}\u0001${s.place}`, 'buffer');
      s.a = digest.readUInt32LE(0);
      s.b = digest.readUInt32LE(4);
    }
    return s;
  };
  const nameHashes = new Map();
  /** A name's 32-bit hash, once a pass. */
  const nameHash = name => {
    let h = nameHashes.get(name);
    if (h === undefined) nameHashes.set(name, h = textHash(name));
    return h;
  };
  /**
   * 32 steady bits of the count `name` of `group`. The group's games and installations are drawn by their role, so
   * groups of the same records publish one number for them. A count of things is drawn by the group's own place and
   * its name, so two groups of the same records with other values under one name draw apart (review m14, QA Q14), and
   * one value of such groups (`lent`: the value, or `s<lane>:<sum>` of a mean) by the label of the group that drew it
   * first, in any view: one count is one number wherever it is published, whatever each view calls it (review C4 m6).
   */
  const steadyDraw = (group, name, own, lent = undefined) => {
    const s = steadyOf(group);
    let label;
    if (own) label = nameHash(name);
    else {
      const meta = metaOf(group);
      meta.placeHash ??= textHash(ownPlace(group));
      label = mix32((meta.placeHash ^ nameHash(name)) >>> 0);
    }
    if (lent !== undefined) {
      const map = s.lent ??= new Map();
      const first = map.get(lent);
      if (first === undefined) map.set(lent, label); else label = first;
    }
    return mix32((mix32((s.a ^ label) >>> 0) ^ s.b ^ salt.words[6]) >>> 0);
  };
  /** The shift of the count `v` named `name` of `group`: its steady shift plus its cell shift. */
  const shiftOf = (group, v, name, own, lane = 0) => pick(NOISE.steady, steadyDraw(group, name, own, own ? undefined : v))
    + pick(NOISE.cell, draw(cellKey(group), v >>> 0, Math.floor(v / TWO32) >>> 0, lane));
  /**
   * A shift of the sum `x` of `group`, in values' worth: both parts, each with a fraction, so no sum moves by whole
   * values. One sum of groups of the same records is one draw, as a count is (lent by `s<lane>:<x>`).
   */
  const jitterOf = (group, x, lane, name) => {
    bits.setFloat64(0, x);
    const lo = bits.getUint32(0);
    const hi = bits.getUint32(4);
    const h = draw(cellKey(group), lo, hi, lane);
    const g = steadyDraw(group, name, false, `s${lane}:${x}`);
    return pick(NOISE.steady, g) + mix32((g ^ salt.words[7]) >>> 0) / TWO32 + pick(NOISE.cell, h) + draw(h, lo, hi, lane) / TWO32 - 1;
  };
  /**
   * `x`, a published count whose true value is `v`, kept on v's side of minGames (a value is shown from minGames) and
   * of `floor` (a deck row is listed from its floor), and not under `least`: the published count never contradicts
   * what was decided on its true value.
   */
  const sided = (x, v, floor = 0, least = 0) => {
    let lo = least;
    let hi = Infinity;
    if (v >= minGames) lo = Math.max(lo, minGames); else hi = minGames - 1;
    if (floor > 0) { if (v >= floor) lo = Math.max(lo, floor); else hi = Math.min(hi, floor - 1); }
    return Math.min(Math.max(x, lo), hi);
  };
  /** The published count of a group's records: its games and their shift, never under minInstalls (QA Q13). */
  const published = group => {
    const v = group.games;
    return salt === null ? v : sided(v + shiftOf(group, v, 'games', true), v, group.floor, Math.min(v, minInstalls));
  };
  /** The published installations of a group: their count and its shift, not under minInstalls nor over the published games. */
  const installsOf = group => {
    const i = size(group.installs);
    if (salt === null) return i;
    return Math.min(Math.max(i + shiftOf(group, i, 'installs', true, 3), Math.min(i, minInstalls)), published(group));
  };
  /** The names of a group's counts in this pass: by value (a count already published lends its name) and by name. */
  const namesOf = group => {
    const meta = metaOf(group);
    return meta.names ??= { byValue: new Map(), byName: new Map() };
  };
  /** Claims `name` for the value `v` of a group: one name never stands for two values in a pass (noise_name). */
  const claim = (reg, name, v) => {
    if (reg.byName.has(name) && reg.byName.get(name) !== v) throw new Error('noise_name');
    reg.byName.set(name, v);
  };
  /**
   * The published count `v` of things of `group` (wins, choices, copies, a place) named `name`: `v` and its shift, on
   * v's side of minGames as every count, not under 0, and not under minInstalls when v is more than the group's games
   * (a thing every record has, a source's choices: such a count is at least 5 in truth, review C4 m6); the group's own
   * games when `v` is that many. A value the group already published in the pass keeps the name it had, and one a group
   * of the same records published in any view keeps its draw (steadyDraw), so one count published twice is one number.
   * Outside a pass with a key, `v` itself; the name is claimed all the same, so a view's tests meet a name used for two
   * counts.
   */
  const countIn = (v, group, name) => {
    if (group === undefined) return v;
    if (v === group.games) return published(group);
    const reg = namesOf(group);
    let own = reg.byValue.get(v);
    if (own === undefined) {
      claim(reg, name, v);
      reg.byValue.set(v, own = name);
    }
    if (salt === null) return v;
    return sided(v + shiftOf(group, v, own, false), v, 0, v > group.games ? Math.min(v, minInstalls) : 0);
  };

  /**
   * A count to publish by itself, as `rows` and `totals` would: `count(group)`, a group's records, or `count(n, group,
   * {as})`, n things of its records (choices, copies, wins) under the name `as` ('count'). Null under minInstalls
   * installations or for a group the nesting check hid. In a pass with a noise key the count moves by its shift and,
   * as every count, stays on its side of minGames: beside `rate(picked, offered, option)`, `count(offered, option)` is
   * its `den` (reviews m8 and C4 m6).
   */
  function count(n, installs, { as = 'count' } = {}) {
    if (n instanceof Group) return enough(n) ? published(n) : null;
    return enough(installs) ? countIn(n, groupOf(installs), as) : null;
  }

  /**
   * The installations to publish of a group (or of the group whose `installs` these are), null as `count` would be.
   * In a pass with a noise key they move as a count does, never under minInstalls nor over the group's published games.
   */
  function installsOut(group) {
    if (!enough(group)) return null;
    const g = groupOf(group);
    return g === undefined ? size(behind(group)) : installsOf(g);
  }

  /**
   * RATE {num, den, value, low, high, rankable}: num of den observations, made by `installs` (a Group, a Set, a Map or a
   * count). `num` and `den` are counts of that group's records (or of things of them), or a Group whose own records they
   * are (a row's share of its slice: rate(row, slice, slice)). `names` ({num, den}) names the counts when a group
   * publishes more than one rate ("Noise"). A Group the nesting check hid gives null. With noise, num and den are
   * published counts and the value and interval come from them; `rankable` comes from the true interval.
   */
  function rate(num, den, installs, { num: numName = 'num', den: denName = 'den' } = {}) {
    if (!enough(installs)) return null;
    if ((num instanceof Group && !enough(num)) || (den instanceof Group && !enough(den))) return null;
    const group = groupOf(installs);
    const trueNum = num instanceof Group ? num.games : num;
    const trueDen = den instanceof Group ? den.games : den;
    const d = den instanceof Group ? published(den) : countIn(den, group, denName);
    let n = num instanceof Group ? published(num) : countIn(num, group, numName);
    if (salt !== null) n = Math.min(n, d);
    if (!(trueDen >= minGames) || trueDen <= 0) return { num: n, den: d, value: null, low: null, high: null, rankable: false };
    const w = wilson(n, d);
    const t = salt === null ? w : wilson(trueNum, trueDen);
    return { num: n, den: d, value: round(n / d), low: round(w.low), high: round(w.high), rankable: (t.high - t.low) / 2 <= LIMITS.rate + EPSILON };
  }

  /**
   * MEAN {n, mean, low, high, rankable} of an array of numbers or a Moments. `kind` names the ranking limit ('place',
   * 'wins'); a mean without one (turns, seconds) is never rankable. `as` names its counts and sums (the kind, else
   * 'mean'); `within` [low, high] holds the mean and its interval inside the values' range. With noise, n is a
   * published count, the sum moves by a few values' worth and the squared deviations by a few values' worth of the
   * variance, so the interval never closes while the values differ (QA Q10); `rankable` comes from the true interval.
   */
  function mean(values, installs, kind = null, { as = kind ?? 'mean', within = null } = {}) {
    if (kind !== null && (kind === 'rate' || !Object.hasOwn(LIMITS, kind))) throw new Error('unknown_rank_limit');
    const limit = kind === null ? null : LIMITS[kind];
    if (!enough(installs)) return null;
    const group = groupOf(installs);
    const m = values instanceof Moments ? values : values.reduce((acc, x) => acc.add(x), new Moments());
    const n = countIn(m.n, group, `${as}.n`);
    if (m.n < minGames || m.n === 0) return { n, mean: null, low: null, high: null, rankable: false };
    const clamp = x => (within === null ? x : Math.min(Math.max(x, within[0]), within[1]));
    const variance = m.n > 1 ? Math.max(0, m.m2 / (m.n - 1)) : 0;
    const rankable = limit !== null && m.n >= 2 && (Z * Math.sqrt(variance)) / Math.sqrt(m.n) <= limit + EPSILON;
    if (salt === null || group === undefined) {
      if (m.n < 2) return { n: m.n, mean: round(clamp(m.mean)), low: null, high: null, rankable: false };
      const half = Z * Math.sqrt(variance) / Math.sqrt(m.n);
      return { n: m.n, mean: round(clamp(m.mean)), low: round(clamp(m.mean - half)), high: round(clamp(m.mean + half)), rankable };
    }
    const sum = m.n * m.mean;
    const reg = namesOf(group);
    claim(reg, `${as}.sum`, sum);
    claim(reg, `${as}.spread`, m.m2);
    // A value's worth: the root mean square, so a sum moves by a few typical values whatever their unit.
    const worth = Math.sqrt((m.m2 + m.n * m.mean * m.mean) / m.n);
    const s = sum + jitterOf(group, sum, 1, `${as}.sum`) * worth;
    const spread = Math.max(0, m.m2 + jitterOf(group, m.m2, 2, `${as}.spread`) * variance);
    const mu = clamp(s / n);
    if (n < 2) return { n, mean: round(mu), low: null, high: null, rankable: false };
    const half = Z * Math.sqrt(spread / (n - 1)) / Math.sqrt(n);
    return { n, mean: round(mu), low: round(clamp(mu - half)), high: round(clamp(mu + half)), rankable };
  }

  /**
   * PLACEMENT {n, mean, low, high, dist, rankable} of final places 1..max (8 solo, 4 duos). A place outside that range
   * is not counted. Under minGames the distribution is hidden with the mean: a handful of places is as revealing as
   * the places themselves. The mean and its interval stay within 1..max (QA Q11). With noise, every place's count is a
   * published count of its own (`place1` ...).
   */
  function placement(places, installs, max = 8) {
    if (!enough(installs)) return null;
    const group = groupOf(installs);
    const valid = places.filter(p => Number.isSafeInteger(p) && p >= 1 && p <= max);
    if (valid.length < minGames || valid.length === 0) {
      return { n: countIn(valid.length, group, 'place.n'), mean: null, low: null, high: null, dist: null, rankable: false };
    }
    const dist = Array.from({ length: max }, () => 0);
    for (const p of valid) dist[p - 1]++;
    const m = mean(valid, installs, 'place', { within: [1, max] });
    return { n: m.n, mean: m.mean, low: m.low, high: m.high, dist: dist.map((c, i) => countIn(c, group, `place${i + 1}`)), rankable: m.rankable };
  }

  /**
   * The totals of a slice, {games, installs, quality}, of a Group or of (games, installs): counts like any other
   * number, so both are null under minInstalls installations or when the nesting check hid the group; `quality` is
   * 'small_sample' then and under minGames games, else 'ok'. With noise both move by their shifts (`installs`).
   */
  function totals(games, installs) {
    if (games instanceof Group) return totals(games.games, games);
    if (!enough(installs)) return { games: null, installs: null, quality: 'small_sample' };
    return { games: countIn(games, groupOf(installs), 'totals'), installs: installsOut(installs), quality: games >= minGames ? 'ok' : 'small_sample' };
  }

  /** The pass hands `rec` to its views now (null: no record): Group.add counts it by its id, to tell groups apart. */
  const record = rec => {
    current = rec === null ? null : recordHash(rec);
    currentIid = rec === null ? undefined : rec.iid;
  };

  /** Whether a number (RATE, MEAN or PLACEMENT, or null) may order rows. */
  const rankable = x => x?.rankable === true;

  /** 'ok' when every number is published with a value, else 'small_sample'. */
  const quality = (...numbers) => (numbers.every(x => x && (x.value ?? x.mean) !== null && (x.value ?? x.mean) !== undefined) ? 'ok' : 'small_sample');

  /** The cells of at least minInstalls installations and `floor` games (`cell.games`, when floor > 0), not hidden, as rows. */
  function collect(cells, makeRow, floor) {
    let suppressed = 0;
    const out = [];
    for (const cell of cells) {
      if (!enough(cell instanceof Group ? cell : cell.installs) || (floor > 0 && !(cell.games >= floor))) { suppressed++; continue; }
      const row = makeRow(cell);
      if (row) out.push(row);
    }
    return { rows: out, suppressed };
  }

  /**
   * Rows of the cells with minInstalls installations or more (each a Group, or a cell whose `installs` are a Set, a Map
   * or a count), each made by `makeRow(cell)` (null leaves it out); the cells under the threshold, or hidden by the
   * nesting check, are only counted in `suppressed`.
   */
  const rows = (cells, makeRow) => collect(cells, makeRow, 0);

  /** Rows of deck cells: as `rows`, and each cell also needs minDeckGames games (`cell.games`) to show its deck. */
  const deckRows = (cells, makeRow) => collect(cells, makeRow, minDeckGames);

  /** Rankable rows first, each group in `compare` order (stable): an unrankable row never sorts above a rankable one. */
  function rankFirst(list, isRankable, compare) {
    return [...list].sort((a, b) => (isRankable(b) ? 1 : 0) - (isRankable(a) ? 1 : 0) || compare(a, b));
  }

  /** Whether the records of `whole` without those of `parts` (published groups inside it) may be published. */
  function restPasses(whole, parts) {
    let games = whole.games;
    let lower = whole.installs.size;
    for (const part of parts) { games -= part.games; lower -= part.installs.size; }
    if (games < 0) throw broken('outside');
    if (games === 0) return true;
    if (games < minGames) return false;
    return lower >= minInstalls || enoughLeft(whole.installs, parts.map(p => p.installs), minInstalls);
  }

  /**
   * One view's groups as the check reads them: each checked for shape and marked as given; each one it may publish by
   * itself becomes an item with a key (its window and coordinates' value indices in mixed radix, so the keys around
   * it are sums, not strings) and a depth (wider groups first).
   */
  function index(view, entries) {
    const eligible = [];
    for (const { window, group } of entries) {
      if (!(group instanceof Group)) throw broken('group');
      const { games, installs, floor, coords } = group;
      if (!Number.isSafeInteger(games) || games < 0 || !(installs instanceof Map || installs instanceof Set) || typeof floor !== 'number'
        || !coords || typeof coords !== 'object' || Array.isArray(coords)) throw broken('group');
      for (const dim in coords) {
        if (!Object.hasOwn(coords, dim) || coords[dim] === undefined) continue;
        if (!scalar(coords[dim])) throw broken('group');
        // A bucket outside its ladder ('Gold', null) would be a group nothing is compared with (review n3).
        if (Object.hasOwn(LADDERS, dim) && !LADDERS[dim].height.has(coords[dim])) throw broken('group');
      }
      // A map stands for one group (review m5): with two, a number on it would take whichever fate was set last.
      if (installs instanceof Installs) {
        if (installs[OWNER] !== group && installs[OWNER]?.[SEEN] === pass) throw broken('group');
        installs[OWNER] = group;
      }
      group[SEEN] = pass;
      if (installs.size < minInstalls) continue;
      // Where a group that may publish numbers is published: the steady part of its noise is keyed by it.
      const meta = metaOf(group);
      meta.view = view.key;
      meta.window = window;
      if (group[HIDDEN] !== pass && games >= floor) eligible.push(window, group);
    }
    const windows = new Map();
    const values = new Map();
    const valueOf = (coords, dim) => (coords[dim] === undefined ? FIRST[dim] : coords[dim]);
    for (let i = 0; i < eligible.length; i += 2) {
      const window = eligible[i];
      const name = `${window.line ?? ''}\u0000${window.patch}\u0000${window.window}`;
      if (!windows.has(name)) windows.set(name, { at: windows.size, line: `${window.line ?? ''}\u0000${window.patch}`, window: window.window });
      const coords = eligible[i + 1].coords;
      for (const dim in coords) {
        if (!Object.hasOwn(coords, dim) || coords[dim] === undefined) continue;
        const known = values.get(dim) ?? values.set(dim, new Map()).get(dim);
        if (!known.has(coords[dim])) known.set(coords[dim], known.size + 1);
      }
    }
    for (const dim of BUCKET_DIMS) {
      const known = values.get(dim) ?? values.set(dim, new Map()).get(dim);
      if (!known.has(FIRST[dim])) known.set(FIRST[dim], known.size + 1);
    }
    view.windowCount = windows.size;
    view.windowNames = [...windows.keys()];
    view.dims = [];
    let radix = windows.size;
    for (const dim of [...values.keys()].sort()) {
      const known = values.get(dim);
      const names = [...known.keys()];
      const ladderOf = Object.hasOwn(LADDERS, dim) ? LADDERS[dim] : null;
      const d = { dim, weight: radix, base: known.size + 1, names, index: known, ladder: ladderOf, ups: null,
        nest: view.nestDims.includes(dim), split: view.splitDims.includes(dim) };
      if (ladderOf) {
        // Each value's nearest wholes that some group of the view has, through the ones none has.
        d.ups = [[], ...names.map(value => {
          const out = [];
          const climb = v => { for (const up of ladderOf.wholes.get(v) ?? []) { const at = known.get(up); if (at === undefined) climb(up); else if (!out.includes(at)) out.push(at); } };
          climb(value);
          return out;
        })];
      }
      view.dims.push(d);
      radix *= d.base;
      if (!Number.isSafeInteger(radix)) throw broken('size');
    }
    view.climbDims = view.dims.filter(d => d.ups !== null || d.nest);
    view.winUps = [...windows.values()].map(w => {
      const out = [];
      const climb = v => { for (const up of WINDOW_LADDER.wholes.get(v) ?? []) { const at = windows.get(`${w.line}\u0000${up}`)?.at; if (at === undefined) climb(up); else out.push(at); } };
      climb(w.window);
      return out;
    });
    const byDim = new Map(view.dims.map(d => [d.dim, d]));
    const items = [];
    for (let i = 0; i < eligible.length; i += 2) {
      const window = eligible[i];
      const group = eligible[i + 1];
      const coords = group.coords;
      let key = windows.get(`${window.line ?? ''}\u0000${window.patch}\u0000${window.window}`).at;
      let depth = WINDOW_LADDER.height.get(window.window) ?? 1;
      for (const d of view.dims) {
        const value = d.ladder ? valueOf(coords, d.dim) : coords[d.dim];
        if (value === undefined) continue;
        key += d.index.get(value) * d.weight;
        depth += d.ladder ? (d.ladder.height.get(value) ?? 1) : d.nest ? 1 : 0;
      }
      if (view.byKey.has(key)) throw broken('repeated');
      const item = { key, view, depth, group, games: group.games, installs: group.installs, out: false, ord: 0, partOf: null, wholeOf: null, inside: null };
      view.byKey.set(key, item);
      items.push(item);
    }
    view.byDim = byDim;
    view.items = items;
  }

  /**
   * The keys of the groups directly around `key`, pushed onto `out`: the nearest wider window of its patch, the nearest
   * wider bucket of each bucket coordinate (through buckets no group of the view has), and the key without each of its
   * row coordinates.
   */
  function parentsOf(view, key, out) {
    const at = key % view.windowCount;
    for (const up of view.winUps[at]) out.push(key - at + up);
    for (const d of view.climbDims) {
      const value = digit(key, d);
      if (d.ups !== null) { for (const up of d.ups[value]) out.push(key + (up - value) * d.weight); }
      else if (value > 0) out.push(key - value * d.weight);
    }
  }

  /**
   * The nearest published groups wider than `key` along one coordinate each, pushed onto `out` as pairs [coordinate,
   * item]: the window (-1), then each coordinate of view.climbDims by its index. A key that is hidden or that no group
   * has is passed along the same coordinate.
   */
  function widerOf(view, key, out) {
    const at = key % view.windowCount;
    const windowUp = w => {
      for (const up of view.winUps[w]) {
        const holder = view.byKey.get(key - at + up);
        if (holder === undefined || holder.out) windowUp(up);
        else if (!out.includes(holder)) out.push(-1, holder);
      }
    };
    windowUp(at);
    for (let n = 0; n < view.climbDims.length; n++) {
      const d = view.climbDims[n];
      const value = digit(key, d);
      if (d.ups === null) {
        const holder = value === 0 ? undefined : view.byKey.get(key - value * d.weight);
        if (holder !== undefined && !holder.out) out.push(n, holder);
        continue;
      }
      const bucketUp = v => {
        for (const up of d.ups[v]) {
          const holder = view.byKey.get(key + (up - value) * d.weight);
          if (holder === undefined || holder.out) bucketUp(up);
          else if (!out.includes(holder)) out.push(n, holder);
        }
      };
      bucketUp(value);
    }
  }

  /**
   * Whether q − pa − pb + g, the records of q in neither pa nor pb when g holds every record the two have in common, is
   * empty or passes: PASSES, FAILS, or UNDER_0. A view that picks its rows cell by cell (the counted lists of C3) may
   * leave some of those out of g: the four counts are then that corner less them, which passes only where the corner
   * itself would, and under 0 is no set of records but still a reading of the ones g left out, so g is hidden (round 6;
   * analytics-records.md, "Tables").
   */
  function corner(q, pa, pb, g) {
    const games = q.games - pa.games - pb.games + g.games;
    if (games < 0) return UNDER_0;
    if (games === 0) return PASSES;
    if (games < minGames) return FAILS;
    const [all, a, b, both] = [q.installs, pa.installs, pb.installs, g.installs];
    // Installations of q in neither pa nor pb keep all their records of q in the corner.
    if (all.size - a.size - b.size >= minInstalls) return PASSES;
    let left = 0;
    if (all instanceof Map && a instanceof Map && b instanceof Map && both instanceof Map) {
      for (const [iid, n] of all) if (n - (a.get(iid) ?? 0) - (b.get(iid) ?? 0) + (both.get(iid) ?? 0) > 0 && ++left >= minInstalls) return PASSES;
      return FAILS;
    }
    for (const iid of all.keys()) if (!a.has(iid) && !b.has(iid) && ++left >= minInstalls) return PASSES;
    return FAILS;
  }

  // One walk at a time: its stack and the keys it has met.
  const stack = [];
  const met = [];
  /**
   * Walks up from `item` through the groups holding it: a key no group of the view publishes is passed through, and
   * `meet(holder)` says whether to go on past a published one (UP), not past it (STOP) or to end the walk (DONE).
   */
  function climb(item, meet) {
    const view = item.view;
    stack.length = 0;
    met.length = 0;
    parentsOf(view, item.key, stack);
    while (stack.length > 0) {
      const key = stack.pop();
      if (met.includes(key)) continue;
      met.push(key);
      const holder = view.byKey.get(key);
      const next = holder === undefined ? UP : meet(holder);
      if (next === DONE) return;
      if (next === UP) parentsOf(view, key, stack);
    }
  }

  /**
   * The nesting check of a pass, over the groups of every view at once (rules: docs/analytics-records.md, "Nested
   * groups"). `views`: [{key, entries, nesting}], `entries` [{window, group}] with each Group the view may publish in a
   * window of the pass, `nesting` its row coordinates ('split' or 'overlap'). Groups of different views with the same
   * window and coordinates are hidden together. Returns {hidden, failed, under0}: how many groups it hid, by view key the
   * NestingError of each view whose groups are malformed, repeated, share an installs map, or are not inside the group
   * their coordinates say holds them (such a view must not be published), and how many it hid for a corner under 0.
   */
  function nestViews(views) {
    armed = true;
    const failed = new Map();
    const fail = (view, e) => {
      view.failed = true;
      if (!failed.has(view.key)) failed.set(view.key, e instanceof NestingError ? e : broken('error'));
    };
    const items = [];
    const indexed = [];
    const live = () => indexed.filter(v => !v.failed);
    for (const { key, entries, nesting = {} } of views) {
      const nestDims = Object.keys(nesting).filter(dim => NESTING_KINDS.includes(nesting[dim]));
      const view = { key, failed: false, nestDims, splitDims: nestDims.filter(dim => nesting[dim] === 'split'), byKey: new Map() };
      try { index(view, entries); } catch (e) { fail(view, e); continue; }
      for (const item of view.items) { item.ord = items.length; items.push(item); }
      indexed.push(view);
    }

    // Twins: a group holding another with the same records. Hiding one hides the other, which would give it away.
    const parent = items.map((_, i) => i);
    const find = i => { while (parent[i] !== i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; };
    const union = (a, b) => { const x = find(a.ord); const y = find(b.ord); if (x !== y) parent[Math.max(x, y)] = Math.min(x, y); };
    for (const view of indexed) {
      try {
        for (const item of view.items) {
          climb(item, holder => {
            if (holder.games < item.games || holder.installs.size < item.installs.size) throw broken('outside');
            if (holder.games === item.games) {
              if (holder.installs.size !== item.installs.size) throw broken('outside');
              union(item, holder);
            }
            return STOP;
          });
        }
      } catch (e) { fail(view, e); }
    }
    // Groups of different views with the same window and coordinates: one fate (QA Q3), whatever records each counts.
    const tied = live();
    if (tied.length > 1) {
      const shapeOf = (view, key) => view.dims.filter(d => digit(key, d) > 0).map(d => d.dim).join('\u0000');
      for (const view of tied) {
        view.shapes = new Map();
        for (const item of view.items) {
          const shape = shapeOf(view, item.key);
          const list = view.shapes.get(shape);
          if (list) list.push(item); else view.shapes.set(shape, [item]);
        }
      }
      for (let i = 0; i < tied.length; i++) {
        for (let j = i + 1; j < tied.length; j++) {
          const [view, other] = [tied[i], tied[j]];
          for (const [shape, list] of view.shapes) {
            if (!other.shapes.has(shape)) continue;
            const dims = view.dims.filter(d => shape.split('\u0000').includes(d.dim));
            for (const item of list) {
              let key = other.windowNames.indexOf(view.windowNames[item.key % view.windowCount]);
              if (key < 0) continue;
              for (const d of dims) {
                const at = other.byDim.get(d.dim).index.get(d.names[digit(item.key, d) - 1]);
                if (at === undefined) { key = -1; break; }
                key += at * other.byDim.get(d.dim).weight;
              }
              const twin = key < 0 ? undefined : other.byKey.get(key);
              if (twin) union(item, twin);
            }
          }
        }
      }
    }
    // Groups of the same records under any coordinates, in one view or two (review C3 r.2): one fate as well, else the
    // group the check hid comes back under the other's name. The records' hashes tell them apart where every add came
    // with them (in the pass, or with the hash of a view that fills its groups later, review m9); a group without
    // them is tied to any of the same records per installation, which costs rows, not a leak.
    const alike = new Map();
    for (const item of items) {
      if (item.view.failed) continue;
      const id = `${item.games}\u0000${item.installs.size}`;
      const list = alike.get(id);
      if (list) list.push(item); else alike.set(id, [item]);
    }
    const hashes = new Map();
    const twins = [];
    for (const list of alike.values()) {
      if (list.length < 2) continue;
      const byPrint = new Map();
      for (const item of list) {
        const print = fingerprint(item.installs, hashes);
        const same = byPrint.get(print);
        if (!same) { byPrint.set(print, [item]); continue; }
        const twin = same.find(other => sameRecords(other.installs, item.installs)
          && (other.group[RECORDS] === null || item.group[RECORDS] === null || other.group[RECORDS] === item.group[RECORDS]));
        if (twin) { union(item, twin); twins.push(item, twin); } else same.push(item);
      }
    }
    // Groups of the same records publish the same numbers ("Noise"): they share the steady part of the one whose place
    // comes first, so a reader gets one steady draw of their records, not one a name. The place is found when one of
    // them publishes a count.
    if (salt !== null && twins.length > 0) {
      const root = new Map();
      const top = item => { let at = item; while (root.has(at)) at = root.get(at); return at; };
      for (let i = 0; i < twins.length; i += 2) { const a = top(twins[i]); const b = top(twins[i + 1]); if (a !== b) root.set(a, b); }
      const shared = new Map();
      for (const item of twins) {
        const head = top(item);
        let s = shared.get(head);
        if (!s) shared.set(head, s = { place: null, groups: [], a: -1, b: 0, lent: null });
        const meta = metaOf(item.group);
        if (meta.steady !== s) { s.groups.push(item.group); meta.steady = s; }
      }
    }
    const classes = new Map();
    for (const item of items) {
      const root = find(item.ord);
      if (root === item.ord) continue;
      const list = classes.get(root);
      if (list) list.push(item); else classes.set(root, [items[root], item]);
    }

    let count = 0;
    const queue = [];
    const requeue = lines => {
      if (lines !== null) for (const line of lines) if (!line.queued) { line.queued = true; queue.push(line); }
    };
    const hide = item => {
      for (const m of classes.get(find(item.ord)) ?? [item]) {
        if (m.out) continue;
        m.out = true;
        m.group[HIDDEN] = pass;
        count++;
        requeue(m.partOf);
        requeue(m.wholeOf);
      }
    };

    // Pairs, widest first: a published group inside a published one leaves a difference that passes the thresholds,
    // or the inner one is hidden. The nearest holder answers for every wider one (review m2), so a walk goes past a
    // holder only when that holder is hidden, and the group becomes its stand-in (`inside`, review M3). Two groups of
    // one fate are checked as well: only twins leave nothing, and a tie across views may join different records
    // (review C3 r.2).
    const depths = [];
    for (const view of live()) for (const item of view.items) (depths[item.depth] ??= []).push(item);
    for (const level of depths) {
      for (const item of level ?? []) {
        if (item.out || item.view.failed) continue;
        try {
          climb(item, holder => {
            if (restPasses(holder, [item])) return STOP;
            if (!holder.out) { hide(item); return DONE; }
            (holder.inside ??= []).push(item);
            return UP;
          });
        } catch (e) { fail(item.view, e); }
      }
    }

    // Lines: each way a published group splits into two or more (a cover of its bucket, its groups one split coordinate
    // below it); a group and a single part are a pair. Overlapping rows add up past their slice and make none.
    for (const view of live()) {
      try {
        const below = new Map();
        const splits = view.dims.filter(d => d.split);
        for (const item of view.items) {
          for (const d of splits) {
            const at = digit(item.key, d);
            if (at === 0) continue;
            const up = item.key - at * d.weight;
            const list = below.get(up);
            if (list) list.push(item); else below.set(up, [item]);
          }
        }
        const addLine = (whole, parts) => {
          let left = whole.games;
          for (const part of parts) left -= part.games;
          if (left < 0) throw broken('outside');
          if (parts.length < 2) return;
          const line = { view, whole, parts, left, queued: true };
          (whole.wholeOf ??= []).push(line);
          for (const part of parts) (part.partOf ??= []).push(line);
          queue.push(line);
        };
        for (const item of view.items) {
          for (const d of view.dims) {
            if (d.ladder === null) continue;
            const at = digit(item.key, d);
            const value = d.names[at - 1];
            if (!Object.hasOwn(d.ladder.covers, value)) continue;
            let last = null;
            for (const cover of d.ladder.covers[value]) {
              const parts = [];
              for (const v of cover) {
                const index = d.index.get(v);
                const part = index === undefined ? undefined : view.byKey.get(item.key + (index - at) * d.weight);
                if (part) parts.push(part);
              }
              if (last === null || parts.length !== last.length || parts.some((p, i) => p !== last[i])) addLine(item, parts);
              last = parts;
            }
          }
          const children = below.get(item.key);
          if (children) {
            // One line per split coordinate: the children that differ from the item in that coordinate only.
            for (const d of splits) {
              if (digit(item.key, d) !== 0) continue;
              const parts = children.filter(c => c.key - item.key === digit(c.key, d) * d.weight);
              if (parts.length > 0) addLine(item, parts);
            }
          }
        }
      } catch (e) { fail(view, e); }
    }

    // Each line until it is safe, again whenever one of its groups is hidden (QA Q1, review M1): a published whole's
    // rest (hidden parts and `left`) passes and is never one hidden part alone; a hidden whole is never all published.
    // Stand-ins of one level are subtracted too (review M3; docs/analytics-records.md, "Nested groups").
    const least = list => list.reduce((a, b) => ((a.games - b.games || a.installs.size - b.installs.size || a.ord - b.ord) <= 0 ? a : b));
    /** The smallest group to hide when `whole` less its published parts and one stand-in of the hidden `part` fails, or null. */
    const standIn = (whole, open, part) => {
      for (const sub of part.wholeOf ?? []) {
        if (sub.parts.some(p => p.out)) continue;
        const known = [...open, ...sub.parts];
        if (!restPasses(whole, known)) return least(known);
      }
      for (const inner of part.inside ?? []) {
        if (inner.out) continue;
        const known = [...open, inner];
        if (!restPasses(whole, known)) return least(known);
      }
      return null;
    };
    const settle = ({ whole, parts, left }) => {
      for (;;) {
        const open = parts.filter(p => !p.out);
        let victim = null;
        if (whole.out) {
          if (left === 0 && open.length === parts.length) victim = least(open);
          else if (open.length === parts.length) {
            climb(whole, holder => {
              if (holder.out) return UP;
              if (restPasses(holder, open)) return STOP;
              victim = least(open);
              return DONE;
            });
          }
        } else if (open.length < parts.length || left > 0) {
          if (open.length > 0 && !restPasses(whole, open)) victim = least(open);
          // A line has two parts at least, so one part hidden leaves one published at least (review n1).
          else if (parts.length - open.length === 1 && left === 0) victim = least(open);
          else for (const part of parts) if (part.out && (victim = standIn(whole, open, part)) !== null) break;
        }
        if (victim === null) return;
        hide(victim);
      }
    };
    let next = 0;
    const drain = () => {
      for (; next < queue.length; next++) {
        const line = queue[next];
        line.queued = false;
        if (line.view.failed) continue;
        try { settle(line); } catch (e) { fail(line.view, e); }
      }
    };
    drain();

    // Tables (owner, 2026-12-01): a published group g, the nearest published group wider along one coordinate (pa) and
    // along another (pb), and q, wider along both. q − pa − pb + g is the records of q in neither pa nor pb: it is empty
    // or passes the thresholds, else g is hidden. A hidden group gives the groups under it wider neighbours, so the
    // tables are read again, the lines settled in between, until nothing changes.
    // How many groups a corner under 0 hid: a view whose groups do not nest as it says would show here (review n7).
    let under0 = 0;
    const wider = [];
    for (let changed = true; changed;) {
      changed = false;
      for (const view of live()) {
        try {
          for (const g of view.items) {
            if (g.out) continue;
            wider.length = 0;
            widerOf(view, g.key, wider);
            for (let i = 0; i < wider.length && !g.out; i += 2) {
              for (let j = i + 2; j < wider.length && !g.out; j += 2) {
                if (wider[i] === wider[j]) continue;
                const q = view.byKey.get(wider[i + 1].key + wider[j + 1].key - g.key);
                if (q === undefined || q.out) continue;
                const verdict = corner(q, wider[i + 1], wider[j + 1], g);
                if (verdict === PASSES) continue;
                if (verdict === UNDER_0) under0++;
                hide(g);
                changed = true;
              }
            }
          }
        } catch (e) { fail(view, e); }
      }
      drain();
    }
    return { hidden: count, failed, under0 };
  }

  /**
   * The nesting check of one view over every window of the pass: nestViews with that view alone. Returns how many
   * groups it hid; throws the NestingError of a malformed, repeated or misplaced group.
   */
  function nest(entries, nesting = {}) {
    const { hidden: count, failed } = nestViews([{ key: '', entries, nesting }]);
    for (const e of failed.values()) throw e;
    return count;
  }

  return Object.freeze({ minInstalls, minGames, minDeckGames, enough, shown, used, count, installs: installsOut, rate, mean, placement, totals,
    rankable, quality, rows, deckRows, rankFirst, nest, nestViews, record, hashOf: recordHash, Moments, Group });
}

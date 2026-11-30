// Numbers of the record views (contract K3/K4, docs/analytics-records.md): shares with a Wilson interval, means with
// ±1.96·s/√n, placements with their distribution, the publication thresholds and the ranking rule. Every number needs
// minInstalls distinct installations among its own observations, else it is null; above that, a denominator under
// minGames keeps its counts and hides the value. A number is `rankable` when its interval is narrow enough to order
// rows by it. Views take every threshold from here (ctx.stats), never as a literal of their own.
//
// The nesting check (A6, docs/analytics-records.md "Nested groups"): the difference of two published groups, one inside
// the other, is a group too, so `nest` hides what such a difference would reveal under the thresholds, before the view
// finishes; the helpers below treat a hidden group as one under the thresholds.
import { wilson } from '../analytics.mjs';
import { COIN, MMR, PARTS, RANKS } from './buckets.mjs';
import { WINDOWS, WINDOW_PARTS } from './periods.mjs';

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

/**
 * The records of a slice or row and how many each installation made. `coords`: the slice's query values and the row's
 * own (class, archetype, card); `floor`: games needed besides the installations (a deck row: ctx.stats.minDeckGames).
 */
export class Group {
  games = 0;
  installs = new Map();
  constructor(coords = {}, floor = 0) {
    this.coords = Object.freeze({ ...coords });
    this.floor = floor;
  }

  add(iid, n = 1) {
    this.games += n;
    this.installs.set(iid, (this.installs.get(iid) ?? 0) + n);
    return this;
  }
}

/** The row kinds a view declares in `nesting`; rank, coin and mmr are the foundation's buckets and nest by PARTS. */
export const NESTING_KINDS = Object.freeze(['split', 'overlap']);
export const BUCKET_DIMS = Object.freeze(Object.keys(PARTS));

/** Of a list of buckets: the parts of each and the buckets holding each, itself first; the first bucket holds all. */
function nestingOf(values, parts) {
  const wholes = new Map();
  for (const [whole, list] of Object.entries(parts)) for (const part of list) wholes.set(part, [...(wholes.get(part) ?? []), whole]);
  const holders = new Map(values.map(value => {
    const found = [value];
    for (let i = 0; i < found.length; i++) for (const whole of wholes.get(found[i]) ?? []) if (!found.includes(whole)) found.push(whole);
    if (!found.includes(values[0])) found.push(values[0]);
    return [value, Object.freeze(found)];
  }));
  return Object.freeze({ parts, holders });
}
const BUCKETS = Object.freeze({ rank: nestingOf(RANKS, PARTS.rank), coin: nestingOf(COIN, PARTS.coin), mmr: nestingOf(MMR, PARTS.mmr) });
const WINDOW_HOLDERS = nestingOf(WINDOWS, WINDOW_PARTS).holders;

/** A group the nesting check cannot trust: not a group, a repeated one, or one that is not inside the group said to hold it. */
export class NestingError extends Error {}
const broken = reason => new NestingError(`nesting_${reason}`);

const scalar = v => v === null || typeof v === 'string' || typeof v === 'boolean' || Number.isFinite(v);
const windowName = (patch, window) => `${patch}\u0000${window}`;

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

/** The numbers of one pass, bound to its thresholds (ctx.stats of a view); a threshold not given is THRESHOLDS'. */
export function createStats({ minInstalls = THRESHOLDS.minInstalls, minGames = THRESHOLDS.minGames, minDeckGames = THRESHOLDS.minDeckGames } = {}) {
  /** The groups the nesting check hid in this pass. */
  const hidden = new WeakSet();
  /** Installations behind a number: a Group's own (none once hidden), or a Set, a Map or a count. */
  const behind = installs => (installs instanceof Group ? (hidden.has(installs) ? 0 : installs.installs) : installs);
  const enough = installs => size(behind(installs)) >= minInstalls;

  /** Whether the nesting check left a group (a Group or a cell of `groups`) published. */
  const shown = group => !hidden.has(group);

  /**
   * RATE {num, den, value, low, high, rankable}: num of den observations, made by `installs` (a Group, a Set, a Map or a
   * count). A Group the nesting check hid gives null.
   */
  function rate(num, den, installs) {
    if (!enough(installs)) return null;
    if (!(den >= minGames) || den <= 0) return { num, den, value: null, low: null, high: null, rankable: false };
    const w = wilson(num, den);
    return { num, den, value: round(num / den), low: round(w.low), high: round(w.high), rankable: (w.high - w.low) / 2 <= LIMITS.rate + EPSILON };
  }

  /**
   * MEAN {n, mean, low, high, rankable} of an array of numbers or a Moments. `kind` names the ranking limit ('place',
   * 'wins'); a mean without one (turns, seconds) is never rankable.
   */
  function mean(values, installs, kind = null) {
    if (kind !== null && (kind === 'rate' || !Object.hasOwn(LIMITS, kind))) throw new Error('unknown_rank_limit');
    const limit = kind === null ? null : LIMITS[kind];
    if (!enough(installs)) return null;
    const m = values instanceof Moments ? values : values.reduce((acc, x) => acc.add(x), new Moments());
    if (m.n < minGames || m.n === 0) return { n: m.n, mean: null, low: null, high: null, rankable: false };
    if (m.n < 2) return { n: m.n, mean: round(m.mean), low: null, high: null, rankable: false };
    const half = Z * Math.sqrt(Math.max(0, m.m2 / (m.n - 1))) / Math.sqrt(m.n);
    return { n: m.n, mean: round(m.mean), low: round(m.mean - half), high: round(m.mean + half), rankable: limit !== null && half <= limit + EPSILON };
  }

  /**
   * PLACEMENT {n, mean, low, high, dist, rankable} of final places 1..max (8 solo, 4 duos). A place outside that range
   * is not counted. Under minGames the distribution is hidden with the mean: a handful of places is as revealing as
   * the places themselves.
   */
  function placement(places, installs, max = 8) {
    if (!enough(installs)) return null;
    const valid = places.filter(p => Number.isSafeInteger(p) && p >= 1 && p <= max);
    if (valid.length < minGames || valid.length === 0) return { n: valid.length, mean: null, low: null, high: null, dist: null, rankable: false };
    const dist = Array.from({ length: max }, () => 0);
    for (const p of valid) dist[p - 1]++;
    const m = mean(valid, installs, 'place');
    return { n: m.n, mean: m.mean, low: m.low, high: m.high, dist, rankable: m.rankable };
  }

  /**
   * The totals of a slice, {games, installs, quality}, of a Group or of (games, installs): counts like any other
   * number, so both are null under minInstalls installations or when the nesting check hid the group; `quality` is
   * 'small_sample' then and under minGames games, else 'ok'.
   */
  function totals(games, installs) {
    if (games instanceof Group) return totals(games.games, games);
    if (!enough(installs)) return { games: null, installs: null, quality: 'small_sample' };
    return { games, installs: size(behind(installs)), quality: games >= minGames ? 'ok' : 'small_sample' };
  }

  /** Whether a number (RATE, MEAN or PLACEMENT, or null) may order rows. */
  const rankable = x => x?.rankable === true;

  /** 'ok' when every number is published with a value, else 'small_sample'. */
  const quality = (...numbers) => (numbers.every(x => x && (x.value ?? x.mean) !== null && (x.value ?? x.mean) !== undefined) ? 'ok' : 'small_sample');

  /** The cells of at least minInstalls installations and `floor` games (`cell.games`, when floor > 0), not hidden, as rows. */
  function collect(cells, makeRow, floor) {
    let suppressed = 0;
    const out = [];
    for (const cell of cells) {
      if (hidden.has(cell) || !enough(cell.installs) || (floor > 0 && !(cell.games >= floor))) { suppressed++; continue; }
      const row = makeRow(cell);
      if (row) out.push(row);
    }
    return { rows: out, suppressed };
  }

  /**
   * Rows of the cells with minInstalls installations or more (`cell.installs`, a Set, a Map or a count), each made by
   * `makeRow(cell)` (null leaves it out); the cells under the threshold, or hidden by the nesting check, are only
   * counted in `suppressed`.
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
   * The nesting check of one view over every window of the pass (rules: docs/analytics-records.md, "Nested groups").
   * `entries`: {window: {patch, window}, group}, each group the view may publish (a Group, or {coords, games, installs,
   * floor}); `nesting`: the view's row coordinates, 'split' or 'overlap'. Returns how many groups it hid; throws a
   * NestingError for a malformed or repeated group, or one found outside the group its coordinates say holds it.
   */
  function nest(entries, nesting = {}) {
    const splits = Object.keys(nesting).filter(dim => nesting[dim] === 'split').sort();
    // The published groups. A group's key is a number: its window and the index of each coordinate's value (0 when it
    // has none) in mixed radix, so the keys of the groups holding it are sums, not strings.
    const items = [];
    const windows = new Map();
    const values = new Map();
    for (const { window, group } of entries) {
      if (!group || typeof group !== 'object' || !group.coords || typeof group.coords !== 'object' || Array.isArray(group.coords)) throw broken('group');
      const { coords, games, installs, floor = 0 } = group;
      if (!Number.isSafeInteger(games) || games < 0 || !(installs instanceof Map || installs instanceof Set)) throw broken('group');
      const dims = Object.keys(coords).filter(dim => coords[dim] !== undefined).sort();
      if (!dims.every(dim => scalar(coords[dim]))) throw broken('group');
      if (hidden.has(group) || installs.size < minInstalls || !(games >= floor)) continue;
      const name = windowName(window.patch, window.window);
      if (!windows.has(name)) windows.set(name, windows.size);
      for (const dim of dims) {
        let known = values.get(dim);
        if (!known) values.set(dim, known = new Map());
        if (!known.has(coords[dim])) known.set(coords[dim], known.size + 1);
      }
      // How deep the group sits: a group holding another is wider in one coordinate at least, never narrower.
      let depth = (WINDOW_HOLDERS.get(window.window) ?? [window.window]).length;
      for (const dim of dims) depth += Object.hasOwn(BUCKETS, dim) ? (BUCKETS[dim].holders.get(coords[dim]) ?? [coords[dim]]).length : NESTING_KINDS.includes(nesting[dim]) ? 1 : 0;
      items.push({ key: 0, name, patch: window.patch, window: window.window, coords, dims, depth, group, games, installs, out: false, splits: [] });
    }
    const weights = new Map();
    let radix = windows.size;
    for (const dim of [...values.keys()].sort()) {
      weights.set(dim, radix);
      radix *= values.get(dim).size + 1;
      if (!Number.isSafeInteger(radix)) throw broken('size');
    }
    const indexOf = (dim, value) => (value === undefined ? 0 : values.get(dim).get(value));
    const byKey = new Map();
    for (const item of items) {
      item.key = windows.get(item.name);
      for (const dim of item.dims) item.key += indexOf(dim, item.coords[dim]) * weights.get(dim);
      if (byKey.has(item.key)) throw broken('repeated');
      byKey.set(item.key, item);
    }
    items.sort((a, b) => a.depth - b.depth);
    /** The key of `item` with `dim` set to `value` (undefined: without it); undefined when no group has that value. */
    const keyWith = (item, dim, value) => {
      const index = indexOf(dim, value);
      return index === undefined ? undefined : item.key + (index - indexOf(dim, item.coords[dim])) * weights.get(dim);
    };

    let count = 0;
    const hide = item => { item.out = true; hidden.add(item.group); count++; };

    // Pairs, widest first, so a holder's fate is settled before the groups inside it; a pair's difference never
    // changes, so each pair is checked once. The holders are the product of the wider windows and values.
    const splitParents = new Map(splits.map(dim => [dim, new Map()]));
    for (const item of items) {
      const own = windows.get(item.name);
      let keys = [item.key];
      for (const w of (WINDOW_HOLDERS.get(item.window) ?? []).slice(1)) {
        const wider = windows.get(windowName(item.patch, w));
        if (wider !== undefined) keys.push(item.key + wider - own);
      }
      for (const dim of item.dims) {
        const holders = Object.hasOwn(BUCKETS, dim) ? (BUCKETS[dim].holders.get(item.coords[dim]) ?? []).slice(1)
          : NESTING_KINDS.includes(nesting[dim]) ? [undefined] : [];
        const offsets = [];
        for (const value of holders) {
          const key = keyWith(item, dim, value);
          if (key !== undefined) offsets.push(key - item.key);
        }
        if (offsets.length > 0) keys = keys.concat(...offsets.map(o => keys.map(k => k + o)));
        if (nesting[dim] === 'split') {
          const parent = keyWith(item, dim, undefined);
          const list = splitParents.get(dim).get(parent);
          if (list) list.push(item); else splitParents.get(dim).set(parent, [item]);
        }
      }
      for (let i = 1; i < keys.length; i++) {
        const holder = byKey.get(keys[i]);
        if (!holder || holder.out) continue;
        if (holder.games < item.games || holder.installs.size < item.installs.size) throw broken('outside');
        if (!restPasses(holder, [item])) { hide(item); break; }
      }
    }

    // Rests: each way a group splits (its bucket's parts, the groups one split coordinate below it), checked again
    // whenever one of its parts is hidden. Overlapping rows add up past their slice and have none.
    const queue = [];
    const add = (whole, parts) => {
      if (parts.length === 0) return;
      const split = { whole, parts };
      queue.push(split);
      for (const part of parts) part.splits.push(split);
    };
    for (const item of items) {
      for (const dim of item.dims) {
        const parts = Object.hasOwn(BUCKETS, dim) ? BUCKETS[dim].parts[item.coords[dim]] : undefined;
        if (parts) add(item, parts.map(v => byKey.get(keyWith(item, dim, v))).filter(Boolean));
      }
      for (const dim of splits) add(item, splitParents.get(dim).get(item.key) ?? []);
    }
    const smaller = (a, b) => a.games - b.games || a.installs.size - b.installs.size || a.key - b.key;
    for (let i = 0; i < queue.length; i++) {
      const split = queue[i];
      if (split.whole.out) continue;
      for (let shown = split.parts.filter(p => !p.out); shown.length > 0 && !restPasses(split.whole, shown); shown = split.parts.filter(p => !p.out)) {
        const least = shown.reduce((a, b) => (smaller(a, b) <= 0 ? a : b));
        hide(least);
        for (const other of least.splits) if (other !== split) queue.push(other);
      }
    }
    return count;
  }

  return Object.freeze({ minInstalls, minGames, minDeckGames, enough, shown, rate, mean, placement, totals, rankable, quality, rows, deckRows,
    rankFirst, nest, Moments, Group });
}

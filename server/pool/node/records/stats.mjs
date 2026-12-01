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
import { wilson } from '../analytics.mjs';
import { COIN, COVERS, MMR, RANKS } from './buckets.mjs';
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

// Marks of the nesting check, kept on the objects themselves (a WeakSet of two million groups costs more than the
// check): which pass's check was given a group, which one hid it, and the group of a group's installs. Symbols, so
// JSON never meets them.
const SEEN = Symbol('seen');
const HIDDEN = Symbol('hidden');
const OWNER = Symbol('owner');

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
    this.installs[OWNER] = this;
  }

  add(iid, n = 1) {
    this.games += n;
    this.installs.set(iid, (this.installs.get(iid) ?? 0) + n);
    return this;
  }
}

/** The row kinds a view declares in `nesting`; rank, coin and mmr are the foundation's buckets and nest by COVERS. */
export const NESTING_KINDS = Object.freeze(['split', 'overlap']);
export const BUCKET_DIMS = Object.freeze(Object.keys(COVERS));
/** The first bucket of each: a group without the coordinate is not limited by it, so it is that bucket (review M2). */
const FIRST = Object.freeze({ rank: RANKS[0], coin: COIN[0], mmr: MMR[0] });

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

/** The numbers of one pass, bound to its thresholds (ctx.stats of a view); a threshold not given is THRESHOLDS'. */
export function createStats({ minInstalls = THRESHOLDS.minInstalls, minGames = THRESHOLDS.minGames, minDeckGames = THRESHOLDS.minDeckGames } = {}) {
  /** This pass, as the marks of its nesting check name it. */
  const pass = {};
  // Once the check has run, a number stands only on a group it was given (review m1): a group a view forgot to declare,
  // or one it rebuilt for `groups`, would be published unchecked.
  let armed = false;
  const groupOf = installs => (installs instanceof Group ? installs : installs instanceof Installs ? installs[OWNER] ?? undefined : undefined);
  /**
   * Installations behind a number: a Group's own (none once hidden), or a Set, a Map or a count; a group's `installs`
   * stand for the group. After the check anything but a group it was given is nesting_undeclared.
   */
  const behind = installs => {
    const group = groupOf(installs);
    if (group !== undefined && (!armed || group[SEEN] === pass)) return group[HIDDEN] === pass ? 0 : group.installs;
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
      for (const dim in coords) if (Object.hasOwn(coords, dim) && coords[dim] !== undefined && !scalar(coords[dim])) throw broken('group');
      // A map stands for one group (review m5): with two, a number on it would take whichever fate was set last.
      if (installs instanceof Installs) {
        if (installs[OWNER] !== group && installs[OWNER]?.[SEEN] === pass) throw broken('group');
        installs[OWNER] = group;
      }
      group[SEEN] = pass;
      if (group[HIDDEN] !== pass && installs.size >= minInstalls && games >= floor) eligible.push(window, group);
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
   * window and coordinates are hidden together. Returns {hidden, failed}: how many groups it hid and, by view key, the
   * NestingError of each view whose groups are malformed, repeated, share an installs map, or are not inside the group
   * their coordinates say holds them (such a view must not be published).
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
    // holder only when that holder is hidden, and the group becomes its stand-in (`inside`, review M3).
    const depths = [];
    for (const view of live()) for (const item of view.items) (depths[item.depth] ??= []).push(item);
    for (const level of depths) {
      for (const item of level ?? []) {
        if (item.out || item.view.failed) continue;
        try {
          climb(item, holder => {
            if (find(holder.ord) === find(item.ord) || restPasses(holder, [item])) return STOP;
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
          else if (parts.length - open.length === 1 && left === 0) victim = open.length > 0 ? least(open) : whole;
          else for (const part of parts) if (part.out && (victim = standIn(whole, open, part)) !== null) break;
        }
        if (victim === null) return;
        hide(victim);
      }
    };
    for (let i = 0; i < queue.length; i++) {
      const line = queue[i];
      line.queued = false;
      if (line.view.failed) continue;
      try { settle(line); } catch (e) { fail(line.view, e); }
    }
    return { hidden: count, failed };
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

  return Object.freeze({ minInstalls, minGames, minDeckGames, enough, shown, rate, mean, placement, totals, rankable, quality, rows, deckRows,
    rankFirst, nest, nestViews, Moments, Group });
}

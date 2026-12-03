// Battlegrounds tavern curves from game records (metric bg.curve.records of docs/analytics-metrics.md): per mode and MMR
// range, the turns of tiers 2, 3 and 4 as one curve ("2-5-7"), how often each is played among the games that reached
// tier 4 and how those games ended. One key, not rows per tier and turn: review M2 of C2 (the metric's section).
import { Group } from '../stats.mjs';
import { answerOf, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-curves';
export const metric = 'bg.curve.records';
export const rules = 'bg-rec-curve-2';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;
// The games that reached tier 4 carry tier2, tier3 and tier4 as bg-tierups' row 4 does; the curves split them. The
// games that went on to tier 5, 6 or 7 are bg-tierups' rows 5-7 under the same coordinates (one fate): the view reads
// which of them the check left (review M1 of bg-rec-curve-2).
export const nesting = { tier2: 'overlap', tier3: 'overlap', tier4: 'overlap', tier5: 'overlap', tier6: 'overlap', tier7: 'overlap', curve: 'split' };

/** A whole list of tier-ups goes 2, 3, ... up to 7, one step a tier. */
const CHAIN = Object.freeze([2, 3, 4, 5, 6, 7]);
/** The turn of tiers 2, 3 and 4 from which a curve says "on this turn or later" (`4+`): rare late turns share a curve. */
const LATE = Object.freeze([4, 7, 9]);
/** The highest tier reached by a game in a curve: 4 to 7, the columns of the table bg-tierups' rows publish. */
const LEVELS = 4;

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, curves: Object.freeze([]) });

/**
 * The turns of a whole tier-up list (tier 2, 3, ... in a row), tier 2 first; empty for any other list, an empty one and
 * none: the rule of bg-tierups (a list after a reconnect lists only what followed it, a skipped tier says nothing sure).
 */
function turnsOf(list) {
  if (!Array.isArray(list)) return [];
  const turns = [];
  for (const step of list) {
    if (!Array.isArray(step) || step[1] !== CHAIN[turns.length] || !Number.isSafeInteger(step[0]) || step[0] < 0) return [];
    turns.push(step[0]);
  }
  return turns;
}

/** The curve of the turns of tiers 2, 3 and 4: "2-5-7", a turn at or past its LATE value written "4+". */
export const curveOf = turns => turns.slice(0, 3).map((turn, i) => (turn >= LATE[i] ? `${LATE[i]}+` : String(turn))).join('-');

/** One cell per level (highest tier 4 to 7): its games and their count per installation. */
const levels = () => Array.from({ length: LEVELS }, () => ({ games: 0, installs: new Map() }));

/** The coordinates of bg-tierups' row of `tier` in a slice: the slice's, and tier2 … tier<tier>. */
function rowCoords(coords, tier) {
  const at = { ...coords };
  for (const t of CHAIN.slice(0, tier - 1)) at[`tier${t}`] = true;
  return at;
}

function addTo(cell, iid) {
  cell.games++;
  cell.installs.set(iid, (cell.installs.get(iid) ?? 0) + 1);
}

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const turns = turnsOf(rec.body.bg.tierups);
  const reachedFour = turns.length >= 3;
  const curve = reachedFour ? curveOf(turns) : null;
  const level = turns.length - 3;
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group(coords), { reached: null, curves: new Map(), rows: new Map(), shown: [] }))) {
    slice.add(rec.iid);
    if (!reachedFour) continue;
    slice.reached ??= Object.assign(new Group(rowCoords(slice.coords, 4)), { levels: levels() });
    slice.reached.add(rec.iid);
    addTo(slice.reached.levels[level], rec.iid);
    for (let l = 1; l <= level; l++) {
      let row = slice.rows.get(l);
      if (!row) slice.rows.set(l, row = new Group(rowCoords(slice.coords, 4 + l)));
      row.add(rec.iid);
    }
    let r = slice.curves.get(curve);
    if (!r) slice.curves.set(curve, r = Object.assign(new Group({ ...slice.reached.coords, curve }), { curve, places: [], top: 0, first: 0, levels: levels() }));
    r.add(rec.iid);
    addTo(r.levels[level], rec.iid);
    r.places.push(game.place);
    if (game.top) r.top++;
    if (game.first) r.first++;
  }
}

/** Whether cells' games may be published together: none, or minGames from minInstalls installations. */
function passes(cells, { minInstalls, minGames }) {
  let games = 0;
  const installs = new Set();
  for (const cell of cells) {
    games += cell.games;
    for (const iid of cell.installs.keys()) installs.add(iid);
  }
  return games === 0 || (games >= minGames && installs.size >= minInstalls);
}

/** One cell of the games of `cells`, `sign` -1 taking those of the rest away from the first. */
function sumOf(cells, sign = 1) {
  const installs = new Map(cells[0].installs);
  let games = cells[0].games;
  for (const cell of cells.slice(1)) {
    games += sign * cell.games;
    for (const [iid, n] of cell.installs) {
      const left = (installs.get(iid) ?? 0) + sign * n;
      if (left > 0) installs.set(iid, left); else installs.delete(iid);
    }
  }
  return { games, installs };
}

/**
 * The levels l (1 to 3) whose row of bg-tierups (tier 4 + l) its check will likely leave, before it has run: a row of
 * minInstalls installations whose games less those of the row kept above it pass the thresholds, or the check hides it
 * and the next row is held against the one above. `finish` reads the rows the check did leave.
 */
function likelyRows(levels, thresholds) {
  const rows = [];
  for (let l = 1; l < LEVELS; l++) {
    const own = new Set(levels.slice(l).flatMap(cell => [...cell.installs.keys()]));
    if (own.size >= thresholds.minInstalls && passes(levels.slice(rows.at(-1) ?? 0, l), thresholds)) rows.push(l);
  }
  return rows;
}

/**
 * The columns a reader can tell apart, as lists of levels: a level begins one when bg-tierups publishes its row (`rows`,
 * levels 1 to 3), else it is one column with the level below it.
 */
function columnsOf(rows) {
  const columns = [[0]];
  for (let l = 1; l < LEVELS; l++) {
    if (rows.includes(l)) columns.push([l]); else columns.at(-1).push(l);
  }
  return columns;
}

/**
 * A set of cells, as [row, column] pairs, that the rows' and columns' published games give and that fails the
 * thresholds, or null: the cells where a_row + b_column = 1, that sum 0 or 1 on every cell with games, b in 0..3 (why
 * that suffices, and why whole columns are left to bg-tierups: the metric's section, "The tier rows across the curves").
 * Given b, a row with two choices has one that takes none of its cells, so the smallest sets are the forced rows
 * together, or else each other row alone.
 */
function leakOf(rows, thresholds) {
  const cols = rows[0].cells.map((_, j) => j).filter(j => rows.some(r => r.cells[j].games > 0));
  const b = new Array(rows[0].cells.length).fill(0);
  for (let code = 0; code < 4 ** cols.length; code++) {
    for (let i = 0, c = code; i < cols.length; i++, c >>= 2) b[cols[i]] = c & 3;
    const forced = [];
    const single = [];
    let feasible = true;
    for (const row of rows) {
      const own = cols.filter(j => row.cells[j].games > 0);
      if (own.length === 0) continue;
      const takes = [];
      for (const a of new Set(own.flatMap(j => [-b[j], 1 - b[j]]))) {
        if (own.every(j => a + b[j] === 0 || a + b[j] === 1)) takes.push(own.filter(j => a + b[j] === 1).map(j => [row, j]));
      }
      if (takes.length === 0) { feasible = false; break; }
      if (takes.every(t => t.length > 0)) forced.push(...takes[0]);
      else for (const t of takes) if (t.length > 0) single.push(t);
    }
    if (!feasible) continue;
    for (const set of forced.length > 0 ? [forced] : single) {
      if (passes(set.map(([row, j]) => row.cells[j]), thresholds)) continue;
      const whole = j => rows.every(r => r.cells[j].games === 0 || set.some(([row, k]) => row === r && k === j));
      const part = set.filter(([, j]) => !whole(j));
      if (part.length > 0) return part;
    }
  }
  return null;
}

/** The smallest curve by games, then installations, then name. */
const smallest = list => list.reduce((x, y) => ((x.games - y.games || x.installs.size - y.installs.size || (x.curve < y.curve ? -1 : 1)) <= 0 ? x : y));

/**
 * The curves of minInstalls installations of `curves`, less curves until `leakOf` finds no failing set, the columns
 * those of bg-tierups' published `rows` (levels 1 to 3; by default the likely ones). A failing set loses its smallest
 * curve to the rest; a set of the rest alone, the smallest curve with games in its columns. Hiding a curve later only
 * takes generators away, so what passed stays safe.
 */
export function auditCurves(reached, curves, thresholds, rows = likelyRows(reached.levels, thresholds)) {
  const columns = columnsOf(rows);
  const merged = levels => columns.map(col => sumOf(col.map(l => levels[l])));
  const all = merged(reached.levels);
  const open = curves.filter(c => c.installs.size >= thresholds.minInstalls).map(curve => ({ curve, cells: merged(curve.levels) }));
  for (;;) {
    const rest = all.map((cell, j) => sumOf([cell, ...open.map(o => o.cells[j])], -1));
    const set = leakOf([...open, { curve: null, cells: rest }], thresholds);
    if (set === null) return open.map(o => o.curve);
    const mine = set.filter(([row]) => row.curve !== null).map(([row]) => row);
    const near = mine.length > 0 ? mine : open.filter(o => set.some(([, j]) => o.cells[j].games > 0));
    const victim = smallest(near.map(o => o.curve));
    open.splice(open.findIndex(o => o.curve === victim), 1);
  }
}

export function groups(acc, ctx) {
  return [...acc.values()].flatMap(slice => {
    if (slice.reached === null) return [slice];
    slice.shown = auditCurves(slice.reached, [...slice.curves.values()], ctx.stats);
    return [slice, slice.reached, ...slice.rows.values(), ...slice.shown];
  });
}

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const last = lastPlace(slice.coords.mode);
    // The check hid the games that reached tier 4 (bg-tierups' row 4, one fate): the curves and the rows of tiers 5-7
    // would add up to them again, so the slice lists none. Else the table again, its columns the rows 5-7 the check
    // left, whatever hid the others (review M1 of bg-rec-curve-2). Fewer published groups never leak.
    const curves = slice.reached !== null && stats.shown(slice.reached)
      ? auditCurves(slice.reached, slice.shown.filter(c => stats.enough(c)), stats,
        [...slice.rows].filter(([, row]) => stats.enough(row)).map(([l]) => l))
      : [];
    const { rows, suppressed } = stats.rows(curves, r => {
      // A share of a group's games in a wider group's: the published counts of both (A6 round 4, "Noise").
      const share = stats.rate(r, slice.reached, slice.reached);
      const placement = stats.placement(r.places, r, last);
      // Two counts of the curve's games, each under a name of its own ("Noise"); the first places are dist[0]'s count.
      const top = stats.rate(r.top, r.games, r, { num: 'top' });
      const first = stats.rate(r.first, r.games, r, { num: 'place1' });
      return { curve: r.curve, games: stats.count(r), installs: stats.installs(r), share, placement, top, first,
        quality: stats.quality(share, placement, top, first) };
    });
    rows.sort((x, y) => y.games - x.games || (x.curve < y.curve ? -1 : x.curve > y.curve ? 1 : 0));
    return { suppressed: suppressed + slice.curves.size - curves.length, curves: rows };
  });
}

export const slice = answerOf(HIDDEN);

// Arena classes by finished runs (metric arena.class.runs, rules arena-run-1; contract K5, package E1 of
// TASK-2026-11-26-pro-collection; docs/analytics-metrics.md). The unit is one arena_run record: one finished run of one
// installation. A slice is one Arena kind (Arena and Underground are never mixed), a row one class: its runs, their
// share of the kind's runs, the share with 7 wins or more, the win rate of their games and the mean wins. Rows are
// ordered by mean wins where that is rankable, the rest below them by runs. A run has one class, so the classes split
// their slice and the rest of a slice after its published classes passes the thresholds too (the nesting check).
import { oneOf } from '../buckets.mjs';
import { Group, Moments } from '../stats.mjs';

export const key = 'arena-classes';
export const metric = 'arena.class.runs';
export const rules = 'arena-run-1';
export const line = 'arena';
// Every mode of the line, Arena games too, which `add` never counts: a forget withdraws the views that took an
// installation's records (A6 round 8), and this way the withdrawal does not tell whether it sent games or runs.
export const modes = ['arena', 'arena_run'];

const KINDS = Object.freeze(['arena', 'underground']);
export const query = { kind: oneOf(KINDS, 'arena') };
export const nesting = { cls: 'split' };

/** A run with this many wins or more counts in `seven`. */
const SEVEN = 7;
const CLASS = /^[A-Z]{4,14}$/;
const score = x => Number.isSafeInteger(x) && x >= 0 && x <= 12;

/** A slice under the installation threshold, or one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ runs: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

/** By kind: the kind's runs (a Group) with its classes, each a Group with the counts of its runs. */
export const start = () => new Map();

export function add(acc, rec) {
  const run = rec.body.run;
  // validateEvent stored only finished runs of this shape; anything else, such as an Arena game, is not counted.
  if (!run || !KINDS.includes(run.kind) || typeof run.cls !== 'string' || !CLASS.test(run.cls) || !score(run.wins) || !score(run.losses)) return;
  let slice = acc.get(run.kind);
  if (!slice) acc.set(run.kind, slice = Object.assign(new Group({ kind: run.kind }), { classes: new Map() }));
  slice.add(rec.iid);
  let cell = slice.classes.get(run.cls);
  if (!cell) {
    slice.classes.set(run.cls, cell = Object.assign(new Group({ kind: run.kind, cls: run.cls }),
      { cls: run.cls, seven: 0, wins: 0, losses: 0, moments: new Moments() }));
  }
  cell.add(rec.iid);
  if (run.wins >= SEVEN) cell.seven++;
  cell.wins += run.wins;
  cell.losses += run.losses;
  cell.moments.add(run.wins);
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...slice.classes.values()]);

const byName = (a, b) => (a.cls < b.cls ? -1 : a.cls > b.cls ? 1 : 0);

export function finish(acc, ctx) {
  const { stats } = ctx;
  // Rankable rows by mean wins, the others by runs; then by class, so the order never depends on the records' order.
  const order = (a, b) => (stats.rankable(a.wins) && stats.rankable(b.wins) ? b.wins.mean - a.wins.mean : 0) || b.runs - a.runs || byName(a, b);
  const body = {};
  for (const [kind, slice] of acc) {
    const totals = stats.totals(slice);
    if (totals.games === null) continue;
    const { rows, suppressed } = stats.rows(slice.classes.values(), cell => {
      // Each number counts the installations of its own denominator: the kind's runs for the share, the class's runs
      // (or their games, for the win rate) for the rest. The class's runs, in `runs` and in its share of the kind, are
      // its own published count (A6 round 4: count(cell), rate(cell, slice, slice)). The class publishes two counts as
      // a share's numerator, so each has a name of its own (A6 round 5: one name, one count of a group).
      const share = stats.rate(cell, slice, slice);
      const seven = stats.rate(cell.seven, cell.games, cell, { num: 'seven' });
      const winrate = stats.rate(cell.wins, cell.wins + cell.losses, cell, { num: 'wins' });
      const wins = stats.mean(cell.moments, cell, 'wins');
      return { cls: cell.cls, runs: stats.count(cell), installs: stats.installs(cell), share, seven, winrate, wins,
        quality: stats.quality(share, seven, winrate, wins) };
    });
    body[kind] = { runs: totals.games, installs: totals.installs, quality: totals.quality, suppressed,
      rows: stats.rankFirst(rows, r => stats.rankable(r.wins), order) };
  }
  return body;
}

export const slice = (body, params) => body[params.kind] ?? HIDDEN;

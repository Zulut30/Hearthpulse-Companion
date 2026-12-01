// What the four Battlegrounds views over game records share (TASK-2026-11-26-pro-collection D1, contract K5): the
// query, which records count with which place, the slices of a record, the body of a window and the order by place.
// Not a view: the loader reads views/ only.
import { oneOf, param } from './buckets.mjs';

/** The query of every Battlegrounds view: `mode` solo (the default) or duos, and an MMR range (default all). */
export const query = Object.freeze({ mode: oneOf(['solo', 'duos'], 'solo'), mmr: param.mmr });

const MODES = Object.freeze({ bg: 'solo', duos: 'duos' });
const LAST = Object.freeze({ solo: 8, duos: 4 });

/** The last place of a mode, the places a PLACEMENT counts: eight players solo, four teams in Duos. */
export const lastPlace = mode => LAST[mode];

/**
 * A record as the Battlegrounds views count it: {mode, place, top, first}, top being the top half (top 4 solo, top 2
 * in Duos); null for a record no view counts. A Duos place is the team's, 1 to 4: a Duos record placed 5 or worse counts
 * nowhere, not even in a slice's games.
 */
export function gameOf(rec) {
  const mode = MODES[rec.mode];
  const place = rec.body.bg?.placement;
  if (!mode || !Number.isSafeInteger(place) || place < 1 || place > LAST[mode]) return null;
  return { mode, place, top: place <= LAST[mode] / 2, first: place === 1 };
}

const sliceKey = (mode, mmr) => `${mode}|${mmr}`;

/**
 * The slices of a window (`acc`, a Map) a record of `mode` falls into, one per MMR range holding it (`all`, and its
 * range when it has a rating), each made by `make({mode, mmr})` the first time.
 */
export function slicesOf(acc, rec, mode, make) {
  return rec.mmr.map(mmr => {
    const key = sliceKey(mode, mmr);
    let slice = acc.get(key);
    if (!slice) acc.set(key, slice = make({ mode, mmr }));
    return slice;
  });
}

/**
 * The body of a window: each slice whose totals are published, as its totals and `publish(slice)`, by slice key. A
 * slice whose totals are hidden publishes nothing else either: it is left out, and `answerOf` gives it as a slice nobody
 * played.
 */
export function finishSlices(acc, ctx, publish) {
  const body = {};
  for (const [key, slice] of acc) {
    const totals = ctx.stats.totals(slice);
    if (totals.games !== null) body[key] = { ...totals, ...publish(slice) };
  }
  return body;
}

/** A view's `slice`: the published slice of the query's mode and MMR range, or `hidden` for one that publishes nothing. */
export const answerOf = hidden => (body, params) => body[sliceKey(params.mode, params.mmr)] ?? hidden;

/** Rows by `placement` (lower first) where it is rankable, the rest below them by `size` (more first), then by `id`. */
export function byPlacement(stats, rows, size, id) {
  const ranked = r => stats.rankable(r.placement);
  return stats.rankFirst(rows, ranked, (a, b) => (ranked(a) && ranked(b) ? a.placement.mean - b.placement.mean : 0)
    || size(b) - size(a) || (id(a) < id(b) ? -1 : id(a) > id(b) ? 1 : 0));
}

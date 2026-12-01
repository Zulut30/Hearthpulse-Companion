// Battlegrounds tavern tier-ups from game records (metric bg.tierup.records of docs/analytics-metrics.md, contract K5):
// per mode and MMR range, the first turn (a round; 0 before the first shop) each tavern tier is reached and the place
// of the games that reached it. The rows are the tiers in order; a tier under the thresholds is just absent.
import { Group, Moments } from '../stats.mjs';
import { answerOf, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-tierups';
export const metric = 'bg.tierup.records';
export const rules = 'bg-rec-tierup-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;

const TIERS = Object.freeze([2, 3, 4, 5, 6, 7]);
// The slice is every record of the mode and MMR range, as in the other three views; row 2 is inside it and row t inside
// row t - 1 (the two would tell the places between them). No ordered coordinate in the foundation: row t carries tier2
// ... tier<t>, each `overlap`, so it is checked against every row below it.
export const nesting = Object.fromEntries(TIERS.map(tier => [`tier${tier}`, 'overlap']));

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', rows: Object.freeze([]) });

/** The coordinates of tier t's row in a slice: the slice's, and tier2 … tier<t>. */
function rowCoords(coords, tier) {
  const at = { ...coords };
  for (let t = TIERS[0]; t <= tier; t++) at[`tier${t}`] = true;
  return at;
}

/**
 * The turns of a whole tier-up list (tier 2, 3, ... in a row), tier 2 first; empty for any other list (QA Q1: after a
 * reconnect a game lists only what followed it, [[10, 5]]), for an empty one (never left tier 1) and without one.
 */
function turnsOf(list) {
  if (!Array.isArray(list)) return [];
  const turns = [];
  for (const step of list) {
    if (!Array.isArray(step) || step[1] !== TIERS[turns.length] || !Number.isSafeInteger(step[0]) || step[0] < 0) return [];
    turns.push(step[0]);
  }
  return turns;
}

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const turns = turnsOf(rec.body.bg.tierups);
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group(coords), { tiers: new Map() }))) {
    slice.add(rec.iid);
    turns.forEach((turn, i) => {
      const tier = TIERS[i];
      let r = slice.tiers.get(tier);
      if (!r) slice.tiers.set(tier, r = Object.assign(new Group(rowCoords(slice.coords, tier)), { tier, turns: new Moments(), places: new Moments() }));
      r.add(rec.iid);
      r.turns.add(turn);
      r.places.add(game.place);
    });
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...slice.tiers.values()]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => ({
    rows: stats.rows([...slice.tiers.values()].sort((a, b) => a.tier - b.tier), r => {
      const turn = stats.mean(r.turns, r);
      // A mean of places 1..last, and its interval, stay in that range (QA Q11 of A6).
      const placement = stats.mean(r.places, r, 'place', { within: [1, lastPlace(slice.coords.mode)] });
      return { tier: r.tier, games: stats.count(r), installs: stats.installs(r), turn, placement, quality: stats.quality(turn, placement) };
    }).rows,
  }));
}

export const slice = answerOf(HIDDEN);

// Battlegrounds tavern curves from game records (metric bg.curve.records of docs/analytics-metrics.md, task
// TASK-2026-12-02-bg-overlay-redesign contract K4): per mode and MMR range, on which turn the tavern reached each tier
// ("tier 3 on turn 3") and which turns of tiers 2, 3 and 4 the games took together (the curve "2-3-5"), with the share
// of the games that reached the tier and the place of each.
import { Group } from '../stats.mjs';
import { answerOf, byPlacement, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-curves';
export const metric = 'bg.curve.records';
export const rules = 'bg-rec-curve-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;

/** The tiers of the rows; a whole list may go on to tier 7 (CHAIN), which has no row. */
const TIERS = Object.freeze([2, 3, 4, 5, 6]);
const CHAIN = Object.freeze([2, 3, 4, 5, 6, 7]);
/** The curve is the turns of tiers 2 up to this one. */
const CURVE_TIER = 4;

// The slice is every record of the mode and MMR range, as in the other Battlegrounds views. The games that reached tier
// t carry tier2 … tier<t> as bg-tierups' rows do (the same records under the same coordinates: one fate); the turn it
// was reached on (`at<t>`) splits them, and a curve, with the turn of tier 4 it ends on, splits that turn's games.
export const nesting = Object.fromEntries([
  ...TIERS.map(t => [`tier${t}`, 'overlap']),
  ...TIERS.map(t => [`at${t}`, 'split']),
  ['curve', 'split'],
]);

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, tiers: Object.freeze([]), curves: Object.freeze([]) });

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

/** The coordinates of the games that reached tier t in a slice: the slice's, and tier2 … tier<t>. */
function tierCoords(coords, tier) {
  const at = { ...coords };
  for (let t = TIERS[0]; t <= tier; t++) at[`tier${t}`] = true;
  return at;
}

/** A Group with the places of its games. */
const placed = (coords, fields) => Object.assign(new Group(coords), fields, { places: [] });

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const turns = turnsOf(rec.body.bg.tierups);
  const curve = turns.length >= CURVE_TIER - 1 ? turns.slice(0, CURVE_TIER - 1).join('-') : null;
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group(coords), { reached: new Map() }))) {
    slice.add(rec.iid);
    turns.forEach((turn, i) => {
      const tier = CHAIN[i];
      if (!TIERS.includes(tier)) return;
      let reached = slice.reached.get(tier);
      if (!reached) slice.reached.set(tier, reached = Object.assign(new Group(tierCoords(slice.coords, tier)), { tier, on: new Map(), curves: new Map() }));
      reached.add(rec.iid);
      let row = reached.on.get(turn);
      if (!row) reached.on.set(turn, row = placed({ ...reached.coords, [`at${tier}`]: turn }, { tier, turn }));
      row.add(rec.iid);
      row.places.push(game.place);
      if (tier !== CURVE_TIER) return;
      let c = reached.curves.get(curve);
      if (!c) reached.curves.set(curve, c = placed({ ...row.coords, curve }, { curve }));
      c.add(rec.iid);
      c.places.push(game.place);
    });
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...[...slice.reached.values()]
  .flatMap(reached => [reached, ...reached.on.values(), ...reached.curves.values()])]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const last = lastPlace(slice.coords.mode);
    const reached = [...slice.reached.values()].sort((a, b) => a.tier - b.tier);
    // A share of a group's games in a wider group's: the published counts of both (A6 round 4, "Noise").
    const row = (r, of) => {
      const share = stats.rate(r, of, of);
      const placement = stats.placement(r.places, r, last);
      return { games: stats.count(r), installs: stats.installs(r), share, placement, quality: stats.quality(share, placement) };
    };
    const tiers = stats.rows(reached.flatMap(t => [...t.on.values()].sort((a, b) => a.turn - b.turn)),
      r => ({ tier: r.tier, turn: r.turn, ...row(r, slice.reached.get(r.tier)) }));
    const fourth = slice.reached.get(CURVE_TIER);
    const curves = stats.rows(fourth ? fourth.curves.values() : [], r => ({ curve: r.curve, ...row(r, fourth) }));
    return {
      suppressed: tiers.suppressed + curves.suppressed,
      tiers: tiers.rows,
      curves: byPlacement(stats, curves.rows, c => c.games, c => c.curve),
    };
  });
}

export const slice = answerOf(HIDDEN);

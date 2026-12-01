// Battlegrounds tavern tier-ups from game records (metric bg.tierup.records of docs/analytics-metrics.md, contract K5):
// per mode and MMR range, the first turn (a round; 0 before the first shop) each tavern tier is reached and the place
// of the games that reached it. The rows are the tiers in order; a tier under the thresholds is just absent.
import { Group, Moments } from '../stats.mjs';
import { answerOf, finishSlices, gameOf, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-tierups';
export const metric = 'bg.tierup.records';
export const rules = 'bg-rec-tierup-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;

const TIERS = Object.freeze([2, 3, 4, 5, 6, 7]);
// Row t is inside row t - 1, and the two would tell the mean place of the games between them. The foundation knows no
// ordered coordinate: row t carries tier2 ... tier<t>, each `overlap`, so it is checked against every row below it.
export const nesting = Object.fromEntries(TIERS.map(tier => [`tier${tier}`, 'overlap']));

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', rows: Object.freeze([]) });

/** The coordinates of tier t's row in a slice: the slice's, and tier2 … tier<t>. */
function rowCoords(coords, tier) {
  const at = { ...coords };
  for (let t = TIERS[0]; t <= tier; t++) at[`tier${t}`] = true;
  return at;
}

/**
 * Of a record's tier-up list: the first turn the tavern was at tier 2, 3, ... or higher, up to the highest it reached (a
 * tavern goes up one tier at a time, so that is the tier's own turn); empty when it never left tier 1.
 */
function firstTurns(list) {
  if (!Array.isArray(list)) return [];
  const steps = list.filter(s => Array.isArray(s) && Number.isSafeInteger(s[0]) && s[0] >= 0 && TIERS.includes(s[1]));
  const top = Math.max(1, ...steps.map(s => s[1]));
  const turns = [];
  for (let tier = TIERS[0]; tier <= top; tier++) turns.push(Math.min(...steps.filter(s => s[1] >= tier).map(s => s[0])));
  return turns;
}

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const turns = firstTurns(rec.body.bg?.tierups);
  if (turns.length === 0) return;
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
      const placement = stats.mean(r.places, r, 'place');
      return { tier: r.tier, games: r.games, installs: r.installs.size, turn, placement, quality: stats.quality(turn, placement) };
    }).rows,
  }));
}

export const slice = answerOf(HIDDEN);

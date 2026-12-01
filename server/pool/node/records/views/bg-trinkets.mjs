// Battlegrounds trinkets from game records (metric bg.trinket.records of docs/analytics-metrics.md, contract K5): per
// mode and MMR range, the share of a trinket's offers that picked it and how the games that picked it ended.
import { Group } from '../stats.mjs';
import { answerOf, byPlacement, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-trinkets';
export const metric = 'bg.trinket.records';
export const rules = 'bg-rec-trinket-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;
// Every group is inside the slice, every record of the mode and MMR range in all four views (review M1). Rows and picks
// overlap. Picks are not inside the row: offered and not picked is the share's own complement, a count without a place.
export const nesting = { trinket: 'overlap', pick: 'overlap' };

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

const list = x => (Array.isArray(x) ? x : []);

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const trinkets = rec.body.bg.trinkets ?? {};
  const picks = new Set(list(trinkets.p));
  // The list of offers holds the picks; a pick it lost to its cap of 12 comes back, so a share never passes 1.
  const offers = new Set([...list(trinkets.o), ...picks]);
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group(coords), { trinkets: new Map() }))) {
    slice.add(rec.iid);
    for (const trinket of offers) {
      let r = slice.trinkets.get(trinket);
      if (!r) {
        slice.trinkets.set(trinket, r = Object.assign(new Group({ ...slice.coords, trinket }), {
          trinket, picks: new Group({ ...slice.coords, pick: trinket }), places: [], top: 0,
        }));
      }
      r.add(rec.iid);
      if (!picks.has(trinket)) continue;
      r.picks.add(rec.iid);
      r.places.push(game.place);
      if (game.top) r.top++;
    }
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...[...slice.trinkets.values()].flatMap(r => [r, r.picks])]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const { rows, suppressed } = stats.rows(slice.trinkets.values(), r => {
      // The picks' share of the trinket's games: the published counts of both groups (A6 round 4, "Noise").
      const pick = stats.rate(r.picks, r, r);
      const placement = stats.placement(r.places, r.picks, lastPlace(slice.coords.mode));
      const top = stats.rate(r.top, r.picks.games, r.picks);
      return { trinket: r.trinket, offered: stats.count(r), pick, placement, top, quality: stats.quality(pick, placement, top) };
    });
    return { suppressed, rows: byPlacement(stats, rows, r => r.offered, r => r.trinket) };
  });
}

export const slice = answerOf(HIDDEN);

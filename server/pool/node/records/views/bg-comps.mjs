// Battlegrounds final comps from game records (metric bg.comp.records of docs/analytics-metrics.md, contract K5): per
// mode and MMR range, the share of games that ended with each main tribe (`bg.comp`) and how they ended.
import { Group } from '../stats.mjs';
import { answerOf, byPlacement, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-comps';
export const metric = 'bg.comp.records';
export const rules = 'bg-rec-comp-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;
// The slice is every record of the mode and MMR range, as in the other three views (review M1); the records with a comp
// (`has: 'comp'`, the share's denominator) are a group inside it, and the comps split that group.
export const nesting = { has: 'split', comp: 'split' };

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const comp = rec.body.bg.comp;
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group(coords), { withComp: new Group({ ...coords, has: 'comp' }), comps: new Map() }))) {
    slice.add(rec.iid);
    if (typeof comp !== 'string') continue;
    slice.withComp.add(rec.iid);
    let r = slice.comps.get(comp);
    if (!r) slice.comps.set(comp, r = Object.assign(new Group({ ...slice.withComp.coords, comp }), { comp, places: [], top: 0, first: 0 }));
    r.add(rec.iid);
    r.places.push(game.place);
    if (game.top) r.top++;
    if (game.first) r.first++;
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, slice.withComp, ...slice.comps.values()]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const { rows, suppressed } = stats.rows(slice.comps.values(), r => {
      // A share of a group's games in a wider group's: the published counts of both (A6 round 4, "Noise").
      const share = stats.rate(r, slice.withComp, slice.withComp);
      const placement = stats.placement(r.places, r, lastPlace(slice.coords.mode));
      // Two counts of the comp's games, each under a name of its own ("Noise"); the first places are dist[0]'s count.
      const top = stats.rate(r.top, r.games, r, { num: 'top' });
      const first = stats.rate(r.first, r.games, r, { num: 'place1' });
      return { comp: r.comp, games: stats.count(r), installs: stats.installs(r), share, placement, top, first, quality: stats.quality(share, placement, top, first) };
    });
    return { suppressed, rows: byPlacement(stats, rows, r => r.games, r => r.comp) };
  });
}

export const slice = answerOf(HIDDEN);

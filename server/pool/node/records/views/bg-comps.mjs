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
// A record has one comp: the rows split the slice, and its rest after the published rows passes the thresholds too.
export const nesting = { comp: 'split' };

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  const comp = game && rec.body.bg.comp;
  if (typeof comp !== 'string') return;
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group(coords), { comps: new Map() }))) {
    slice.add(rec.iid);
    let r = slice.comps.get(comp);
    if (!r) slice.comps.set(comp, r = Object.assign(new Group({ ...slice.coords, comp }), { comp, places: [], top: 0, first: 0 }));
    r.add(rec.iid);
    r.places.push(game.place);
    if (game.top) r.top++;
    if (game.first) r.first++;
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...slice.comps.values()]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const { rows, suppressed } = stats.rows(slice.comps.values(), r => {
      const share = stats.rate(r.games, slice.games, slice);
      const placement = stats.placement(r.places, r, lastPlace(slice.coords.mode));
      const top = stats.rate(r.top, r.games, r);
      const first = stats.rate(r.first, r.games, r);
      return { comp: r.comp, games: r.games, installs: r.installs.size, share, placement, top, first, quality: stats.quality(share, placement, top, first) };
    });
    return { suppressed, rows: byPlacement(stats, rows, r => r.games, r => r.comp) };
  });
}

export const slice = answerOf(HIDDEN);

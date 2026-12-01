// Battlegrounds heroes from game records (metric bg.hero.records of docs/analytics-metrics.md, contract K5): per mode
// and MMR range, the share of a hero's offers that picked it and how the games that picked it ended.
import { Group } from '../stats.mjs';
import { answerOf, byPlacement, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-heroes';
export const metric = 'bg.hero.records';
export const rules = 'bg-rec-hero-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;
// Every group is inside the slice, every record of the mode and MMR range in all four views (review M1); picks split it.
// Not inside the row: offers and picks differ from it by counts without a place, and declaring them there would hide
// the places of every hero picked in most of its offers.
export const nesting = { hero: 'overlap', offer: 'overlap', pick: 'split' };

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

/** A hero's row in a slice: the games it was offered or picked in, the offers and picks among them, the picks' places. */
function heroRow(coords, hero) {
  return Object.assign(new Group({ ...coords, hero }), {
    hero, offer: new Group({ ...coords, offer: hero }), picks: new Group({ ...coords, pick: hero }),
    chosen: 0, places: [], top: 0, first: 0,
  });
}

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const bg = rec.body.bg;
  const picked = typeof bg.picked === 'string' ? bg.picked : null;
  const offered = Array.isArray(bg.offered) ? [...new Set(bg.offered)] : [];
  const heroes = new Set(picked === null ? offered : [...offered, picked]);
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group(coords), { heroes: new Map() }))) {
    slice.add(rec.iid);
    const row = hero => {
      let r = slice.heroes.get(hero);
      if (!r) slice.heroes.set(hero, r = heroRow(slice.coords, hero));
      return r;
    };
    for (const hero of heroes) row(hero).add(rec.iid);
    for (const hero of offered) {
      const r = row(hero);
      r.offer.add(rec.iid);
      if (hero === picked) r.chosen++;
    }
    if (picked !== null) {
      const r = row(picked);
      r.picks.add(rec.iid);
      r.places.push(game.place);
      if (game.top) r.top++;
      if (game.first) r.first++;
    }
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...[...slice.heroes.values()].flatMap(r => [r, r.offer, r.picks])]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const { rows, suppressed } = stats.rows(slice.heroes.values(), r => {
      const pick = stats.rate(r.chosen, r.offer.games, r.offer);
      const placement = stats.placement(r.places, r.picks, lastPlace(slice.coords.mode));
      // Two counts of the picks, each under a name of its own ("Noise"); the first places are dist[0]'s count.
      const top = stats.rate(r.top, r.picks.games, r.picks, { num: 'top' });
      const first = stats.rate(r.first, r.picks.games, r.picks, { num: 'place1' });
      // `offered` is the share's denominator: hidden with it (review m1).
      return { hero: r.hero, offered: stats.count(r.offer), installs: stats.installs(r), pick, placement, top, first,
        quality: stats.quality(pick, placement, top, first) };
    });
    return { suppressed, rows: byPlacement(stats, rows, r => r.offered ?? -1, r => r.hero) };
  });
}

export const slice = answerOf(HIDDEN);

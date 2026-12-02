// Battlegrounds hero power presses from game records (metric bg.heropower.records of docs/analytics-metrics.md, task
// TASK-2026-12-02-bg-overlay-redesign contract K4): per mode and MMR range, for each hero played, how often and on which
// turns its player pressed the hero power, and how those games ended.
import { Group, Moments } from '../stats.mjs';
import { answerOf, byPlacement, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-heropower';
export const metric = 'bg.heropower.records';
export const rules = 'bg-rec-heropower-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;
// The slice is the records with `bg.hp` only, under a coordinate no other view has (`hp: true`): the other views' slices
// are every record, and under the same coordinates they would share a fate, so what this view hides of its own records
// would hide theirs too. The heroes split it; the games with a press (`used`) and those still playing on turn t
// (`alive`) are subsets of a hero's games, the denominators of `first` and of `turns[t − 1]`, each checked against them.
export const nesting = { hero: 'split', used: 'overlap', alive: 'overlap' };

/** Turns of `turns`: 1 to 12. */
const TURNS = 12;

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

/** A hero's games in a slice, with the games among them that pressed and those still playing on each turn. */
function heroRow(coords, hero) {
  const row = new Group({ ...coords, hero });
  return Object.assign(row, {
    hero,
    used: new Group({ ...row.coords, used: true }),
    alive: Array.from({ length: TURNS }, (_, i) => Object.assign(new Group({ ...row.coords, alive: i + 1 }), { pressed: 0 })),
    pressed: 0,
    uses: new Moments(),
    first: new Moments(),
    places: [],
  });
}

/** The turn of a game's last fight (0 without one): the game was still playing on every turn up to it. */
function lastFight(combats) {
  let last = 0;
  for (const c of Array.isArray(combats) ? combats : []) {
    if (Array.isArray(c) && Number.isSafeInteger(c[0]) && c[0] > last) last = c[0];
  }
  return last;
}

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game || !Array.isArray(rec.body.bg.hp)) return;
  const bg = rec.body.bg;
  const turns = bg.hp.filter(p => Array.isArray(p) && Number.isSafeInteger(p[0]) && p[0] >= 0).map(p => p[0]);
  const pressedOn = new Set(turns);
  const last = Math.min(TURNS, lastFight(bg.combats));
  const hero = typeof bg.picked === 'string' ? bg.picked : null;
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group({ ...coords, hp: true }), { heroes: new Map() }))) {
    slice.add(rec.iid);
    if (hero === null) continue;
    let r = slice.heroes.get(hero);
    if (!r) slice.heroes.set(hero, r = heroRow(slice.coords, hero));
    r.add(rec.iid);
    r.uses.add(turns.length);
    r.places.push(game.place);
    if (turns.length > 0) {
      r.pressed++;
      r.used.add(rec.iid);
      r.first.add(Math.min(...turns));
    }
    for (let t = 1; t <= last; t++) {
      const alive = r.alive[t - 1];
      alive.add(rec.iid);
      if (pressedOn.has(t)) alive.pressed++;
    }
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...[...slice.heroes.values()].flatMap(r => [r, r.used, ...r.alive])]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const { rows, suppressed } = stats.rows(slice.heroes.values(), r => {
      // Three numbers of the hero's games, each count under a name of its own ("Noise"); `first` and each turn are
      // numbers of their own subsets, hidden by their own thresholds.
      const used = stats.rate(r.pressed, r.games, r, { num: 'used' });
      const uses = stats.mean(r.uses, r, null, { as: 'uses' });
      const first = stats.mean(r.first, r.used, null, { as: 'first' });
      const turns = r.alive.map(alive => stats.rate(alive.pressed, alive, alive));
      const placement = stats.placement(r.places, r, lastPlace(slice.coords.mode));
      return { hero: r.hero, games: stats.count(r), installs: stats.installs(r), used, uses, first, turns, placement,
        quality: stats.quality(used, uses, placement) };
    });
    return { suppressed, rows: byPlacement(stats, rows, row => row.games, row => row.hero) };
  });
}

export const slice = answerOf(HIDDEN);

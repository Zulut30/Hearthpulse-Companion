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
// The numbers are of the records with `bg.hp` (`hp: true`), and the check holds them against the same groups of every
// record (review M1): the slice `{mode, mmr}` and a hero's picks `{…, pick}`, bg-heroes' slice and picks, one fate with
// them. A slice or hero with hp whose rest among every record (games of apps without the field, picked up after a
// reconnect, recovered) is under the thresholds is hidden here, and bg-heroes keeps its rows. The games with a press
// (`used`) and those still playing on turn t (`alive`) are subsets of a hero's games with hp, the denominators of
// `first` and of `turns[t − 1]`, each checked against them.
export const nesting = { pick: 'split', hp: 'overlap', used: 'overlap', alive: 'overlap' };

/** Turns of `turns`: 1 to 12. */
const TURNS = 12;

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

/** A hero's games with hp in a slice, with the games among them that pressed and those still playing on each turn. */
function heroRow(coords, hero) {
  const row = new Group({ ...coords, pick: hero, hp: true });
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

/** A slice of every record of the mode and MMR range with its heroes' picks, and the same slice of the records with hp. */
const sliceOf = coords => Object.assign(new Group(coords), {
  picks: new Map(),
  hp: Object.assign(new Group({ ...coords, hp: true }), { heroes: new Map() }),
});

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
  if (!game) return;
  const bg = rec.body.bg;
  const hero = typeof bg.picked === 'string' ? bg.picked : null;
  const hp = Array.isArray(bg.hp);
  const turns = hp ? bg.hp.filter(p => Array.isArray(p) && Number.isSafeInteger(p[0]) && p[0] >= 0).map(p => p[0]) : [];
  const pressedOn = new Set(turns);
  const last = Math.min(TURNS, lastFight(bg.combats));
  for (const all of slicesOf(acc, rec, game.mode, sliceOf)) {
    all.add(rec.iid);
    if (hero !== null) {
      let pick = all.picks.get(hero);
      if (!pick) all.picks.set(hero, pick = new Group({ ...all.coords, pick: hero }));
      pick.add(rec.iid);
    }
    if (!hp) continue;
    const slice = all.hp;
    slice.add(rec.iid);
    if (hero === null) continue;
    let r = slice.heroes.get(hero);
    if (!r) slice.heroes.set(hero, r = heroRow(all.coords, hero));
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

export const groups = acc => [...acc.values()].flatMap(all => [all, ...all.picks.values(), all.hp,
  ...[...all.hp.heroes.values()].flatMap(r => [r, r.used, ...r.alive])]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  // The published slice is the records with hp: its totals, and nothing when the check hid them.
  return finishSlices(new Map([...acc].map(([k, all]) => [k, all.hp])), ctx, slice => {
    const { rows, suppressed } = stats.rows(slice.heroes.values(), r => {
      // The games that pressed are one number (review m1): `used.num` and `first.n` are both the published games of
      // `r.used` while it is published; under the thresholds or hidden, `used` counts them in the hero's games under a
      // name of its own and `first` is null.
      const used = stats.enough(r.used) ?stats.rate(r.used, r, r) : stats.rate(r.pressed, r.games, r, { num: 'used' });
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

// The Timewarped tavern from game records (metric bg.timewarp.records, TASK-2026-12-02-bg-overlay-redesign K4): per mode
// and MMR range, each card its offers held, for every board (ALL) and for the board tribe the offer opened at (the
// choice's 6th element): the games that offered it, the share that took it, and how the games that took it ended.
import { Group } from '../stats.mjs';
import { answerOf, byPlacement, finishSlices, gameOf, lastPlace, query as battlegroundsQuery, slicesOf } from '../battlegrounds.mjs';

export const key = 'bg-timewarp';
export const metric = 'bg.timewarp.records';
export const rules = 'bg-rec-timewarp-1';
export const line = 'battlegrounds';
export const modes = ['bg', 'duos'];
export const query = battlegroundsQuery;
// A game offers several cards, so rows and picks overlap the slice. A tribe row is inside its card's ALL row, and a game
// the tavern opened in at two boards is in two tribe rows of one card: the tribes overlap too, as a split they would
// make a line whose parts add up past their whole.
export const nesting = { card: 'overlap', pick: 'overlap', tribe: 'overlap' };

/** The cards whose choice is the Timewarped tavern (BgTimewarp.TavernSource in the app). */
export const TIMEWARP_SOURCES = Object.freeze(['BG34_BlackMarket']);
/** Fewest minions of one tribe for a board to count as that tribe (BgTableTribe.MinCount in the app). */
export const MIN_COUNT = 3;

const ALL = 'ALL';
const MIXED = 'MIXED';
// Every group carries `base`: the view counts the games the tavern opened in, where the other Battlegrounds views count
// every game. With their window and coordinates its slice would share their slices' fate whatever records each counts,
// and a slice hidden here for the tavern's few games would hide theirs.
const BASE = 'timewarp';
const SOURCES = new Set(TIMEWARP_SOURCES);
const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', suppressed: null, rows: Object.freeze([]) });

/** The row a choice's table puts its cards in: the tribe from MIN_COUNT minions, else MIXED; null without a table. */
function tribeOf(table) {
  if (!Array.isArray(table) || typeof table[0] !== 'string' || table[0] === ALL || !Number.isSafeInteger(table[1])) return null;
  return table[1] >= MIN_COUNT ? table[0] : MIXED;
}

/**
 * The record's rows of the tavern, by card and tribe (ALL for every board): whether the game offered the card there and
 * took it there. A game counts once a row however many of its offers held the card. A choice of another shape is
 * skipped, since a view that throws is not published at all.
 */
function rowsOf(bg) {
  const rows = new Map();
  const note = (card, tribe, took) => {
    const k = `${card}\u0000${tribe}`;
    const row = rows.get(k);
    if (row) row.took ||= took;
    else rows.set(k, { card, tribe, took });
  };
  for (const choice of Array.isArray(bg?.choices) ? bg.choices : []) {
    if (!Array.isArray(choice) || !SOURCES.has(choice[2]) || !Array.isArray(choice[3]) || !Array.isArray(choice[4])) continue;
    const tribe = tribeOf(choice[5]);
    for (const card of new Set(choice[3])) {
      if (typeof card !== 'string') continue;
      const took = choice[4].includes(card);
      note(card, ALL, took);
      if (tribe !== null) note(card, tribe, took);
    }
  }
  return rows;
}

export const start = () => new Map();

export function add(acc, rec) {
  const game = gameOf(rec);
  if (!game) return;
  const offers = rowsOf(rec.body.bg);
  if (offers.size === 0) return;
  for (const slice of slicesOf(acc, rec, game.mode, coords => Object.assign(new Group({ base: BASE, ...coords }), { rows: new Map() }))) {
    slice.add(rec.iid);
    for (const [k, o] of offers) {
      let r = slice.rows.get(k);
      if (!r) {
        const tribe = o.tribe === ALL ? {} : { tribe: o.tribe };
        slice.rows.set(k, r = Object.assign(new Group({ ...slice.coords, card: o.card, ...tribe }), {
          card: o.card, tribe: o.tribe, picks: new Group({ ...slice.coords, pick: o.card, ...tribe }), places: [],
        }));
      }
      r.add(rec.iid);
      if (!o.took) continue;
      r.picks.add(rec.iid);
      r.places.push(game.place);
    }
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [slice, ...[...slice.rows.values()].flatMap(r => [r, r.picks])]);

export function finish(acc, ctx) {
  const { stats } = ctx;
  return finishSlices(acc, ctx, slice => {
    const last = lastPlace(slice.coords.mode);
    const { rows, suppressed } = stats.rows(slice.rows.values(), r => {
      // The share of the row's games that took the card: the published counts of both groups, so its num is the count
      // its places stand on (A6 round 4, as bg-trinkets).
      const pick = stats.rate(r.picks, r, r);
      const placement = stats.placement(r.places, r.picks, last);
      return { card: r.card, tribe: r.tribe, offered: stats.count(r), installs: stats.installs(r), pick, placement, quality: stats.quality(pick, placement) };
    });
    return { suppressed, rows: byPlacement(stats, rows, r => r.offered, r => `${r.card}\u0000${r.tribe}`) };
  });
}

export const slice = answerOf(HIDDEN);

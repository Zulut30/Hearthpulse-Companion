// View constructed-cards (TASK-2026-11-26-pro-collection C3, contract K5, AC14): the cards of a class in Ranked Standard
// and Wild, metric constructed.card; the rules are written out in docs/analytics-metrics.md. The records are those
// constructed-decks counts as a list (deckOf).
//
// Card rows overlap and have no rest; every game of the class {fmt, rank, cls} holds them, as constructed-classes counts
// them, so a card in nearly every list cannot give the result of the few games outside it; the games a card was played
// in are a group of their own (docs/analytics-records.md, "Nested groups").
import { oneOf, param } from '../buckets.mjs';
import { cardIdOf } from '../derive/archetypes.mjs';
import { Group } from '../stats.mjs';
import { CLASSES, FORMATS, deckOf, installsOf, leftOut, total } from './constructed-decks.mjs';

export const key = 'constructed-cards';
export const metric = 'constructed.card';
export const rules = 'cons-card-1';
export const line = 'constructed';
export const modes = ['ranked'];

// The class is required: the view lists the cards of one class (a neutral card is asked for class by class).
export const query = { fmt: oneOf(FORMATS, 'standard'), rank: param.rank, cls: oneOf(CLASSES, undefined) };
export const nesting = { card: 'overlap', played: 'split' };

const plays = new WeakMap();

/**
 * The cards of `deck` a record played a deck copy of, as their places in the list (dbf order, the key's), once a pass a
 * record; null when the record lists no plays.
 */
function playedOf(rec, deck) {
  let out = plays.get(rec);
  if (out !== undefined) return out;
  out = null;
  if (Array.isArray(rec.body.plays)) {
    const places = new Map();
    let place = 0;
    for (const dbf of deck.cards.keys()) {
      const id = cardIdOf(dbf);
      if (id !== null) places.set(id, place);
      place++;
    }
    const seen = new Set();
    for (const play of rec.body.plays) if (Array.isArray(play) && play[3] === 0 && places.has(play[1])) seen.add(places.get(play[1]));
    out = [...seen];
  }
  plays.set(rec, out);
  return out;
}

export function start() {
  return new Map();
}

/** Counts a record of result `res` in `counts` from `at`: games, wins, ties. */
function score(counts, res, at = 0) {
  counts[at]++;
  if (res === 'W') counts[at + 1]++;
  else if (res === 'T') counts[at + 2]++;
}

// A game counts once in its list, per installation; cardsOf spreads each list over its cards when the window is done.
// Counting every card of every game took 2.8 times as long (measured on 100,000 synthetic records for C3).
export function add(acc, rec) {
  const cls = rec.body.cls;
  if (!FORMATS.includes(rec.fmt) || !CLASSES.includes(cls)) return;
  const deck = deckOf(rec);
  const played = deck && playedOf(rec, deck);
  const { iid, body } = rec;
  for (const rank of rec.ranks) {
    const name = `${rec.fmt}|${rank}|${cls}`;
    let slice = acc.get(name);
    if (!slice) {
      const coords = { fmt: rec.fmt, rank, cls };
      // `coded` is no nesting coordinate: the slice's totals less every game of the class is a count of games without a
      // list, with no result to subtract.
      acc.set(name, slice = { all: new Group(coords), coded: new Group({ ...coords, coded: true }), lists: new Map(), cards: null });
    }
    slice.all.add(iid);
    if (!deck) continue;
    slice.coded.add(iid);
    let list = slice.lists.get(deck.key);
    if (!list) slice.lists.set(deck.key, list = { dbfs: [...deck.cards.keys()], installs: new Map() });
    let counts = list.installs.get(iid);
    // games, wins, ties, games without plays; then games, wins and ties with a deck copy played, three a card.
    if (!counts) list.installs.set(iid, counts = new Uint32Array(4 + 3 * list.dbfs.length));
    score(counts, body.res);
    if (played === null) counts[3]++;
    else for (const place of played) score(counts, body.res, 4 + 3 * place);
  }
}

/** The card rows of a slice, Groups {fmt, rank, cls, card} by dbf id, spread from its lists once. */
function cardsOf(slice) {
  if (slice.cards) return slice.cards;
  slice.cards = new Map();
  for (const list of slice.lists.values()) {
    list.dbfs.forEach((dbf, place) => {
      let row = slice.cards.get(dbf);
      if (!row) slice.cards.set(dbf, row = Object.assign(new Group({ ...slice.all.coords, card: dbf }), { wins: 0, ties: null, unknown: null, played: null }));
      for (const [iid, counts] of list.installs) {
        row.add(iid, counts[0]);
        row.wins += counts[1];
        if (counts[2] > 0) row.ties = leftOut(row.ties, iid, counts[2]);
        if (counts[3] > 0) row.unknown = leftOut(row.unknown, iid, counts[3]);
        const at = 4 + 3 * place;
        if (counts[at] === 0) continue;
        row.played ??= Object.assign(new Group({ ...row.coords, played: true }), { wins: 0, ties: null });
        row.played.add(iid, counts[at]);
        row.played.wins += counts[at + 1];
        if (counts[at + 2] > 0) row.played.ties = leftOut(row.played.ties, iid, counts[at + 2]);
      }
    });
  }
  return slice.cards;
}

export function groups(acc, { stats }) {
  const out = [];
  for (const slice of acc.values()) {
    out.push(slice.all, slice.coded);
    for (const row of cardsOf(slice).values()) {
      // A card under the installation threshold is never listed and hides nothing: the check would pass over it.
      if (row.installs.size < stats.minInstalls) continue;
      out.push(row);
      if (row.played && row.played.installs.size >= stats.minInstalls) out.push(row.played);
    }
  }
  return out;
}

/** The published row of a card: its four shares, each with the installations of its own denominator. */
function cardRow(row, coded, stats) {
  const dbf = row.coords.card;
  const card = cardIdOf(dbf);
  const decks = stats.rate(row.games, coded.games, coded);
  const deckWinrate = stats.rate(row.wins, row.games - total(row.ties), installsOf(stats, row, row.ties));
  let played = null;
  let playedWinrate = null;
  if (card !== null) {
    const p = row.played;
    played = stats.rate(p?.games ?? 0, row.games - total(row.unknown), installsOf(stats, row, row.unknown));
    if (p) playedWinrate = stats.rate(p.wins, p.games - total(p.ties), installsOf(stats, p, p.ties));
  }
  return { card, dbf, decks, deckWinrate, played, playedWinrate, quality: stats.quality(decks, deckWinrate, played, playedWinrate) };
}

/**
 * body: {slices: {"<fmt>|<rank>|<CLASS>": {games, installs, quality, rows}}}, only the slices whose games with a list
 * are published; a card under the installation threshold is absent (contract K5: no suppressed count).
 */
export function finish(acc, { stats }) {
  const slices = {};
  for (const [name, slice] of acc) {
    const totals = stats.totals(slice.coded);
    if (totals.games === null) continue;
    const { rows } = stats.rows(cardsOf(slice).values(), row => cardRow(row, slice.coded, stats));
    slices[name] = { ...totals, rows: stats.rankFirst(rows, r => stats.rankable(r.decks),
      (a, b) => (stats.rankable(a.decks) ? b.decks.value - a.decks.value : 0) || b.decks.num - a.decks.num || a.dbf - b.dbf) };
  }
  return { slices };
}

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', rows: Object.freeze([]) });

/** data: {games, installs, quality, rows} of one format, rank bucket and class; a slice not published answers as one nobody played. */
export function slice(body, { fmt, rank, cls }) {
  return body.slices[`${fmt}|${rank}|${cls}`] ?? HIDDEN;
}

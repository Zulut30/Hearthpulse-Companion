// View constructed-cards (TASK-2026-11-26-pro-collection C3, contract K5, AC14): the cards of a class in Ranked Standard
// and Wild, metric constructed.card; the rules are written out in docs/analytics-metrics.md. The records are those
// constructed-decks counts as a list (deckOf).
//
// A card row counts only the lists that pass the thresholds of K3 by themselves in their slice and window: games of 5
// installations or more, at least 10, and as many won or lost (the coordinator's decision on M1 of the C3 review). Any
// sum or difference of card rows, or of a card row and a published list of constructed-decks, is then whole such
// lists, never a few games of one installation. The same holds against an archetype of constructed-archetypes: a list
// counts only while its archetype's other games are none or pass the thresholds too. The counted lists' games are a
// group {..., lists: 'k3'} inside the class's games {fmt, rank, cls}, every game of the class as constructed-classes
// counts them, and the classes split the slice {fmt, rank}: what one view hides, the others hide too
// (docs/analytics-records.md, "Nested groups").
//
// Every number stands on a group: a card's games {..., card}, those in which a deck copy was played {..., card, in:
// 'played'}, and of each, the games won or lost and the games that list their plays ({..., n: 'wl'}, {..., n:
// 'known'}; `n` is no nesting coordinate, so a tie or a missing replay is no difference).
import { oneOf, param } from '../buckets.mjs';
import { cardIdOf } from '../derive/archetypes.mjs';
import { Group, createStats } from '../stats.mjs';
import { CLASSES, FORMATS, archOf, deckOf, installOf } from './constructed-decks.mjs';

export const key = 'constructed-cards';
export const metric = 'constructed.card';
export const rules = 'cons-card-1';
export const line = 'constructed';
export const modes = ['ranked'];

// The class is required: the view lists the cards of one class (a neutral card is asked for class by class).
export const query = { fmt: oneOf(FORMATS, 'standard'), rank: param.rank, cls: oneOf(CLASSES, undefined) };
export const nesting = { cls: 'split', lists: 'overlap', card: 'overlap', in: 'overlap' };

/** Lists whose card places a pass keeps; past that the cache starts over, as the deck deriver's codes. */
const CACHED_LISTS = 4096;
const placesByPass = new WeakMap();

/** A list's cards by card id -> place (dbf order, the key's), read once a pass for each list (review n1). */
function placesOf(deck, stats) {
  let cache = placesByPass.get(stats);
  if (!cache) placesByPass.set(stats, cache = new Map());
  let places = cache.get(deck.key);
  if (places) return places;
  places = new Map();
  let place = 0;
  for (const dbf of deck.cards.keys()) {
    const id = cardIdOf(dbf);
    if (id !== null) places.set(id, place);
    place++;
  }
  if (cache.size >= CACHED_LISTS) cache.clear();
  cache.set(deck.key, places);
  return places;
}

const plays = new WeakMap();

/**
 * The places of the cards of `deck` a record played a deck copy of, once a pass a record; null when the record lists
 * no plays.
 */
function playedOf(rec, deck, stats) {
  let out = plays.get(rec);
  if (out !== undefined) return out;
  out = null;
  if (Array.isArray(rec.body.plays)) {
    const places = placesOf(deck, stats);
    const seen = new Set();
    for (const play of rec.body.plays) {
      if (!Array.isArray(play) || play[3] !== 0) continue;
      const place = places.get(play[1]);
      if (place !== undefined) seen.add(place);
    }
    out = [...seen];
  }
  plays.set(rec, out);
  return out;
}

export function start() {
  return { slices: new Map(), classes: new Map() };
}

/** Counts a record of result `res` in `counts` from `at`: games, wins, ties. */
function score(counts, res, at = 0) {
  counts[at]++;
  if (res === 'W') counts[at + 1]++;
  else if (res === 'T') counts[at + 2]++;
}

// A game counts once in its list, per installation; `counted` spreads the lists over their cards when the window is
// done. Counting every card of every game took 2.8 times as long (measured on 100,000 synthetic records for C3).
export function add(acc, rec, ctx) {
  const cls = rec.body.cls;
  if (!FORMATS.includes(rec.fmt) || typeof cls !== 'string') return;
  const install = installOf(rec, ctx.stats);
  const own = CLASSES.includes(cls);
  const deck = own ? deckOf(rec) : null;
  const played = deck && playedOf(rec, deck, ctx.stats);
  const arch = archOf(rec);
  const { res } = rec.body;
  const decided = res === 'W' || res === 'L';
  for (const rank of rec.ranks) {
    const at = `${rec.fmt}|${rank}`;
    let slice = acc.slices.get(at);
    if (!slice) acc.slices.set(at, slice = new Group({ fmt: rec.fmt, rank }));
    slice.add(install);
    if (!own) continue;
    const name = `${at}|${cls}`;
    let entry = acc.classes.get(name);
    if (!entry) {
      const coords = { fmt: rec.fmt, rank, cls };
      acc.classes.set(name, entry = { all: new Group(coords), wl: new Group({ ...coords, n: 'wl' }), arches: new Map(), lists: new Map(), counted: null });
    }
    entry.all.add(install);
    if (decided) entry.wl.add(install);
    // Games and won or lost games of each archetype, per installation: what constructed-archetypes publishes of it.
    let kind = entry.arches.get(arch);
    if (!kind) entry.arches.set(arch, kind = new Map());
    let games = kind.get(install);
    if (!games) kind.set(install, games = new Uint32Array(2));
    games[0]++;
    if (decided) games[1]++;
    if (!deck) continue;
    let list = entry.lists.get(deck.key);
    if (!list) entry.lists.set(deck.key, list = { dbfs: [...deck.cards.keys()], arch, installs: new Map() });
    let counts = list.installs.get(install);
    // games, wins, ties, games without plays; then games, wins and ties with a deck copy played, three a card.
    if (!counts) list.installs.set(install, counts = new Uint32Array(4 + 3 * list.dbfs.length));
    score(counts, res);
    if (played === null) counts[3]++;
    else for (const place of played) score(counts, res, 4 + 3 * place);
  }
}

/** Whether a list passes K3 by itself: minGames games of minInstalls installations, of all its games and of those won or lost. */
function passes(list, stats) {
  if (list.installs.size < stats.minInstalls) return false;
  let games = 0;
  let decided = 0;
  let deciders = 0;
  for (const counts of list.installs.values()) {
    games += counts[0];
    decided += counts[0] - counts[2];
    if (counts[0] > counts[2]) deciders++;
  }
  return games >= stats.minGames && decided >= stats.minGames && deciders >= stats.minInstalls;
}

/**
 * The archetypes whose passing lists the card rows count: those whose games outside the passing lists are none, or
 * minGames games of minInstalls installations, and as many won or lost. constructed-archetypes publishes each
 * archetype's games and win rate, so an archetype minus a card would otherwise be its other lists, perhaps one
 * installation's variant of the counted one.
 */
function keptArchetypes(entry, passing, stats) {
  const rest = new Map();
  for (const [arch, installs] of entry.arches) rest.set(arch, new Map([...installs].map(([install, games]) => [install, [games[0], games[1]]])));
  for (const list of passing) {
    const left = rest.get(list.arch);
    for (const [install, counts] of list.installs) {
      const games = left.get(install);
      games[0] -= counts[0];
      games[1] -= counts[0] - counts[2];
    }
  }
  const fine = (n, installs) => n === 0 || (n >= stats.minGames && installs >= stats.minInstalls);
  const kept = new Set();
  for (const [arch, left] of rest) {
    let games = 0;
    let installs = 0;
    let decided = 0;
    let deciders = 0;
    for (const [n, d] of left.values()) {
      games += n;
      decided += d;
      if (n > 0) installs++;
      if (d > 0) deciders++;
    }
    if (fine(games, installs) && fine(decided, deciders)) kept.add(arch);
  }
  return kept;
}

/** A card row {..., card} with the groups of its numbers. */
function cardRow(coords, dbf) {
  const own = { ...coords, card: dbf };
  const played = { ...own, in: 'played' };
  return Object.assign(new Group(own), {
    wins: 0, wl: new Group({ ...own, n: 'wl' }), known: new Group({ ...own, n: 'known' }),
    played: Object.assign(new Group(played), { wins: 0, wl: new Group({ ...played, n: 'wl' }) }),
  });
}

/**
 * The lists of a class that pass K3, of the archetypes kept, spread over their cards once a window: {lists, cards}.
 * `lists` is the group of their games {..., lists: 'k3'} (the slice's totals and the denominator of `decks`), with its
 * won or lost games; `cards` the card rows by dbf id.
 */
function counted(entry, stats) {
  if (entry.counted) return entry.counted;
  const coords = { ...entry.all.coords, lists: 'k3' };
  const lists = Object.assign(new Group(coords), { wl: new Group({ ...coords, n: 'wl' }) });
  const cards = new Map();
  const passing = [...entry.lists.values()].filter(list => passes(list, stats));
  const kept = keptArchetypes(entry, passing, stats);
  for (const list of passing) {
    if (!kept.has(list.arch)) continue;
    for (const [install, counts] of list.installs) {
      lists.add(install, counts[0]);
      if (counts[0] > counts[2]) lists.wl.add(install, counts[0] - counts[2]);
    }
    list.dbfs.forEach((dbf, place) => {
      let row = cards.get(dbf);
      if (!row) cards.set(dbf, row = cardRow(coords, dbf));
      const at = 4 + 3 * place;
      for (const [install, counts] of list.installs) {
        row.add(install, counts[0]);
        row.wins += counts[1];
        if (counts[0] > counts[2]) row.wl.add(install, counts[0] - counts[2]);
        if (counts[0] > counts[3]) row.known.add(install, counts[0] - counts[3]);
        if (counts[at] === 0) continue;
        row.played.add(install, counts[at]);
        row.played.wins += counts[at + 1];
        if (counts[at] > counts[at + 2]) row.played.wl.add(install, counts[at] - counts[at + 2]);
      }
    });
  }
  return (entry.counted = { lists, cards });
}

export function groups(acc, { stats }) {
  const out = [...acc.slices.values()];
  for (const entry of acc.classes.values()) {
    const { lists, cards } = counted(entry, stats);
    out.push(entry.all, entry.wl, lists, lists.wl);
    for (const row of cards.values()) out.push(row, row.wl, row.known, row.played, row.played.wl);
  }
  return out;
}

/** The numbers of a card: four shares, each on the group of its own denominator. */
function numbersOf(row, lists, stats) {
  const card = cardIdOf(row.coords.card);
  const decks = stats.rate(row.games, lists.games, lists);
  const deckWinrate = stats.rate(row.wins, row.wl.games, row.wl);
  let played = null;
  let playedWinrate = null;
  if (card !== null) {
    // The share played counts the games of its own group: hidden with it (review m3).
    if (stats.shown(row.played)) played = stats.rate(row.played.games, row.known.games, row.known);
    playedWinrate = stats.rate(row.played.wins, row.played.wl.games, row.played.wl);
  }
  return { dbf: row.coords.card, decks, deckWinrate, played, playedWinrate };
}

const pair = x => (x === null ? null : [x.num, x.den]);

/**
 * body: {minGames, slices: {"<fmt>|<rank>|<CLASS>": {games, installs, quality, rows}}}, only the classes whose games and
 * counted lists are published; a row is [dbf, decks, deckWinrate, played, playedWinrate], each number [num, den] or null
 * (review m5: an eighth of the size of four RATE objects; `slice` makes them again). A card the check hides is absent
 * (contract K5: no suppressed count).
 */
export function finish(acc, { stats }) {
  const slices = {};
  for (const [name, entry] of acc.classes) {
    // A class whose games are hidden lists no card (constructed-classes hides it the same way, review m1).
    if (stats.totals(entry.all).games === null) continue;
    const { lists, cards } = entry.counted;
    const totals = stats.totals(lists);
    if (totals.games === null) continue;
    const { rows } = stats.rows(cards.values(), row => numbersOf(row, lists, stats));
    const ordered = stats.rankFirst(rows, r => stats.rankable(r.decks),
      (a, b) => (stats.rankable(a.decks) ? b.decks.value - a.decks.value : 0) || b.decks.num - a.decks.num || a.dbf - b.dbf);
    slices[name] = { ...totals, rows: ordered.map(r => [r.dbf, pair(r.decks), pair(r.deckWinrate), pair(r.played), pair(r.playedWinrate)]) };
  }
  return { minGames: stats.minGames, slices };
}

const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', rows: Object.freeze([]) });

// A RATE again from its [num, den] by the same stats.rate, with the pass's minGames; the installations passed at the
// build, or the pair is null.
let rates = null;
const ratesOf = minGames => (rates?.minGames === minGames ? rates : (rates = createStats({ minGames })));

/**
 * data: {games, installs, quality, rows: [{card, dbf, decks, deckWinrate, played, playedWinrate, quality}]} of one
 * format, rank bucket and class; a slice not published answers as one nobody played.
 */
export function slice(body, { fmt, rank, cls }) {
  const entry = body.slices[`${fmt}|${rank}|${cls}`];
  if (!entry) return HIDDEN;
  const stats = ratesOf(body.minGames);
  const rate = p => (p === null ? null : stats.rate(p[0], p[1], stats.minInstalls));
  const rows = entry.rows.map(([dbf, ...numbers]) => {
    const [decks, deckWinrate, played, playedWinrate] = numbers.map(rate);
    return { card: cardIdOf(dbf), dbf, decks, deckWinrate, played, playedWinrate, quality: stats.quality(decks, deckWinrate, played, playedWinrate) };
  });
  return { games: entry.games, installs: entry.installs, quality: entry.quality, rows };
}

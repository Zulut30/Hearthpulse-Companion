// View constructed-cards (TASK-2026-11-26-pro-collection C3, contract K5, AC14): the cards of a class in Ranked Standard
// and Wild, metric constructed.card; the rules are written out in docs/analytics-metrics.md. The records are those
// constructed-decks counts as a list (deckOf).
//
// A card row counts only the lists that pass the thresholds of K3 by themselves: games of 5 installations or more, at
// least 10, and as many won or lost (the coordinator's decision on M1 of the C3 review). The lists are chosen down both
// ladders, the rank buckets (COVERS) and the windows of a patch (WINDOW_PARTS): a list counts in a bucket and window
// only when it counts in each one right around it and its games there beyond these are none or pass the thresholds
// too (review M2 of round 2). So the counted lists and the card rows nest as the nesting check expects, and two card
// rows, or a card row and a published list of constructed-decks, of any bucket and window differ by whole such lists
// or games, never a few games of one installation. The same holds against an archetype of constructed-archetypes: a
// list counts only while its archetype's other games are none or pass the thresholds too. The counted lists' games are
// a group {..., lists: 'k3'} inside the class's games {fmt, rank, cls}, every game of the class as constructed-classes
// counts them, and the classes split the slice {fmt, rank}: what one view hides, the others hide too
// (docs/analytics-records.md, "Nested groups").
//
// Every number stands on a group: a card's games {..., card}, those in which a deck copy was played {..., card, in:
// 'played'}, and of each, the games won or lost and the games that list their plays ({..., n: 'wl'}, {..., n:
// 'known'}; `n` is no nesting coordinate, so a tie or a missing replay is no difference).
import { COVERS, oneOf, param } from '../buckets.mjs';
import { cardIdOf } from '../derive/archetypes.mjs';
import { WINDOW_PARTS } from '../periods.mjs';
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

/** The rank buckets right around each one, by COVERS (d4-1: diamond and d4-legend). */
const WIDER_RANKS = new Map();
for (const [whole, covers] of Object.entries(COVERS.rank)) {
  for (const part of covers.flat()) {
    const wider = WIDER_RANKS.get(part) ?? WIDER_RANKS.set(part, []).get(part);
    if (!wider.includes(whole)) wider.push(whole);
  }
}
/** The window right around each window of a patch, by WINDOW_PARTS (7d: 30d, 30d: the patch). */
const WIDER_WINDOW = new Map(Object.entries(WINDOW_PARTS).flatMap(([whole, parts]) => parts.map(part => [part, whole])));

// A window chooses its lists from those of the window around it: the windows of one patch find each other through
// ctx.stats, one per pass (as installOf's ids).
const windowsByPass = new WeakMap();

export function start(ctx) {
  const { line, patch, window } = ctx.window;
  let patches = windowsByPass.get(ctx.stats);
  if (!patches) windowsByPass.set(ctx.stats, patches = new Map());
  const at = `${line}|${patch}`;
  if (!patches.has(at)) patches.set(at, new Map());
  const acc = { slices: new Map(), classes: new Map(), window, siblings: patches.get(at) };
  acc.siblings.set(window, acc);
  return acc;
}

/**
 * Counts a record of result `res` and hash `hash` in `counts`: from `at` games, wins, ties; from `hashAt` the hashes of
 * the games and the ties (the array keeps each sum mod 2^32).
 */
function score(counts, res, hash, at, hashAt) {
  counts[at]++;
  counts[hashAt] += hash;
  if (res === 'W') counts[at + 1]++;
  else if (res === 'T') { counts[at + 2]++; counts[hashAt + 1] += hash; }
}

/** Where the hashes start in a list's counts of an installation, for a list of `cards` cards. */
const hashesAt = cards => 4 + 3 * cards;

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
  let hash;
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
      acc.classes.set(name, entry = { all: new Group(coords), wl: new Group({ ...coords, n: 'wl' }), arches: new Map(), lists: new Map(), keys: null, counted: null });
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
    if (!list) entry.lists.set(deck.key, list = { key: deck.key, dbfs: [...deck.cards.keys()], arch, installs: new Map() });
    let counts = list.installs.get(install);
    // games, wins, ties, games without plays; then games, wins and ties with a deck copy played, three a card. Then the
    // hashes of the records of the groups `counted` makes of them, as Group.add takes them after the pass (review m9):
    // of the games, the ties and the games without plays, then of the games with a deck copy played and their ties, two
    // a card. A record counts once in each group, so its hash is added once.
    const hashes = hashesAt(list.dbfs.length);
    if (!counts) list.installs.set(install, counts = new Uint32Array(hashes + 3 + 2 * list.dbfs.length));
    hash ??= ctx.stats.hashOf(rec);
    score(counts, res, hash, 0, hashes);
    if (played === null) { counts[3]++; counts[hashes + 2] += hash; }
    else for (const place of played) score(counts, res, hash, 4 + 3 * place, hashes + 3 + 2 * place);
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

/** Whether games may stand apart: none, or minGames games of minInstalls installations (K3). */
const apart = (games, installs, stats) => games === 0 || (games >= stats.minGames && installs >= stats.minInstalls);

/** Whether a list's games in a wider bucket or window beyond its games here stand apart, and their won or lost games too. */
function beyondPasses(wide, here, stats) {
  let games = 0;
  let installs = 0;
  let decided = 0;
  let deciders = 0;
  for (const [install, counts] of wide.installs) {
    const own = here.installs.get(install);
    const more = counts[0] - (own ? own[0] : 0);
    const moreDecided = counts[0] - counts[2] - (own ? own[0] - own[2] : 0);
    games += more;
    decided += moreDecided;
    if (more > 0) installs++;
    if (moreDecided > 0) deciders++;
  }
  return apart(games, installs, stats) && apart(decided, deciders, stats);
}

/**
 * The archetypes whose chosen lists the card rows count: those whose games outside the chosen lists stand apart, and
 * their won or lost games too. constructed-archetypes publishes each archetype's games and win rate, so an archetype
 * minus a card would otherwise be its other lists, perhaps one installation's variant of the counted one.
 */
function keptArchetypes(entry, chosen, stats) {
  const rest = new Map();
  for (const [arch, installs] of entry.arches) rest.set(arch, new Map([...installs].map(([install, games]) => [install, [games[0], games[1]]])));
  for (const list of chosen) {
    const left = rest.get(list.arch);
    for (const [install, counts] of list.installs) {
      const games = left.get(install);
      games[0] -= counts[0];
      games[1] -= counts[0] - counts[2];
    }
  }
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
    if (apart(games, installs, stats) && apart(decided, deciders, stats)) kept.add(arch);
  }
  return kept;
}

/** The keys of the lists a class counts in its bucket and window (the rule at the head of the file), once a pass. */
function countedKeys(acc, entry, stats) {
  if (entry.keys) return entry.keys;
  const { fmt, rank, cls } = entry.all.coords;
  const around = (WIDER_RANKS.get(rank) ?? []).map(up => [acc, acc.classes.get(`${fmt}|${up}|${cls}`)]);
  const outer = acc.siblings.get(WIDER_WINDOW.get(acc.window));
  if (outer) around.push([outer, outer.classes.get(`${fmt}|${rank}|${cls}`)]);
  const chosen = [...entry.lists.values()].filter(list => passes(list, stats)
    && around.every(([at, wide]) => countedKeys(at, wide, stats).has(list.key) && beyondPasses(wide.lists.get(list.key), list, stats)));
  const kept = keptArchetypes(entry, chosen, stats);
  return (entry.keys = new Set(chosen.filter(list => kept.has(list.arch)).map(list => list.key)));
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
 * The lists a class counts (countedKeys) spread over their cards once a window: {lists, cards}. `lists` is the group of
 * their games {..., lists: 'k3'} (the slice's totals and the denominator of `decks`), with its won or lost games;
 * `cards` the card rows by dbf id.
 */
function counted(acc, entry, stats) {
  if (entry.counted) return entry.counted;
  const coords = { ...entry.all.coords, lists: 'k3' };
  const lists = Object.assign(new Group(coords), { wl: new Group({ ...coords, n: 'wl' }) });
  const cards = new Map();
  const keys = countedKeys(acc, entry, stats);
  for (const list of entry.lists.values()) {
    if (!keys.has(list.key)) continue;
    // The hashes of a list's games, won or lost games and games that list their plays, per installation.
    const h = hashesAt(list.dbfs.length);
    const allOf = counts => counts[h];
    const wlOf = counts => (counts[h] - counts[h + 1]) >>> 0;
    const knownOf = counts => (counts[h] - counts[h + 2]) >>> 0;
    for (const [install, counts] of list.installs) {
      lists.add(install, counts[0], allOf(counts));
      if (counts[0] > counts[2]) lists.wl.add(install, counts[0] - counts[2], wlOf(counts));
    }
    list.dbfs.forEach((dbf, place) => {
      let row = cards.get(dbf);
      if (!row) cards.set(dbf, row = cardRow(coords, dbf));
      const at = 4 + 3 * place;
      const hashAt = h + 3 + 2 * place;
      for (const [install, counts] of list.installs) {
        row.add(install, counts[0], allOf(counts));
        row.wins += counts[1];
        if (counts[0] > counts[2]) row.wl.add(install, counts[0] - counts[2], wlOf(counts));
        if (counts[0] > counts[3]) row.known.add(install, counts[0] - counts[3], knownOf(counts));
        if (counts[at] === 0) continue;
        row.played.add(install, counts[at], counts[hashAt]);
        row.played.wins += counts[at + 1];
        if (counts[at] > counts[at + 2]) row.played.wl.add(install, counts[at] - counts[at + 2], (counts[hashAt] - counts[hashAt + 1]) >>> 0);
      }
    });
  }
  return (entry.counted = { lists, cards });
}

export function groups(acc, { stats }) {
  // Every window has started by now and keeps its siblings; installOf keeps the pass's stats past the pass, and the
  // accumulators must not stay with it (measured: 50 MiB held between passes on 100,000 synthetic records).
  windowsByPass.delete(stats);
  const out = [...acc.slices.values()];
  for (const entry of acc.classes.values()) {
    const { lists, cards } = counted(acc, entry, stats);
    out.push(entry.all, entry.wl, lists, lists.wl);
    for (const row of cards.values()) out.push(row, row.wl, row.known, row.played, row.played.wl);
  }
  return out;
}

/** The numbers of a card: four shares, each on the group of its own denominator. */
function numbersOf(row, lists, stats) {
  const card = cardIdOf(row.coords.card);
  // A share of a group's games in a wider group's: the published counts of both groups (A6 round 4, "Noise").
  const decks = stats.rate(row, lists, lists);
  const deckWinrate = stats.rate(row.wins, row.wl.games, row.wl);
  let played = null;
  let playedWinrate = null;
  if (card !== null) {
    // The share played counts the games of its own group: null under 5 installations or hidden with it (review m3).
    played = stats.rate(row.played, row.known, row.known);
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

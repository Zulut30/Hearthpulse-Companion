// The mulligan guide per card (metric mulligan.card, rules mull-card-1, TASK-2026-11-26-pro-collection C1): HSReplay's
// six numbers for each card of a slice - format, rank bucket, coin, class or the server's archetype within it - and
// the deviation of three of them from the slice's base. Definitions: docs/analytics-metrics.md, `mulligan.card`.
//
// Every number stands on a Group of the nesting check (docs/analytics-records.md, "Nested groups"), each counting
// records:
// - the slice {fmt, rank, coin, cls[, arch]}: every Ranked record of the class or archetype, the records the class and
//   archetype rows of constructed-archetypes and constructed-classes count under the same coordinates, so the views
//   share one fate; base {..slice, n: 'base'}: those won or lost;
// - a card's numbers nest by construction, and the view declares it: inside base, kept {..base, offered: card} (the
//   card was offered) and drawn {..base, drawn: card} (a deck copy came into the hand or was played); inside drawn,
//   opening {..drawn, open: 'yes'} and played {..drawn, play: 'yes'}; inside played, the games of turns held
//   {..played, turns: 'held'} (a played copy whose arrival is known);
// - opening and played may nest in the data (every game with the card in the opening hand played it, or the other way
//   round), and the check never compares two groups beside each other: so the view declares their intersection,
//   both {..drawn, open: 'yes', play: 'yes'}, which publishes no number. The check then compares opening and played
//   with both, and drawn - opening - played + both (review M2);
// - the row {..slice, row: card} only lists the card and its installations: it is checked against wider buckets,
//   windows and the class of an archetype, not the slice.
import { readFileSync } from 'node:fs';
import { oneOf, param } from '../buckets.mjs';
import { deckFits } from '../derive/archetypes.mjs';
import { Group, Moments } from '../stats.mjs';

export const key = 'constructed-mulligan';
export const metric = 'mulligan.card';
export const rules = 'mull-card-1';
export const line = 'constructed';
export const modes = ['ranked'];

const FORMATS = Object.freeze(['standard', 'wild']);
const CLASS = /^[A-Z]{4,14}$/;
// The record's own pattern for an archetype (src/events.js): the server's archetype keys are HSGuru's names.
const ARCHETYPE = /^[\p{L}\p{N}' .&-]{2,48}$/u;

/**
 * Hero and hero skin dbf id -> class, the `heroes` of the archetype dictionary (data/archetypes.json, B1) that deckFits
 * reads, as constructed-decks reads them. Without the file every code fits; derive/archetypes.mjs logs the missing or
 * broken dictionary.
 */
const HEROES = (() => {
  const heroes = new Map();
  try {
    const json = JSON.parse(readFileSync(new URL('../../../data/archetypes.json', import.meta.url), 'utf8'));
    for (const [cls, list] of Object.entries(json?.heroes ?? {})) {
      if (Array.isArray(list)) for (const dbf of list) if (Number.isInteger(dbf)) heroes.set(dbf, cls.toUpperCase());
    }
  } catch { /* no dictionary: no hero is known, every code fits */ }
  return { heroes };
})();

/**
 * `cls` is required: an archetype is asked for within its class (`cls` and `arch`), which keeps a name two classes
 * might share apart. `arch` absent is the class's slice.
 */
export const query = {
  fmt: oneOf(FORMATS, 'standard'),
  rank: param.rank,
  coin: param.coin,
  cls: v => (typeof v === 'string' && CLASS.test(v) ? v : undefined),
  arch: v => (v === undefined ? null : ARCHETYPE.test(v) ? v : undefined),
};

export const nesting = Object.freeze({ arch: 'split', offered: 'overlap', drawn: 'overlap', open: 'overlap', play: 'overlap', turns: 'overlap' });

/** The data of a slice under the thresholds, or of one nobody played: the two answer the same. */
const HIDDEN = Object.freeze({ games: null, installs: null, quality: 'small_sample', base: null, suppressed: null, cards: Object.freeze([]) });

const sliceName = (fmt, rank, coin, cls, arch) => (arch === null ? `${fmt}|${rank}|${coin}|${cls}` : `${fmt}|${rank}|${coin}|${cls}|${arch}`);
const round = x => Math.round(x * 1000) / 1000;

/** What a record says, read once a pass however many windows it falls in (the pass gives every view the same Rec). */
const read = new WeakMap();

function factsOf(rec) {
  let f = read.get(rec);
  if (f === undefined) read.set(rec, f = facts(rec));
  return f;
}

function tally(list) {
  const out = new Map();
  if (Array.isArray(list)) for (const card of list) out.set(card, (out.get(card) ?? 0) + 1);
  return out;
}

function push(map, card, turn) {
  const list = map.get(card);
  if (list) list.push(turn);
  else map.set(card, [turn]);
}

/**
 * A record as this view counts it, or null when it is no unit (another format, no class). Every unit counts in its
 * slice; a game won or lost with a mulligan has one entry per card. A game keeps at most the copies it offered. The win
 * rates and turns need the deck's list: a code the deck deriver read, of the record's class (the client keeps the deck
 * of an earlier game on a reconnect, GameRecords.DeckFits). Played copies are matched first in, first out to the copies
 * that came into the hand, the opening hand at turn 0, and a game with a played copy is a game the card was drawn in.
 */
function facts(rec) {
  const b = rec.body;
  if (!FORMATS.includes(rec.fmt) || typeof b.cls !== 'string' || !CLASS.test(b.cls)) return null;
  const arch = typeof rec.d?.arch === 'string' && ARCHETYPE.test(rec.d.arch) ? rec.d.arch : null;
  const f = {
    fine: [rec.fmt, rec.ranks.join(','), rec.coin.join(','), b.cls, arch ?? ''].join('\u0000'),
    fmt: rec.fmt, ranks: rec.ranks, coin: rec.coin, cls: b.cls, arch, wl: b.res === 'W' || b.res === 'L', win: b.res === 'W' ? 1 : 0, cards: [],
  };
  if (!f.wl || !Array.isArray(b.mull?.o) || b.mull.o.length === 0) return f;

  const offered = tally(b.mull.o);
  const kept = tally(b.mull.k);
  const coded = rec.d?.cards instanceof Map && deckFits(HEROES, b.deck, b.cls);
  const opening = new Map();
  const arrivals = new Map();
  const plays = new Map();
  if (coded) {
    for (const [card, n] of kept) if (Math.min(n, offered.get(card) ?? 0) > 0) opening.set(card, Math.min(n, offered.get(card)));
    for (const [card, n] of tally(b.mull.n)) opening.set(card, (opening.get(card) ?? 0) + n);
    for (const [card, n] of opening) arrivals.set(card, Array(n).fill(0));
    for (const r of b.draws ?? []) if (r[2] === 0) push(arrivals, r[1], r[0]);
    for (const r of b.plays ?? []) if (r[3] === 0) push(plays, r[1], r[0]);
  }
  for (const card of new Set([...offered.keys(), ...arrivals.keys(), ...plays.keys()])) {
    const came = arrivals.get(card) ?? [];
    const went = plays.get(card) ?? [];
    let heldN = 0;
    let heldSum = 0;
    let heldSq = 0;
    // A play past the copies that came in (lists cut at the server's limits), or before its copy came, has no known arrival.
    for (let i = 0; i < went.length && i < came.length; i++) {
      const held = went[i] - came[i];
      if (held < 0) continue;
      heldN++;
      heldSum += held;
      heldSq += held * held;
    }
    const o = offered.get(card) ?? 0;
    f.cards.push({ card, offered: o, kept: Math.min(kept.get(card) ?? 0, o), opening: opening.has(card), drawn: came.length > 0 || went.length > 0,
      played: went.length > 0, heldN, heldSum, heldSq, first: went.length > 0 ? Math.min(...went) : 0 });
  }
  return f;
}

export function start() {
  return { cells: new Map(), built: null };
}

/**
 * `sum` with the hash of one more record: Group.add takes the sum of Math.imul(hash, copies) over the records it adds
 * (review m9), and a record is one game of each group it counts in.
 */
const plus = (sum, h) => (sum + h) >>> 0;

/**
 * Records are summed per installation and finest slice (format, the record's rank buckets and coin, class, archetype):
 * a window then merges each installation once into every slice that holds it, not each record. Each sum keeps the
 * hashes of its records beside their count (`h...`), so a group filled from the sums is tied only to groups of the same
 * records, not to any of the same counts per installation (A6 round 5, review m9).
 */
export function add(acc, rec, ctx) {
  const f = factsOf(rec);
  if (f === null) return;
  const h = ctx.stats.hashOf(rec);
  let cell = acc.cells.get(f.fine);
  if (!cell) acc.cells.set(f.fine, cell = { fmt: f.fmt, ranks: f.ranks, coin: f.coin, cls: f.cls, arch: f.arch, units: new Map() });
  let u = cell.units.get(rec.iid);
  if (!u) cell.units.set(rec.iid, u = { games: 0, h: 0, wl: 0, hwl: 0, wins: 0, cards: new Map() });
  u.games++;
  u.h = plus(u.h, h);
  if (!f.wl) return;
  u.wl++;
  u.hwl = plus(u.hwl, h);
  u.wins += f.win;
  for (const c of f.cards) {
    let x = u.cards.get(c.card);
    if (!x) {
      u.cards.set(c.card, x = { row: 0, hRow: 0, offeredGames: 0, hKept: 0, offered: 0, kept: 0, opening: 0, hOpening: 0, openingW: 0, drawn: 0,
        hDrawn: 0, drawnW: 0, played: 0, hPlayed: 0, playedW: 0, firstSum: 0, firstSq: 0, both: 0, hBoth: 0, heldGames: 0, hHeld: 0, heldN: 0,
        heldSum: 0, heldSq: 0 });
    }
    x.row++;
    x.hRow = plus(x.hRow, h);
    if (c.offered > 0) { x.offeredGames++; x.hKept = plus(x.hKept, h); x.offered += c.offered; x.kept += c.kept; }
    if (c.opening) { x.opening++; x.hOpening = plus(x.hOpening, h); x.openingW += f.win; }
    if (c.drawn) { x.drawn++; x.hDrawn = plus(x.hDrawn, h); x.drawnW += f.win; }
    if (c.played) { x.played++; x.hPlayed = plus(x.hPlayed, h); x.playedW += f.win; x.firstSum += c.first; x.firstSq += c.first * c.first; }
    if (c.opening && c.played) { x.both++; x.hBoth = plus(x.hBoth, h); }
    if (c.heldN > 0) { x.heldGames++; x.hHeld = plus(x.hHeld, h); x.heldN += c.heldN; x.heldSum += c.heldSum; x.heldSq += c.heldSq; }
  }
}

/**
 * A card row of a slice: the row's Group (games with the card), one Group per number and `both`, the games in opening
 * and in played, each counting records.
 */
function cardRow(coords, base, card) {
  const drawn = new Group({ ...base, drawn: card });
  const played = new Group({ ...drawn.coords, play: 'yes' });
  return Object.assign(new Group({ ...coords, row: card }), {
    card, kept: new Group({ ...base, offered: card }), keptNum: 0, keptDen: 0, drawn, drawnW: 0,
    opening: new Group({ ...drawn.coords, open: 'yes' }), openingW: 0, played, playedW: 0, firstSum: 0, firstSq: 0,
    both: new Group({ ...drawn.coords, open: 'yes', play: 'yes' }),
    held: new Group({ ...played.coords, turns: 'held' }), heldN: 0, heldSum: 0, heldSq: 0,
  });
}

function merge(slice, iid, u) {
  slice.add(iid, u.games, u.h);
  if (u.wl > 0) slice.base.add(iid, u.wl, u.hwl);
  slice.wins += u.wins;
  for (const [card, x] of u.cards) {
    let r = slice.cards.get(card);
    if (!r) slice.cards.set(card, r = cardRow(slice.coords, slice.base.coords, card));
    r.add(iid, x.row, x.hRow);
    if (x.offeredGames > 0) { r.kept.add(iid, x.offeredGames, x.hKept); r.keptNum += x.kept; r.keptDen += x.offered; }
    if (x.drawn > 0) { r.drawn.add(iid, x.drawn, x.hDrawn); r.drawnW += x.drawnW; }
    if (x.opening > 0) { r.opening.add(iid, x.opening, x.hOpening); r.openingW += x.openingW; }
    if (x.both > 0) r.both.add(iid, x.both, x.hBoth);
    if (x.played > 0) { r.played.add(iid, x.played, x.hPlayed); r.playedW += x.playedW; r.firstSum += x.firstSum; r.firstSq += x.firstSq; }
    if (x.heldGames > 0) { r.held.add(iid, x.heldGames, x.hHeld); r.heldN += x.heldN; r.heldSum += x.heldSum; r.heldSq += x.heldSq; }
  }
}

/**
 * The slices of the window, built once from the installations' sums: every rank bucket, coin, and class and archetype.
 * A slice's Group holds all its games, ties too; `base` holds those won or lost.
 */
function slices(acc) {
  if (acc.built) return acc.built;
  const out = new Map();
  for (const cell of acc.cells.values()) {
    const owners = cell.arch === null ? [null] : [null, cell.arch];
    for (const rank of cell.ranks) {
      for (const coin of cell.coin) {
        for (const arch of owners) {
          const name = sliceName(cell.fmt, rank, coin, cell.cls, arch);
          let s = out.get(name);
          if (!s) {
            const coords = arch === null ? { fmt: cell.fmt, rank, coin, cls: cell.cls } : { fmt: cell.fmt, rank, coin, cls: cell.cls, arch };
            out.set(name, s = Object.assign(new Group(coords), { base: new Group({ ...coords, n: 'base' }), wins: 0, cards: new Map() }));
          }
          for (const [iid, u] of cell.units) merge(s, iid, u);
        }
      }
    }
  }
  return (acc.built = out);
}

/** Every group the window may publish, each one `finish` gives a number on: the slices, their base and the cards' groups. */
export function groups(acc) {
  const out = [];
  for (const s of slices(acc).values()) {
    out.push(s, s.base);
    for (const r of s.cards.values()) out.push(r, r.kept, r.drawn, r.opening, r.played, r.both, r.held);
  }
  return out;
}

function moments(n, sum, sq) {
  const m = new Moments();
  if (n > 0) {
    m.n = n;
    m.mean = sum / n;
    m.m2 = Math.max(0, sq - (sum * sum) / n);
  }
  return m;
}

const delta = (x, base) => (x?.value != null && base?.value != null ? round(x.value - base.value) : null);

// The snapshot keeps numbers as arrays (review m4: a third of the size); `slice` gives the K5 objects back.
const packRate = x => (x === null ? null : [x.num, x.den, x.value, x.low, x.high, x.rankable ? 1 : 0]);
const packMean = x => (x === null ? null : [x.n, x.mean, x.low, x.high, x.rankable ? 1 : 0]);
const rateOf = a => (a === null ? null : { num: a[0], den: a[1], value: a[2], low: a[3], high: a[4], rankable: a[5] === 1 });
const meanOf = a => (a === null ? null : { n: a[0], mean: a[1], low: a[2], high: a[3], rankable: a[4] === 1 });
const qualityOf = ok => (ok === 1 ? 'ok' : 'small_sample');

/**
 * One card's numbers; `games`, the row's published count (not in the answer), orders the cards whose opening win rate
 * cannot be ranked: an order by the true games would give the true counts away (A6 round 4, "Noise").
 */
function cardNumbers(r, base, stats) {
  const kept = stats.rate(r.keptNum, r.keptDen, r.kept);
  const opening = stats.rate(r.openingW, r.opening.games, r.opening);
  const drawn = stats.rate(r.drawnW, r.drawn.games, r.drawn);
  const played = stats.rate(r.playedW, r.played.games, r.played);
  const turnsHeld = stats.mean(moments(r.heldN, r.heldSum, r.heldSq), r.held);
  const turnPlayed = stats.mean(moments(r.played.games, r.firstSum, r.firstSq), r.played);
  return {
    card: r.card, games: stats.count(r), opening,
    row: [r.card, stats.installs(r), packRate(kept), packRate(opening), packRate(drawn), packRate(played), packMean(turnsHeld), packMean(turnPlayed),
      [delta(opening, base), delta(drawn, base), delta(played, base)], stats.quality(kept, opening, drawn, played, turnsHeld, turnPlayed) === 'ok' ? 1 : 0],
  };
}

const byCard = (a, b) => (a.card < b.card ? -1 : a.card > b.card ? 1 : 0);

/**
 * The window's slices: {slices: {"<fmt>|<rank>|<coin>|<cls>[|<arch>]": [games, installs, ok, base, suppressed, cards]}},
 * a card [card, installs, kept, opening, drawn, played, turnsHeld, turnPlayed, deltas, ok]. A slice whose totals are
 * hidden is left out. Cards with a rankable opening win rate come first, highest first; the rest follow by their
 * published games.
 */
export function finish(acc, ctx) {
  const { stats } = ctx;
  const out = {};
  for (const [name, s] of slices(acc)) {
    const totals = stats.totals(s);
    if (totals.games === null) continue;
    const base = stats.rate(s.wins, s.base.games, s.base);
    const { rows, suppressed } = stats.rows(s.cards.values(), r => cardNumbers(r, base, stats));
    const ranked = stats.rankFirst(rows, x => stats.rankable(x.opening),
      (a, b) => (stats.rankable(a.opening) ? b.opening.value - a.opening.value : 0) || b.games - a.games || byCard(a, b));
    out[name] = [totals.games, totals.installs, totals.quality === 'ok' ? 1 : 0, packRate(base), suppressed, ranked.map(x => x.row)];
  }
  return { slices: out };
}

/** data of contract K5: {games, installs, quality, base, suppressed, cards: [...]}. */
export function slice(body, p) {
  const name = sliceName(p.fmt, p.rank, p.coin, p.cls, p.arch);
  if (!Object.hasOwn(body.slices, name)) return HIDDEN;
  const [games, installs, ok, base, suppressed, cards] = body.slices[name];
  return {
    games, installs, quality: qualityOf(ok), base: rateOf(base), suppressed,
    cards: cards.map(([card, rowInstalls, kept, opening, drawn, played, turnsHeld, turnPlayed, d, rowOk]) => ({
      card, installs: rowInstalls, kept: rateOf(kept), opening: rateOf(opening), drawn: rateOf(drawn), played: rateOf(played),
      turnsHeld: meanOf(turnsHeld), turnPlayed: meanOf(turnPlayed), delta: { opening: d[0], drawn: d[1], played: d[2] }, quality: qualityOf(rowOk),
    })),
  };
}

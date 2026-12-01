// The mulligan guide per card (metric mulligan.card, rules mull-card-1, TASK-2026-11-26-pro-collection C1): HSReplay's
// six numbers for each card of a slice - format, rank bucket, coin, class or the server's archetype within it - and
// the deviation of three of them from the slice's base. Definitions: docs/analytics-metrics.md, `mulligan.card`.
//
// Every slice, card row and number is a Group of the nesting check (docs/analytics-records.md, "Nested groups"): a
// number's group is {..slice, card, n}. Card rows overlap (one game holds many cards) and have no rest, but a card's
// win-rate games (opening, drawn, played) sit inside the slice's games won or lost, which base counts: {..slice, n}
// holds them, and the difference would be the games without the card. Kept and turns held count copies and the row
// only lists the card: these are checked against wider buckets, windows and the class of an archetype, not the slice.
import { oneOf, param } from '../buckets.mjs';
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
/** The win rates of a card row whose games the slice's games hold. */
const WIN_RATES = Object.freeze(['opening', 'drawn', 'played']);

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

export const nesting = Object.freeze({ arch: 'split', card: 'overlap' });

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
 * A record as this view counts it, or null when it is not a unit (another format, no class, no mulligan). A game won or
 * lost has one entry per card; a game keeps at most the copies it offered, and played copies are matched first in,
 * first out to the copies that came into the hand, the opening hand at turn 0.
 */
function facts(rec) {
  const b = rec.body;
  if (!FORMATS.includes(rec.fmt) || typeof b.cls !== 'string' || !CLASS.test(b.cls) || !Array.isArray(b.mull?.o) || b.mull.o.length === 0) return null;
  const arch = typeof rec.d?.arch === 'string' && ARCHETYPE.test(rec.d.arch) ? rec.d.arch : null;
  const f = {
    fine: [rec.fmt, rec.ranks.join(','), rec.coin.join(','), b.cls, arch ?? ''].join('\u0000'),
    fmt: rec.fmt, ranks: rec.ranks, coin: rec.coin, cls: b.cls, arch, wl: b.res === 'W' || b.res === 'L', win: b.res === 'W' ? 1 : 0, cards: [],
  };
  if (!f.wl) return f;

  const offered = tally(b.mull.o);
  const kept = tally(b.mull.k);
  const opening = new Map();
  for (const [card, n] of kept) if (Math.min(n, offered.get(card) ?? 0) > 0) opening.set(card, Math.min(n, offered.get(card)));
  for (const [card, n] of tally(b.mull.n)) opening.set(card, (opening.get(card) ?? 0) + n);
  // Without a list the client marks nothing created: draws and plays are not read.
  const arrivals = new Map();
  const plays = new Map();
  if (rec.d?.cards instanceof Map) {
    for (const [card, n] of opening) arrivals.set(card, Array(n).fill(0));
    for (const r of b.draws ?? []) if (r[2] === 0) push(arrivals, r[1], r[0]);
    for (const r of b.plays ?? []) if (r[3] === 0) push(plays, r[1], r[0]);
  }
  for (const card of new Set([...offered.keys(), ...opening.keys(), ...arrivals.keys(), ...plays.keys()])) {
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
    f.cards.push({ card, offered: o, kept: Math.min(kept.get(card) ?? 0, o), opening: opening.has(card), drawn: came.length > 0,
      played: went.length > 0, heldN, heldSum, heldSq, first: went.length > 0 ? Math.min(...went) : 0 });
  }
  return f;
}

export function start() {
  return { cells: new Map(), built: null };
}

/**
 * Records are summed per installation and finest slice (format, the record's rank buckets and coin, class, archetype):
 * a window then merges each installation once into every slice that holds it, not each record.
 */
export function add(acc, rec) {
  const f = factsOf(rec);
  if (f === null) return;
  let cell = acc.cells.get(f.fine);
  if (!cell) acc.cells.set(f.fine, cell = { fmt: f.fmt, ranks: f.ranks, coin: f.coin, cls: f.cls, arch: f.arch, units: new Map() });
  let u = cell.units.get(rec.iid);
  if (!u) cell.units.set(rec.iid, u = { games: 0, wl: 0, wins: 0, cards: new Map() });
  u.games++;
  if (!f.wl) return;
  u.wl++;
  u.wins += f.win;
  for (const c of f.cards) {
    let x = u.cards.get(c.card);
    if (!x) {
      u.cards.set(c.card, x = { row: 0, offered: 0, kept: 0, opening: 0, openingW: 0, drawn: 0, drawnW: 0, played: 0, playedW: 0,
        firstSum: 0, firstSq: 0, heldN: 0, heldSum: 0, heldSq: 0 });
    }
    x.row++;
    x.offered += c.offered;
    x.kept += c.kept;
    if (c.opening) { x.opening++; x.openingW += f.win; }
    if (c.drawn) { x.drawn++; x.drawnW += f.win; }
    if (c.played) { x.played++; x.playedW += f.win; x.firstSum += c.first; x.firstSq += c.first * c.first; }
    x.heldN += c.heldN;
    x.heldSum += c.heldSum;
    x.heldSq += c.heldSq;
  }
}

/** A card row of a slice: the row's Group (games with the card) and one Group per number. */
function cardRow(coords, card) {
  const at = n => new Group({ ...coords, card, n });
  return Object.assign(at('row'), {
    card, kept: at('kept'), keptNum: 0, opening: at('opening'), openingW: 0, drawn: at('drawn'), drawnW: 0,
    played: at('played'), playedW: 0, firstSum: 0, firstSq: 0, held: at('held'), heldSum: 0, heldSq: 0,
  });
}

function merge(slice, iid, u) {
  slice.add(iid, u.games);
  if (u.wl > 0) slice.decided.add(iid, u.wl);
  slice.wins += u.wins;
  for (const [card, x] of u.cards) {
    let r = slice.cards.get(card);
    if (!r) slice.cards.set(card, r = cardRow(slice.coords, card));
    r.add(iid, x.row);
    if (x.offered > 0) { r.kept.add(iid, x.offered); r.keptNum += x.kept; }
    if (x.opening > 0) { r.opening.add(iid, x.opening); r.openingW += x.openingW; }
    if (x.drawn > 0) { r.drawn.add(iid, x.drawn); r.drawnW += x.drawnW; }
    if (x.played > 0) { r.played.add(iid, x.played); r.playedW += x.playedW; r.firstSum += x.firstSum; r.firstSq += x.firstSq; }
    if (x.heldN > 0) { r.held.add(iid, x.heldN); r.heldSum += x.heldSum; r.heldSq += x.heldSq; }
  }
}

/**
 * The slices of the window, built once from the installations' sums: every rank bucket, coin, and class and archetype.
 * A slice's Group holds all its games, ties too (`games`); `decided` holds those won or lost, base's denominator.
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
            out.set(name, s = Object.assign(new Group(coords), { decided: new Group({ ...coords, n: 'base' }), wins: 0, cards: new Map() }));
          }
          for (const [iid, u] of cell.units) merge(s, iid, u);
        }
      }
    }
  }
  return (acc.built = out);
}

/**
 * Every group the window may publish: each slice, its games won or lost (base) and those once more as the holder of
 * each card's win-rate games ({..slice, n}; ties are in no win rate, so they are no part of the difference), and each
 * card's row and numbers. A slice under the installation threshold publishes nothing and none of its groups take part.
 */
export function groups(acc, ctx) {
  const min = ctx.stats.minInstalls;
  const out = [];
  for (const s of slices(acc).values()) {
    if (s.installs.size < min) continue;
    out.push(s, s.decided);
    for (const n of WIN_RATES) out.push({ coords: { ...s.coords, n }, games: s.decided.games, installs: s.decided.installs });
    for (const r of s.cards.values()) {
      for (const g of [r, r.kept, r.opening, r.drawn, r.played, r.held]) if (g.installs.size >= min) out.push(g);
    }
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

/** One card's numbers; `games` (the row's, never published) orders the cards whose opening win rate cannot be ranked. */
function cardNumbers(r, base, stats) {
  const kept = stats.rate(r.keptNum, r.kept.games, r.kept);
  const opening = stats.rate(r.openingW, r.opening.games, r.opening);
  const drawn = stats.rate(r.drawnW, r.drawn.games, r.drawn);
  const played = stats.rate(r.playedW, r.played.games, r.played);
  const turnsHeld = stats.mean(moments(r.held.games, r.heldSum, r.heldSq), r.held);
  const turnPlayed = stats.mean(moments(r.played.games, r.firstSum, r.firstSq), r.played);
  return {
    games: r.games,
    row: {
      card: r.card, installs: r.installs.size, kept, opening, drawn, played, turnsHeld, turnPlayed,
      delta: { opening: delta(opening, base), drawn: delta(drawn, base), played: delta(played, base) },
      quality: stats.quality(kept, opening, drawn, played, turnsHeld, turnPlayed),
    },
  };
}

const byCard = (a, b) => (a.row.card < b.row.card ? -1 : a.row.card > b.row.card ? 1 : 0);

/**
 * The window's slices: {slices: {"<fmt>|<rank>|<coin>|<cls>[|<arch>]": data}}. A slice whose totals are hidden is left
 * out. Cards with a rankable opening win rate come first, highest first; the rest follow by games.
 */
export function finish(acc, ctx) {
  const { stats } = ctx;
  const out = {};
  for (const [name, s] of slices(acc)) {
    const totals = stats.totals(s);
    if (totals.games === null) continue;
    const base = stats.rate(s.wins, s.decided.games, s.decided);
    const { rows, suppressed } = stats.rows(s.cards.values(), r => cardNumbers(r, base, stats));
    const ranked = stats.rankFirst(rows, x => stats.rankable(x.row.opening),
      (a, b) => (stats.rankable(a.row.opening) ? b.row.opening.value - a.row.opening.value : 0) || b.games - a.games || byCard(a, b));
    out[name] = { ...totals, base, suppressed, cards: ranked.map(x => x.row) };
  }
  return { slices: out };
}

/** data of contract K5: {games, installs, quality, base, suppressed, cards: [...]}. */
export function slice(body, p) {
  const name = sliceName(p.fmt, p.rank, p.coin, p.cls, p.arch);
  return Object.hasOwn(body.slices, name) ? body.slices[name] : HIDDEN;
}

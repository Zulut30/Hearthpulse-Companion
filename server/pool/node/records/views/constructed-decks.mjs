// View constructed-decks (TASK-2026-11-26-pro-collection C3, contract K5, AC14): popular deck lists of Ranked Standard
// and Wild, metric constructed.deck; the rules are written out in docs/analytics-metrics.md.
//
// The published code is never one a player sent (decision 17; the coordinator's decision on m3 of the B2 review): the
// class's default hero, as a rare skin could single a player out, and only a sideboard 5 installations played.
//
// A class {fmt, rank, cls} holds every game of the class, as constructed-classes counts them, so that the class's
// win rate minus the published lists' cannot single out a few games (docs/analytics-records.md, "Nested groups").
import { readFileSync } from 'node:fs';
import { oneOf, param } from '../buckets.mjs';
import { deckFits } from '../derive/archetypes.mjs';
import { CLASS_HEROES, encodeDeck } from '../derive/deck.mjs';
import { Group, Moments } from '../stats.mjs';

export const key = 'constructed-decks';
export const metric = 'constructed.deck';
export const rules = 'cons-deck-1';
export const line = 'constructed';
export const modes = ['ranked'];

/** The formats counted: Ranked Standard and Wild (Classic and Twist are other games). */
export const FORMATS = Object.freeze(['standard', 'wild']);
/** The classes a list is published for: the eleven with a default hero (DeckString.ClassHero), in name order. */
export const CLASSES = Object.freeze(Object.keys(CLASS_HEROES).sort());
const CLASS_INDEX = new Map(CLASSES.map((cls, i) => [cls, i]));

export const query = { fmt: oneOf(FORMATS, 'standard'), rank: param.rank, cls: oneOf(CLASSES, null) };
export const nesting = { cls: 'split', deck: 'split', ocls: 'split' };

const MAX_INT = 0x7fffffff;

/**
 * Hero and hero skin dbf id -> class, the `heroes` of the archetype dictionary (data/archetypes.json, B1) that deckFits
 * reads. Without the file every code fits; derive/archetypes.mjs logs the missing or broken dictionary.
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

const NO_SIDEBOARD = Object.freeze({ key: '', entries: Object.freeze([]) });

/**
 * A code's sideboard with each card's owner (E.T.C., Zilliax), which the deck deriver does not keep: {key, entries}, key
 * "<owner>:<dbf>x<copies>,..." in (owner, dbf) order, '' without one; null when it does not read or names an owner
 * outside the main deck `cards`. Never throws.
 */
export function sideboardOf(code, cards) {
  try {
    const bytes = Buffer.from(code.trim(), 'base64');
    let at = 0;
    const varint = () => {
      let value = 0;
      for (let shift = 0; shift <= 28; shift += 7) {
        if (at >= bytes.length) throw new RangeError('cut short');
        const b = bytes[at++];
        value += (b & 0x7f) * 2 ** shift;
        if ((b & 0x80) === 0) {
          if (value > MAX_INT) throw new RangeError('too large');
          return value;
        }
      }
      throw new RangeError('too long');
    };
    if (varint() !== 0 || varint() !== 1) return null;
    varint();
    for (let n = varint(); n > 0; n--) varint();
    for (let group = 1; group <= 3; group++) {
      for (let n = varint(); n > 0; n--) {
        varint();
        if (group === 3) varint();
      }
    }
    if (at >= bytes.length) return NO_SIDEBOARD;
    const flag = varint();
    if (flag === 0) return NO_SIDEBOARD;
    if (flag !== 1) return null;
    const list = new Map();
    for (let group = 1; group <= 3; group++) {
      for (let n = varint(); n > 0; n--) {
        const dbf = varint();
        const copies = group === 3 ? varint() : group;
        const owner = varint();
        if (dbf < 1 || copies < 1 || !cards.has(owner)) return null;
        const slot = `${owner}:${dbf}`;
        const sum = (list.get(slot)?.copies ?? 0) + copies;
        if (sum > MAX_INT) return null;
        list.set(slot, { owner, dbf, copies: sum });
      }
    }
    if (list.size === 0) return NO_SIDEBOARD;
    const entries = [...list.values()].sort((a, b) => a.owner - b.owner || a.dbf - b.dbf);
    return { key: entries.map(e => `${e.owner}:${e.dbf}x${e.copies}`).join(','), entries };
  } catch {
    return null;
  }
}

const varints = values => {
  const bytes = [];
  for (let v of values) {
    while (v >= 0x80) { bytes.push((v & 0x7f) | 0x80); v = Math.floor(v / 0x80); }
    bytes.push(v);
  }
  return Buffer.from(bytes);
};

/**
 * The code a list is published with: encodeDeck (B2) - the class's default hero, the format, the main deck by copies in
 * dbf order - and, when `sideboard` has entries, the sideboard flag on and its cards in the deck's three groups, each
 * followed by its owner, in (owner, dbf) order. Null where encodeDeck gives null.
 */
export function canonicalCode(cards, cls, fmt, sideboard = null) {
  const code = encodeDeck(cards, cls, fmt);
  if (code === null || !sideboard || sideboard.entries.length === 0) return code;
  const tail = [1];
  for (const group of [1, 2, 3]) {
    const cardsOf = sideboard.entries.filter(e => (group === 3 ? e.copies >= 3 : e.copies === group));
    tail.push(cardsOf.length);
    for (const e of cardsOf) tail.push(...(group === 3 ? [e.dbf, e.copies, e.owner] : [e.dbf, e.owner]));
  }
  // encodeDeck ends with the sideboard flag off: a single 0 byte, replaced by the flag on and the sideboard.
  const bytes = Buffer.from(code, 'base64');
  return Buffer.concat([bytes.subarray(0, bytes.length - 1), varints(tail)]).toString('base64');
}

/** A list key ("<dbf>x<copies>,...", deckKey of B2) as a Map dbf -> copies. */
const listOf = key => new Map(key.split(',').map(entry => entry.split('x').map(Number)));

const decks = new WeakMap();

/**
 * The list a record counts as, {key, cards, arch, sideboard}, once a pass for both views: null without a list the deck
 * deriver kept, or when the code's hero is of another class - a deck the client still held from an earlier game
 * (GameRecords.DeckFits, as deckFits applies it to the archetype dictionary's heroes).
 */
export function deckOf(rec) {
  let deck = decks.get(rec);
  if (deck !== undefined) return deck;
  deck = null;
  const { body, d } = rec;
  if (FORMATS.includes(rec.fmt) && CLASSES.includes(body.cls) && typeof d.deckKey === 'string' && d.cards instanceof Map
    && deckFits(HEROES, body.deck, body.cls)) {
    deck = { key: d.deckKey, cards: d.cards, arch: typeof d.arch === 'string' ? d.arch : null, sideboard: sideboardOf(body.deck, d.cards) };
  }
  decks.set(rec, deck);
  return deck;
}

/** Counts `n` records of installation `iid` in `map` (records per installation, made on first use) and returns it. */
export function leftOut(map, iid, n = 1) {
  const out = map ?? new Map();
  out.set(iid, (out.get(iid) ?? 0) + n);
  return out;
}

/** The records counted in `map` (see leftOut); 0 for none. */
export function total(map) {
  let n = 0;
  if (map) for (const records of map.values()) n += records;
  return n;
}

/**
 * The installations behind a number made of part of `group`: those with a record that `left` (records per
 * installation the number leaves out: the ties of a win rate, the records without the field of a mean) does not take
 * whole. The group's own Map when nothing is left out; 0 once the nesting check hid the group.
 */
export function installsOf(stats, group, left) {
  if (!stats.shown(group)) return 0;
  if (!left) return group.installs;
  let n = 0;
  for (const [iid, records] of group.installs) if (records > (left.get(iid) ?? 0)) n++;
  return n;
}

/** Counts a record in `group` (a Group with `wins` and `ties`): a tie is a game, not in a win rate. */
export function tally(group, iid, res) {
  group.add(iid);
  if (res === 'W') group.wins++;
  else if (res === 'T') group.ties = leftOut(group.ties, iid);
}

export function start() {
  return new Map();
}

export function add(acc, rec, ctx) {
  const cls = rec.body.cls;
  if (!FORMATS.includes(rec.fmt) || typeof cls !== 'string') return;
  const deck = deckOf(rec);
  for (const rank of rec.ranks) {
    const name = `${rec.fmt}|${rank}`;
    let slice = acc.get(name);
    if (!slice) acc.set(name, slice = Object.assign(new Group({ fmt: rec.fmt, rank }), { classes: new Map() }));
    slice.add(rec.iid);
    let group = slice.classes.get(cls);
    if (!group) slice.classes.set(cls, group = Object.assign(new Group({ fmt: rec.fmt, rank, cls }), { lists: new Map() }));
    group.add(rec.iid);
    if (deck) count(group, deck, rec, ctx);
  }
}

/** Counts a record in the row of its list: result, length, opponent's class and sideboard. */
function count(group, deck, rec, ctx) {
  let row = group.lists.get(deck.key);
  if (!row) {
    row = Object.assign(new Group({ ...group.coords, deck: deck.key }, ctx.stats.minDeckGames), {
      wins: 0, ties: null, arch: null, secs: new Moments(), turns: new Moments(), noSecs: null, noTurns: null, against: null,
      vs: null, sideboards: null, unread: null,
    });
    group.lists.set(deck.key, row);
  }
  const { iid, body } = rec;
  tally(row, iid, body.res);
  if (Number.isInteger(body.secs)) row.secs.add(body.secs); else row.noSecs = leftOut(row.noSecs, iid);
  if (Number.isInteger(body.turns)) row.turns.add(body.turns); else row.noTurns = leftOut(row.noTurns, iid);
  row.arch ??= deck.arch;
  const against = CLASS_INDEX.get(body.ocls);
  if (body.res !== 'T' && against !== undefined) {
    // Games and wins against each class per installation: most lists never reach their floor, and only those that do
    // get the Groups of their cells (cellsOf).
    row.against ??= new Map();
    let counts = row.against.get(iid);
    if (!counts) row.against.set(iid, counts = new Uint32Array(CLASSES.length * 2));
    counts[against * 2]++;
    if (body.res === 'W') counts[against * 2 + 1]++;
  }
  if (deck.sideboard === null) row.unread = leftOut(row.unread, iid);
  else if (deck.sideboard.key !== '') {
    row.sideboards ??= new Map();
    let vote = row.sideboards.get(deck.sideboard.key);
    if (!vote) row.sideboards.set(deck.sideboard.key, vote = { sideboard: deck.sideboard, games: 0, installs: new Map() });
    vote.games++;
    vote.installs.set(iid, (vote.installs.get(iid) ?? 0) + 1);
  }
}

/** The won or lost games of a list against each class it met, as Groups {..., ocls}, made once from its counts. */
function cellsOf(row) {
  if (row.vs) return row.vs;
  row.vs = new Map();
  for (const [iid, counts] of row.against ?? []) {
    for (let i = 0; i < CLASSES.length; i++) {
      if (counts[i * 2] === 0) continue;
      let cell = row.vs.get(CLASSES[i]);
      if (!cell) row.vs.set(CLASSES[i], cell = Object.assign(new Group({ ...row.coords, ocls: CLASSES[i] }), { wins: 0 }));
      cell.add(iid, counts[i * 2]);
      cell.wins += counts[i * 2 + 1];
    }
  }
  return row.vs;
}

export function groups(acc, { stats }) {
  const out = [];
  for (const slice of acc.values()) {
    out.push(slice);
    for (const group of slice.classes.values()) {
      out.push(group);
      for (const row of group.lists.values()) {
        // A list under its floor is never published and hides nothing: the check would pass over it.
        if (row.games < stats.minDeckGames || row.installs.size < stats.minInstalls) continue;
        out.push(row);
        for (const cell of cellsOf(row).values()) if (cell.installs.size >= stats.minInstalls) out.push(cell);
      }
    }
  }
  return out;
}

/**
 * The sideboard a list's code carries: of the sideboards its records were played with (none is one of them; one that
 * does not read is none of them), the one the most installations played, then the most games, then the first key; only
 * from minInstalls installations. Null for none.
 */
function chosenSideboard(row, minInstalls) {
  if (!row.sideboards) return null;
  const votes = [...row.sideboards.values()];
  let plainGames = row.games - total(row.unread);
  for (const vote of votes) plainGames -= vote.games;
  let plainInstalls = 0;
  for (const [iid, records] of row.installs) {
    let left = records - (row.unread?.get(iid) ?? 0);
    for (const vote of votes) left -= vote.installs.get(iid) ?? 0;
    if (left > 0) plainInstalls++;
  }
  let best = { sideboard: null, key: '', games: plainGames, installs: plainInstalls };
  for (const vote of votes) {
    const option = { sideboard: vote.sideboard, key: vote.sideboard.key, games: vote.games, installs: vote.installs.size };
    if (option.installs > best.installs || (option.installs === best.installs
      && (option.games > best.games || (option.games === best.games && option.key < best.key)))) best = option;
  }
  return best.installs >= minInstalls ? best.sideboard : null;
}

/** The published row of a list of class `cls`; null when its code cannot be written. */
function deckRow(row, cls, stats) {
  const code = canonicalCode(listOf(row.coords.deck), cls, row.coords.fmt, chosenSideboard(row, stats.minInstalls));
  if (code === null) return null;
  const winrate = stats.rate(row.wins, row.games - total(row.ties), installsOf(stats, row, row.ties));
  const secs = stats.mean(row.secs, installsOf(stats, row, row.noSecs));
  const turns = stats.mean(row.turns, installsOf(stats, row, row.noTurns));
  // Every class, so a class without a number reads the same whether it was met or not.
  const cells = cellsOf(row);
  const vsClass = {};
  for (const other of CLASSES) {
    const cell = cells.get(other);
    vsClass[other] = cell ? stats.rate(cell.wins, cell.games, cell) : null;
  }
  return { key: row.coords.deck, code, cls, arch: row.arch, games: row.games, installs: row.installs.size, winrate, secs, turns,
    vsClass, quality: stats.quality(winrate, secs, turns) };
}

const text = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

/**
 * body: {minGames, slices: {"<fmt>|<rank>": {suppressed, classes: {CLASS: suppressed}, rows}}}. A class whose games are
 * not published lists nothing, in its own answer or the slice's, so the slice's `suppressed` has no class to subtract.
 */
export function finish(acc, { stats }) {
  const slices = {};
  for (const [name, slice] of acc) {
    const entry = { suppressed: 0, classes: {}, rows: [] };
    for (const [cls, group] of slice.classes) {
      if (!CLASSES.includes(cls) || stats.totals(group).games === null) continue;
      const { rows, suppressed } = stats.deckRows(group.lists.values(), row => deckRow(row, cls, stats));
      entry.classes[cls] = suppressed;
      entry.suppressed += suppressed;
      entry.rows.push(...rows);
    }
    if (stats.totals(slice).games === null) entry.suppressed = null;
    if (entry.suppressed === null && Object.keys(entry.classes).length === 0) continue;
    entry.rows = stats.rankFirst(entry.rows, r => stats.rankable(r.winrate),
      (a, b) => (stats.rankable(a.winrate) ? b.winrate.value - a.winrate.value : 0) || b.games - a.games || text(a.cls, b.cls) || text(a.key, b.key));
    slices[name] = entry;
  }
  return { minGames: stats.minDeckGames, slices };
}

/**
 * data: {minGames, suppressed, rows} of one format and rank bucket, every class or `cls` alone. A slice without
 * published records answers as one nobody played: suppressed null, no rows.
 */
export function slice(body, { fmt, rank, cls }) {
  const entry = body.slices[`${fmt}|${rank}`];
  const none = { minGames: body.minGames, suppressed: null, rows: [] };
  if (!entry) return none;
  if (cls === null) return entry.suppressed === null ? none : { minGames: body.minGames, suppressed: entry.suppressed, rows: entry.rows };
  if (!Object.hasOwn(entry.classes, cls)) return none;
  return { minGames: body.minGames, suppressed: entry.classes[cls], rows: entry.rows.filter(r => r.cls === cls) };
}

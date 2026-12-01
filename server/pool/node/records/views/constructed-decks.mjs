// View constructed-decks (TASK-2026-11-26-pro-collection C3, contract K5, AC14): popular deck lists of Ranked Standard
// and Wild, metric constructed.deck; the rules are written out in docs/analytics-metrics.md.
//
// The published code is never one a player sent (decision 17; the coordinator's decision on m3 of the B2 review): the
// class's default hero, as a rare skin could single a player out, and only a sideboard 5 installations played.
//
// Every number stands on a group of the nesting check (docs/analytics-records.md, "Nested groups"), under the
// coordinates the views of C2 give the same records, so the views hide them together: the slice {fmt, rank}, the class
// {fmt, rank, cls} with every game of the class and the server's archetype {fmt, rank, cls, arch} with every game of
// it (as constructed-classes and constructed-archetypes count them), so that their numbers minus the published lists'
// cannot single out a few games, and a list {..., arch, deck}. Won or lost games are groups of their own ({..., n:
// 'wl'}; `n` is no nesting coordinate, so a tie is no difference): a list's win rate stands on them and its cells
// against each class split them. The games with a length in seconds or turns are the means' groups.
import { readFileSync } from 'node:fs';
import { oneOf, param } from '../buckets.mjs';
import { compile, deckFits } from '../derive/archetypes.mjs';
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
export const nesting = { cls: 'split', arch: 'split', deck: 'split', ocls: 'split' };

/** The server's archetype of a record (deriver archetypes, B1), null when unknown: constructed-archetypes' rows. */
export const archOf = rec => (typeof rec.d?.arch === 'string' ? rec.d.arch : null);

const MAX_INT = 0x7fffffff;

/**
 * Hero and hero skin dbf id -> class: the `heroes` of the archetype dictionary (data/archetypes.json) as B1's own
 * `compile` reads them, so a dictionary B1 refuses gives no heroes here either and every code fits (review n3).
 * derive/archetypes.mjs logs the missing or broken dictionary.
 */
const HEROES = (() => {
  try {
    return { heroes: compile(JSON.parse(readFileSync(new URL('../../../data/archetypes.json', import.meta.url), 'utf8'))).heroes };
  } catch {
    return { heroes: new Map() };
  }
})();

// Installations by their id, one string of it a pass: a Group keyed by each record's own copy of the 32-character id
// spends a third of `add` hashing it (review n2). Not by a number of the pass: the noise keys a count by its
// installations' ids (A6 round 4), so the same records keep their shift in every pass and view; a number by the order
// the pass meets them gave every count a new shift whenever an earlier record came or went. Every window and both
// views of C3 get the same ctx.stats, so one string holds across them.
const passes = new WeakMap();
let lastStats = null;
let lastIid = null;
let lastInstall = null;

/** A record's installation id, the same string for every record of it in the pass of `stats`. */
export function installOf(rec, stats) {
  if (rec.iid === lastIid && stats === lastStats) return lastInstall;
  let installs = passes.get(stats);
  if (!installs) passes.set(stats, installs = new Map());
  let id = installs.get(rec.iid);
  if (id === undefined) installs.set(rec.iid, id = rec.iid);
  [lastStats, lastIid, lastInstall] = [stats, rec.iid, id];
  return id;
}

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
    deck = { key: d.deckKey, cards: d.cards, arch: archOf(rec), sideboard: sideboardOf(body.deck, d.cards) };
  }
  decks.set(rec, deck);
  return deck;
}

// A list's counts per installation: games won or lost, games with a length in seconds and in turns, games whose
// sideboard does not read, then the games won or lost against each class and their wins. From HASHED, the hashes of
// the records of the groups partsOf makes of them, as Group.add takes them after the pass (review m9): won or lost,
// with seconds, with turns, then won or lost against each class. A record counts once in each, so its hash is added
// once; the array keeps each sum mod 2^32.
const DECIDED = 0;
const SECS = 1;
const TURNS = 2;
const UNREAD = 3;
const AGAINST = 4;
const HASHED = AGAINST + 2 * CLASSES.length;
const AGAINST_HASHED = HASHED + 3;
const SLOTS = AGAINST_HASHED + CLASSES.length;

export function start() {
  return new Map();
}

export function add(acc, rec, ctx) {
  const cls = rec.body.cls;
  if (!FORMATS.includes(rec.fmt) || typeof cls !== 'string') return;
  const install = installOf(rec, ctx.stats);
  const deck = deckOf(rec);
  const arch = archOf(rec);
  const decided = rec.body.res === 'W' || rec.body.res === 'L';
  for (const rank of rec.ranks) {
    const name = `${rec.fmt}|${rank}`;
    let slice = acc.get(name);
    if (!slice) acc.set(name, slice = Object.assign(new Group({ fmt: rec.fmt, rank }), { classes: new Map() }));
    slice.add(install);
    let group = slice.classes.get(cls);
    if (!group) slice.classes.set(cls, group = holder({ fmt: rec.fmt, rank, cls }, { arches: new Map() }));
    let kind = group.arches.get(arch);
    if (!kind) group.arches.set(arch, kind = holder({ ...group.coords, arch }, { lists: new Map() }));
    for (const g of [group, kind]) {
      g.add(install);
      if (decided) g.wl.add(install);
    }
    if (deck) count(kind, deck, rec, install, ctx);
  }
}

/** A class or an archetype: a Group of all its games with its won or lost games beside it, and fields of its own. */
const holder = (coords, own) => Object.assign(new Group(coords), { wl: new Group({ ...coords, n: 'wl' }) }, own);

/** Counts a record in the row of its list, inside its archetype `kind`: result, length, opponent's class and sideboard. */
function count(kind, deck, rec, install, ctx) {
  let row = kind.lists.get(deck.key);
  if (!row) {
    row = Object.assign(new Group({ ...kind.coords, deck: deck.key }, ctx.stats.minDeckGames), {
      wins: 0, secs: new Moments(), turns: new Moments(), counts: new Map(), sideboards: null, parts: null,
    });
    kind.lists.set(deck.key, row);
  }
  const { body } = rec;
  row.add(install);
  let counts = row.counts.get(install);
  if (!counts) row.counts.set(install, counts = new Uint32Array(SLOTS));
  const hash = ctx.stats.hashOf(rec);
  if (body.res === 'W' || body.res === 'L') {
    const won = body.res === 'W' ? 1 : 0;
    row.wins += won;
    counts[DECIDED]++;
    counts[HASHED + DECIDED] += hash;
    const against = CLASS_INDEX.get(body.ocls);
    if (against !== undefined) {
      counts[AGAINST + 2 * against]++;
      counts[AGAINST + 2 * against + 1] += won;
      counts[AGAINST_HASHED + against] += hash;
    }
  }
  if (Number.isInteger(body.secs)) { row.secs.add(body.secs); counts[SECS]++; counts[HASHED + SECS] += hash; }
  if (Number.isInteger(body.turns)) { row.turns.add(body.turns); counts[TURNS]++; counts[HASHED + TURNS] += hash; }
  if (deck.sideboard === null) counts[UNREAD]++;
  else if (deck.sideboard.key !== '') {
    row.sideboards ??= new Map();
    let vote = row.sideboards.get(deck.sideboard.key);
    if (!vote) row.sideboards.set(deck.sideboard.key, vote = { sideboard: deck.sideboard, games: 0, installs: new Map() });
    vote.games++;
    vote.installs.set(install, (vote.installs.get(install) ?? 0) + 1);
  }
}

/** Whether a list can be listed: minDeckGames games of minInstalls installations, before the nesting check. */
const atFloor = (row, stats) => row.games >= stats.minDeckGames && row.installs.size >= stats.minInstalls;

/**
 * The groups of a list's numbers, made once from its counts: its won or lost games {..., n: 'wl'} and their cells
 * against each class {..., n: 'wl', ocls}, and its games with a length in seconds and in turns. Most lists never reach
 * their floor and never get them.
 */
function partsOf(row) {
  if (row.parts) return row.parts;
  const wl = new Group({ ...row.coords, n: 'wl' });
  const secs = new Group({ ...row.coords, n: 'secs' });
  const turns = new Group({ ...row.coords, n: 'turns' });
  const cells = new Map();
  for (const [install, counts] of row.counts) {
    if (counts[DECIDED] > 0) wl.add(install, counts[DECIDED], counts[HASHED + DECIDED]);
    if (counts[SECS] > 0) secs.add(install, counts[SECS], counts[HASHED + SECS]);
    if (counts[TURNS] > 0) turns.add(install, counts[TURNS], counts[HASHED + TURNS]);
    for (let i = 0; i < CLASSES.length; i++) {
      const games = counts[AGAINST + 2 * i];
      if (games === 0) continue;
      let cell = cells.get(CLASSES[i]);
      if (!cell) cells.set(CLASSES[i], cell = Object.assign(new Group({ ...wl.coords, ocls: CLASSES[i] }), { wins: 0 }));
      cell.add(install, games, counts[AGAINST_HASHED + i]);
      cell.wins += counts[AGAINST + 2 * i + 1];
    }
  }
  return (row.parts = { wl, secs, turns, cells });
}

export function groups(acc, { stats }) {
  const out = [];
  for (const slice of acc.values()) {
    out.push(slice);
    for (const group of slice.classes.values()) {
      out.push(group, group.wl);
      for (const kind of group.arches.values()) {
        out.push(kind, kind.wl);
        for (const row of kind.lists.values()) {
          // A list under its floor is never published: finish counts it in suppressed without a number.
          if (!atFloor(row, stats)) continue;
          const { wl, secs, turns, cells } = partsOf(row);
          out.push(row, wl, secs, turns, ...cells.values());
        }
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
  let plainGames = row.games;
  for (const counts of row.counts.values()) plainGames -= counts[UNREAD];
  for (const vote of votes) plainGames -= vote.games;
  let plainInstalls = 0;
  for (const [install, records] of row.installs) {
    let left = records - row.counts.get(install)[UNREAD];
    for (const vote of votes) left -= vote.installs.get(install) ?? 0;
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
  const { wl, cells } = row.parts;
  const winrate = stats.rate(row.wins, wl.games, wl);
  const secs = stats.mean(row.secs, row.parts.secs);
  const turns = stats.mean(row.turns, row.parts.turns);
  // Every class, so a class without a number reads the same whether it was met or not.
  const vsClass = {};
  for (const other of CLASSES) {
    const cell = cells.get(other);
    vsClass[other] = cell ? stats.rate(cell.wins, cell.games, cell) : null;
  }
  return { key: row.coords.deck, code, cls, arch: row.coords.arch, games: stats.count(row), installs: stats.installs(row), winrate, secs, turns,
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
      const lists = [];
      let under = 0;
      for (const kind of group.arches.values()) {
        for (const row of kind.lists.values()) {
          if (atFloor(row, stats)) lists.push(row);
          else under++;
        }
      }
      const { rows, suppressed } = stats.deckRows(lists, row => deckRow(row, cls, stats));
      entry.classes[cls] = suppressed + under;
      entry.suppressed += suppressed + under;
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

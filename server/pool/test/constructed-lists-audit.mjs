// What the views of C3 publish, as the audit of records-audit.mjs reads it (TASK-2026-11-26-pro-collection C3, round
// 2): the records behind every published number of constructed-decks and constructed-cards, and of winrateView of the
// kit, which stands for constructed-classes (C2): the same slices {fmt, rank} and class rows {fmt, rank, cls}. Each
// group is worked out from the audit record and the answer, apart from the views' code; which lists the card rows count
// is the test's own hand calculation.
import { oneOf, param } from '../node/records/buckets.mjs';
import { decodeDeck, deckKey } from '../node/records/derive/deck.mjs';
import { Group } from '../node/records/stats.mjs';
import { windowOf } from './records-audit.mjs';

const read = new WeakMap();

/** The main deck of an audit record (dbf -> copies); null without a readable code. */
export function cardsOf(rec) {
  if (!read.has(rec)) read.set(rec, typeof rec.deck === 'string' ? decodeDeck(rec.deck)?.cards ?? null : null);
  return read.get(rec);
}

/** The list key of an audit record; null without a readable code. */
export const keyOf = rec => (cardsOf(rec) ? deckKey(cardsOf(rec)) : null);

const decided = rec => rec.res === 'W' || rec.res === 'L';

/** Whether an audit record of slice `q` ({fmt, rank}, and `cls` when given) is in window `inWindow`. */
const inSlice = (inWindow, q) => rec => inWindow(rec) && rec.fmt === q.fmt && rec.ranks.includes(q.rank) && (q.cls === undefined || rec.cls === q.cls);

/**
 * Every published group of the C3 views for `queries` ({fmt, rank, cls}) in every window of the snapshot: a list's
 * games, its won or lost games, its games with a length and its cells; the cards' counted lists, and of each card its
 * games, won or lost games, games that list their plays, games a deck copy was played in and their won or lost ones.
 * `counted`: the keys of the lists the card rows count, by hand, or a function of the window ({patch, window}) and the
 * query giving them. A group whose size the answer states carries it as `count` (checkCounts).
 */
export function publishedC3(kit, queries, counted) {
  const countedIn = typeof counted === 'function' ? counted : () => counted;
  const out = [];
  const has = key => kit.modules.views.some(v => v.key === key);
  const views = ['constructed-decks', 'constructed-cards'].filter(has);
  for (const w of kit.answer(views[0], queries[0]).windows) {
    const inWindow = windowOf(kit, w);
    for (const q of queries) {
      const keys = countedIn(w, q);
      const at = { ...q, patch: w.patch, window: w.window };
      const base = inSlice(inWindow, q);
      const name = `${w.window} ${q.rank} ${q.cls}`;
      for (const row of has('constructed-decks') ? kit.answer('constructed-decks', at).data.rows : []) {
        const list = rec => base(rec) && keyOf(rec) === row.key;
        out.push({ name: `decks ${name} list`, has: list, count: row.games });
        if (row.winrate) out.push({ name: `decks ${name} list won or lost`, has: rec => list(rec) && decided(rec) });
        if (row.secs) out.push({ name: `decks ${name} secs`, has: rec => list(rec) && Number.isInteger(rec.secs) });
        if (row.turns) out.push({ name: `decks ${name} turns`, has: rec => list(rec) && Number.isInteger(rec.turns) });
        for (const [ocls, cell] of Object.entries(row.vsClass)) {
          if (cell) out.push({ name: `decks ${name} vs ${ocls}`, has: rec => list(rec) && decided(rec) && rec.ocls === ocls });
        }
      }
      const cards = has('constructed-cards') ? kit.answer('constructed-cards', at).data : null;
      if (cards === null || cards.games === null) continue;
      const lists = rec => base(rec) && keys.has(keyOf(rec));
      out.push({ name: `cards ${name} counted lists`, has: lists, count: cards.games });
      for (const row of cards.rows) {
        const holds = rec => lists(rec) && cardsOf(rec).has(row.dbf);
        const played = rec => holds(rec) && Array.isArray(rec.plays) && rec.plays.some(p => p[1] === row.card && p[3] === 0);
        out.push({ name: `cards ${name} ${row.dbf}`, has: holds, count: row.decks.num });
        if (row.deckWinrate) out.push({ name: `cards ${name} ${row.dbf} won or lost`, has: rec => holds(rec) && decided(rec) });
        if (row.played) {
          out.push({ name: `cards ${name} ${row.dbf} plays listed`, has: rec => holds(rec) && Array.isArray(rec.plays) });
          out.push({ name: `cards ${name} ${row.dbf} played`, has: played });
        }
        if (row.playedWinrate) out.push({ name: `cards ${name} ${row.dbf} played won or lost`, has: rec => played(rec) && decided(rec) });
      }
    }
  }
  return out;
}

/** The groups, once each one carrying a `count` holds that many of `records`: the hand calculation agrees with the answer. */
export function checkCounts(records, groups) {
  for (const g of groups) {
    if (g.count === undefined) continue;
    const n = records.filter(g.has).length;
    if (n !== g.count) throw new Error(`audit: ${g.name} is ${n} records by hand, ${g.count} in the answer`);
  }
  return groups;
}

/** Every published group of winrateView (the stand-in for constructed-classes) for `queries` ({fmt, rank}). */
export function publishedClasses(kit, queries) {
  const out = [];
  for (const w of kit.answer('test-winrate', queries[0]).windows) {
    const inWindow = windowOf(kit, w);
    for (const q of queries) {
      const data = kit.answer('test-winrate', { ...q, patch: w.patch, window: w.window }).data;
      if (data.games === null) continue;
      const base = inSlice(inWindow, q);
      out.push({ name: `classes ${w.window} ${q.rank}`, has: base });
      for (const row of data.rows) out.push({ name: `classes ${w.window} ${q.rank} ${row.cls}`, has: rec => base(rec) && rec.cls === row.cls });
    }
  }
  return out;
}

/** The rows a stand-in for constructed-classes lists in a slice: their classes. */
export const classesShown = (kit, query) => kit.answer('test-winrate', query).data.rows.map(r => r.cls);

/**
 * A stand-in for constructed-classes and constructed-archetypes (C2), over the records they count: Standard and Wild
 * with a class. Slices {fmt, rank}, class rows {fmt, rank, cls} and archetype rows {fmt, rank, cls, arch}, the server's
 * archetype or null; data {games, installs, rows: [{cls, games}, {cls, arch, games}]} of what the check leaves.
 */
export function archetypesView() {
  return {
    key: 'test-archetypes', metric: 'test.archetypes', rules: 'test-archetypes-1', line: 'constructed', modes: ['ranked'],
    query: { fmt: oneOf(['standard', 'wild'], 'standard'), rank: param.rank },
    nesting: { cls: 'split', arch: 'split' },
    start: () => new Map(),
    add(acc, rec) {
      const cls = rec.body.cls;
      if ((rec.fmt !== 'standard' && rec.fmt !== 'wild') || typeof cls !== 'string') return;
      const arch = typeof rec.d?.arch === 'string' ? rec.d.arch : null;
      for (const rank of rec.ranks) {
        const at = `${rec.fmt}|${rank}`;
        let slice = acc.get(at);
        if (!slice) acc.set(at, slice = Object.assign(new Group({ fmt: rec.fmt, rank }), { rows: new Map() }));
        slice.add(rec.iid);
        for (const own of [{ cls }, { cls, arch }]) {
          const id = JSON.stringify(own);
          let row = slice.rows.get(id);
          if (!row) slice.rows.set(id, row = Object.assign(new Group({ fmt: rec.fmt, rank, ...own }), { own }));
          row.add(rec.iid);
        }
      }
    },
    groups: acc => [...acc.values()].flatMap(slice => [slice, ...slice.rows.values()]),
    finish(acc, { stats }) {
      const body = {};
      for (const [at, slice] of acc) {
        const totals = stats.totals(slice);
        if (totals.games === null) continue;
        body[at] = { ...totals, rows: stats.rows(slice.rows.values(), row => ({ ...row.own, games: row.games })).rows };
      }
      return body;
    },
    slice: (body, p) => body[`${p.fmt}|${p.rank}`] ?? { games: null, installs: null, quality: 'small_sample', rows: [] },
  };
}

/** The rows the archetypes stand-in lists in a slice: "CLASS" for a class, "CLASS/archetype" (or "/-") for an archetype. */
export const archetypeRows = (kit, query) => kit.answer('test-archetypes', query).data.rows
  .map(r => (Object.hasOwn(r, 'arch') ? `${r.cls}/${r.arch ?? '-'}` : r.cls));

/**
 * Every published group of the archetypes stand-in for `queries` ({fmt, rank}); `archOf(rec)`: the archetype of an audit
 * record, by hand. `classes: false` leaves out the slices and the class rows: the archetype rows alone.
 */
export function publishedArchetypes(kit, queries, archOf, { classes = true } = {}) {
  const out = [];
  for (const w of kit.answer('test-archetypes', queries[0]).windows) {
    const inWindow = windowOf(kit, w);
    for (const q of queries) {
      const data = kit.answer('test-archetypes', { ...q, patch: w.patch, window: w.window }).data;
      if (data.games === null) continue;
      const base = inSlice(inWindow, q);
      if (classes) out.push({ name: `archetypes ${w.window} ${q.rank}`, has: base });
      for (const row of data.rows) {
        if (!classes && !Object.hasOwn(row, 'arch')) continue;
        const own = Object.hasOwn(row, 'arch') ? rec => rec.cls === row.cls && archOf(rec) === row.arch : rec => rec.cls === row.cls;
        out.push({ name: `archetypes ${w.window} ${q.rank} ${row.cls}/${row.arch}`, has: rec => base(rec) && own(rec) });
      }
    }
  }
  return out;
}

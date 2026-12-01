// Choices from a source card in Ranked records (metric constructed.choice, rules choice-1; docs/analytics-metrics.md):
// data {sources: [{source, kind, offers, installs, options: [{card, offered, picked: RATE, winrate: RATE, quality}]}]}.
// No slice totals (contract K5): a slice under five installations has no row, since each row needs five.
//
// Groups ("Nested groups", docs/analytics-records.md): a source, an option, and the games that took the option with a
// W or L result. Sources and options overlap their holder (a record holds several). The taken games carry `pick`,
// undeclared: they are checked across buckets and windows, where a win rate could be recovered by subtraction, but not
// against their option, about whose other games nothing is published; that pair would only hide the win rate of an
// option nearly always taken.
import { oneOf, param } from '../buckets.mjs';
import { Group } from '../stats.mjs';

export const key = 'constructed-choices';
export const metric = 'constructed.choice';
export const rules = 'choice-1';
export const line = 'constructed';
export const modes = ['ranked'];
export const query = { fmt: oneOf(['standard', 'wild'], 'standard'), rank: param.rank };
export const nesting = { source: 'overlap', card: 'overlap' };

const FORMATS = new Set(['standard', 'wild']);
const NONE = Object.freeze({ sources: Object.freeze([]) });

export const start = () => new Map();

/**
 * The record's counted choices by source: kinds seen, choices, and per option the choices offering and picking it. A
 * row is as validateEvent stored it ([turn, kind, source, offered, picked]); one of another shape is skipped, since a
 * view that throws is not published at all.
 */
function choicesOf(body) {
  const bySource = new Map();
  for (const choice of Array.isArray(body.choices) ? body.choices : []) {
    if (!Array.isArray(choice)) continue;
    const [, kind, source, offered, picked] = choice;
    if (typeof source !== 'string' || !Array.isArray(offered) || !Array.isArray(picked)) continue;
    let s = bySource.get(source);
    if (!s) bySource.set(source, s = { kinds: new Map(), offers: 0, options: new Map() });
    const name = typeof kind === 'string' ? kind : 'choice';
    s.kinds.set(name, (s.kinds.get(name) ?? 0) + 1);
    s.offers++;
    for (const card of new Set(offered)) {
      if (typeof card !== 'string') continue;
      let o = s.options.get(card);
      if (!o) s.options.set(card, o = { offered: 0, picked: 0 });
      o.offered++;
      if (picked.includes(card)) o.picked++;
    }
  }
  return bySource;
}

export function add(acc, rec) {
  if (!FORMATS.has(rec.fmt)) return;
  const bySource = choicesOf(rec.body);
  if (bySource.size === 0) return;
  const decided = rec.body.res === 'W' || rec.body.res === 'L';
  const won = rec.body.res === 'W';
  for (const rank of rec.ranks) {
    const sliceKey = `${rec.fmt}|${rank}`;
    let slice = acc.get(sliceKey);
    if (!slice) acc.set(sliceKey, slice = new Map());
    for (const [source, s] of bySource) {
      let row = slice.get(source);
      if (!row) {
        slice.set(source, row = Object.assign(new Group({ fmt: rec.fmt, rank, source }),
          { source, kinds: new Map(), offers: 0, options: new Map() }));
      }
      row.add(rec.iid);
      row.offers += s.offers;
      for (const [kind, n] of s.kinds) row.kinds.set(kind, (row.kinds.get(kind) ?? 0) + n);
      for (const [card, o] of s.options) {
        let option = row.options.get(card);
        if (!option) {
          const coords = { fmt: rec.fmt, rank, source, card };
          row.options.set(card, option = Object.assign(new Group(coords),
            { card, offered: 0, picked: 0, won: 0, pick: new Group({ ...coords, pick: true }) }));
        }
        option.add(rec.iid);
        option.offered += o.offered;
        option.picked += o.picked;
        // The win rate counts games: a game counts once, however many of its choices took the option.
        if (o.picked > 0 && decided) {
          option.pick.add(rec.iid);
          if (won) option.won++;
        }
      }
    }
  }
}

export const groups = acc => [...acc.values()].flatMap(slice => [...slice.values()]
  .flatMap(row => [row, ...[...row.options.values()].flatMap(option => [option, option.pick])]));

/** The kind most of the source's choices had (the client's, from the card's mechanics); a tie goes to the first name. */
function kindOf(kinds) {
  let best = null;
  for (const [kind, n] of kinds) if (best === null || n > best[1] || (n === best[1] && kind < best[0])) best = [kind, n];
  return best[0];
}

export function finish(acc, ctx) {
  const { stats } = ctx;
  const body = {};
  for (const [sliceKey, slice] of acc) {
    const { rows } = stats.rows(slice.values(), row => {
      const options = stats.rows(row.options.values(), option => {
        // `offered` is the share's denominator, one count on the side of minGames the share was decided on (review
        // m8): published first, under count's name, it lends that name to the share's `den`. The source's `offers`
        // has the same name and side, so an option offered in every choice of its source (the same records) publishes
        // one number for both (review m6 of C4).
        const offered = stats.count(option.offered, option, { sided: true });
        const picked = stats.rate(option.picked, option.offered, option);
        const winrate = stats.rate(option.won, option.pick.games, option.pick);
        return { card: option.card, offered, picked, winrate, quality: stats.quality(picked, winrate) };
      }).rows;
      // Options by how often they are picked, among those whose share may order them; the rest below, by offers.
      const ordered = stats.rankFirst(options, o => stats.rankable(o.picked), (a, b) =>
        (stats.rankable(a.picked) && stats.rankable(b.picked) ? b.picked.value - a.picked.value : 0)
        || b.offered - a.offered || (a.card < b.card ? -1 : a.card > b.card ? 1 : 0));
      return { source: row.source, kind: kindOf(row.kinds), offers: stats.count(row.offers, row, { sided: true }), installs: stats.installs(row),
        options: ordered };
    });
    if (rows.length === 0) continue;
    rows.sort((a, b) => b.offers - a.offers || (a.source < b.source ? -1 : a.source > b.source ? 1 : 0));
    body[sliceKey] = { sources: rows };
  }
  return body;
}

export const slice = (body, p) => body[`${p.fmt}|${p.rank}`] ?? NONE;

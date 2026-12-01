// What the three Constructed views publish together, as records-audit.mjs reads it (TASK-2026-11-26-pro-collection
// C2, round 2): a test's records with the archetypes its deriver names, and every group the snapshot shows - each
// slice, row and cell, and the decided games (W or L) under each win rate.
import { RANKS, coinOf, ranksOf } from '../node/records/buckets.mjs';
import { patchOf } from '../node/records/periods.mjs';
import { disclosures, exactDisclosures, windowOf } from './records-audit.mjs';

/** The views whose numbers the audit reads, all three by default. */
export const VIEWS = Object.freeze(['constructed-classes', 'constructed-archetypes', 'constructed-matchups']);

/**
 * Records stored through the kit and kept for the audit: `add(n, ...games)` as kit.add, each with its installation,
 * rank and coin buckets, patch and the archetypes `deriver` names (the opponent's only beside its class, as
 * derive/archetypes.mjs).
 */
export function auditRecords(kit, deriver) {
  const records = [];
  return {
    records,
    add(n, ...games) {
      kit.add(n, ...games);
      for (const g of games) {
        const rec = { fmt: g.fmt ?? 'standard', body: g, d: {} };
        deriver.derive(rec);
        const ocls = typeof g.ocls === 'string' ? g.ocls : null;
        records.push({ iid: n, day: g.day, mode: g.mode, fmt: rec.fmt, cls: g.cls ?? null, res: g.res, first: g.first, rank: g.rank,
          band: g.band, arch: rec.d.arch ?? null, ocls, oarch: ocls === null ? null : rec.d.oarch ?? null,
          patch: patchOf(kit.patches, 'constructed', g.build ?? null), ranks: ranksOf(g.mode, g), coins: coinOf(g) });
      }
    },
  };
}

const decided = r => r.res === 'W' || r.res === 'L';
const counted = r => r.mode === 'ranked' && typeof r.cls === 'string';

/** Every group the views publish in the kit's snapshot, each window and rank of `fmts`: {name, has(record)}. */
export function publishedGroups(kit, { fmts = ['standard'], views = VIEWS } = {}) {
  const out = [];
  const add = (name, has) => out.push({ name, has });
  /** A number's group, and the decided games under it when it is a win rate with a value or counts. */
  const number = (name, has, rate) => { if (rate) add(`${name} wl`, r => has(r) && decided(r)); };
  for (const key of views) {
    for (const w of kit.answer(key).windows) {
      const inWindow = windowOf(kit, w);
      for (const fmt of fmts) {
        for (const rank of RANKS) {
          const slice = r => counted(r) && r.fmt === fmt && inWindow(r) && r.ranks.includes(rank);
          const tag = `${key} ${w.window} ${fmt} ${rank}`;
          const q = { fmt, rank, patch: w.patch, window: w.window };
          if (key === 'constructed-matchups') {
            for (const by of ['class', 'archetype']) {
              for (const row of kit.answer(key, { ...q, by }).data.rows) {
                const has = by === 'class' ? r => slice(r) && r.cls === row.a && r.ocls === row.b : r => slice(r) && r.arch === row.a && r.oarch === row.b;
                add(`${tag} ${row.a} v ${row.b}`, has);
                number(`${tag} ${row.a} v ${row.b}`, has, row.winrate);
              }
            }
            continue;
          }
          const data = kit.answer(key, q).data;
          if (data.games === null) continue;
          add(`${tag} slice`, slice);
          for (const row of data.rows) {
            const name = `${tag} ${row.cls}${key === 'constructed-archetypes' ? '/' + row.arch : ''}`;
            const has = key === 'constructed-archetypes' ? r => slice(r) && r.cls === row.cls && r.arch === row.arch : r => slice(r) && r.cls === row.cls;
            add(name, has);
            if (row.shareClass) add(`${tag} ${row.cls}`, r => slice(r) && r.cls === row.cls);
            number(name, has, row.winrate);
            number(`${name} first`, r => has(r) && r.first === true, row.first);
            number(`${name} coin`, r => has(r) && r.first === false, row.coin);
          }
        }
      }
    }
  }
  return out;
}

/**
 * One record per cell a reader cannot rule out, for exactDisclosures: no rank, silver, gold; each class of `classes` and
 * one more; each archetype `archsOf(cls)` gives and none; each [ocls, oarch] of `opponents`; going first, second or not
 * said; won, lost or tied.
 */
export function cellsOf(kit, { classes, archsOf, opponents, patch }) {
  const out = [];
  for (const league of [{}, { rank: 'silver' }, { rank: 'gold' }]) {
    for (const cls of [...classes, 'HUNTER']) {
      for (const arch of [...archsOf(cls), null]) {
        for (const [ocls, oarch] of opponents) {
          for (const first of [true, false, undefined]) {
            for (const res of ['W', 'L', 'T']) {
              out.push({ iid: null, day: kit.today, mode: 'ranked', fmt: 'standard', cls, res, first, arch, ocls, oarch, patch, ...league,
                ranks: ranksOf('ranked', league), coins: coinOf({ first }) });
            }
          }
        }
      }
    }
  }
  return out;
}

const label = r => `i${r.iid} ${r.rank ?? '-'} ${r.cls}/${r.arch ?? '-'} v ${r.ocls ?? '-'}/${r.oarch ?? '-'} ${r.first === true ? 'F' : r.first === false ? 'C' : '-'} ${r.res}`;

/** The strict audit: it knows which cells are empty, so it may report more than a reader can use, never less. */
export const audit = (pool, groups) => disclosures(pool.records, groups, { label });

/** The exact audit: a reader who does not know which cells of `cells` are empty, ties included. */
export const exactAudit = (pool, cells, groups) => exactDisclosures(pool.records, cells, groups, { label });

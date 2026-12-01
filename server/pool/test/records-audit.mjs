// What published record views give away, worked out apart from the code under test (A6 round 2: QA Q1, review M1): a
// set of records is given exactly when its indicator is in the span of the published groups' indicators (exact
// rational kernel), and every such set must hold records of 5 installations or none.
//
// Limits (QA Q8): for small fixtures only. `disclosures` refuses more than 22 atoms (sets of records in the same
// published groups) and walks all 2^atoms unions; `exactDisclosures` takes the empty cells too and its walk is
// exponential in the atoms with records and in the empty cells, so a few hundred cells already run for minutes; the
// domain of empty cells is built for Ranked Standard only (`rankedCells`: rank buckets, classes, the coin, days).
// A view of cards, archetypes, heroes or Battlegrounds needs a domain of its own and fixtures of a few dozen records.
// Both read the groups as the published coordinates say, without noise: they find what the rules let through, not
// what the noise hides. `steadyNumbers` (below) checks the noise reaches every count.
import { coinOf, ranksOf } from '../node/records/buckets.mjs';
import { patchOf, windowsOf } from '../node/records/periods.mjs';

const MIN_INSTALLS = 5;
const MAX_ATOMS = 22;
const gcd = (a, b) => { while (b !== 0n) [a, b] = [b, a % b]; return a < 0n ? -a : a; };
const abs = x => (x < 0n ? -x : x);

/** Integer vectors spanning {x : row · x = 0 for every row} (rows of 0/1 numbers, n columns). */
export function kernel(rows, n) {
  const m = rows.map(r => r.map(BigInt));
  const pivots = [];
  for (let c = 0, r = 0; c < n && r < m.length; c++) {
    const p = m.findIndex((row, i) => i >= r && row[c] !== 0n);
    if (p < 0) continue;
    [m[r], m[p]] = [m[p], m[r]];
    for (let i = 0; i < m.length; i++) {
      if (i === r || m[i][c] === 0n) continue;
      const [a, b] = [m[r][c], m[i][c]];
      let g = 0n;
      for (let j = 0; j < n; j++) { m[i][j] = m[i][j] * a - m[r][j] * b; g = gcd(g, m[i][j]); }
      if (g > 1n) for (let j = 0; j < n; j++) m[i][j] /= g;
    }
    pivots.push(c);
    r++;
  }
  const free = [...Array(n).keys()].filter(c => !pivots.includes(c));
  return free.map(f => {
    let l = 1n;
    for (let i = 0; i < pivots.length; i++) l = (l * abs(m[i][pivots[i]])) / gcd(l, m[i][pivots[i]]);
    const x = Array(n).fill(0n);
    x[f] = l;
    for (let i = 0; i < pivots.length; i++) x[pivots[i]] = (-m[i][f] * l) / m[i][pivots[i]];
    return x.map(v => {
      if (abs(v) > BigInt(Number.MAX_SAFE_INTEGER)) throw new Error('audit: kernel too large');
      return Number(v);
    });
  });
}

/**
 * Unions of atoms (records in the same published groups) given exactly and made by 1 to 4 installations: [{records,
 * installs, atoms}], at most 5. It knows which cells are empty, so it may report more than a reader can use, never less.
 */
export function disclosures(records, groups, { label = r => JSON.stringify(r) } = {}) {
  const atoms = new Map();
  for (const rec of records) {
    const sig = groups.map(g => (g.has(rec) ? '1' : '0')).join('');
    if (!sig.includes('1')) continue;
    let atom = atoms.get(sig);
    if (!atom) atoms.set(sig, atom = { sig, records: [], installs: new Set() });
    atom.records.push(rec);
    atom.installs.add(rec.iid);
  }
  const list = [...atoms.values()];
  const n = list.length;
  if (n > MAX_ATOMS) throw new Error(`audit: ${n} atoms`);
  const rows = [...new Set(groups.map((_, g) => list.map(a => a.sig[g]).join('')))].map(s => [...s].map(Number));
  const basis = kernel(rows, n);
  const iids = new Map();
  for (const a of list) for (const iid of a.installs) if (!iids.has(iid)) iids.set(iid, iids.size);
  const members = list.map(a => [...a.installs].map(iid => iids.get(iid)));
  const counts = new Int32Array(iids.size);
  const sums = new Float64Array(basis.length);
  const inside = new Uint8Array(n);
  let distinct = 0;
  const found = [];
  // Every union in Gray-code order: each step adds or removes one atom.
  for (let step = 1; step < 2 ** n && found.length < 5; step++) {
    const a = 31 - Math.clz32(step & -step);
    const sign = inside[a] ? -1 : 1;
    inside[a] ^= 1;
    for (let k = 0; k < basis.length; k++) sums[k] += sign * basis[k][a];
    for (const i of members[a]) {
      if (sign > 0) { if (counts[i]++ === 0) distinct++; } else if (--counts[i] === 0) distinct--;
    }
    if (distinct >= MIN_INSTALLS || !sums.every(s => s === 0)) continue;
    const chosen = list.filter((_, j) => inside[j]);
    found.push({ records: chosen.reduce((t, x) => t + x.records.length, 0), installs: distinct, atoms: chosen.map(x => label(x.records[0])) });
  }
  return found;
}

/**
 * As `disclosures`, with a reader who does not know which cells are empty: `cells` holds a record for each cell of the
 * domain, and a set given exactly is its cells with records (T) and some empty ones (E, found by K·1_E = −K·1_T).
 */
export function exactDisclosures(records, cells, groups, { label = r => JSON.stringify(r) } = {}) {
  const sigOf = r => groups.map(g => (g.has(r) ? '1' : '0')).join('');
  const atoms = new Map();
  for (const rec of records) {
    const sig = sigOf(rec);
    if (!sig.includes('1')) continue;
    let atom = atoms.get(sig);
    if (!atom) atoms.set(sig, atom = { sig, records: [], installs: new Set() });
    atom.records.push(rec);
    atom.installs.add(rec.iid);
  }
  for (const cell of cells) {
    const sig = sigOf(cell);
    if (sig.includes('1') && !atoms.has(sig)) atoms.set(sig, { sig, records: [], installs: new Set() });
  }
  const list = [...atoms.values()];
  const rows = [...new Set(groups.map((_, g) => list.map(a => a.sig[g]).join('')))].map(s => [...s].map(Number));
  const k = kernel(rows, list.length);
  const full = list.flatMap((a, j) => (a.records.length > 0 ? [j] : []));
  const empty = list.flatMap((a, j) => (a.records.length === 0 ? [j] : []));
  // Whether some empty cells from the e-th on add up to `need` under every kernel vector (bounds prune).
  const bound = (e, sign) => k.map(v => empty.slice(e).reduce((t, j) => t + (sign * v[j] > 0 ? v[j] : 0), 0));
  const high = empty.map((_, e) => bound(e, 1));
  const low = empty.map((_, e) => bound(e, -1));
  const fill = (e, need) => {
    if (need.every(x => x === 0)) return true;
    if (e === empty.length || need.some((x, i) => x > high[e][i] || x < low[e][i])) return false;
    return fill(e + 1, need) || fill(e + 1, need.map((x, i) => x - k[i][empty[e]]));
  };
  const found = [];
  const counts = new Map();
  const chosen = [];
  const walk = (t, sums) => {
    if (found.length >= 3) return;
    if (t === full.length) {
      if (chosen.length > 0 && fill(0, sums.map(x => -x))) {
        found.push({ records: chosen.reduce((s, j) => s + list[j].records.length, 0), installs: counts.size, atoms: chosen.map(j => label(list[j].records[0])) });
      }
      return;
    }
    walk(t + 1, sums);
    const j = full[t];
    for (const iid of list[j].installs) counts.set(iid, (counts.get(iid) ?? 0) + 1);
    if (counts.size < MIN_INSTALLS) {
      chosen.push(j);
      walk(t + 1, sums.map((x, i) => x + k[i][j]));
      chosen.pop();
    }
    for (const iid of list[j].installs) { const c = counts.get(iid) - 1; if (c === 0) counts.delete(iid); else counts.set(iid, c); }
  };
  walk(0, k.map(() => 0));
  return found;
}

/**
 * One record per cell a reader cannot rule out for Ranked Standard records of patch `patch` (null: unknown) on the
 * days given: every rank bucket a record can have (none, a league, diamond 4-1), each class of `classes` and one more,
 * going first, second or not said.
 */
export function rankedCells({ days, patch = null, classes }) {
  const leagues = [{}, ...['bronze', 'silver', 'gold', 'platinum', 'diamond', 'legend'].map(rank => ({ rank })), { rank: 'diamond', band: 'd4-1' }];
  const out = [];
  for (const day of days) {
    for (const league of leagues) {
      for (const cls of [...classes, 'HUNTER']) {
        for (const first of [true, false, undefined]) {
          out.push({ iid: null, day, patch, fmt: 'standard', mode: 'ranked', cls, first, ...league, ranks: ranksOf('ranked', league), coins: coinOf({ first }) });
        }
      }
    }
  }
  return out;
}

/**
 * Records of a records-kit as the audit reads them: `add(n, ...games)` stores them through the kit and keeps, for each,
 * its installation, day, patch, rank buckets, coin buckets and body fields.
 */
export function auditPool(kit) {
  const records = [];
  return {
    records,
    add(n, ...games) {
      kit.add(n, ...games);
      for (const g of games) {
        records.push({ ...g, iid: n, patch: patchOf(kit.patches, 'constructed', g.build ?? null), ranks: ranksOf(g.mode, g), coins: coinOf(g) });
      }
    },
    /** `games` records made by `make(o)` spread over installations from, from + 1, ..., the first `wins` of them won. */
    spread(make, { games, installs, wins = 0, from = 1, ...o }) {
      for (let i = 0; i < games; i++) this.add(from + (i % installs), make({ res: i < wins ? 'W' : 'L', ...o }));
    },
  };
}

/**
 * The whole numbers of a view's answers that the noise does not move (A6 round 4): `build(key)` makes a kit with that
 * noise key and the same records and runs the pass; `ask(kit)` gives the answers' data to compare. A count published
 * through a helper (`totals`, `count`, `installs`, `rate`, `mean`, `placement`) moves under some of the keys; one that
 * never moves was published as it is, unless it is no count (`suppressed`, a coordinate, a threshold). A count on a
 * bound (0 wins, 10 games on the side of minGames, 5 installations) stays there under a key with a chance of about
 * 0.6, so 8 keys took some for steady (review m12); under 32 the chance is 2·10^-7 a count. A group of 5 games of 5
 * installations sits on two bounds at once (its installations not under 5, nor over its published games, which are 5
 * under half the keys): 0.85 a key, 0.6 % under 32 (QA Q16). Its fixture declares its installations through
 * `installations` below, two records each. Returns the paths of the steady numbers with every index as `*`
 * ('rows.*.games'), sorted.
 */
export function steadyNumbers(build, ask, keys = 32) {
  const runs = Array.from({ length: keys }, (_, k) => {
    const kit = build(`${(k + 1).toString(16)}`.repeat(64).slice(0, 64));
    try { return leaves(ask(kit)); } finally { kit.close(); }
  });
  const steady = new Set();
  for (const [path, value] of runs[0]) {
    if (!Number.isSafeInteger(value)) continue;
    if (runs.every(run => run.get(path) === value)) steady.add(path.replace(/(^|\.)\d+(?=\.|$)/g, '$1*'));
  }
  return [...steady].sort();
}

/**
 * The installations of a steadyNumbers fixture (QA Q16): `installs` of them from `from` on, `perInstall` records each
 * made by `make(i, k)` (the i-th installation, its k-th record) and stored through the kit. Two records an
 * installation at least, so no group of every record of its installations sits on 5 games of 5 installations; a group
 * of a part of them (the games won, going first) needs two of each as well.
 */
export function installations(kit, { installs, perInstall = 2, from = 1 }, make) {
  if (!Number.isSafeInteger(perInstall) || perInstall < 2) throw new Error('installations: two records an installation at least (QA Q16)');
  for (let i = 0; i < installs; i++) for (let k = 0; k < perInstall; k++) kit.add(from + i, make(i, k));
}

/** Every leaf of a JSON value by its path ('rows.0.games'). */
function leaves(value, path = '', out = new Map()) {
  if (value !== null && typeof value === 'object') {
    for (const [k, v] of Object.entries(value)) leaves(v, path === '' ? k : `${path}.${k}`, out);
  } else out.set(path, value);
  return out;
}

/** Whether a record of the pool is in a published Constructed window ({patch, window}) on the kit's day. */
export function windowOf(kit, { patch, window }) {
  const w = windowsOf(kit.patches, 'constructed', kit.today).find(x => x.patch === patch && x.window === window);
  return rec => w.has({ patch: rec.patch, day: rec.day ?? kit.today });
}

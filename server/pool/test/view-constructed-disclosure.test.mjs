// TASK-2026-11-26-pro-collection C2, round 2 (review M1, m1; QA): the three Constructed views in one pass, as the pool
// runs them. Each publishes the same records at another level - classes, archetypes, matchups - so the nesting check
// must see the differences between them. Each test works the outcome out by hand, then audits every number the three
// views publish (constructed-audit.mjs): no combination of them is the count of fewer than 5 installations.
import assert from 'node:assert/strict';
import test from 'node:test';
import { ranked } from './records-kit.mjs';
import { audit, auditRecords, cellsOf, exactAudit, publishedGroups } from './constructed-audit.mjs';
import { BUILD, DECKS, archetypesByHand, constructedKit, scenario } from './constructed-records.mjs';

/** An archetypes deriver from fixed names: the deck code names the player's archetype, the first card the opponent's. */
function namer(decks, cards) {
  return Object.freeze({
    name: 'archetypes', order: 20, version: 'disclosure-test-1',
    derive(rec) {
      rec.d.arch = decks[rec.body.deck] ?? null;
      rec.d.oarch = cards[rec.body.oplays?.[0]?.[1]] ?? null;
    },
  });
}

const SPELL = 'SPELLMAGE0001';
const BIG = 'BIGSPELL0001';
const NAMES = namer({ [SPELL]: 'Spell Mage', [BIG]: 'Big Spell Mage' },
  { AGGRO: 'Aggro Paladin', HOLY: 'Holy Paladin', WALL: 'Control Warrior', TEMPO: 'Tempo Rogue' });

/** A pass of the three views over records the audit keeps too. */
function pass(deriver = NAMES) {
  const kit = constructedKit(deriver);
  return { kit, pool: auditRecords(kit, deriver) };
}

/** A Ranked Standard gold MAGE game of the patch going first: the Spell Mage deck unless `o` says otherwise. */
const game = o => ranked({ build: BUILD, cls: 'MAGE', deck: SPELL, first: true, ...o });
/** An opponent of class `ocls` whose first card is `card`. */
const versus = (ocls, card = 'VAGUE') => ({ ocls, oplays: [[1, card]] });
/** `games` games made by `make(res)` over installations from..from+installs-1, half of them won. */
function spread(pool, { games, installs, from }, make) {
  for (let i = 0; i < games; i++) pool.add(from + (i % installs), make(i < games / 2 ? 'W' : 'L'));
}

const cells = (kit, rows) => kit.answer('constructed-matchups', { by: rows }).data.rows.map(r => [r.a, r.b, r.games]);

test('AC13: nothing the three views publish of the AC13 records combines into fewer than 5 installations', () => {
  const { kit, pool } = pass(archetypesByHand);
  scenario(pool);
  kit.refresh();
  // The ties of AC13 (Control Priest with the Coin) are five installations': games minus decided games of a row are
  // its ties, which a reader of both numbers knows, as in C1.
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('review M1, probe 1: the classes\' MAGE minus the published MAGE cells would be MAGE v ROGUE, 3 wins of one installation', () => {
  const { kit, pool } = pass();
  const odd = o => game({ deck: 'ODDMAGE0001', ...o });
  for (let n = 1; n <= 5; n++) pool.add(n, game({ ...versus('PALADIN'), res: 'W' }), odd({ ...versus('PALADIN'), res: 'L' }));
  for (let n = 6; n <= 10; n++) pool.add(n, game({ ...versus('WARRIOR'), res: 'W' }), odd({ ...versus('WARRIOR'), res: 'L' }));
  pool.add(11, game({ ...versus('ROGUE'), res: 'W' }), odd({ ...versus('ROGUE'), res: 'W' }), odd({ ...versus('ROGUE'), res: 'W' }));
  kit.refresh();
  // By hand: MAGE 23 games of 11 installations, 13 won (the classes' row); each installation played Spell Mage and an
  // unrecognised deck, so the tier list's rows (Spell Mage 11, unrecognised 12) cut across the cells. The matchups hold
  // the whole class, {cls}, which their cells split: MAGE v PALADIN 10 of 5, v WARRIOR 10 of 5, v ROGUE 3 of one. The
  // class minus the two published cells would be the ROGUE games: the smaller cell, PALADIN (a tie: the first
  // declared), is hidden, and the rest is 13 games of 6 installations. (The review's records, one deck, are the same
  // records in the tier list and in the cells: there the archetype row hides PALADIN too.)
  assert.deepEqual(kit.answer('constructed-classes').data.rows.map(r => [r.cls, r.games, r.winrate.num]), [['MAGE', 23, 13]]);
  assert.deepEqual(cells(kit, 'class'), [['MAGE', 'WARRIOR', 10]]);
  assert.equal(kit.answer('constructed-matchups', { by: 'class' }).data.suppressed, 2);
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('review M1, probe 2: the classes\' MAGE going first minus the tier list\'s would be the hidden unrecognised decks\' 3 wins', () => {
  const { kit, pool } = pass();
  for (let n = 1; n <= 5; n++) {
    for (const first of [true, true, false, false]) pool.add(n, game({ first, res: 'W' }), game({ first, res: 'L' }));
  }
  for (let n = 6; n <= 10; n++) pool.add(n, game({ deck: 'ODDMAGE0001', first: false, res: 'W' }), game({ deck: 'ODDMAGE0001', first: false, res: 'L' }));
  pool.add(11, ...[1, 2, 3].map(() => game({ deck: 'ODDMAGE0001', res: 'W' })));
  kit.refresh();
  // By hand: MAGE 53 games of 11 installations; going first 23 decided of installations 1-5 and 11 (13 won), with the
  // Coin 30 of 1-10 (15 won): the classes publish both. Spell Mage (1-5): going first 20, 10 won. The tier list holds
  // the class's coin buckets too: MAGE going first minus Spell Mage's would be installation 11's 3 games, so Spell
  // Mage's going first is hidden, and its Coin's with it (its win rate minus them would give going first back). The
  // unrecognised decks going first are installation 11's alone; their Coin's 10 games are their row minus those 3.
  const mage = kit.answer('constructed-classes').data.rows[0];
  assert.deepEqual([mage.first.num, mage.first.den, mage.coin.num, mage.coin.den], [13, 23, 15, 30]);
  assert.deepEqual(kit.answer('constructed-archetypes').data.rows.map(r => [r.arch, r.games, r.first, r.coin]), [['Spell Mage', 40, null, null], [null, 13, null, null]]);
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('review M1, probe 4 (the coordinator\'s probe 3): Spell Mage minus its published archetype cells would be 3 wins of one installation', () => {
  const { kit, pool } = pass();
  for (let n = 1; n <= 5; n++) pool.add(n, game({ ...versus('PALADIN', 'AGGRO'), res: 'W' }), game({ ...versus('PALADIN', 'AGGRO'), res: 'L' }));
  for (let n = 6; n <= 10; n++) pool.add(n, game({ ...versus('WARRIOR', 'WALL'), res: 'W' }), game({ ...versus('WARRIOR', 'WALL'), res: 'L' }));
  pool.add(11, ...[1, 2, 3].map(() => game({ ...versus('ROGUE', 'TEMPO'), res: 'W' })));
  kit.refresh();
  // By hand: Spell Mage 23 games of 11 installations, the tier list's row and the class's. Each class cell is the
  // archetype cell inside it (v Aggro Paladin, v Control Warrior, v Tempo Rogue: 10, 10, 3). The class minus its cells
  // would be the Tempo Rogue games: the cell v PALADIN goes, with Spell Mage v Aggro Paladin, the same records.
  assert.deepEqual(cells(kit, 'archetype'), [['Spell Mage', 'Control Warrior', 10]]);
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('the coordinator\'s probe 3: the archetype row minus its cells is one line, though the cells\' class cell is hidden', () => {
  const { kit, pool } = pass();
  spread(pool, { games: 10, installs: 5, from: 1 }, res => game({ ...versus('PALADIN', 'AGGRO'), res }));
  spread(pool, { games: 10, installs: 5, from: 6 }, res => game({ ...versus('PALADIN', 'HOLY'), res }));
  pool.add(11, game({ ...versus('PALADIN'), res: 'W' }));
  pool.add(12, game({ ...versus('WARRIOR'), res: 'W' }), game({ ...versus('WARRIOR'), res: 'W' }));
  spread(pool, { games: 10, installs: 5, from: 13 }, res => game({ deck: BIG, ...versus('PALADIN'), res }));
  kit.refresh();
  // By hand: Spell Mage 23 games of 12 installations: v Aggro Paladin 10 of 1-5, v Holy Paladin 10 of 6-10, an unclear
  // Paladin (11), two games v WARRIOR (12). Big Spell Mage: 10 games v unclear Paladins (13-17). MAGE v PALADIN, 31
  // games, is hidden (MAGE minus it is installation 12's 2 games), and so is Spell Mage v PALADIN (Spell Mage minus it,
  // the same 2). Each archetype cell passes against Spell Mage (13 games of 7 installations) and against MAGE, but
  // Spell Mage minus both would be installations 11 and 12's 3 games. {cls, arch, oarch}, the same records as an
  // archetype cell, splits the row directly: the smaller cell, v Aggro Paladin (a tie: the first), is hidden.
  assert.deepEqual(cells(kit, 'archetype'), [['Spell Mage', 'Holy Paladin', 10]]);
  assert.deepEqual(kit.answer('constructed-archetypes').data.rows.map(r => [r.arch, r.games]), [['Spell Mage', 23], ['Big Spell Mage', 10]]);
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('a class cell minus its archetype cells is checked along the opponent\'s archetype too', () => {
  const { kit, pool } = pass();
  spread(pool, { games: 10, installs: 5, from: 1 }, res => game({ ...versus('PALADIN', 'AGGRO'), res }));
  spread(pool, { games: 10, installs: 5, from: 6 }, res => game({ ...versus('PALADIN', 'HOLY'), res }));
  pool.add(11, game({ ...versus('PALADIN'), res: 'W' }));
  pool.add(12, game({ deck: BIG, ...versus('PALADIN'), res: 'W' }), game({ deck: BIG, ...versus('PALADIN'), res: 'W' }));
  spread(pool, { games: 10, installs: 5, from: 13 }, res => game({ ...versus('WARRIOR', 'WALL'), res }));
  kit.refresh();
  // By hand: MAGE v PALADIN 23 games of 12 installations: Spell Mage v Aggro Paladin 10 of 1-5, v Holy Paladin 10 of
  // 6-10, v an unclear Paladin 1 (11), Big Spell Mage v unclear Paladins 2 (12). Spell Mage v PALADIN, 21 games, is
  // hidden (the cell minus it is installation 12's 2 games). Both archetype cells pass against Spell Mage and the
  // class cell, but the class cell minus both would be installations 11 and 12's 3 games. Along the opponent's archetype,
  // {cls, ocls, oarch} lies between them: the cell v Aggro Paladin (a tie: the first) goes.
  assert.deepEqual(cells(kit, 'class'), [['MAGE', 'PALADIN', 23], ['MAGE', 'WARRIOR', 10]]);
  assert.deepEqual(cells(kit, 'archetype'), [['Spell Mage', 'Control Warrior', 10], ['Spell Mage', 'Holy Paladin', 10]]);
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('the tier list\'s unrecognised decks are a row of the matchups too: a class cell minus them would be the other decks\' games', () => {
  const { kit, pool } = pass();
  for (let i = 0; i < 18; i++) pool.add(1 + (i % 7), game({ deck: 'ODDMAGE0001', ...versus('PALADIN'), res: i % 2 ? 'L' : 'W' }));
  pool.add(8, game({ ...versus('PALADIN'), res: 'W' }), game({ ...versus('PALADIN'), res: 'W' }));
  spread(pool, { games: 10, installs: 5, from: 9 }, res => game({ res }));
  kit.refresh();
  // By hand: MAGE 30 games of 13 installations: unrecognised decks v PALADIN 18 of 1-7, Spell Mage v PALADIN 2 (8) and
  // 10 games without an opponent's class (9-13). MAGE v PALADIN, 20 games of 8, passes against MAGE (10 of 5); the tier
  // list's rows, unrecognised 18 of 7 and Spell Mage 12 of 6, against the class. But the unrecognised row is all of
  // MAGE v PALADIN without an archetype: the cell minus it would be installation 8's 2 games. The matchups hold that row
  // and the cell's part without an archetype, the same records: both are hidden, and Spell Mage with them (the class
  // minus Spell Mage would give the row back). Before, the tier list listed both rows beside the cell.
  assert.deepEqual(cells(kit, 'class'), [['MAGE', 'PALADIN', 20]]);
  assert.deepEqual(kit.answer('constructed-archetypes').data.rows, []);
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('the matchups hold the slice: with the class hidden, the slice minus a class cell would be 4 installations\' games', () => {
  const { kit, pool } = pass();
  for (let i = 0; i < 12; i++) pool.add(1 + (i % 6), game({ deck: 'ODDMAGE0001', ...versus('WARRIOR'), res: i % 2 ? 'L' : 'W' }));
  pool.add(7, game({ deck: 'ODDMAGE0001', ...versus('PALADIN'), res: 'W' }), game({ deck: 'ODDMAGE0001', ...versus('PALADIN'), res: 'W' }));
  pool.add(8, game({ deck: 'ODDMAGE0001', res: 'W' }), game({ deck: 'ODDMAGE0001', res: 'L' }));
  for (let i = 0; i < 6; i++) pool.add(10 + (i % 2), game({ cls: 'PRIEST', deck: DECKS.control, res: 'L' }));
  kit.refresh();
  // By hand: the slice 22 games of 10 installations: MAGE 16 of 8 (v WARRIOR 12 of 1-6, v PALADIN 2 of 7, no opponent's
  // class 2 of 8) and PRIEST 6 of 2. The slice minus MAGE is PRIEST's 6 games: the class is hidden, in every view. MAGE v
  // WARRIOR passes against the hidden class's slice only if the matchups hold the slice: the slice minus it is 10 games
  // of 4 installations, so it is hidden too.
  assert.deepEqual(kit.answer('constructed-classes').data.rows, []);
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'class' }).data, { suppressed: 2, rows: [] });
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

test('a group and its decided games share their fate without ties: the row minus its win rate going first is not the Coin games', () => {
  const { kit, pool } = pass();
  [3, 3, 3, 2, 2].forEach((k, i) => { for (let j = 0; j < k; j++) pool.add(1 + i, game({ first: true, res: j % 2 ? 'L' : 'W' })); });
  [3, 3, 2].forEach((k, i) => { for (let j = 0; j < k; j++) pool.add(6 + i, game({ first: false, res: j % 2 ? 'L' : 'W' })); });
  [2, 2, 1].forEach((k, i) => { for (let j = 0; j < k; j++) pool.add([9, 10, 14][i], game({ deck: 'ODDMAGE0001', res: 'W' })); });
  [3, 3, 2].forEach((k, i) => { for (let j = 0; j < k; j++) pool.add(11 + i, game({ cls: 'PRIEST', deck: DECKS.control, res: 'L' })); });
  kit.refresh();
  // By hand: no ties, so every group is its own decided games. The slice 34 games of 14 installations: MAGE 26 of 11
  // (Spell Mage going first 13 of 1-5, with the Coin 8 of 6-8; unrecognised decks 5 of 9, 10, 14), PRIEST 8 of 3. The
  // slice minus MAGE is PRIEST's 8 games: MAGE is hidden. Spell Mage, 21 games, passes against the slice (13 games of 6
  // installations); minus its 13 going first it would be the Coin's 8 games of 3 installations, so going first is
  // hidden. Both sets of groups, all games and decided games, have the slice and the coin buckets: the check gives them
  // the same fate. Before, the decided games had no slice: MAGE's decided games stayed, hid Spell Mage's (MAGE minus
  // them, 5 games), and its going first stayed beside the row's 21 games.
  assert.deepEqual(kit.answer('constructed-archetypes').data.rows.map(r => [r.arch, r.games, r.winrate.num, r.first, r.coin]), [['Spell Mage', 21, 13, null, null]]);
  assert.deepEqual(audit(pool, publishedGroups(kit)), []);
});

/** A seeded generator (mulberry32): the same pools on every run. */
function random(seed) {
  let a = seed;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

test('random small pools through the three views: no combination of the published numbers is fewer than 5 installations', () => {
  // Pools of 6 to 14 installations, silver and gold, each installation one or two runs of 1 to 4 games, won or lost: the
  // tier list's shape (two classes of two archetypes and unrecognised decks), the class table's (opponents' classes,
  // games without one), the matchups' (archetypes on both sides). The audit is exact: a reader is not told which cells
  // are empty. Ties are out: a row's ties are its games minus its decided games, published as in C1.
  const opp = (ocls, card) => (card === 'X' ? `${ocls}-X` : card === 'Y' ? `${ocls}-Y` : null);
  const names = shape => Object.freeze({
    name: 'archetypes', order: 20, version: 'random-1',
    derive(rec) {
      const own = shape === 'tiers' ? `${rec.body.cls}-` : '';
      rec.d.arch = rec.body.deck === 'ARCHA0001' ? `${own}A1` : rec.body.deck === 'ARCHB0001' ? `${own}A2` : null;
      rec.d.oarch = typeof rec.body.ocls === 'string' ? opp(rec.body.ocls, rec.body.oplays?.[0]?.[1]) : null;
    },
  });
  const shapes = {
    tiers: { draw: pick => ({ cls: pick(['MAGE', 'PRIEST']), deck: pick(['ARCHA0001', 'ARCHB0001', 'NONE0001']) }),
      cells: { classes: ['MAGE', 'PRIEST'], archsOf: cls => (cls === 'HUNTER' ? [] : [`${cls}-A1`, `${cls}-A2`]), opponents: [[null, null]] } },
    classes: { draw: pick => ({ cls: pick(['MAGE', 'PRIEST']), deck: pick(['ARCHA0001', 'NONE0001']), ocls: pick(['PALADIN', 'WARRIOR', undefined]), oplays: [[1, pick(['X', 'Z'])]] }),
      cells: { classes: ['MAGE', 'PRIEST'], archsOf: () => ['A1'], opponents: [['PALADIN', 'PALADIN-X'], ['PALADIN', null], ['WARRIOR', 'WARRIOR-X'], ['WARRIOR', null], [null, null]] } },
    matchups: { draw: pick => ({ cls: 'MAGE', deck: pick(['ARCHA0001', 'ARCHB0001', 'NONE0001']), ocls: pick(['PALADIN', 'WARRIOR']), oplays: [[1, pick(['X', 'Y', 'Z'])]] }),
      cells: { classes: ['MAGE'], archsOf: () => ['A1', 'A2'],
        opponents: ['PALADIN', 'WARRIOR'].flatMap(o => [[o, `${o}-X`], [o, `${o}-Y`], [o, null]]) } },
  };
  for (const [shape, { draw, cells: domain }] of Object.entries(shapes)) {
    for (let seed = 1; seed <= 100; seed++) {
      const next = random(seed);
      const pick = list => list[Math.floor(next() * list.length)];
      const { kit, pool } = pass(names(shape));
      const installs = 6 + Math.floor(next() * 9);
      for (let n = 1; n <= installs; n++) {
        for (let run = 1 + Math.floor(next() * 2); run > 0; run--) {
          const g = { rank: pick(['silver', 'gold']), ...draw(pick), first: next() < 0.5 };
          for (let k = 1 + Math.floor(next() * 4); k > 0; k--) pool.add(n, ranked({ build: BUILD, ...g, res: next() < 0.5 ? 'W' : 'L' }));
        }
      }
      kit.refresh();
      const found = exactAudit(pool, cellsOf(kit, { ...domain, patch: '34.2.0' }), publishedGroups(kit));
      assert.deepEqual(found, [], `${shape}, seed ${seed}`);
    }
  }
});

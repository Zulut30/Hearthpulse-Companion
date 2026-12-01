// TASK-2026-11-26-pro-collection C2, AC13: matchups (view constructed-matchups, metric constructed.matchup, rules
// cons-matchup-1), class by class and archetype by archetype, from the recording player's side. The opponent's
// archetype is the server's (rec.d.oarch); every record of the AC13 scenario also carries a client guess `oarch:
// "Aggro Paladin"`, which no number below may follow. Expectations are worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as archetypes from '../node/records/derive/archetypes.mjs';
import * as view from '../node/records/views/constructed-matchups.mjs';
import * as classes from '../node/records/views/constructed-classes.mjs';
import { createStats } from '../node/records/stats.mjs';
import { ranked, recordsKit } from './records-kit.mjs';
import { BUILD, DECKS, PATCHES, archetypesByHand, caseRecords, golden, rateByHand, scenario } from './constructed-records.mjs';

const HIDDEN = { suppressed: null, rows: [] };
const kitOf = () => recordsKit({ views: [view, classes], derivers: [archetypesByHand], patches: PATCHES });
const row = (a, b, games, installs, [won, decided]) => ({ a, b, games, installs, winrate: rateByHand(won, decided), quality: decided >= 10 ? 'ok' : 'small_sample' });

test('AC13: class by class and archetype by archetype by hand; a pair without 5 installations is not published', () => {
  const kit = kitOf();
  scenario(kit);
  kit.refresh();
  // Class by class (constructed-records.mjs), cells in (a, b) order:
  // - MAGE v PALADIN: Spell Mage F W, F L and the unrecognised MAGE's four games of installations 1-5: 30 games, 10 won.
  // - MAGE v WARRIOR: Spell Mage's two Coin games, both won: 10 of 10.
  // - PRIEST v PALADIN: F W and C L of installations 6-10: 5 of 10. PRIEST v WARRIOR: F W and the tie: 5 won of 5
  //   decided, 10 games: counts only.
  // - ROGUE v PALADIN: 5 won of 5. ROGUE v WARRIOR (installations 13-15) and ROGUE v DRUID (11, 12): under 5
  //   installations, suppressed.
  const byClass = kit.answer('constructed-matchups', { by: 'class' });
  assert.deepEqual([byClass.available, byClass.rulesVersion], [true, 'cons-matchup-1']);
  assert.deepEqual(byClass.data, {
    suppressed: 2, rows: [
      row('MAGE', 'PALADIN', 30, 5, [10, 30]), row('MAGE', 'WARRIOR', 10, 5, [10, 10]), row('PRIEST', 'PALADIN', 10, 5, [5, 10]),
      row('PRIEST', 'WARRIOR', 10, 5, [5, 5]), row('ROGUE', 'PALADIN', 5, 5, [5, 5]),
    ],
  });

  // Archetype by archetype: only games in which both archetypes are known (the unrecognised MAGE and ROGUE decks, and
  // the opponents who showed only TEST_VAGUE, are in the class matrix only).
  // - Spell Mage v Aggro Paladin: F W and F L of installations 1-5: 5 of 10. MAGE v PALADIN minus it is the 20
  //   unrecognised MAGE games of 5 installations: it stays.
  // - Spell Mage v Control Warrior: the Coin W against the wall, 5 games of 5 installations; MAGE v WARRIOR minus it is
  //   the 5 games against a WARRIOR that showed nothing clear: under 10, so the nesting check hides it (suppressed).
  //   Read from the client's guess, every Spell Mage game would be against Aggro Paladin: 20 games, 15 won.
  // - Control Priest v Aggro Paladin: 5 of 10, the whole PRIEST v PALADIN cell; v Control Warrior: 5 of 5 decided.
  const byArchetype = kit.answer('constructed-matchups', { by: 'archetype' });
  assert.deepEqual(byArchetype.data, {
    suppressed: 1, rows: [
      row('Control Priest', 'Aggro Paladin', 10, 5, [5, 10]), row('Control Priest', 'Control Warrior', 10, 5, [5, 5]),
      row('Spell Mage', 'Aggro Paladin', 10, 5, [5, 10]),
    ],
  });
  assert.deepEqual(kit.answer('constructed-matchups').data, byArchetype.data, 'without `by`, archetype by archetype');

  for (const query of [{ fmt: 'wild' }, { fmt: 'wild', by: 'class' }, { rank: 'silver', by: 'class' }]) {
    assert.deepEqual(kit.answer('constructed-matchups', query).data, HIDDEN, JSON.stringify(query));
  }
  for (const by of ['deck', 'CLASS', '']) assert.equal(kit.request('constructed-matchups', { by }).status, 400, by);
  golden('constructed-matchups', [
    { query: { fmt: 'standard', rank: 'all', by: 'archetype' }, answer: byArchetype },
    { query: { fmt: 'standard', rank: 'all', by: 'class' }, answer: byClass },
  ]);
});

test('a record without the opponent\'s class is in no matrix, but in the classes; one archetype unknown keeps a game in the class matrix only', () => {
  const kit = kitOf();
  const game = o => ranked({ build: BUILD, first: true, cls: 'MAGE', deck: DECKS.spell, ocls: 'PALADIN', oplays: [[1, 'TEST_AGGRO']], ...o });
  for (let n = 1; n <= 5; n++) kit.add(n, game({}), game({}), game({ ocls: undefined }), game({ oplays: [[1, 'TEST_VAGUE']] }));
  kit.refresh();
  // MAGE: 20 games. MAGE v PALADIN: 15 (the 5 without ocls are in no cell). Spell Mage v Aggro Paladin: 10; the class
  // cell minus it is the 5 games whose opponent showed nothing clear, under 10 games: hidden.
  assert.equal(kit.answer('constructed-classes').data.rows[0].games, 20);
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'class' }).data.rows.map(r => [r.a, r.b, r.games]), [['MAGE', 'PALADIN', 15]]);
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'archetype' }).data, { suppressed: 1, rows: [] });
});

test('a matrix under 5 installations publishes nothing, while the other matrix of the slice does', () => {
  const kit = kitOf();
  const game = o => ranked({ build: BUILD, first: true, cls: 'MAGE', ocls: 'PALADIN', oplays: [[1, 'TEST_AGGRO']], ...o });
  for (let n = 1; n <= 4; n++) kit.add(n, game({ deck: DECKS.spell }), game({ deck: DECKS.spell }), game({ deck: DECKS.spell }));
  for (let n = 5; n <= 6; n++) kit.add(n, game({ deck: DECKS.rogue }), game({ deck: DECKS.rogue }));
  kit.refresh();
  // The archetype matrix holds the 12 Spell Mage games of installations 1-4 only: it publishes nothing, not even a
  // suppressed count. The class matrix holds 16 games of 6 installations.
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'archetype' }).data, HIDDEN);
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'class' }).data.rows.map(r => [r.a, r.b, r.games, r.installs]), [['MAGE', 'PALADIN', 16, 6]]);
});

test('the groups the view declares: each class cell, and each archetype cell inside its class cell by one pair coordinate', () => {
  const stats = createStats();
  const acc = view.start();
  const rec = (iid, d) => ({ iid, fmt: 'standard', ranks: ['all'], coin: ['any'], body: { cls: 'MAGE', ocls: 'PALADIN', res: 'W' }, d });
  view.add(acc, rec('i1', { arch: 'Spell Mage', oarch: 'Aggro Paladin' }), { stats });
  view.add(acc, rec('i2', { arch: 'Spell Mage', oarch: null }), { stats });
  assert.deepEqual(view.nesting, { pair: 'split' });
  assert.deepEqual(view.groups(acc).map(g => [g.coords, g.games]), [
    [{ fmt: 'standard', rank: 'all', cls: 'MAGE', ocls: 'PALADIN' }, 2],
    [{ fmt: 'standard', rank: 'all', cls: 'MAGE', ocls: 'PALADIN', pair: '["Spell Mage","Aggro Paladin"]' }, 1],
  ]);
});

test('the real archetypes deriver names the cells: each Ranked case of the B1 fixture recorded by ten installations', () => {
  const kit = recordsKit({ views: [view], derivers: [caseRecords.deck, archetypes] });
  const expected = caseRecords.add(kit, 10);
  kit.refresh();
  // As in the tier list's test: nothing is hidden, so each cell is 10 × its cases. By archetype, the opponent's
  // archetype is what derive/archetypes.mjs reads from the cards the opponent showed (the golden answers of B1).
  for (const fmt of ['standard', 'wild']) {
    const cells = by => Object.fromEntries(kit.answer('constructed-matchups', { fmt, by }).data.rows.map(r => [`${r.a}|${r.b}`, r.games]));
    const times10 = map => Object.fromEntries([...map].map(([cell, n]) => [cell, 10 * n]));
    assert.deepEqual(cells('class'), times10(expected[fmt].classPairs), `${fmt} by class`);
    assert.deepEqual(cells('archetype'), times10(expected[fmt].archetypePairs), `${fmt} by archetype`);
    assert.ok(expected[fmt].archetypePairs.size >= 5, `${fmt}: archetype pairs`);
  }
});

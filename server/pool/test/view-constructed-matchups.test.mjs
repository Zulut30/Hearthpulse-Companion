// TASK-2026-11-26-pro-collection C2, AC13: matchups (view constructed-matchups, metric constructed.matchup, rules
// cons-matchup-1), class by class and archetype by archetype, from the recording player's side. The opponent's
// archetype is the server's (rec.d.oarch); every record of the AC13 scenario also carries a client guess `oarch:
// "Aggro Paladin"`, which no number below may follow. Expectations are worked out by hand.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as archetypes from '../node/records/derive/archetypes.mjs';
import * as view from '../node/records/views/constructed-matchups.mjs';
import { createStats } from '../node/records/stats.mjs';
import { ranked, recordsKit } from './records-kit.mjs';
import { BUILD, DECKS, caseRecords, constructedKit, golden, rateByHand, scenario } from './constructed-records.mjs';

const HIDDEN = { suppressed: null, rows: [] };
/** A cell: its win rate by hand from [won, decided], or null when the nesting check hid the decided games. */
const row = (a, b, games, installs, wl) => ({ a, b, games, installs, winrate: wl && rateByHand(...wl), quality: wl?.[1] >= 10 ? 'ok' : 'small_sample' });

test('AC13: class by class and archetype by archetype by hand; a pair without 5 installations is not published', () => {
  const kit = constructedKit();
  scenario(kit);
  kit.refresh();
  // Class by class (constructed-records.mjs), cells in (a, b) order, in a pass with the classes and the tier list, as in
  // the pool. A win rate stands on its decided games (W or L), a group of the nesting check.
  // - MAGE v PALADIN: Spell Mage F W, F L and the unrecognised MAGE's four games of installations 1-5: 30 games, 10 won.
  // - MAGE v WARRIOR: Spell Mage's two Coin games, both won: 10 of 10.
  // - PRIEST v PALADIN: F W and C L of installations 6-10, 10 games; PRIEST v WARRIOR: F W and the tie, 10 games. Win
  //   rates: PRIEST's 15 decided games minus PALADIN's 10 are WARRIOR's 5, under 10 games, so PALADIN's decided games are
  //   hidden. They are all of the cell's games (no tie): the same records, one fate (A6 round 4), so the cell goes with
  //   them, and then WARRIOR's, else PRIEST's 20 games minus PALADIN's would give PALADIN's back.
  // - ROGUE v PALADIN: ROGUE's 10 games minus its 5 are the 5 against WARRIOR and DRUID: hidden. ROGUE v WARRIOR
  //   (installations 13-15) and ROGUE v DRUID (11, 12): under 5 installations. Suppressed: 5.
  const byClass = kit.answer('constructed-matchups', { by: 'class' });
  assert.deepEqual([byClass.available, byClass.rulesVersion], [true, 'cons-matchup-1']);
  assert.deepEqual(byClass.data, {
    suppressed: 5, rows: [row('MAGE', 'PALADIN', 30, 5, [10, 30]), row('MAGE', 'WARRIOR', 10, 5, [10, 10])],
  });

  // Archetype by archetype: only games in which both archetypes are known (the unrecognised MAGE and ROGUE decks, and
  // the opponents who showed only TEST_VAGUE, are in the class matrix only).
  // - Spell Mage v Aggro Paladin: F W and F L of installations 1-5: 5 of 10. MAGE v PALADIN minus it is the 20
  //   unrecognised MAGE games of 5 installations: it stays.
  // - Spell Mage v Control Warrior: the Coin W against the wall, 5 games of 5 installations; MAGE v WARRIOR minus it is
  //   the 5 games against a WARRIOR that showed nothing clear: under 10, so the nesting check hides it (suppressed).
  //   Read from the client's guess, every Spell Mage game would be against Aggro Paladin: 20 games, 15 won.
  // - Control Priest v Aggro Paladin and v Control Warrior: the same records as PRIEST's two cells, hidden with them.
  //   Suppressed: 3.
  const byArchetype = kit.answer('constructed-matchups', { by: 'archetype' });
  assert.deepEqual(byArchetype.data, { suppressed: 3, rows: [row('Spell Mage', 'Aggro Paladin', 10, 5, [5, 10])] });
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
  const kit = constructedKit();
  const game = o => ranked({ build: BUILD, first: true, cls: 'MAGE', deck: DECKS.spell, ocls: 'PALADIN', oplays: [[1, 'TEST_AGGRO']], ...o });
  for (let n = 1; n <= 5; n++) kit.add(n, game({}), game({}), game({ ocls: undefined }), game({ oplays: [[1, 'TEST_VAGUE']] }));
  kit.refresh();
  // MAGE: 20 games. MAGE v PALADIN: 15 (the 5 without ocls are in no cell): MAGE minus it, the classes' row minus the
  // cell, would be those 5 games, under 10: the cell is hidden. The class matrix's records are those 15 games too, its
  // only cell's: one fate (A6 round 4), so the matrix answers as one nobody played. Spell Mage v Aggro Paladin: 10; the
  // class cell minus it (the 5 whose opponent showed nothing clear) is hidden with the cell, and against the wider
  // groups it passes: Spell Mage minus it is 10 games of 5 installations, the 5 without ocls and the 5 unclear.
  assert.equal(kit.answer('constructed-classes').data.rows[0].games, 20);
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'class' }).data, HIDDEN);
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'archetype' }).data, { suppressed: 0, rows: [row('Spell Mage', 'Aggro Paladin', 10, 5, [10, 10])] });
});

test('a matrix under 5 installations publishes nothing, while the other matrix of the slice does', () => {
  const kit = constructedKit();
  const game = o => ranked({ build: BUILD, first: true, cls: 'MAGE', ocls: 'PALADIN', oplays: [[1, 'TEST_AGGRO']], ...o });
  for (let n = 1; n <= 4; n++) kit.add(n, game({ deck: DECKS.spell }), game({ deck: DECKS.spell }), game({ deck: DECKS.spell }));
  for (let n = 5; n <= 6; n++) kit.add(n, game({ deck: DECKS.rogue }), game({ deck: DECKS.rogue }));
  kit.refresh();
  // The archetype matrix holds the 12 Spell Mage games of installations 1-4 only: it publishes nothing, not even a
  // suppressed count. The class matrix holds 16 games of 6 installations.
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'archetype' }).data, HIDDEN);
  assert.deepEqual(kit.answer('constructed-matchups', { by: 'class' }).data.rows.map(r => [r.a, r.b, r.games, r.installs]), [['MAGE', 'PALADIN', 16, 6]]);
});

test('the groups the view declares: the matrices\' records, and on the lattice the slice, class, archetype row, class cell, archetype cell and the groups between, with their decided games', () => {
  const stats = createStats();
  const acc = view.start();
  const rec = (iid, body, d) => ({ iid, fmt: 'standard', ranks: ['all'], coin: ['any'], body: { cls: 'MAGE', res: 'W', ...body }, d });
  view.add(acc, rec('i1', { ocls: 'PALADIN' }, { arch: 'Spell Mage', oarch: 'Aggro Paladin' }), { stats });
  view.add(acc, rec('i2', { ocls: 'PALADIN', res: 'T' }, { arch: null, oarch: 'Aggro Paladin' }), { stats });
  view.add(acc, rec('i3', {}, { arch: 'Spell Mage', oarch: 'Aggro Paladin' }), { stats });
  assert.deepEqual(view.nesting, { cls: 'split', arch: 'split', ocls: 'split', oarch: 'split' });
  // i1 is in every group; i2 (a tie, an unrecognised deck) in no decided games and no archetype cell; i3 has no
  // opponent's class, so no cell and no opponent's archetype, whatever the deriver named. `by` is no coordinate.
  const at = (coords, games, decided) => [[{ fmt: 'standard', rank: 'all', ...coords }, games], [{ fmt: 'standard', rank: 'all', ...coords, n: 'wl' }, decided]];
  const spell = { cls: 'MAGE', arch: 'Spell Mage' };
  assert.deepEqual(view.groups(acc).map(g => [g.coords, g.games]), [
    [{ fmt: 'standard', rank: 'all', n: 'class-matrix' }, 2], [{ fmt: 'standard', rank: 'all', n: 'archetype-matrix' }, 1],
    ...at({}, 3, 2), ...at({ cls: 'MAGE' }, 3, 2), ...at({ cls: 'MAGE', ocls: 'PALADIN' }, 2, 1),
    ...at({ cls: 'MAGE', ocls: 'PALADIN', oarch: 'Aggro Paladin' }, 2, 1),
    ...at(spell, 2, 2), ...at({ ...spell, ocls: 'PALADIN' }, 1, 1), ...at({ ...spell, ocls: 'PALADIN', oarch: 'Aggro Paladin' }, 1, 1),
    ...at({ ...spell, oarch: 'Aggro Paladin' }, 1, 1),
    ...at({ cls: 'MAGE', arch: null }, 1, 0), ...at({ cls: 'MAGE', arch: null, ocls: 'PALADIN' }, 1, 0),
  ]);
  // The groups pass the foundation's own check of a declaration: nothing outside the group said to hold it.
  assert.equal(stats.nest(view.groups(acc).map(group => ({ window: { patch: 'unknown', window: '30d' }, group })), view.nesting), 0);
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

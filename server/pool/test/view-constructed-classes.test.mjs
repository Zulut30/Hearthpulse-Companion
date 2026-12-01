// TASK-2026-11-26-pro-collection C2, AC13: classes (view constructed-classes, metric constructed.class, rules
// cons-class-1). Every expectation is worked out by hand from the records of constructed-records.mjs or of the test.
import assert from 'node:assert/strict';
import test from 'node:test';
import { REBUILD_AFTER_DELETION } from '../node/records/index.mjs';
import { createStats } from '../node/records/stats.mjs';
import * as view from '../node/records/views/constructed-classes.mjs';
import { TODAY, ranked, recordsKit } from './records-kit.mjs';
import { auditRecords, cellsOf, exactAudit, publishedGroups } from './constructed-audit.mjs';
import { BUILD, DECKS, PATCHES, archetypesByHand, constructedKit, golden, rateByHand, scenario } from './constructed-records.mjs';

const HIDDEN = { games: null, installs: null, quality: 'small_sample', rows: [] };
const kitOf = () => recordsKit({ views: [view], derivers: [archetypesByHand], patches: PATCHES });
/** A Ranked Standard gold MAGE game of the patch. */
const game = o => ranked({ build: BUILD, ...o });

test('AC13: classes by hand: games, share of the slice, win rate, going first and with the Coin; no suppressed count', () => {
  const kit = constructedKit();
  scenario(kit);
  kit.refresh();
  const answer = kit.answer('constructed-classes');
  assert.deepEqual([answer.available, answer.rulesVersion], [true, 'cons-class-1']);
  // 70 games of 15 installations (constructed-records.mjs), with the tier list and the matchups in the pass, as in the
  // pool. A win rate stands on its decided games (W or L), a group of the nesting check. MAGE: Spell Mage and its
  // unrecognised decks, 40 games of installations 1-5, no ties: 15 + 5 won of 40; going first 5 + 5 of 20, with the
  // Coin 10 + 0 of 20. PRIEST: 10 won, 5 lost, 5 ties of 20: 10 of 15. Its decided games are 10 going first and 5 with
  // the Coin: the decided games minus those going first would be the Coin's 5, under 10 games, so going first is hidden;
  // then the Coin's go too, else the win rate minus them would give going first back. ROGUE: 5 of 10, its 5 games
  // going first and 5 with the Coin hidden the same way. A row with a null number is small_sample (QA Q1). Shares of
  // the 70: 40, 20, 10. Nothing is rankable at these counts: the classes go by games.
  const data = answer.data;
  assert.deepEqual(data, {
    games: 70, installs: 15, quality: 'ok', rows: [
      { cls: 'MAGE', games: 40, installs: 5, winrate: rateByHand(20, 40), share: rateByHand(40, 70), first: rateByHand(10, 20), coin: rateByHand(10, 20), quality: 'ok' },
      { cls: 'PRIEST', games: 20, installs: 5, winrate: rateByHand(10, 15), share: rateByHand(20, 70), first: null, coin: null, quality: 'small_sample' },
      { cls: 'ROGUE', games: 10, installs: 5, winrate: rateByHand(5, 10), share: rateByHand(10, 70), first: null, coin: null, quality: 'small_sample' },
    ],
  });
  assert.equal(Object.hasOwn(data, 'suppressed'), false, 'contract K5: the class view counts no suppressed rows');
  assert.deepEqual(kit.answer('constructed-classes', { fmt: 'wild' }).data, HIDDEN, 'the Wild slice of three installations publishes nothing');
  assert.deepEqual(kit.answer('constructed-classes', { rank: 'd4-1' }).data, HIDDEN);
  golden('constructed-classes', [{ query: { fmt: 'standard', rank: 'all' }, answer }]);
});

test('coin: the win rate minus the win rate going first would give the Coin games of one installation, so going first is hidden', () => {
  const kit = kitOf();
  for (let n = 1; n <= 5; n++) kit.add(n, game({ first: true, res: 'W' }), game({ first: true, res: 'L' }));
  kit.add(6, game({ first: false, res: 'W' }), game({ first: false, res: 'W' }));
  kit.refresh();
  // MAGE: 12 games of 6 installations, 7 won. Going first: 10 games of 5 installations, 5 won; published, it would leave
  // 2 of 2 for installation 6's games with the Coin. The nesting check hides it; the Coin part has one installation.
  const [mage] = kit.answer('constructed-classes').data.rows;
  assert.deepEqual([mage.games, mage.installs, mage.winrate, mage.first, mage.coin], [12, 6, rateByHand(7, 12), null, null]);
});

test('coin: a game without first counts in the win rate and the share; the rest after first and Coin hides the smaller part', () => {
  const kit = kitOf();
  for (let n = 1; n <= 5; n++) kit.add(n, game({ first: true }), game({ first: true }), game({ first: true, res: 'L' }));
  for (let n = 6; n <= 10; n++) kit.add(n, game({ first: false }), game({ first: false, res: 'L' }));
  kit.add(11, game({ first: undefined }));
  kit.refresh();
  // MAGE: 26 games of 11 installations, 16 won: first 15 games of 5 (10 won), Coin 10 of 5 (5 won), and one game of
  // installation 11 without the field. Each pair passes (the row minus first is 11 games of 6 installations, minus the
  // Coin 16 of 6); the rest after both is that one game, so the smaller part, the Coin's 10, is hidden as well.
  const [mage] = kit.answer('constructed-classes').data.rows;
  assert.deepEqual([mage.games, mage.installs, mage.winrate, mage.share, mage.first, mage.coin],
    [26, 11, rateByHand(16, 26), rateByHand(26, 26), rateByHand(10, 15), null]);
});

test('an installation keeps its number in every window of the pass: the last 7 days are compared with the patch install by install', () => {
  const kit = kitOf();
  kit.add(1, game({ day: TODAY - 9 }));
  for (let i = 0; i < 9; i++) kit.add(2, game({ day: TODAY - 8 }));
  for (let n = 3; n <= 7; n++) kit.add(n, game({}), game({}));
  assert.deepEqual(kit.refresh().failed, []);
  // The patch (and its 30 days): 20 games of 7 installations; the 7 days: 10 games of installations 3-7. The patch
  // minus the 7 days is 10 games of installations 1 and 2: the 7 days are hidden. Numbered per window, installation 3
  // of the 7 days would be compared with installation 1 of the patch, which has fewer records: the view would fail.
  assert.deepEqual(kit.answer('constructed-classes', { window: '7d' }).data, HIDDEN);
  const patch = kit.answer('constructed-classes').data;
  assert.deepEqual([patch.games, patch.installs, patch.rows.map(r => [r.cls, r.games])], [20, 7, [['MAGE', 20]]]);
});

test('a forget withdraws the classes; the pass after the pause counts without that installation', () => {
  const kit = kitOf();
  scenario(kit);
  kit.refresh();
  kit.forget(15);
  assert.equal(kit.answer('constructed-classes').reason, 'rebuilding');
  kit.advance(REBUILD_AFTER_DELETION);
  assert.equal(kit.refresh().built, true);
  // Installation 15 had two ROGUE games: ROGUE is 8 games of 4 installations, under the threshold. The slice minus MAGE
  // and PRIEST would be those 8 games: the smaller class, PRIEST (20 games), is hidden as well, and the rest is 28
  // games of 9 installations.
  const data = kit.answer('constructed-classes').data;
  assert.deepEqual([data.games, data.installs, data.rows.map(r => r.cls)], [68, 14, ['MAGE']]);
});

test("review m1: the decided games are a group; all ranks minus gold would be one installation's 2 wins of 2 games", () => {
  const kit = constructedKit();
  const pool = auditRecords(kit, archetypesByHand);
  const spell = o => game({ deck: DECKS.spell, first: true, ...o });
  for (let n = 1; n <= 5; n++) pool.add(n, spell({ res: 'W' }), spell({ res: 'L' }));
  for (let n = 6; n <= 10; n++) pool.add(n, spell({ rank: 'silver', res: 'T' }), spell({ rank: 'silver', res: 'T' }));
  pool.add(11, spell({ rank: 'silver', res: 'W' }), spell({ rank: 'silver', res: 'W' }));
  kit.refresh();
  // By hand: all ranks 22 games of 11 installations, 12 decided (installations 1-5 and 11), 7 won; gold 10 games of 1-5,
  // all decided, 5 won; silver 12 games, 10 ties of 6-10 and installation 11's 2 wins. All minus gold is 12 games of 6
  // installations, but its decided games minus gold's are installation 11's 2: gold's decided games are hidden, and its
  // win rate with them (before, 7 of 12 minus 5 of 10 gave 2 wins of 2). Silver's 2 decided games are one installation's.
  const row = rank => kit.answer('constructed-classes', { rank }).data.rows.map(r => [r.games, r.winrate]);
  assert.deepEqual([row('all'), row('gold'), row('silver')], [[[22, rateByHand(7, 12)]], [[10, null]], [[12, null]]]);
  // Games minus decided games is a row's ties, published as in C1 (a tie must not hide a win rate). Whether gold has
  // any, a reader cannot tell: the audit that does not know which cells are empty finds nothing.
  const cells = cellsOf(kit, { classes: ['MAGE'], archsOf: cls => (cls === 'MAGE' ? ['Spell Mage'] : []), opponents: [[null, null]], patch: '34.2.0' });
  assert.deepEqual(exactAudit(pool, cells, publishedGroups(kit)), []);
});

test("review n1: an installation's number belongs to its pass; the record asked for last is numbered afresh in a new pass", () => {
  const rec = iid => ({ iid, fmt: 'standard', ranks: ['all'], coin: ['any', 'first'], body: { cls: 'MAGE', res: 'W' }, d: {} });
  const [first, second] = [createStats(), createStats()];
  const [a, b] = [rec('a'), rec('b')];
  view.add(view.start(), a, { stats: first });
  view.add(view.start(), b, { stats: first });
  const acc = view.start();
  view.add(acc, b, { stats: second });
  // b is installation 1 of the first pass and the first of the second: number 0 there, not the 1 asked for just before.
  assert.deepEqual([...view.groups(acc)[0].installs.keys()], [0]);
});

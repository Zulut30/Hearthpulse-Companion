// The 6th element of a Battlegrounds choice (TASK-2026-12-02-bg-overlay-redesign AC11a, contract K2): the main tribe of
// the player's own board when the choice opened, [tribe, n, size], through POST /v1/events of the shared code on the
// real schema. A valid one is stored, a bad one is dropped by itself and its choice kept, a choice of 5 elements is
// taken as before, and a Constructed choice keeps 5.
import assert from 'node:assert/strict';
import test from 'node:test';
import worker from '../src/index.js';
import { openDatabase } from '../node/sqlite.mjs';

const IID = 'd'.repeat(32);
let sequence = 0;
const id = () => (0x7ab1e000 + ++sequence).toString(16).padStart(32, '0');

// The Timewarped tavern of the owner's log of 2026-12-02 (11:15:48): five cards, one taken.
const OFFER = ['BG37_Giant_805', 'BG37_Giant_911', 'BG34_Treasure_610', 'BG34_Giant_202', 'BG37_HeroPowerSpell_000'];
const tavern = table => [9, 'discover', 'BG34_BlackMarket', OFFER, ['BG37_Giant_911'], ...(table === undefined ? [] : [table])];
const bg = (choices, o = {}) => ({ id: id(), mode: 'bg', res: 'W', bg: { placement: 3, mmr: 6500, choices }, ...o });

function pool() {
  const store = openDatabase(':memory:');
  const post = (path, body) => worker.fetch(new Request(`https://pool.test${path}`, {
    method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body),
  }), { DB: store.DB }, {});
  const stored = recordId => JSON.parse(store.sqlite.prepare('SELECT body FROM e WHERE id = ?').get(recordId).body);
  return { post, stored };
}

test('AC11a: a valid table is stored as the 6th element of its choice', async () => {
  const p = pool();
  const tables = [['MECHANICAL', 4, 6], ['MIXED', 0, 3], ['BEAST', 7, 7], ['UNDEAD', 1, 1], ['ABERRATION', 2, 5]];
  const games = tables.map(t => bg([tavern(t)]));
  const answer = await p.post('/v1/events', { v: 1, iid: IID, games });
  assert.deepEqual(await answer.json(), { ok: true, stored: games.length });
  for (const [i, g] of games.entries()) assert.deepEqual(p.stored(g.id).bg.choices, [tavern(tables[i])], JSON.stringify(tables[i]));
});

test('AC11a: a choice of 5 elements from an older app is stored as before', async () => {
  const p = pool();
  const discover = [4, 'discover', 'BG25_032', ['BG24_017', 'BG26_174', 'BG25_039'], ['BG26_174']];
  const g = bg([tavern(), discover, [6, 'discover', 'BG34_BlackMarket', OFFER, ['BG34_Giant_202'], ['DRAGON', 3, 5]]]);
  await p.post('/v1/events', { v: 1, iid: IID, games: [g] });
  assert.deepEqual(p.stored(g.id).bg.choices, [tavern(), discover, [6, 'discover', 'BG34_BlackMarket', OFFER, ['BG34_Giant_202'], ['DRAGON', 3, 5]]]);
});

test('AC11a: a bad table is dropped by itself, its choice and the record stay', async () => {
  const p = pool();
  const bad = [
    'BEAST', ['BEAST'], ['BEAST', 3], ['BEAST', 3, 5, 1], { tribe: 'BEAST', n: 3, size: 5 }, null, 7,
    ['beast', 3, 5], ['B', 1, 1], ['BEAST ', 1, 1], [3, 3, 5], ['A'.repeat(25), 1, 1],
    ['BEAST', 6, 5], ['BEAST', 3, 8], ['BEAST', 3, 0], ['BEAST', -1, 5], ['BEAST', 1.5, 3], ['BEAST', '3', 5],
    ['BEAST', 0, 5], ['MIXED', 2, 5], ['ALL', 3, 5],
  ];
  const games = bad.map(t => bg([tavern(t)]));
  // A request takes 20 games at most.
  for (const part of [games.slice(0, 20), games.slice(20)]) {
    const answer = await p.post('/v1/events', { v: 1, iid: IID, games: part });
    assert.deepEqual(await answer.json(), { ok: true, stored: part.length });
  }
  for (const [i, g] of games.entries()) {
    const body = p.stored(g.id);
    assert.deepEqual(body.bg.choices, [tavern()], JSON.stringify(bad[i]));
    assert.equal(body.bg.placement, 3);
  }
});

test('AC11a: a table does not save a bad choice, and a Constructed choice keeps 5 elements', async () => {
  const p = pool();
  const lonely = [9, 'discover', 'BG34_BlackMarket', ['BG37_Giant_805'], ['BG37_Giant_805'], ['BEAST', 3, 5]];
  const g = bg([lonely, tavern(['BEAST', 3, 5])]);
  const ranked = { id: id(), mode: 'ranked', fmt: 'standard', rank: 'gold', cls: 'MAGE', res: 'W',
    choices: [[3, 'discover', 'CORE_EX1_277', ['CS2_029', 'CS2_024', 'CS2_032'], ['CS2_029'], ['BEAST', 3, 5]]] };
  await p.post('/v1/events', { v: 1, iid: IID, games: [g, ranked] });
  assert.deepEqual(p.stored(g.id).bg.choices, [tavern(['BEAST', 3, 5])], 'one offered card is no choice, with or without a table');
  assert.deepEqual(p.stored(ranked.id).choices, [[3, 'discover', 'CORE_EX1_277', ['CS2_029', 'CS2_024', 'CS2_032'], ['CS2_029']]]);
});

// The field bg.hp of TASK-2026-12-02-bg-overlay-redesign (AC13a, contract K3): the player's hero power presses
// [turn, card], through POST /v1/events of the shared code on the real schema. A bad row is dropped and the rest of the
// list kept, a list that is not one drops the field, the record is always kept.
import assert from 'node:assert/strict';
import test from 'node:test';
import worker from '../src/index.js';
import { openDatabase } from '../node/sqlite.mjs';

const IID = 'd'.repeat(32);
let sequence = 0;
const id = () => (0x4e900000 + ++sequence).toString(16).padStart(32, '0');
const bg = (b = {}, o = {}) => ({ id: id(), mode: 'bg', res: 'W', bg: { placement: 3, mmr: 6500, ...b }, ...o });
const HP = 'TB_BaconShop_HP_050';

function pool() {
  const store = openDatabase(':memory:');
  const post = body => worker.fetch(new Request('https://pool.test/v1/events', {
    method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body),
  }), { DB: store.DB }, {});
  const stored = recordId => JSON.parse(store.sqlite.prepare('SELECT body FROM e WHERE id = ?').get(recordId).body);
  return { post, stored };
}

test('AC13a: presses are stored as sent, in order, repeats of a turn kept; none is an empty list; no field, no list', async () => {
  const p = pool();
  const presses = [[2, HP], [4, HP], [4, HP], [7, HP]];
  const games = [bg({ hp: presses }), bg({ hp: [] }, { mode: 'duos' }), bg()];
  const answer = await p.post({ v: 1, iid: IID, games });
  assert.deepEqual(await answer.json(), { ok: true, stored: 3 });
  assert.deepEqual(p.stored(games[0].id).bg.hp, presses);
  assert.deepEqual(p.stored(games[1].id).bg.hp, [], 'a game seen from the hero pick without a press');
  assert.equal('hp' in p.stored(games[2].id).bg, false, 'a game the app did not see from the hero pick');
});

test('AC13a: a bad row is dropped and the rest kept; anything but a list drops the field; the record stays', async () => {
  const p = pool();
  const rows = [[0, HP], [-1, HP], [201, HP], [1.5, HP], ['3', HP], [3, 'x'], [3, 'BAD-ID'], [3], 'TB_BaconShop_HP_050', null, [200, HP, 'extra']];
  const games = [bg({ hp: rows }), bg({ hp: { 2: HP } }), bg({ hp: 'TB_BaconShop_HP_050' }), bg({ hp: null })];
  const answer = await p.post({ v: 1, iid: IID, games });
  assert.deepEqual(await answer.json(), { ok: true, stored: games.length });
  // Turn 0 (before the first shop) and 200 are turns; an extra element of a row is not kept.
  assert.deepEqual(p.stored(games[0].id).bg.hp, [[0, HP], [200, HP]]);
  for (const g of games.slice(1)) {
    const body = p.stored(g.id);
    assert.equal('hp' in body.bg, false, JSON.stringify(g.bg.hp));
    assert.equal(body.bg.placement, 3, 'the rest of the record stays');
  }
});

test('AC13a: at most 200 presses are kept, the first ones', async () => {
  const p = pool();
  const presses = Array.from({ length: 230 }, (_, i) => [Math.floor(i / 10), HP]);
  const game = bg({ hp: presses });
  await p.post({ v: 1, iid: IID, games: [game] });
  assert.deepEqual(p.stored(game.id).bg.hp, presses.slice(0, 200));
});

test('AC13a: hp is a Battlegrounds field only: a Ranked record keeps none', async () => {
  const p = pool();
  const ranked = { id: id(), mode: 'ranked', fmt: 'standard', rank: 'gold', cls: 'MAGE', res: 'W', hp: [[2, HP]], bg: { placement: 1, hp: [[2, HP]] } };
  const answer = await p.post({ v: 1, iid: IID, games: [ranked] });
  assert.deepEqual(await answer.json(), { ok: true, stored: 1 });
  const body = p.stored(ranked.id);
  assert.equal('hp' in body, false);
  assert.equal(body.bg, undefined);
});

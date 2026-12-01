// The view bg-heroes (TASK-2026-11-26-pro-collection D1, AC16; metric bg.hero.records): Battlegrounds heroes from game
// records by mode and MMR range. Every expectation is worked out by hand in the comments; intervals come from the
// formulas in bg-records-kit.mjs.
import assert from 'node:assert/strict';
import test from 'node:test';
import * as view from '../node/records/views/bg-heroes.mjs';
import * as tierups from '../node/records/views/bg-tierups.mjs';
import { battlegrounds, install, recordsKit } from './records-kit.mjs';
import { bgAudit, bgAuditPool, bgPublished, golden, noiseKeys, placementByHand, rateByHand, repeat } from './bg-records-kit.mjs';

const H = n => `TB_BaconShop_HERO_0${n}`;
const HIDDEN = { games: null, installs: null, quality: 'small_sample', suppressed: null, rows: [] };
/** RATE of num of den under 10 games: the counts without a value. */
const counts = (num, den) => ({ num, den, value: null, low: null, high: null, rankable: false });

/**
 * The worked example, solo without a rating: ten installations, four games each. 1: offered H1-H4, picked H1 (place 1,
 * installs 6-10 place 2). 2: offered H1, H2, H5, H6 (install 1: H8 for H6), picked H2 (place 3, installs 6-10 place 7).
 * 3: no offer (the pick past the four), picked H1, place 5. 4: offered H3, H4, H5, H6 (installs 1-5: H7 for H6), picked
 * H3, place 4.
 */
function soloGames(kit) {
  for (let n = 1; n <= 10; n++) {
    const low = n <= 5;
    kit.add(n,
      battlegrounds({ offered: [H(1), H(2), H(3), H(4)], picked: H(1), placement: low ? 1 : 2 }),
      battlegrounds({ offered: [H(1), H(2), H(5), n === 1 ? H(8) : H(6)], picked: H(2), placement: low ? 3 : 7 }),
      battlegrounds({ offered: [], picked: H(1), placement: 5 }),
      battlegrounds({ offered: [H(3), H(4), H(5), low ? H(7) : H(6)], picked: H(3), placement: 4 }));
  }
}

/** Duos: five installations, two games each, H1 picked from H1 and H2; a sixth installation's game placed 6. */
function duosGames(kit) {
  const places = [[1, 2], [2, 2], [3, 1], [4, 3], [1, 4]];
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ...places[n - 1].map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement }, { mode: 'duos' })));
  }
  kit.add(6, battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement: 6 }, { mode: 'duos' }));
}

test('AC16: a hero\'s pick share counts the games that offered it, its places count the games that picked it', () => {
  const kit = recordsKit({ views: [view] });
  soloGames(kit);
  assert.equal(kit.refresh().built, true);
  const d = kit.answer('bg-heroes', { mode: 'solo' }).data;
  // 40 games of 10 installations. H8 was offered once, by one installation: not listed, counted in suppressed.
  assert.deepEqual([d.games, d.installs, d.quality, d.suppressed], [40, 10, 'ok', 1]);
  const row = n => d.rows.find(r => r.hero === H(n));

  // H1: offered in games 1 and 2 (20), picked in game 1 (10 of them) and in game 3 without an offer, so the share is
  // 10/20 and the places are those of games 1 and 3: 1 ×5, 2 ×5, 5 ×10 (mean 65/20 = 3.25); top 4: game 1's 10; first:
  // 5. Installations: 10, the games it was offered or picked in.
  assert.deepEqual(row(1), {
    hero: H(1), offered: 20, installs: 10, pick: rateByHand(10, 20),
    placement: placementByHand([...repeat([1, 2], 5), ...repeat([5], 10)]), top: rateByHand(10, 20), first: rateByHand(5, 20), quality: 'ok',
  });
  assert.deepEqual([row(1).pick.value, row(1).pick.low, row(1).pick.high], [0.5, 0.299, 0.701]);
  assert.deepEqual([row(1).placement.mean, row(1).placement.low, row(1).placement.high, row(1).placement.dist], [3.25, 2.447, 4.053, [5, 5, 0, 0, 10, 0, 0, 0]]);
  assert.deepEqual([row(1).first.value, row(1).first.low, row(1).first.high], [0.25, 0.112, 0.469]);

  // H2: offered in 1 and 2 (20), picked in 2 (10): places 3 ×5 and 7 ×5, mean 5; top 4: 5 of 10; never first.
  assert.deepEqual(row(2), {
    hero: H(2), offered: 20, installs: 10, pick: rateByHand(10, 20), placement: placementByHand(repeat([3, 7], 5)),
    top: rateByHand(5, 10), first: rateByHand(0, 10), quality: 'ok',
  });
  // H3: offered in 1 and 4, picked in 4, always 4th: the mean 4 has no spread, so it is rankable and H3 comes first.
  assert.deepEqual(row(3), {
    hero: H(3), offered: 20, installs: 10, pick: rateByHand(10, 20), placement: placementByHand(repeat([4], 10)),
    top: rateByHand(10, 10), first: rateByHand(0, 10), quality: 'ok',
  });
  assert.deepEqual([row(3).placement.dist, row(3).placement.rankable, row(3).top.low], [[0, 0, 0, 10, 0, 0, 0, 0], true, 0.722]);
  // Offered and never picked: the share is 0 and no place exists (no installation behind it).
  for (const [n, offered, installs] of [[4, 20, 10], [5, 20, 10], [6, 14, 9]]) {
    assert.deepEqual(row(n), { hero: H(n), offered, installs, pick: rateByHand(0, offered), placement: null, top: null, first: null, quality: 'small_sample' }, `H${n}`);
  }
  // H7: offered in five games of five installations: listed, its share keeps the counts and has no value (under 10).
  assert.deepEqual(row(7), { hero: H(7), offered: 5, installs: 5, pick: counts(0, 5), placement: null, top: null, first: null, quality: 'small_sample' });

  // Rankable rows first by place (H3), then by offered, then by id.
  assert.deepEqual(d.rows.map(r => r.hero), [H(3), H(1), H(2), H(4), H(5), H(6), H(7)]);
  assert.equal(JSON.stringify(kit.answer('bg-heroes', { mode: 'solo' })).includes(install(1)), false, 'no install id in the answer');
});

test('AC16: in Duos top is the top 2 of four places, and a Duos record placed above 4 is not counted', () => {
  const kit = recordsKit({ views: [view] });
  duosGames(kit);
  kit.refresh();
  const d = kit.answer('bg-heroes', { mode: 'duos' }).data;
  // Ten games of five installations: the sixth installation's game placed 6 counts nowhere, not even in the totals.
  assert.deepEqual([d.games, d.installs, d.suppressed], [10, 5, 0]);
  // H1's places 1, 2, 2, 2, 3, 1, 4, 3, 1, 4: three 1sts, three 2nds, two 3rds, two 4ths; mean 23/10 = 2.3; top 2: 6.
  const h1 = d.rows.find(r => r.hero === H(1));
  assert.deepEqual(h1, {
    hero: H(1), offered: 10, installs: 5, pick: rateByHand(10, 10), placement: placementByHand([1, 2, 2, 2, 3, 1, 4, 3, 1, 4], 4),
    top: rateByHand(6, 10), first: rateByHand(3, 10), quality: 'ok',
  });
  assert.deepEqual([h1.placement.mean, h1.placement.dist, h1.top.value, h1.first.value], [2.3, [3, 3, 2, 2], 0.6, 0.3]);
  assert.deepEqual(d.rows.map(r => r.hero), [H(1), H(2)]);
  assert.deepEqual(kit.answer('bg-heroes', { mode: 'solo' }).data, HIDDEN, 'solo and Duos are never mixed');
});

test('AC16: a 6000 record is in all and 6000-7999, 9500 in 8000+, a record without MMR in all only', () => {
  const kit = recordsKit({ views: [view] });
  // Five installations per rating, two games each, H1 picked from H1-H4: 3500 at places 2 and 6, 6000 at 1 and 3, 9500
  // at 4 and 4, no rating at 5 and 8.
  const groups = [[3500, [2, 6]], [6000, [1, 3]], [9500, [4, 4]], [undefined, [5, 8]]];
  groups.forEach(([mmr, places], g) => {
    for (let n = 1; n <= 5; n++) {
      kit.add(g * 5 + n, ...places.map(placement => battlegrounds({ offered: [H(1), H(2), H(3), H(4)], picked: H(1), placement, mmr })));
    }
  });
  kit.refresh();
  const answer = mmr => kit.answer('bg-heroes', { mode: 'solo', mmr }).data;
  const h1 = mmr => answer(mmr).rows.find(r => r.hero === H(1));
  // all: 40 games of 20 installations; each range its 10 games of 5. The records without a rating are all's last 10:
  // all − (0-3999 + 6000-7999 + 8000+) = 10 games of 5 installations, so every range passes the nesting check.
  assert.deepEqual(['all', '0-3999', '6000-7999', '8000+'].map(mmr => [answer(mmr).games, answer(mmr).installs]), [[40, 20], [10, 5], [10, 5], [10, 5]]);
  assert.deepEqual(answer('4000-5999'), HIDDEN, 'nobody played 4000-5999');
  assert.deepEqual(h1('all').placement, placementByHand([...repeat([2, 6, 1, 3], 5), ...repeat([4], 10), ...repeat([5, 8], 5)]));
  assert.deepEqual([h1('all').placement.mean, h1('all').placement.dist], [4.125, [5, 5, 5, 10, 5, 5, 0, 5]]);
  assert.deepEqual(h1('0-3999').placement, placementByHand(repeat([2, 6], 5)));
  assert.deepEqual(h1('6000-7999').placement, placementByHand(repeat([1, 3], 5)));
  assert.equal(h1('6000-7999').placement.mean, 2);
  assert.deepEqual(h1('8000+').placement, placementByHand(repeat([4], 10)));
  assert.deepEqual(['all', '0-3999', '6000-7999', '8000+'].map(mmr => h1(mmr).pick.den), [40, 10, 10, 10]);
});

test('nesting: a range whose picks all would tell one installation\'s places hides them, and the row stays', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5 at 6000, offered H1 and H2 four times: H1 picked twice (places 1, 2), H2 twice (3, 4). Without a
  // rating: installs 6-10 pick H3 from H1-H4 twice (5, 6); install 11 picks H1 from H1 and H2 twice (8, 8); install 12
  // picks H2 from them twice (7, 7).
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ...[[H(1), 1], [H(1), 2], [H(2), 3], [H(2), 4]].map(([picked, placement]) => battlegrounds({ offered: [H(1), H(2)], picked, placement, mmr: 6000 })));
  }
  for (let n = 6; n <= 10; n++) kit.add(n, ...[5, 6].map(placement => battlegrounds({ offered: [H(1), H(2), H(3), H(4)], picked: H(3), placement })));
  kit.add(11, ...[8, 8].map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement })));
  kit.add(12, ...[7, 7].map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(2), placement })));
  kit.refresh();
  // all 34 games of 12 installations, the range 20 of 5: all − range is 14 of 7. H1's picks: all 12 of 6, the range 10
  // of installs 1-5; the difference is install 11's two games, whose places 8 and 8 the two means would give: the
  // range's H1 picks are hidden, and H2's the same way (install 12). The range's picks are then two hidden parts of
  // it: nothing else goes. H1's row and offers in the range are the range's 20 games: published, so is the share.
  const range = kit.answer('bg-heroes', { mode: 'solo', mmr: '6000-7999' }).data;
  assert.deepEqual([range.games, range.installs, range.suppressed], [20, 5, 0]);
  for (const n of [1, 2]) {
    assert.deepEqual(range.rows.find(r => r.hero === H(n)),
      { hero: H(n), offered: 20, installs: 5, pick: rateByHand(10, 20), placement: null, top: null, first: null, quality: 'small_sample' }, `H${n}`);
  }
  const all = kit.answer('bg-heroes', { mode: 'solo' }).data.rows.find(r => r.hero === H(1));
  assert.deepEqual([all.offered, all.pick, all.placement], [34, rateByHand(12, 34), placementByHand([...repeat([1, 2], 5), 8, 8])]);
});

test('review m1: offered goes with the share when the nesting check hides the offers, and such a row comes last', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5 at 6000: offered H1 and H2 twice, H1 picked (places 1, 2); H1 picked twice with no offer (3, 4); offered
  // H3 and H4 twice, H3 picked (5, 6). Without a rating: install 6 picks H1 from H1 and H2 twice (7, 8); installs 7-11
  // pick H1 twice with no offer (3, 4).
  for (let n = 1; n <= 5; n++) {
    kit.add(n, ...[1, 2].map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement, mmr: 6000 })),
      ...[3, 4].map(placement => battlegrounds({ offered: [], picked: H(1), placement, mmr: 6000 })),
      ...[5, 6].map(placement => battlegrounds({ offered: [H(3), H(4)], picked: H(3), placement, mmr: 6000 })));
  }
  kit.add(6, ...[7, 8].map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement })));
  for (let n = 7; n <= 11; n++) kit.add(n, ...[3, 4].map(placement => battlegrounds({ offered: [], picked: H(1), placement })));
  kit.refresh();
  // H1's offers: all 12 of 6, the range 10 of installs 1-5: all − range is install 6's two offers, so the range's offers
  // are hidden, its pick share and its offered with them (offered alone would give 12 − 10 = install 6's 2 games). H1's
  // row (all 32 of 11, the range 20 of 5) and picks (the same) pass: the row stays with its places. (Without the picks
  // with no offer the range's row and picks would be the offers' records, and go with them: A6 round 4.) H2's row in
  // the range has install 6's difference too: hidden. Nothing ranks (places 1-4: half-width 0.5); by offered, the row
  // without one last: H3 and H4 (10 each, then by id), then H1.
  const range = kit.answer('bg-heroes', { mode: 'solo', mmr: '6000-7999' }).data;
  assert.deepEqual([range.games, range.installs, range.suppressed], [30, 5, 1]);
  assert.deepEqual(range.rows.find(r => r.hero === H(1)), {
    hero: H(1), offered: null, installs: 5, pick: null, placement: placementByHand(repeat([1, 2, 3, 4], 5)), top: rateByHand(20, 20),
    first: rateByHand(5, 20), quality: 'small_sample',
  });
  assert.deepEqual(range.rows.map(r => [r.hero, r.offered]), [[H(3), 10], [H(4), 10], [H(1), null]]);
  const all = kit.answer('bg-heroes', { mode: 'solo' }).data.rows.find(r => r.hero === H(1));
  assert.deepEqual([all.offered, all.pick], [12, rateByHand(12, 12)]);
});

test('QA Q3: heroes without a rankable place are ordered by offered, not by installations or picks', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-6, five games each: H1 picked from H1 and H5, places 1, 8, 1, 8, 1. Installs 7-16, two games each,
  // offered H1 and H4: H4 picked (place 2 for odd installs, 7 for even), then H1 picked (1 odd, 8 even).
  for (let n = 1; n <= 6; n++) kit.add(n, ...[1, 8, 1, 8, 1].map(placement => battlegrounds({ offered: [H(1), H(5)], picked: H(1), placement })));
  for (let n = 7; n <= 16; n++) {
    kit.add(n, battlegrounds({ offered: [H(1), H(4)], picked: H(4), placement: n % 2 ? 2 : 7 }), battlegrounds({ offered: [H(1), H(4)], picked: H(1), placement: n % 2 ? 1 : 8 }));
  }
  kit.refresh();
  // Offered: H1 50 (16 installations, 40 picks), H5 30 (6, never picked), H4 20 (10, 10 picks). No place ranks (H1
  // 23 firsts and 17 eighths, H4 2 and 7). By offered: H1, H5, H4; by installations or picks it would be H1, H4, H5,
  // and by id H1, H4, H5 too.
  const d = kit.answer('bg-heroes', { mode: 'solo' }).data;
  assert.deepEqual(d.rows.map(r => [r.hero, r.offered, r.installs, r.pick.num, r.placement?.rankable ?? null]),
    [[H(1), 50, 16, 40, false], [H(5), 30, 6, 0, null], [H(4), 20, 10, 10, false]]);
});

test('the picks split the slice: the timings\' places minus the published picks never leave a rare hero\'s games', () => {
  const kit = recordsKit({ views: [view, tierups] });
  const pool = bgAuditPool(kit);
  // Every game offers H1-H4 and reaches tier 3. Installs 1-5 pick H1 twice (places 1, 3), installs 6-10 H2 (2, 4),
  // install 11 picks H3 twice (8, 8).
  const to3 = [[2, 2], [4, 3]];
  const offered = [H(1), H(2), H(3), H(4)];
  for (let n = 1; n <= 5; n++) pool.add(n, ...[1, 3].map(placement => battlegrounds({ offered, picked: H(1), placement, tierups: to3 })));
  for (let n = 6; n <= 10; n++) pool.add(n, ...[2, 4].map(placement => battlegrounds({ offered, picked: H(2), placement, tierups: to3 })));
  pool.add(11, ...[8, 8].map(placement => battlegrounds({ offered, picked: H(3), placement, tierups: to3 })));
  kit.refresh();
  // The slice is 22 games of 11 installations, and so is the row of tier 2, whose mean place 3 gives their place sum,
  // 66. H3's picks are one installation: hidden. Were H1's (20) and H2's (30) both shown, 66 − 20 − 30 would be
  // install 11's 16. The picks split the slice: its rest after the shown picks would be H3's two games alone, so the
  // smaller shown one goes too (H1 and H2 are 10 games of 5 each: the first met, H1), and the rest is 12 of 6. Nothing
  // ranks and every hero was offered 22 times: by id.
  const rows = kit.answer('bg-heroes', { mode: 'solo' }).data.rows;
  assert.deepEqual(rows.map(r => [r.hero, r.placement?.n ?? null]), [[H(1), null], [H(2), 10], [H(3), null], [H(4), null]]);
  assert.deepEqual(kit.answer('bg-tierups', { mode: 'solo' }).data.rows.map(r => [r.tier, r.games, r.placement.mean]), [[2, 22, 3], [3, 22, 3]]);
  const queries = [{ mode: 'solo', mmr: 'all' }];
  assert.deepEqual(bgAudit(pool, bgPublished(kit, ['bg-heroes', 'bg-tierups'], queries)), []);
});

test('nesting: a hero row is inside its slice, so a row that leaves out a few games of one installation is hidden', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5 pick H1 from H1 and H2 twice; install 6 picks H2 from H2 and H3 twice.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 2].map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement })));
  kit.add(6, ...[7, 8].map(placement => battlegrounds({ offered: [H(2), H(3)], picked: H(2), placement })));
  kit.refresh();
  // The slice is 12 games of 6 installations; H1's row 10 of 5. Their difference, install 6's two games, is under 10
  // games and 5 installations: H1 is hidden. H2 was in every game; H3 has one installation.
  const d = kit.answer('bg-heroes', { mode: 'solo' }).data;
  assert.deepEqual([d.games, d.installs, d.suppressed, d.rows.map(r => r.hero)], [12, 6, 2, [H(2)]]);
});

test('the pick share needs 5 installations among the games that offered the hero, the places 5 among those that picked it', () => {
  const kit = recordsKit({ views: [view] });
  // Installs 1-5 pick H1 twice with no offer, places 1 and 2; installs 1-3 are offered H1 and H2 once more, installs 4
  // and 5 H2 and H3, and all five pick H2 (place 6); installs 6-10 pick H3 from H3 and H4 twice.
  for (let n = 1; n <= 5; n++) kit.add(n, ...[1, 2].map(placement => battlegrounds({ offered: [], picked: H(1), placement })));
  for (let n = 1; n <= 5; n++) kit.add(n, battlegrounds({ offered: n <= 3 ? [H(1), H(2)] : [H(2), H(3)], picked: H(2), placement: 6 }));
  for (let n = 6; n <= 10; n++) kit.add(n, ...[3, 4].map(placement => battlegrounds({ offered: [H(3), H(4)], picked: H(3), placement })));
  kit.refresh();
  // H1's row: 13 games of 5 installations, listed. Its offers: 3 games of 3 installations, so no share at all, not even
  // its counts, and no offered (review m1: it is the share's denominator); its picks: 10 games of 5, so places.
  const h1 = kit.answer('bg-heroes', { mode: 'solo' }).data.rows.find(r => r.hero === H(1));
  assert.deepEqual(h1, { hero: H(1), offered: null, installs: 5, pick: null, placement: placementByHand(repeat([1, 2], 5)), top: rateByHand(10, 10),
    first: rateByHand(5, 10), quality: 'small_sample' });
});

test('a slice under 5 installations publishes nothing, and answers as a slice nobody played', () => {
  const kit = recordsKit({ views: [view] });
  for (let n = 1; n <= 4; n++) kit.add(n, ...repeat([1], 5).map(placement => battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement })));
  kit.refresh();
  assert.deepEqual(kit.answer('bg-heroes', { mode: 'solo' }).data, HIDDEN);
  assert.deepEqual(kit.answer('bg-heroes', { mode: 'duos', mmr: '8000+' }).data, HIDDEN);
});

test('the query is mode and MMR range; anything else is refused', () => {
  const kit = recordsKit({ views: [view] });
  for (const query of [{ mode: 'duo' }, { mmr: '9000+' }, { fmt: 'standard' }, { rank: 'gold' }]) {
    assert.equal(kit.request('bg-heroes', query).status, 400, JSON.stringify(query));
  }
  assert.equal(kit.answer('bg-heroes').reason, 'not_published', 'solo and all by default');
});

// A6 round 5 (handover-A6, section 16): a name for each count of a group that publishes more than one share.
test('A6 round 5: a hero picked in fewer than 10 games publishes its top and first, two counts under names of their own', () => {
  // Installs 1-5, one game each, H1 picked from H1 and H2 at places 1, 3, 5, 6 and 7: 2 in the top 4, 1 first. Under 10
  // games the places are hidden with their mean, and top and first count the picks apart: under one name ('num') two
  // values were refused (noise_name), and the view was not published.
  const kit = recordsKit({ views: [view] });
  [1, 3, 5, 6, 7].forEach((placement, i) => kit.add(i + 1, battlegrounds({ offered: [H(1), H(2)], picked: H(1), placement })));
  assert.deepEqual(kit.refresh().failed, []);
  const row = kit.answer('bg-heroes', { mode: 'solo' }).data.rows.find(r => r.hero === H(1));
  assert.deepEqual([row.offered, row.placement.dist, row.top, row.first], [5, null, counts(2, 5), counts(1, 5)]);
  kit.close();
  // The first places of a hero with places are the count of place 1: under the noise one number.
  for (const key of noiseKeys(8)) {
    const noisy = recordsKit({ views: [view], noise: key });
    soloGames(noisy);
    noisy.refresh();
    for (const r of noisy.answer('bg-heroes', { mode: 'solo' }).data.rows) {
      if (r.placement?.dist) assert.equal(r.first.num, r.placement.dist[0], `${key.slice(0, 2)} ${r.hero}`);
    }
    noisy.close();
  }
});

test('golden: the worked example as the route answers it, which OwnBattlegroundsTests reads', () => {
  const kit = recordsKit({ views: [view] });
  soloGames(kit);
  duosGames(kit);
  kit.refresh();
  const queries = [{ mode: 'solo' }, { mode: 'duos' }, { mode: 'solo', mmr: '8000+' }];
  golden(view, queries.map(query => ({ query, answer: kit.answer('bg-heroes', query) })));
});

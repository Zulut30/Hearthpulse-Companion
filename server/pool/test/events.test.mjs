import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import test from "node:test";
import worker from "../src/index.js";
import { PUBLISH_HOUR, pruneEvents, rebuildEvents, validateEvent } from "../src/events.js";
import { openDatabase } from "../node/sqlite.mjs";

const TODAY = Math.floor(Date.now() / 86_400_000);
const IID = "1".repeat(32);
/** hh:mm UTC of `day` (days since 1970). */
const at = (day, hours, minutes = 0) => day * 86_400_000 + hours * 3_600_000 + minutes * 60_000;
/** A build at noon UTC counts up to today whatever the hour the tests run (one before 04:00 UTC counts the day before). */
const NOON = at(TODAY, 12);
/** What the pair route answers with no table to serve, as the app's tests read it too (MulliganPairsTests). */
const UNPUBLISHED = JSON.parse(readFileSync(new URL("fixtures/mulligan-pairs-unpublished.json", import.meta.url), "utf8")).answers;
/** What the summary answers with none to serve. */
const noSummary = (reason) => ({ rules: "events-summary-2", window: 30, updated: null, reason, games: null });

const ranked = (overrides = {}) => ({
  id: "a".repeat(32), day: TODAY, mode: "ranked", fmt: "standard", rank: "diamond", cls: "MAGE", hero: "HERO_08",
  deck: "AAECAf0EBuwH", ocls: "WARRIOR", oarch: "Control Warrior", res: "W", turns: 9, secs: 540, first: true,
  mull: { o: ["CARD_A", "CARD_B", "CARD_C"], k: ["CARD_A"], r: ["CARD_B", "CARD_C"], n: ["CARD_D", "CARD_E"] },
  plays: [[1, "CARD_A", 1, 0], [3, "CARD_X", 2, 1]],
  oplays: [[2, "CARD_O"]],
  choices: [[3, "discover", "CARD_S", ["CARD_X", "CARD_Y", "CARD_Z"], ["CARD_X"]]],
  draws: [[1, "CARD_F", 0], [3, "CARD_X", 1]],
  exc: [[4, "WW_001t"]],
  ...overrides,
});

// A Casual game: the summary counts it in its games, no record view reads it.
const casual = (overrides = {}) => ranked({ mode: "casual", rank: undefined, ...overrides });

const bg = (overrides = {}) => ({
  id: "b".repeat(32), day: TODAY, mode: "bg", res: "W", turns: 12, secs: 1300,
  bg: {
    offered: ["BG_HERO_1", "BG_HERO_2"], picked: "BG_HERO_1", placement: 2, mmr: 6500, anomaly: "BG_ANOMALY_1",
    tribes: ["BEAST", "DRAGON"], tierups: [[3, 2], [5, 3]], trinkets: { o: ["T_A", "T_B"], p: ["T_A"] },
    board: [{ c: "MINION_A", g: 1, a: 10, h: 12 }], buys: [[1, "MINION_A"]], sells: [[2, "MINION_B"]],
    choices: [[4, "discover", "SRC", ["A_1", "A_2"], ["A_1"]]], quests: ["QUEST_A"],
  },
  ...overrides,
});

function sqlite() {
  const db = new DatabaseSync(":memory:");
  db.exec(readFileSync(new URL("../schema.sql", import.meta.url), "utf8"));
  const statement = (sql, args = []) => ({
    bind: (...values) => statement(sql, values),
    first: async () => db.prepare(sql).get(...args) ?? null,
    all: async () => ({ results: db.prepare(sql).all(...args) }),
    run: async () => db.prepare(sql).run(...args),
  });
  return { db, DB: { prepare: (sql) => statement(sql), batch: async (list) => Promise.all(list.map((s) => s.run())) } };
}

const post = (path, body, env) => worker.fetch(new Request(`https://pool.test${path}`, {
  method: "POST", headers: { "content-type": "application/json" },
  body: typeof body === "string" ? body : JSON.stringify(body),
}), env, {});

test("a Constructed record keeps every known field and nothing else", () => {
  const row = validateEvent({ ...ranked(), name: "Player#1234", battletag: "x", accountId: 5 }, TODAY);
  assert.equal(row.id, "a".repeat(32));
  assert.equal(row.mode, "ranked");
  assert.equal(row.fmt, "standard");
  const body = JSON.parse(row.body);
  assert.equal(body.name, undefined);
  assert.equal(body.battletag, undefined);
  assert.equal(body.accountId, undefined);
  assert.deepEqual(body.mull, ranked().mull);
  assert.deepEqual(body.plays, ranked().plays);
  assert.deepEqual(body.choices, ranked().choices);
  assert.deepEqual(body.exc, ranked().exc);
  assert.equal(body.oarch, "Control Warrior");
});

test("a Battlegrounds record keeps its lobby, buys, sells, picks and placement", () => {
  const row = validateEvent(bg(), TODAY);
  const body = JSON.parse(row.body);
  assert.equal(row.mode, "bg");
  assert.equal(body.bg.placement, 2);
  assert.equal(body.bg.mmr, 6500);
  assert.deepEqual(body.bg.buys, [[1, "MINION_A"]]);
  assert.deepEqual(body.bg.sells, [[2, "MINION_B"]]);
  assert.deepEqual(body.bg.trinkets, { o: ["T_A", "T_B"], p: ["T_A"] });
  assert.deepEqual(body.bg.quests, ["QUEST_A"]);
  assert.equal(JSON.parse(validateEvent(bg({ bg: { placement: 1, mmr: 14500 } }), TODAY).body).bg.mmr, 10_000, "10000+");
});

test("a record with a bad core field is rejected", () => {
  for (const overrides of [
    { id: "short" }, { mode: "mercenaries" }, { mode: "friendly" }, { res: "maybe" }, { day: TODAY - 500 }, { day: TODAY + 3 },
    { fmt: "classicx" }, { turns: -1 }, { secs: 10 ** 8 },
  ]) assert.equal(validateEvent(ranked(overrides), TODAY), null, JSON.stringify(overrides));
  assert.equal(validateEvent(bg({ bg: { placement: 9 } }), TODAY), null);
  assert.equal(validateEvent("junk", TODAY), null);
  assert.equal(validateEvent([], TODAY), null);
});

test("bad optional parts are dropped, not the record", () => {
  const body = JSON.parse(validateEvent(ranked({
    rank: "legend-7", cls: "mage<script>", deck: "not a deck code!", oarch: "<b>x</b>", first: "yes",
    mull: { o: ["CARD_A"], k: ["NOT A CARD"] },
    plays: [[1, "CARD_A", 1, 0], [2, "bad card"], "junk", [500, "CARD_B", 1, 0]],
    choices: [[3, "discover", "CARD_S", ["CARD_X"], ["CARD_Q"]], [3, "spy", "CARD_S", ["A_1", "A_2"], ["A_1"]]],
  }), TODAY).body);
  assert.equal(body.rank, undefined);
  assert.equal(body.cls, undefined);
  assert.equal(body.deck, undefined);
  assert.equal(body.oarch, undefined);
  assert.equal(body.first, undefined);
  assert.equal(body.mull, undefined);
  assert.deepEqual(body.plays, [[1, "CARD_A", 1, 0]]);
  assert.deepEqual(body.choices, [[3, "choice", "CARD_S", ["A_1", "A_2"], ["A_1"]]]);
});

test("the opponent's plays keep an older app's [turn, card] and a newer one's created flag", () => {
  const oplays = (list) => JSON.parse(validateEvent(ranked({ oplays: list }), TODAY).body).oplays;
  assert.deepEqual(oplays([[2, "CARD_O"], [3, "CARD_P"]]), [[2, "CARD_O"], [3, "CARD_P"]]);
  // 1: not a card of the opponent's starting deck (made during the game, taken from the player, the Coin).
  assert.deepEqual(oplays([[2, "CARD_O", 0], [3, "CARD_P", 1], [3, "GAME_005", 1]]), [[2, "CARD_O", 0], [3, "CARD_P", 1], [3, "GAME_005", 1]]);
  // Any other third element drops the row; nothing after the flag is kept.
  assert.deepEqual(oplays([[2, "CARD_O", 2], [2, "CARD_O", "1"], [2, "CARD_O", true], [2, "CARD_O", null], [2, "CARD_O", -1], [2, "CARD_O", 0.5],
    [2, "bad card", 1], [500, "CARD_O", 1], [4, "CARD_Q", 1, "x"]]), [[4, "CARD_Q", 1]]);
  assert.equal(oplays(Array.from({ length: 300 }, (_, i) => [1 + (i % 40), "CARD_O", i % 2])).length, 200);
});

test("a long deck code the game writes is kept, one past the limit is dropped", () => {
  // A 40-card deck with E.T.C. and Zilliax is 224 characters (B2): it must not lose its deck.
  const long = "AAEC" + "A".repeat(220);
  assert.equal(JSON.parse(validateEvent(ranked({ deck: long }), TODAY).body).deck, long);
  const limit = "AAEC" + "A".repeat(316);
  assert.equal(JSON.parse(validateEvent(ranked({ deck: limit }), TODAY).body).deck, limit);
  assert.equal(JSON.parse(validateEvent(ranked({ deck: limit + "A" }), TODAY).body).deck, undefined);
});

test("lists are capped", () => {
  const plays = Array.from({ length: 900 }, (_, i) => [1 + (i % 40), "CARD_A", 1, 0]);
  const body = JSON.parse(validateEvent(ranked({ plays }), TODAY).body);
  assert.equal(body.plays.length, 400);
});

test("POST /v1/events stores a batch once, and a second send is not counted twice", async () => {
  const env = sqlite();
  const first = await post("/v1/events", { v: 1, iid: IID, games: [ranked(), bg()] }, env);
  assert.equal(first.status, 200);
  assert.deepEqual(await first.json(), { ok: true, stored: 2 });
  await post("/v1/events", { v: 1, iid: IID, games: [ranked()] }, env);
  assert.equal(env.db.prepare("SELECT COUNT(*) AS n FROM e").get().n, 2);
  assert.equal(env.db.prepare("SELECT iid FROM e LIMIT 1").get().iid, IID);
});

test("POST /v1/events refuses a bad envelope", async () => {
  const env = sqlite();
  for (const body of [
    "not json", { v: 2, iid: IID, games: [ranked()] }, { v: 1, iid: "short", games: [ranked()] },
    { v: 1, iid: IID, games: [] }, { v: 1, iid: IID, games: Array.from({ length: 21 }, () => ranked()) },
    { v: 1, iid: IID, games: [{ id: "junk" }] },
  ]) assert.equal((await post("/v1/events", body, env)).status, 400, JSON.stringify(body).slice(0, 60));
});

test("POST /v1/events refuses a body over the size limit", async () => {
  const env = sqlite();
  const big = JSON.stringify({ v: 1, iid: IID, games: [ranked({ pad: "x".repeat(600 * 1024) })] });
  assert.equal((await post("/v1/events", big, env)).status, 413);
});

test("a record over the per-game size limit is dropped", () => {
  const plays = Array.from({ length: 400 }, (_, i) => [1 + (i % 40), "CARD_" + "A".repeat(55) + i, 10, 1]);
  const choices = Array.from({ length: 150 }, () => [3, "discover", "C".repeat(60), ["A".repeat(60), "B".repeat(60), "D".repeat(60)], ["A".repeat(60)]]);
  assert.equal(validateEvent(ranked({ plays, choices, draws: plays.map((p) => [p[0], p[1], 1]) }), TODAY), null);
});

test("the daily cap answers 503 past it", async () => {
  const env = { ...sqlite(), EVENTS_DAILY: "1" };
  assert.equal((await post("/v1/events", { v: 1, iid: IID, games: [ranked()] }, env)).status, 200);
  assert.equal((await post("/v1/events", { v: 1, iid: IID, games: [bg()] }, env)).status, 503);
});

test("POST /v1/events/forget deletes every record of the install and nobody else's", async () => {
  const env = sqlite();
  await post("/v1/events", { v: 1, iid: IID, games: [ranked()] }, env);
  await post("/v1/events", { v: 1, iid: "2".repeat(32), games: [bg()] }, env);
  const response = await post("/v1/events/forget", { iid: IID }, env);
  assert.equal(response.status, 200);
  assert.deepEqual(await response.json(), { ok: true, deleted: 1 });
  assert.equal(env.db.prepare("SELECT COUNT(*) AS n FROM e").get().n, 1);
  assert.equal((await post("/v1/events/forget", { iid: "nope" }, env)).status, 400);
});

/** The same schema behind the Node service's D1 adapter: numbered parameters bound by name, batches in a savepoint. */
function nodeSqlite() {
  const { sqlite: db, DB } = openDatabase(":memory:");
  return { db, DB };
}

const recordId = (n) => n.toString(16).padStart(32, "0");
const installId = (n) => (0xc0de00 + n).toString(16).padStart(32, "0");
const arena = (overrides = {}) => ranked({ mode: "arena", fmt: undefined, rank: undefined, ...overrides });

/** Sends the records round `installs` installs (record i from install 1 + i % installs), at most 20 a request. */
async function deal(env, records, installs = 5) {
  for (let n = 0; n < installs; n++) {
    const own = records.filter((_, i) => i % installs === n);
    for (let i = 0; i < own.length; i += 20) {
      const response = await post("/v1/events", { v: 1, iid: installId(n + 1), games: own.slice(i, i + 20) }, env);
      assert.equal(response.status, 200);
    }
  }
}

test("games is published from 5 installs, as every number of the summary: 4 answer null", async () => {
  const env = sqlite();
  let n = 0;
  const id = () => recordId(0xc000 + n++);
  // Four installs, three games each, and a fifth that sent only a finished Arena run: no game of its own.
  for (let i = 1; i <= 4; i++) await post("/v1/events", { v: 1, iid: installId(i), games: Array.from({ length: 3 }, () => casual({ id: id() })) }, env);
  await post("/v1/events", { v: 1, iid: installId(5), games: [{ id: id(), day: TODAY, mode: "arena_run", run: { kind: "arena", cls: "MAGE", wins: 7, losses: 3 } }] }, env);
  assert.equal(JSON.parse(await rebuildEvents(env, true)).games, null, "12 games of 4 installs");
  await post("/v1/events", { v: 1, iid: installId(5), games: [bg({ id: id() })] }, env);
  assert.equal(JSON.parse(await rebuildEvents(env, true)).games, 13, "the fifth install's first game");
});

test("the install count behind games reads the window's records by day, under 5 installs too: none of the older ones", async () => {
  // Five installs sent a game 31 days ago, a day before the window, and four of them one today. Read by install, the
  // count went through every stored record looking for a fifth install of the window (A3 QA Q5).
  const env = sqlite();
  let n = 0;
  const id = () => recordId(0xe000 + n++);
  for (let i = 1; i <= 5; i++) {
    await post("/v1/events", { v: 1, iid: installId(i), games: [casual({ id: id(), day: TODAY - 31 }), ...(i < 5 ? [casual({ id: id() })] : [])] }, env);
  }
  const sql = [];
  const { prepare } = env.DB;
  env.DB.prepare = (text) => {
    sql.push(text);
    return prepare(text);
  };
  assert.equal(JSON.parse(await rebuildEvents(env, true, NOON)).games, null, "4 games of 4 installs in the window");
  const count = sql.find((text) => text.includes("SELECT DISTINCT iid"));
  const plan = env.db.prepare(`EXPLAIN QUERY PLAN ${count}`).all().map((row) => row.detail).filter((detail) => / e /.test(` ${detail} `));
  assert.equal(plan.length, 2, plan.join("; "));
  assert.ok(plan.every((detail) => detail.startsWith("SEARCH e USING") && detail.includes("e_by_day (day>?)")), plan.join("; "));
});

// ---- Opening-hand pairs (metric mulligan.pair_winrate, rules mull-pairs-1) ---------------------------------------

let sequence = 0x1000;
const install = (n) => (0xabc000 + n).toString(16).padStart(32, "0");
const hand = (offered, kept) => ({ o: offered, k: kept, r: offered.filter((c) => !kept.includes(c)), n: [] });

/** Stores `count` Ranked games of one install, the first `wins` of them won, in batches of 20. */
async function send(env, iid, count, wins, overrides) {
  const games = Array.from({ length: count }, (_, i) => ranked({ id: (sequence++).toString(16).padStart(32, "0"), res: i < wins ? "W" : "L", ...overrides }));
  for (let i = 0; i < games.length; i += 20) {
    const response = await post("/v1/events", { v: 1, iid, games: games.slice(i, i + 20) }, env);
    assert.equal(response.status, 200);
  }
}

/** The same cell spread over installs: `perInstall` games each, `winsEach` of them won. */
async function spread(env, installs, perInstall, winsEach, overrides) {
  for (const n of installs) await send(env, install(n), perInstall, winsEach, overrides);
}

const pairs = async (env, query = "fmt=standard&cls=MAGE") =>
  worker.fetch(new Request(`https://pool.test/v1/events/mulligan-pairs?${query}`), env, { waitUntil() {} });

test("the pair table counts the four keep cells of a pair by hand, and nothing from outside the sample", async () => {
  const env = sqlite();
  const AB = ["CARD_A", "CARD_B", "CARD_Z"];
  // Both kept: 5 installs x 40 games, 24 won each = 200 games, 120 wins.
  await spread(env, [1, 2, 3, 4, 5], 40, 24, { mull: hand(AB, ["CARD_A", "CARD_B"]) });
  // Only A kept: 5 installs x 10 games, 4 won each = 50 games, 20 wins.
  await spread(env, [1, 2, 3, 4, 5], 10, 4, { mull: hand(AB, ["CARD_A"]) });
  // Only B kept: 6 installs x 2 games, 1 won each = 12 games, 6 wins.
  await spread(env, [1, 2, 3, 4, 5, 6], 2, 1, { mull: hand(AB, ["CARD_B", "CARD_Z"]) });
  // Neither kept: 9 games of 5 installs, under the 10 games of a cell: not published.
  await spread(env, [1, 2, 3, 4], 2, 1, { mull: hand(AB, []) });
  await send(env, install(5), 1, 1, { mull: hand(AB, ["CARD_Z"]) });
  // Outside the sample, each of which would change a count above if it leaked in:
  await send(env, install(1), 3, 3, { mode: "casual", mull: hand(AB, ["CARD_A", "CARD_B"]) });
  await send(env, install(2), 3, 3, { res: "T", mull: hand(AB, ["CARD_A", "CARD_B"]) });
  await send(env, install(3), 3, 3, { fmt: "wild", mull: hand(AB, ["CARD_A", "CARD_B"]) });
  await send(env, install(4), 3, 3, { cls: "PRIEST", mull: hand(AB, ["CARD_A", "CARD_B"]) });
  await send(env, install(5), 3, 3, { cls: undefined, mull: hand(AB, ["CARD_A", "CARD_B"]) });
  await send(env, install(6), 3, 3, { day: TODAY - 31, mull: hand(AB, ["CARD_A", "CARD_B"]) });
  // The window ends today: a record dated tomorrow (a clock running ahead is accepted) waits until tomorrow.
  await send(env, install(6), 3, 3, { day: TODAY + 1, mull: hand(AB, ["CARD_A", "CARD_B"]) });
  assert.equal(env.db.prepare("SELECT COUNT(*) AS n FROM e WHERE day = ?").get(TODAY + 1).n, 3, "stored, not counted yet");
  // The first day of the window does count: two more only-B games bring that cell from 12 to 14 below.
  await send(env, install(6), 2, 1, { day: TODAY - 30, mull: hand(AB, ["CARD_B"]) });
  // A kept without B on offer says nothing about the pair; both copies of one card are not a pair.
  await send(env, install(1), 5, 5, { mull: hand(["CARD_A", "CARD_A", "CARD_Q"], ["CARD_A", "CARD_A"]) });

  await rebuildEvents(env, true, NOON);
  const response = await pairs(env);
  assert.equal(response.status, 200);
  assert.equal(response.headers.get("cache-control"), "no-store");
  const text = await response.text();
  const body = JSON.parse(text);
  assert.deepEqual({ ...body, updated: 0 }, {
    v: 1, metric: "mulligan.pair_winrate", rules: "mull-pairs-1", fmt: "standard", cls: "MAGE", window: 30, updated: 0,
    minGames: 200, minInstalls: 5,
    pairs: [{ a: "CARD_A", b: "CARD_B", installs: 5, both: [200, 120], onlyA: [50, 20], onlyB: [14, 7], none: null }],
  });
  // Nothing that identifies an install, a record or a deck leaves with the totals.
  for (const secret of [install(1).slice(-6), "AAECAf0EBuwH", "iid", "deck"]) assert.equal(text.includes(secret), false, secret);
  // Other groups hold nothing of their own: three games are far below the threshold.
  assert.deepEqual((await (await pairs(env, "fmt=wild&cls=MAGE")).json()).pairs, []);
  assert.deepEqual((await (await pairs(env, "fmt=standard&cls=PRIEST")).json()).pairs, []);
});

test("a pair needs 200 games with both kept and 5 installs: 199 games or 4 installs publish nothing", async () => {
  const short = sqlite();
  await spread(short, [1, 2, 3, 4], 40, 20, { mull: hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]) });
  await send(short, install(5), 39, 20, { mull: hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]) });
  await rebuildEvents(short, true, NOON);
  assert.deepEqual((await (await pairs(short)).json()).pairs, [], "199 games of 5 installs");

  const few = sqlite();
  await spread(few, [1, 2, 3, 4], 50, 25, { mull: hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]) });
  await rebuildEvents(few, true, NOON);
  assert.deepEqual((await (await pairs(few)).json()).pairs, [], "200 games of 4 installs");

  // The 200th game publishes it; a comparison cell of four installs stays hidden.
  await send(short, install(5), 1, 0, { mull: hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]) });
  await spread(short, [1, 2, 3, 4], 5, 2, { mull: hand(["CARD_A", "CARD_B"], ["CARD_A"]) });
  await rebuildEvents(short, true, NOON);
  assert.deepEqual((await (await pairs(short)).json()).pairs,
    [{ a: "CARD_A", b: "CARD_B", installs: 5, both: [200, 100], onlyA: null, onlyB: null, none: null }]);
});

test("a class the game does not have opens no pair group: its games are left out of the table", async () => {
  // One sender posing as five installs: 200 Ranked Standard games with both cards kept under a made-up class (any word
  // of four to fourteen capitals passes the record's check) and 200 under NEUTRAL, a card's class and no player's,
  // beside 200 Mage games. As groups of their own, each would publish its pair: a group for every word sent.
  const env = sqlite();
  const both = hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]);
  for (const cls of ["ZZZZ", "NEUTRAL", "MAGE"]) await spread(env, [1, 2, 3, 4, 5], 40, 20, { cls, mull: both });

  await rebuildEvents(env, true, NOON);
  assert.deepEqual((await (await pairs(env)).json()).pairs,
    [{ a: "CARD_A", b: "CARD_B", installs: 5, both: [200, 100], onlyA: null, onlyB: null, none: null }]);
  for (const cls of ["ZZZZ", "NEUTRAL"]) assert.deepEqual((await (await pairs(env, `fmt=standard&cls=${cls}`)).json()).pairs, [], cls);
  const table = JSON.parse(env.db.prepare("SELECT body FROM snap WHERE mode = 'mull-pairs'").get().body);
  assert.deepEqual(Object.keys(table.groups), ["standard|MAGE"]);
});

/** The two routes' answers as text, read through the Worker's fetch. */
const readBoth = async (env) => Promise.all([
  worker.fetch(new Request("https://pool.test/v1/events/summary"), env, { waitUntil() {} }).then((r) => r.text()),
  pairs(env).then((r) => r.text()),
]);
/** How many of the two views serve numbers now. */
const served = (env) => env.db.prepare("SELECT COUNT(*) AS n FROM snap WHERE mode IN ('events', 'mull-pairs') AND body <> ''").get().n;
const keptBoth = () => hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]);

/**
 * The reading A12 round 2 shuts out. A count published under a day that was over before the first publication changes
 * only by the records deleted or sent late since, so the first publication's count minus the next's is what a forget
 * deleted of that day. Every row under such a day that both bodies hold, anywhere in them, with its counts as that
 * difference.
 */
function closedDayDifferences(before, after, publicationDay) {
  const rows = (body, found = new Map()) => {
    if (Array.isArray(body)) body.forEach((x) => rows(x, found));
    else if (body && typeof body === "object") {
      if (Number.isInteger(body.day) && body.day < publicationDay) {
        found.set(JSON.stringify(Object.entries(body).filter(([name, value]) => name === "day" || typeof value !== "number")), body);
      }
      Object.values(body).forEach((x) => rows(x, found));
    }
    return found;
  };
  const next = rows(after);
  return [...rows(before)].filter(([key]) => next.has(key)).map(([key, row]) => Object.fromEntries(Object.entries(row)
    .map(([name, value]) => [name, name !== "day" && typeof value === "number" ? value - next.get(key)[name] : value])));
}

for (const [adapter, open] of [["the Worker", sqlite], ["the Node service", nodeSqlite]]) {
  test(`A12 on ${adapter}: the summary and the pair table are built once a day, from 04:00 UTC; reads, new records and the clean-up build nothing`, async () => {
    const env = open();
    // 200 Ranked Standard Mage games of five installs, played yesterday, both cards kept: a published pair.
    await spread(env, [1, 2, 3, 4, 5], 40, 24, { day: TODAY - 1, mull: keptBoth() });
    const [summary, table] = await readBoth(env);
    assert.deepEqual(JSON.parse(summary), noSummary("not_published"), "no read builds them");
    assert.deepEqual(JSON.parse(table), UNPUBLISHED.not_published);

    // Yesterday's publication, the pool's first.
    assert.notEqual(await rebuildEvents(env, false, at(TODAY - 1, 4)), null);
    const first = await readBoth(env);
    assert.deepEqual([JSON.parse(first[0]).updated, JSON.parse(first[0]).games], [at(TODAY - 1, 4), 200]);
    assert.deepEqual(JSON.parse(first[1]).pairs[0].both, [200, 120]);

    // A sixth install's games come in, the clean-up runs, the cron runs again before 04:00: two reads of the day are one.
    await send(env, install(6), 40, 24, { day: TODAY - 1, mull: keptBoth() });
    await pruneEvents(env);
    assert.equal(await rebuildEvents(env, false, at(TODAY, 3, 59)), null, "not due before 04:00 UTC");
    assert.deepEqual(await readBoth(env), first);

    // 04:00 UTC: today's publication counts them, and is the day's only one.
    assert.notEqual(await rebuildEvents(env, false, at(TODAY, 4)), null);
    const second = await readBoth(env);
    assert.deepEqual([JSON.parse(second[0]).updated, JSON.parse(second[0]).games], [at(TODAY, 4), 240]);
    assert.deepEqual(JSON.parse(second[1]).pairs[0].both, [240, 144]);
    await send(env, install(7), 40, 24, { day: TODAY - 1, mull: keptBoth() });
    assert.equal(await rebuildEvents(env, false, at(TODAY, 23, 59)), null);
    assert.deepEqual(await readBoth(env), second);
  });

  test(`A12 on ${adapter}: a forget withdraws both until the next day's publication, which counts without that install`, async () => {
    const env = open();
    await spread(env, [1, 2, 3, 4, 5, 6], 40, 24, { day: TODAY - 1, mull: keptBoth() });
    await rebuildEvents(env, false, at(TODAY, 4));
    const [summary, table] = (await readBoth(env)).map((text) => JSON.parse(text));
    assert.deepEqual([summary.games, table.pairs[0].both], [240, [240, 144]]);

    assert.deepEqual(await (await post("/v1/events/forget", { iid: install(6) }, env)).json(), { ok: true, deleted: 40 });
    const withdrawn = [JSON.stringify(noSummary("rebuilding")), JSON.stringify(UNPUBLISHED.rebuilding)];
    assert.deepEqual((await readBoth(env)).map((text) => JSON.stringify(JSON.parse(text))), withdrawn);
    // Nothing brings them back within the day: neither the cron nor the clean-up, so no second reading of the day
    // differs from the first by the deleted games.
    assert.equal(await rebuildEvents(env, false, at(TODAY, 23, 59)), null);
    await pruneEvents(env);
    assert.deepEqual((await readBoth(env)).map((text) => JSON.stringify(JSON.parse(text))), withdrawn);

    assert.notEqual(await rebuildEvents(env, false, at(TODAY + 1, 4)), null);
    const [next, nextTable] = (await readBoth(env)).map((text) => JSON.parse(text));
    assert.deepEqual([next.updated, next.games], [at(TODAY + 1, 4), 200]);
    assert.deepEqual(nextTable.pairs, [{ a: "CARD_A", b: "CARD_B", installs: 5, both: [200, 120], onlyA: null, onlyB: null, none: null }]);
  });

  test(`A12 on ${adapter}: a forget of an install the publication read nothing of withdraws nothing`, async () => {
    const env = open();
    await spread(env, [1, 2, 3, 4, 5], 40, 24, { day: TODAY - 1, mull: keptBoth() });
    // Install 9 played 40 days ago, before the 31 days the publication reads; install 8 sent nothing.
    await send(env, install(9), 3, 3, { day: TODAY - 40, mull: keptBoth() });
    await rebuildEvents(env, false, at(TODAY, 4));
    const published = await readBoth(env);

    assert.deepEqual(await (await post("/v1/events/forget", { iid: install(8) }, env)).json(), { ok: true, deleted: 0 });
    assert.deepEqual(await (await post("/v1/events/forget", { iid: install(9) }, env)).json(), { ok: true, deleted: 3 });
    assert.equal(served(env), 2);
    assert.deepEqual(await readBoth(env), published);
  });

  test(`A12 on ${adapter}: the clean-up withdraws both only when it deletes a record their publication read`, async () => {
    const env = open();
    const old = (id, day) => env.db.prepare("INSERT INTO e (id, iid, day, mode, fmt, v, body) VALUES (?, ?, ?, 'ranked', 'standard', 1, '{}')")
      .run(id, install(2), day);
    await spread(env, [1, 2, 3, 4, 5], 40, 24, { day: TODAY - 1, mull: keptBoth() });
    await rebuildEvents(env, false, at(TODAY, 4));
    const published = await readBoth(env);

    // A record came in, and the clean-up deleted one of 181 days ago, which this publication did not read.
    await send(env, install(1), 1, 1, { day: TODAY - 1, mull: keptBoth() });
    old("old1", TODAY - 181);
    await pruneEvents(env, TODAY);
    assert.equal(env.db.prepare("SELECT COUNT(*) AS n FROM e WHERE id = 'old1'").get().n, 0);
    assert.equal(served(env), 2);
    assert.deepEqual(await readBoth(env), published);

    // A publication of a pool that published nothing for five months read a record the clean-up deletes: both go.
    old("old2", TODAY - 185);
    await rebuildEvents(env, true, at(TODAY - 160, 4));
    assert.equal(served(env), 2);
    await pruneEvents(env, TODAY);
    assert.deepEqual((await readBoth(env)).map((text) => JSON.stringify(JSON.parse(text))),
      [JSON.stringify(noSummary("rebuilding")), JSON.stringify(UNPUBLISHED.rebuilding)]);
  });

  test(`A12 round 3 on ${adapter}: the summary is the window's games alone, published or not: no list, no count of a day`, async () => {
    // Ten games each from five installs: Casual, Arena and Brawl, each with a mulligan and a Discover over the floors of a
    // cell, which the lists published until A12 round 3 (and a day row each until round 2); Ranked, Battlegrounds solo
    // and duos; and ten finished Arena runs, which are no game.
    const env = open();
    let n = 0;
    const ten = (make) => Array.from({ length: 10 }, () => make({ id: recordId(0xf000 + n++) }));
    await deal(env, [...ten(casual), ...ten(arena), ...ten((overrides) => arena({ mode: "brawl", ...overrides })), ...ten(ranked),
      ...ten(bg), ...ten((overrides) => bg({ mode: "duos", ...overrides })),
      ...ten((overrides) => ({ ...overrides, day: TODAY, mode: "arena_run", run: { kind: "arena", cls: "MAGE", wins: 7, losses: 3 } }))]);
    const read = () => worker.fetch(new Request("https://pool.test/v1/events/summary"), env, { waitUntil() {} });

    assert.deepEqual(await (await read()).json(), { rules: "events-summary-2", window: 30, updated: null, reason: "not_published", games: null });
    const built = await rebuildEvents(env, true, NOON);
    assert.deepEqual(JSON.parse(built), { rules: "events-summary-2", window: 30, updated: NOON, games: 60 });
    const answer = await read();
    assert.equal(answer.headers.get("cache-control"), "no-store");
    assert.equal(await answer.text(), built, "the route answers the published body");
  });

  test(`A12 round 3 on ${adapter}: a forget withdraws both for a record of the first day their publication read, not of the day before (review m1)`, async () => {
    // A publication at 04:00 reads from 30 days before its day; one before 04:00 is the day before's, which reads from 31
    // days before the day it was built. Five installs played yesterday; install 9 played one game, on `day`, and forgets.
    for (const [hour, day, games, withdrawn] of [[4, TODAY - 30, 6, true], [3, TODAY - 31, 6, true], [4, TODAY - 32, 5, false]]) {
      const label = `built at ${hour}:00, a game ${TODAY - day} days back`;
      const env = open();
      await spread(env, [1, 2, 3, 4, 5], 1, 1, { day: TODAY - 1 });
      await send(env, install(9), 1, 1, { day });
      await rebuildEvents(env, false, at(TODAY, hour));
      const published = await readBoth(env);
      assert.equal(JSON.parse(published[0]).games, games, `${label}: read or not`);

      assert.deepEqual(await (await post("/v1/events/forget", { iid: install(9) }, env)).json(), { ok: true, deleted: 1 });
      assert.equal(served(env), withdrawn ? 0 : 2, label);
      if (!withdrawn) assert.deepEqual(await readBoth(env), published, label);
    }
  });

  test(`A12 round 2 on ${adapter}: yesterday's publication minus today's around a forget: no count of a day, games moves with the day's records`, async () => {
    const env = open();
    let n = 0;
    const games = (count, day) => Array.from({ length: count }, () => casual({ id: recordId(0xd000 + n++), day }));
    // Five installs: a game each on the day the next publication leaves out, two each two days ago. Install 6 played 7
    // games two days ago, and forgets after the first publication; the five play two games each today.
    await deal(env, [...games(5, TODAY - 30), ...games(10, TODAY - 2)]);
    await post("/v1/events", { v: 1, iid: installId(6), games: games(7, TODAY - 2) }, env);
    await rebuildEvents(env, false, at(TODAY, 4));
    const before = (await readBoth(env)).map((text) => JSON.parse(text));
    assert.equal((await (await post("/v1/events/forget", { iid: installId(6) }, env)).json()).deleted, 7);
    await deal(env, games(10, TODAY));
    await rebuildEvents(env, false, at(TODAY + 1, 4));
    const after = (await readBoth(env)).map((text) => JSON.parse(text));

    // Before round 2 the Casual Standard day two days ago read 17 games, then 10: install 6's 7.
    assert.deepEqual(closedDayDifferences(before, after, TODAY), []);
    // The window's games lost the 7 deleted and the 5 of the day left out, and took in the 10 of today: 22, then 20.
    assert.deepEqual([before[0].games, after[0].games], [22, 20]);
  });
}

test("A12: the Worker's cron runs at the publication hour every day", () => {
  const toml = readFileSync(new URL("../wrangler.toml", import.meta.url), "utf8");
  const crons = JSON.parse(/^crons = (\[.*\])$/m.exec(toml)[1]);
  const daily = crons.filter((cron) => {
    const [minute, hours, ...rest] = cron.split(" ");
    return minute === "0" && hours.split(",").map(Number).includes(PUBLISH_HOUR) && rest.join(" ") === "* * *";
  });
  assert.equal(daily.length, 1, crons.join("; "));
});

test("A12: the Node service drops the triggers 0008 put on the records; those of the shared games and picks stay", () => {
  const { db } = nodeSqlite();
  const triggers = db.prepare("SELECT tbl_name AS t FROM sqlite_master WHERE type = 'trigger'").all().map((r) => r.t);
  assert.deepEqual([...new Set(triggers)].sort(), ["c", "g"]);
});

test("GET /v1/events/mulligan-pairs answers 400 to a missing or malformed format or class", async () => {
  const env = sqlite();
  for (const query of ["", "fmt=standard", "cls=MAGE", "fmt=classic&cls=MAGE", "fmt=STANDARD&cls=MAGE", "fmt=standard&cls=mage",
    "fmt=standard&cls=MA", "fmt=standard&cls=MAGE%27--", "fmt=standard&cls=", "fmt=standard%7Cwild&cls=MAGE"]) {
    const response = await pairs(env, query);
    assert.equal(response.status, 400, query);
    assert.equal(response.headers.get("cache-control"), "no-store");
  }
  assert.equal(env.db.prepare("SELECT COUNT(*) AS n FROM snap").get().n, 0, "a refused request builds nothing");
  assert.equal((await post("/v1/events/mulligan-pairs?fmt=standard&cls=MAGE", {}, env)).status, 404, "read-only");
});

// ---- The deletion fence: a forget between a build's reads and its publication (D1 has no transaction across them) --

/** Runs `between` once, at the moment the build has read the records and is about to publish. */
function interleave(env, between, every = false) {
  const batch = env.DB.batch;
  let busy = false;
  let done = false;
  env.DB.batch = async (list) => {
    if (!busy && (every || !done)) {
      busy = true;
      done = true;
      await between();
      busy = false;
    }
    return batch(list);
  };
}

test("a forget that lands between the build's reads and its publication is not published by that build", async () => {
  const env = sqlite();
  await spread(env, [1, 2, 3, 4, 5], 40, 24, { mull: hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]) });
  // Without the fence this build would publish the pair (200 games of 5 installs) it read before the forget.
  interleave(env, () => post("/v1/events/forget", { iid: install(5) }, env));

  await rebuildEvents(env, true, NOON);
  const response = await pairs(env);

  assert.equal(response.status, 200);
  assert.deepEqual((await response.json()).pairs, [], "the build counted again: 160 games of 4 installs");
  assert.deepEqual(JSON.parse(env.db.prepare("SELECT body FROM snap WHERE mode = 'mull-pairs'").get().body).groups, {});
  const summary = JSON.parse(env.db.prepare("SELECT body FROM snap WHERE mode = 'events'").get().body);
  assert.equal(summary.games, null, "the summary went through the same fence: 200 games of 5 installs before, 4 installs after");
});

test("the summary goes through the same fence", async () => {
  const env = sqlite();
  await spread(env, [1, 2, 3, 4, 5], 4, 2, { mode: "casual", rank: undefined, mull: hand(["CARD_A", "CARD_B"], ["CARD_A"]) });
  interleave(env, () => post("/v1/events/forget", { iid: install(1) }, env));

  await rebuildEvents(env, true, NOON);
  const response = await worker.fetch(new Request("https://pool.test/v1/events/summary"), env, { waitUntil() {} });

  const summary = await response.json();
  assert.equal(summary.updated, NOON, "published");
  assert.equal(summary.games, null, "20 games of 5 installs before the forget, 16 of 4 after");
});

test("a build that deletions keep overtaking publishes nothing and fails; the routes answer that nothing is published", async () => {
  const env = sqlite();
  await spread(env, [1, 2, 3, 4, 5], 40, 24, { mull: hand(["CARD_A", "CARD_B"], ["CARD_A", "CARD_B"]) });
  interleave(env, () => pruneEvents(env), true);

  await assert.rejects(rebuildEvents(env, true, NOON), /events_build_overtaken/);
  assert.equal(env.db.prepare("SELECT COUNT(*) AS n FROM snap WHERE mode IN ('events', 'mull-pairs')").get().n, 0);
  for (const response of [await pairs(env), await worker.fetch(new Request("https://pool.test/v1/events/summary"), env, { waitUntil() {} })]) {
    assert.equal(response.status, 200);
    assert.equal(response.headers.get("cache-control"), "no-store");
    assert.equal((await response.json()).reason, "not_published");
  }
});

test("the fence is a row of snap that deletions raise and nothing else touches", async () => {
  const env = sqlite();
  const revision = () => env.db.prepare("SELECT last_row FROM snap WHERE mode = 'events-rev'").get()?.last_row ?? 0;
  await send(env, install(1), 2, 1, {});
  await rebuildEvents(env, true);
  assert.equal(revision(), 0, "storing and building leave it alone");
  await post("/v1/events/forget", { iid: install(1) }, env);
  assert.equal(revision(), 1);
  await pruneEvents(env);
  assert.equal(revision(), 2);
  assert.equal(JSON.parse(await rebuildEvents(env, true)).rules, "events-summary-2", "a build after the deletions publishes again");
  assert.equal(revision(), 2);
});

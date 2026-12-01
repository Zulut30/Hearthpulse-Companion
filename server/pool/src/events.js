// Game records (docs/game-stats.md, ADR 0011): every finished game a player agreed to send, all modes, as one
// compact versioned record. What the record may hold is decided here: every field is checked and rebuilt, anything
// unknown is dropped, so a name or an account id the app never sends cannot be stored either.
//
// A record is one row of table `e` (WITHOUT ROWID: the row and the day index are the only writes), with the random id
// of the install that sent it so the player can have all of their records deleted (POST /v1/events/forget).
// Records are kept for KEEP_DAYS. Once a day, at PUBLISH_HOUR UTC, the cron job (the Node service: the timer of its
// record pass) publishes the summary (/v1/events/summary) over the days from the publication day - WINDOW_DAYS on,
// which is 31 days plus a record dated tomorrow: the games and, of the Casual, Arena and Brawl games, the games per day
// and for each mode, format and class the most picked Discover options and the mulligan keep rate per card, each from
// MIN_CELL games of MIN_PLAYERS installs or more. The same build makes the opening-hand pair table
// (/v1/events/mulligan-pairs, metric mulligan.pair_winrate of docs/analytics-metrics.md). A read serves what was
// published and builds nothing.
// Records are pseudonymous personal data (ADR 0011): one install's records are never published, and a deletion of
// records the publication read withdraws both views until the next day's publication, which counts without them.
// Nothing is built before it: a build right after a forget, set against the one before, would give the deleted records
// exactly (TASK-2026-11-26-pro-collection A12).
// A finished Arena run is one record of its own (mode "arena_run", contract K1 of TASK-2026-11-26-pro-collection). The
// Node service also publishes the views of node/records from the records at the same hour (docs/analytics-records.md):
// a forget withdraws the views that took its records until the next publication.

const CARD = /^[A-Za-z0-9_]{3,64}$/;
const TRIBE = /^[A-Z0-9_]{2,24}$/;
const HEX32 = /^[0-9a-f]{32}$/;
const CLASS = /^[A-Z]{4,14}$/;
// A 40-card deck with E.T.C.'s band and Zilliax's modules is a 224-character code the game writes (B2); 320 leaves room.
const DECK = /^[A-Za-z0-9+/=]{8,320}$/;
const ARCHETYPE = /^[\p{L}\p{N}' .&-]{2,48}$/u;
const MODES = new Set(["ranked", "casual", "arena", "brawl", "bg", "duos", "arena_run"]);
// The game's build (GameState.BuildNumber): it places a record in a balance patch (server/pool/data).
const MAX_BUILD = 99_999_999;
// The loss limit of each kind of Arena: a run is over at 12 wins or at its loss limit, and only then sent.
const RUN_LOSSES = new Map([["arena", 3], ["underground", 5]]);
const FORMATS = new Set(["standard", "wild", "classic", "twist"]);
const RANKS = new Set(["bronze", "silver", "gold", "platinum", "diamond", "legend"]);
const RESULTS = new Set(["W", "L", "T"]);
const KINDS = new Set(["discover", "adapt", "chooseone", "dredge", "excavate", "trinket", "quest", "reward", "hero", "choice"]);

const DAY = 86_400_000;
const HOUR = 3_600_000;
/**
 * The hour (UTC) of the daily publication of the summary and the pair table here and of the record views
 * (node/records/index.mjs): one reading a day (owner, 2026-12-01). 07:00 in Moscow, before most players' evening, and
 * after midnight UTC, so a publication counts up to the day it is made.
 */
export const PUBLISH_HOUR = 4;
/** The publication day of a time: a day runs from PUBLISH_HOUR UTC to the next. */
export const publicationOf = (now) => Math.floor((now - PUBLISH_HOUR * HOUR) / DAY);
/** When the publication of publication day `p` is due. */
export const publicationTime = (p) => p * DAY + PUBLISH_HOUR * HOUR;
const KEEP_DAYS = 180;
const WINDOW_DAYS = 30;
const MAX_BATCH = 20;
// One record as stored, after validation. A long Constructed game is about 4 KB.
const MAX_RECORD = 24 * 1024;
// Records stored per day: a record writes its row, its day index and its install index, and the clean-up deletes as
// many, so 8,000 records stay near 48,000 rows written a day (D1's free plan allows 100,000 for the whole database).
const EVENTS_DAILY = 8_000;
// A published cell needs this many games, and MIN_PLAYERS installs among them (one player's picks are not published).
const MIN_CELL = 10;
const MIN_PLAYERS = 5;
// Ratings at or above this are stored as this ("10000+"): the few players up there are on Blizzard's public leaderboard.
const MAX_MMR = 10_000;
const TOP = 200;
// The opening-hand pair table (rules mull-pairs-1): a pair is published from this many games with both cards kept,
// of MIN_PLAYERS installs or more; at most MAX_PAIRS pairs a format and class, most played first. With only the game's
// classes, that is at most 2 x 11 x 200 pairs, 1.21 MB with 64-character ids and eight-digit counts: under the
// 2,000,000 bytes D1 keeps in a row, so the table needs no ceiling of its own.
const PAIR_RULES = "mull-pairs-1";
const MIN_PAIR_GAMES = 200;
const MAX_PAIRS = 200;
const PAIR_FORMATS = new Set(["standard", "wild"]);
// The game's classes: a summary cell or a pair group names one of them. A record may name any word of CLASS; any other
// (a made-up one, NEUTRAL, or a class newer than this list) counts in the summary's cell without a class and is left
// out of the pair table, so a sender cannot open groups of its own.
const GAME_CLASSES = ["DEATHKNIGHT", "DEMONHUNTER", "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE", "SHAMAN",
  "WARLOCK", "WARRIOR"];
const quoted = (list) => list.map((x) => `'${x}'`).join(", ");
// Withdraws the summary and the pair table: body '' with `built` kept, so the day stays published and nothing is built
// before the next. The days they read start WINDOW_DAYS before the publication day, one more for a build before
// PUBLISH_HOUR (publicationOf); a record of those days sent after the build withdraws them too. Before the delete.
const withdrawReading = (filter) => `UPDATE snap SET body = '' WHERE mode IN ('events', 'mull-pairs')
  AND EXISTS (SELECT 1 FROM e WHERE e.day >= snap.built / ${DAY} - ${WINDOW_DAYS + 1} AND ${filter})`;
const WITHDRAW = withdrawReading("e.iid = ?1");
// The views of the Node service's record pass are `snap` rows with this prefix (node/records/index.mjs; none in D1),
// published once a day from the records of the 90 days up to that day. A forget withdraws the views that took the
// deleted records through env.RECORDS (the Node service's hook, in the forget's transaction; docs/analytics-records.md,
// "Deletion"). The clean-up withdraws a view only when its publication read a record the clean-up deletes, which a
// view published in the last 91 days never did: 180 days old is older than any view reads. That publication's index
// and count of withdrawals (`records-in:<view>`, `records-out:<view>`) go with it, so no key of an installation outlives
// the records it read (review n12). The first day a publication read is 89 days before its publication day, which is
// the day of `built`, or the day before for a pass before 04:00 UTC (review m16): 90 days before `built`'s day takes
// both. Read before the delete.
export const RECORD_VIEWS = "records:";
const WITHDRAW_RECORDS = `UPDATE snap SET body = '' WHERE mode LIKE '${RECORD_VIEWS}%' AND octet_length(body) > 0
  AND EXISTS (SELECT 1 FROM e WHERE e.day >= snap.built / ${DAY} - 90 AND `;
// The same first day, for the index rows of each view (`v`).
const DROP_RECORD_INDEXES = `DELETE FROM snap WHERE (mode LIKE 'records-in:%' OR mode LIKE 'records-out:%')
  AND EXISTS (SELECT 1 FROM snap AS v WHERE v.mode = '${RECORD_VIEWS}' || substr(snap.mode, instr(snap.mode, ':') + 1)
    AND EXISTS (SELECT 1 FROM e WHERE e.day >= v.built / ${DAY} - 90 AND e.day < ?1))`;
// The deletion fence. D1 gives a build no transaction across its reads, so a forget can land between the moment a
// build read the records and the moment it publishes. Row 'events-rev' of `snap` counts deletions (in last_row): every
// batch that deletes records raises it, a build notes it before its first read, and PUBLISH writes only while it is
// still the same. A build that lost the race publishes nothing and counts again from the records that are left.
const REVISION = "SELECT last_row FROM snap WHERE mode = 'events-rev'";
const DELETED = `INSERT INTO snap (mode, last_row, built, body) VALUES ('events-rev', 1, ?1, '')
  ON CONFLICT(mode) DO UPDATE SET last_row = last_row + 1, built = ?1`;
const PUBLISH = `INSERT INTO snap (mode, last_row, built, body)
  SELECT ?4, ?1, ?2, ?3 WHERE COALESCE((${REVISION}), 0) = ?5
  ON CONFLICT(mode) DO UPDATE SET last_row = excluded.last_row, built = excluded.built, body = excluded.body`;
const BUILD_ATTEMPTS = 3;
const changes = (result) => result?.meta?.changes ?? result?.changes ?? 0;

const MAX = { plays: 400, oplays: 200, choices: 120, draws: 300, exc: 40, mull: 6, turns: 200, buys: 300, sells: 300 };

const int = (x, min, max) => Number.isInteger(x) && x >= min && x <= max;
const card = (x) => typeof x === "string" && CARD.test(x);
const cards = (list, max) => Array.isArray(list) && list.length <= max && list.every(card);
const turn = (x) => int(x, 0, MAX.turns);

/** Keeps only the rows <paramref name="ok"/> accepts, at most <paramref name="max"/>, each rebuilt by <paramref name="map"/>. */
function rows(list, max, ok, map = (r) => r) {
  if (!Array.isArray(list)) return undefined;
  const kept = [];
  for (const r of list) {
    if (kept.length >= max) break;
    if (Array.isArray(r) && ok(r)) kept.push(map(r));
  }
  return kept;
}

const choiceRow = (r) => turn(r[0]) && typeof r[1] === "string" && (r[2] === null || card(r[2]))
  && cards(r[3], 8) && r[3].length >= 2 && cards(r[4], 4) && r[4].length >= 1 && r[4].every((c) => r[3].includes(c));
const choiceOf = (r) => [r[0], KINDS.has(r[1]) ? r[1] : "choice", r[2], [...new Set(r[3])], [...new Set(r[4])]];
const turnCard = (list, max) => rows(list, max, (r) => turn(r[0]) && card(r[1]), (r) => [r[0], r[1]]);

function mulligan(m) {
  if (!m || typeof m !== "object" || Array.isArray(m)) return undefined;
  const parts = ["o", "k", "r", "n"].map((key) => m[key] ?? []);
  if (!parts.every((list) => cards(list, MAX.mull)) || parts[0].length === 0) return undefined;
  const [o, k, r, n] = parts;
  return { o, k, r, n };
}

function battlegrounds(b) {
  if (!b || typeof b !== "object" || Array.isArray(b)) return null;
  if (!int(b.placement, 1, 8)) return null;
  const out = { placement: b.placement };
  if (card(b.picked)) out.picked = b.picked;
  if (cards(b.offered, 4)) out.offered = [...new Set(b.offered)];
  if (int(b.mmr, 0, 30_000) && b.mmr % 500 === 0) out.mmr = Math.min(b.mmr, MAX_MMR);
  if (card(b.anomaly)) out.anomaly = b.anomaly;
  if (Array.isArray(b.tribes) && b.tribes.length <= 8 && b.tribes.every((t) => typeof t === "string" && TRIBE.test(t))) out.tribes = [...new Set(b.tribes)];
  // The main tribe of the final board (PoolGame.MainTribe): a tribe or MIXED.
  if (typeof b.comp === "string" && TRIBE.test(b.comp)) out.comp = b.comp;
  if (int(b.tier, 1, 7)) out.tier = b.tier;
  if (int(b.triples, 0, 60)) out.triples = b.triples;
  const tierups = rows(b.tierups, 8, (r) => turn(r[0]) && int(r[1], 2, 7), (r) => [r[0], r[1]]);
  if (tierups) out.tierups = tierups;
  if (b.trinkets && typeof b.trinkets === "object" && cards(b.trinkets.o ?? [], 12) && cards(b.trinkets.p ?? [], 4)) {
    out.trinkets = { o: [...new Set(b.trinkets.o ?? [])], p: [...new Set(b.trinkets.p ?? [])] };
  }
  if (cards(b.quests, 8)) out.quests = b.quests;
  if (Array.isArray(b.board) && b.board.length <= 7) {
    const board = b.board.filter((m) => m && card(m.c) && int(m.a, 0, 100_000) && int(m.h, 0, 100_000))
      .map((m) => ({ c: m.c, g: m.g ? 1 : 0, a: m.a, h: m.h }));
    if (board.length === b.board.length) out.board = board;
  }
  for (const key of ["buys", "sells"]) {
    const list = turnCard(b[key], MAX[key]);
    if (list) out[key] = list;
  }
  const choices = rows(b.choices, MAX.choices, choiceRow, choiceOf);
  if (choices) out.choices = choices;
  const plays = turnCard(b.plays, MAX.plays);
  if (plays) out.plays = plays;
  const combats = rows(b.combats, 60, (r) => turn(r[0]) && ["W", "T", "L"].includes(r[1]) && int(r[2], 0, 100) && int(r[3], 0, 100),
    (r) => [r[0], r[1], r[2], r[3]]);
  if (combats) out.combats = combats;
  return out;
}

/** The fields every record may carry next to its own: the app version and the game's build. */
function common(g, out) {
  if (typeof g.app === "string" && /^\d{1,3}\.\d{1,3}\.\d{1,4}$/.test(g.app)) out.app = g.app;
  if (int(g.build, 1, MAX_BUILD)) out.build = g.build;
}

/**
 * A finished Arena run (contract K1): {id, day, mode: "arena_run", app?, build?, run: {kind, cls, wins, losses}}, no
 * result of its own. A run that is not over (fewer than 12 wins and fewer losses than its limit), or that claims both
 * ends at once, is not a run summary: null. Stored with no format. A deck is not kept: no metric reads one (LEGAL L-m3
 * of TASK-2026-11-26-pro-collection), so a run.deck an app sends is dropped like any unknown field.
 */
function arenaRun(g, day) {
  const r = g.run;
  if (!r || typeof r !== "object" || Array.isArray(r)) return null;
  const limit = RUN_LOSSES.get(r.kind);
  if (!limit || typeof r.cls !== "string" || !CLASS.test(r.cls) || !int(r.wins, 0, 12) || !int(r.losses, 0, limit)) return null;
  if ((r.wins === 12) === (r.losses === limit)) return null;
  const out = { id: g.id, day, mode: "arena_run" };
  common(g, out);
  out.run = { kind: r.kind, cls: r.cls, wins: r.wins, losses: r.losses };
  return { id: g.id, day, mode: "arena_run", fmt: null, body: JSON.stringify(out) };
}

/**
 * The record as stored ({id, day, mode, fmt, body}), or null when a core field is missing or out of range, or the
 * record is too big. Bad optional parts are dropped; unknown fields never reach the database.
 */
export function validateEvent(g, today) {
  if (!g || typeof g !== "object" || Array.isArray(g)) return null;
  if (typeof g.id !== "string" || !HEX32.test(g.id) || !MODES.has(g.mode)) return null;
  const day = g.day ?? today;
  if (!int(day, today - 400, today + 1)) return null;
  if (g.mode === "arena_run") return arenaRun(g, day);
  if (!RESULTS.has(g.res)) return null;
  if (g.fmt !== undefined && g.fmt !== null && !FORMATS.has(g.fmt)) return null;
  if (g.turns !== undefined && !int(g.turns, 0, MAX.turns)) return null;
  if (g.secs !== undefined && !int(g.secs, 0, 6 * 3600)) return null;

  const bgMode = g.mode === "bg" || g.mode === "duos";
  const out = { id: g.id, day, mode: g.mode, res: g.res };
  if (g.fmt) out.fmt = g.fmt;
  if (g.turns !== undefined) out.turns = g.turns;
  if (g.secs !== undefined) out.secs = g.secs;
  common(g, out);

  if (bgMode) {
    const b = battlegrounds(g.bg);
    if (!b) return null;
    out.bg = b;
  } else {
    if (RANKS.has(g.rank)) out.rank = g.rank;
    // Diamond 4 to 1 (star level 47 to 50) of a Ranked game: the "d4-1" rank bucket.
    if (g.mode === "ranked" && out.rank === "diamond" && g.band === "d4-1") out.band = g.band;
    for (const key of ["cls", "ocls"]) if (typeof g[key] === "string" && CLASS.test(g[key])) out[key] = g[key];
    if (card(g.hero)) out.hero = g.hero;
    if (typeof g.deck === "string" && DECK.test(g.deck)) out.deck = g.deck;
    if (typeof g.oarch === "string" && ARCHETYPE.test(g.oarch)) out.oarch = g.oarch;
    if (typeof g.first === "boolean") out.first = g.first;
    const mull = mulligan(g.mull);
    if (mull) out.mull = mull;
    const plays = rows(g.plays, MAX.plays, (r) => turn(r[0]) && card(r[1]) && int(r[2], 0, 30) && int(r[3], 0, 1), (r) => [r[0], r[1], r[2], r[3]]);
    if (plays) out.plays = plays;
    // [turn, card] from an older app, [turn, card, created] from a newer one: created 1 when the card was not in the
    // opponent's starting deck. A row with another third element is dropped.
    const oplays = rows(g.oplays, MAX.oplays, (r) => turn(r[0]) && card(r[1]) && (r.length === 2 || int(r[2], 0, 1)),
      (r) => (r.length === 2 ? [r[0], r[1]] : [r[0], r[1], r[2]]));
    if (oplays) out.oplays = oplays;
    const choices = rows(g.choices, MAX.choices, choiceRow, choiceOf);
    if (choices) out.choices = choices;
    const draws = rows(g.draws, MAX.draws, (r) => turn(r[0]) && card(r[1]) && int(r[2], 0, 1), (r) => [r[0], r[1], r[2]]);
    if (draws) out.draws = draws;
    const exc = turnCard(g.exc, MAX.exc);
    if (exc) out.exc = exc;
  }

  const body = JSON.stringify(out);
  if (body.length > MAX_RECORD) return null;
  return { id: g.id, day, mode: g.mode, fmt: out.fmt ?? null, body };
}

const INSERT = `INSERT OR IGNORE INTO e (id, iid, day, mode, fmt, v, body)
  SELECT json_extract(value, '$.id'), ?2, json_extract(value, '$.day'), json_extract(value, '$.mode'), json_extract(value, '$.fmt'), 1,
         json_extract(value, '$.body')
  FROM json_each(?1)`;

/** POST /v1/events: {v:1, iid, games:[...]}, 1 to 20 records. */
export async function submitEvents(body, env, reply) {
  const today = Math.floor(Date.now() / DAY);
  if (body?.v !== 1 || typeof body.iid !== "string" || !HEX32.test(body.iid)) return reply({ error: "send {v:1, iid, games}" }, 400);
  const batch = Array.isArray(body.games) ? body.games : [];
  if (batch.length === 0 || batch.length > MAX_BATCH) return reply({ error: "send 1 to 20 games" }, 400);
  const records = batch.map((g) => validateEvent(g, today)).filter(Boolean);
  if (records.length === 0) return reply({ error: "invalid game" }, 400);

  const limit = Number(env.EVENTS_DAILY ?? EVENTS_DAILY);
  const quota = await env.DB.prepare(`INSERT INTO equota (day, n) SELECT ?1, ?2 WHERE ?2 <= ?3
    ON CONFLICT(day) DO UPDATE SET n = n + ?2 WHERE n + ?2 <= ?3`).bind(today, records.length, limit).run();
  if ((quota?.meta?.changes ?? quota?.changes ?? 0) !== 1) return reply({ error: "full for today, try tomorrow" }, 503, { "retry-after": "3600" });
  await env.DB.prepare(INSERT).bind(JSON.stringify(records), body.iid).run();
  return reply({ ok: true, stored: records.length });
}

/** POST /v1/events/forget: {iid}. Deletes every record that install sent. Only the app knows its install id. */
export async function forgetEvents(body, env, reply) {
  if (typeof body?.iid !== "string" || !HEX32.test(body.iid)) return reply({ error: "send {iid}" }, 400);
  // The Node service withdraws its record views that took these records, in the request's transaction. Its hook is
  // synchronous (node:sqlite), as the batch below is: every write of a forget is done when this call returns.
  env.RECORDS?.forget(body.iid);
  // One batch (a transaction in D1 and in the Node service): the records and the views they were read into go
  // together, and the fence rises with them, so a build that read these records before the delete cannot publish them
  // after it.
  const [, result] = await env.DB.batch([
    env.DB.prepare(WITHDRAW).bind(body.iid),
    env.DB.prepare("DELETE FROM e WHERE iid = ?1").bind(body.iid),
    env.DB.prepare(DELETED).bind(Date.now()),
  ]);
  return reply({ ok: true, deleted: changes(result) });
}

// The clean-up: the records it deletes, older than KEEP_DAYS, which only a publication five months old read (a pool
// that published nothing since). Records that came in since the publication withdraw nothing: they wait for the next.
const WITHDRAW_OLD = withdrawReading("e.day < ?1");

/** Deletes records older than KEEP_DAYS and the events' old daily counters. */
export async function pruneEvents(env, today = Math.floor(Date.now() / DAY)) {
  await env.DB.batch([
    env.DB.prepare(DROP_RECORD_INDEXES).bind(today - KEEP_DAYS),
    env.DB.prepare(WITHDRAW_RECORDS + "day < ?1)").bind(today - KEEP_DAYS),
    env.DB.prepare(WITHDRAW_OLD).bind(today - KEEP_DAYS),
    env.DB.prepare("DELETE FROM e WHERE day < ?1").bind(today - KEEP_DAYS),
    env.DB.prepare("DELETE FROM equota WHERE day < ?1").bind(today - 7),
    env.DB.prepare(DELETED).bind(Date.now()),
  ]);
}

const round = (x) => Math.round(x * 1000) / 1000;

// Opening-hand pairs. The sample: Ranked Standard/Wild records of the last WINDOW_DAYS up to today (a record may be
// dated tomorrow by a clock that runs ahead, validateEvent allows one day: it waits until that day comes) with one of
// the game's classes, a win or a loss and a mulligan. Every pair of different cards offered together in one opening
// hand falls into one of four cells by what was kept (both, only a, only b, neither). The cells are disjoint and every
// game of a pair comes from a deck holding both cards, so the comparison cells are the pair's own base numbers, not the
// class's: two cards of one strong archetype do not look like a synergy (or its opposite) merely because their deck
// wins more than the class does.
const PAIR_CELLS = [["both", 3], ["onlyA", 2], ["onlyB", 1], ["none", 0]];
const PAIRS_SQL = `
  WITH r AS (
    SELECT id, iid, fmt, json_extract(body, '$.cls') AS cls, json_extract(body, '$.res') = 'W' AS won, body
    FROM e
    WHERE day >= ?1 AND day <= ?4 AND mode = 'ranked' AND fmt IN ('standard', 'wild')
      AND json_extract(body, '$.res') IN ('W', 'L') AND json_extract(body, '$.cls') IN (${quoted(GAME_CLASSES)})
  ), o AS (
    SELECT DISTINCT r.id, r.iid, r.fmt, r.cls, r.won, x.value AS card,
           EXISTS (SELECT 1 FROM json_each(r.body, '$.mull.k') k WHERE k.value = x.value) AS kept
    FROM r, json_each(r.body, '$.mull.o') x
  ), p AS (
    SELECT a.iid, a.fmt, a.cls, a.won, a.card AS a, b.card AS b, a.kept * 2 + b.kept AS cell
    FROM o a JOIN o b ON b.id = a.id AND a.card < b.card
  )
  SELECT fmt, cls, a, b,
    ${PAIR_CELLS.map(([, n]) => `SUM(cell = ${n}) AS g${n}, SUM(cell = ${n} AND won) AS w${n}, COUNT(DISTINCT CASE WHEN cell = ${n} THEN iid END) AS i${n}`).join(", ")}
  FROM p GROUP BY fmt, cls, a, b
  HAVING g3 >= ?2 AND i3 >= ?3
  ORDER BY fmt, cls, g3 DESC, a, b`;

/**
 * The pair table as stored: {window, updated, groups: {"<fmt>|<CLASS>": [pair, ...]}}. A pair is
 * {a, b, installs, both: [games, wins], onlyA, onlyB, none}; a comparison cell (only a kept, only b kept, neither
 * kept) is null under MIN_PLAYERS installs or MIN_CELL games. No install id, record id or deck.
 */
async function buildPairs(env, since, today, now) {
  const rows = (await env.DB.prepare(PAIRS_SQL).bind(since, MIN_PAIR_GAMES, MIN_PLAYERS, today).all()).results;
  const groups = {};
  for (const r of rows) {
    const list = groups[`${r.fmt}|${r.cls}`] ??= [];
    if (list.length >= MAX_PAIRS) continue;
    const pair = { a: r.a, b: r.b, installs: r.i3 };
    for (const [name, n] of PAIR_CELLS) {
      pair[name] = r[`i${n}`] >= MIN_PLAYERS && r[`g${n}`] >= MIN_CELL ? [r[`g${n}`], r[`w${n}`]] : null;
    }
    list.push(pair);
  }
  return { window: WINDOW_DAYS, updated: now, groups };
}

/**
 * The daily publication of the summary and the pair table at `now`: due at the first call of a publication day (from
 * PUBLISH_HOUR UTC; at once for a pool with none) or with force; records that came in and a withdrawal do not make it
 * due. Written together, behind the deletion fence. Returns the summary's body, null when not due; throws when
 * deletions kept overtaking the build (nothing is published; the next call tries again).
 */
export async function rebuildEvents(env, force = false, now = Date.now()) {
  if (!force) {
    const last = await env.DB.prepare("SELECT built FROM snap WHERE mode = 'events'").first();
    if (last && publicationOf(last.built) >= publicationOf(now)) return null;
  }
  for (let attempt = 0; attempt < BUILD_ATTEMPTS; attempt++) {
    const built = await buildOnce(env, now);
    if (built !== undefined) return built;
  }
  throw new Error("events_build_overtaken");
}

// The summary's rules (docs/game-stats.md): no cell sums modes, formats or classes.
const SUMMARY_RULES = "events-summary-2";
// The modes of the mulligan and choice cells and of the days. Not Ranked or Battlegrounds: the record views publish
// their numbers (Ranked's keep rates and choices by rank, the games of both by rank or rating) under the nesting check
// of docs/analytics-records.md, which a summary cell or day of the same games would get around (A3 review m2, m8).
// A finished Arena run (arena_run) is no game and holds no mulligan or choice.
const CELL_MODES = ["casual", "arena", "brawl"];
// A list has at most 3 modes x 5 formats x 12 classes (GAME_CLASSES and none) = 180 groups. The body's ceiling in
// bytes: half of the 2,000,000 D1 keeps in a row. The summary is written in one batch with the pair table, so a body
// D1 refused would take the pairs down with it.
const BODY_MAX = 1_000_000;

// The window's records of CELL_MODES, each read once (MATERIALIZED): its class and the one list a query counts. Read
// inside the join, json_extract(e.body, ...) parsed the whole record again for every option or copy it offered.
const windowRecords = (list) => `WITH r AS MATERIALIZED (
  SELECT id, iid, mode, fmt, json_extract(body, '${list}') AS list,
         CASE WHEN json_extract(body, '$.cls') IN (${quoted(GAME_CLASSES)}) THEN json_extract(body, '$.cls') END AS cls
  FROM e WHERE day >= ?1 AND mode IN (${quoted(CELL_MODES)}))`;

/**
 * The rows of each list in order: at most TOP of each group its `key` names, so a big group does not crowd out a small
 * one, and `budget` bytes of JSON in all, past which every group keeps its first k rows, the largest k that fits.
 * A row's strings are ASCII (validateEvent's patterns): a length is a size in bytes.
 */
function capRows(lists, budget) {
  const placed = lists.map(({ rows, key }) => {
    const taken = new Map();
    return rows.map((row) => {
      const group = JSON.stringify(key(row));
      const place = taken.get(group) ?? 0;
      taken.set(group, place + 1);
      return { row, place };
    });
  });
  // Bytes of the rows at each place of their groups, a comma each.
  const size = new Array(TOP).fill(0);
  for (const list of placed) for (const { row, place } of list) if (place < TOP) size[place] += JSON.stringify(row).length + 1;
  let k = 0;
  for (let used = 0; k < TOP && used + size[k] <= budget; k++) used += size[k];
  return placed.map((list) => list.filter(({ place }) => place < k).map(({ row }) => row));
}

/** One build, published at `now`: the summary's body, or undefined when a deletion overtook it (nothing is written). */
async function buildOnce(env, now) {
  // Before any read of the records: whatever is deleted from here on raises the fence above this number.
  const revision = (await env.DB.prepare(REVISION).first())?.last_row ?? 0;
  // The publication day, not the UTC day: a build before PUBLISH_HOUR publishes the day before, so a day's windows are
  // published once, at the hour, as the record views' are.
  const today = publicationOf(now);
  const since = today - WINDOW_DAYS;
  const last = (await env.DB.prepare("SELECT COUNT(*) AS n FROM e").first())?.n ?? 0;

  // A day is a cell too, of CELL_MODES only.
  const days = (await env.DB.prepare(
    `SELECT day, mode, fmt, COUNT(*) AS games FROM e WHERE day >= ?1 AND mode IN (${quoted(CELL_MODES)}) GROUP BY day, mode, fmt
     HAVING COUNT(DISTINCT iid) >= ?2 AND COUNT(*) >= ?3 ORDER BY day, mode, fmt`).bind(since, MIN_PLAYERS, MIN_CELL).all()).results;
  // An option offered by a Discover-style card, and whether it was the one taken, by the player's class: a neutral
  // source offers each class cards of its own. A format, class or source the record does not name is a cell of its own
  // (null), here and in the mulligan below, never merged into a named one. Both queries hand over at most TOP cells a
  // group (ROW_NUMBER): a sender's records can hold any number of cells above the floor, and every row handed over
  // stays in memory until the build ends (A3 review M2).
  const discover = (await env.DB.prepare(
    `${windowRecords("$.choices")}, cell AS (
     SELECT r.mode AS mode, r.fmt AS fmt, r.cls AS cls, json_extract(c.value, '$[1]') AS kind,
            json_extract(c.value, '$[2]') AS source, o.value AS card, COUNT(*) AS offered,
            SUM(EXISTS (SELECT 1 FROM json_each(c.value, '$[4]') p WHERE p.value = o.value)) AS picked
     FROM r, json_each(r.list) c, json_each(c.value, '$[3]') o
     WHERE json_extract(c.value, '$[1]') IN ('discover', 'adapt', 'chooseone', 'dredge')
     GROUP BY r.mode, r.fmt, r.cls, kind, source, card HAVING COUNT(DISTINCT r.id) >= ?2 AND COUNT(DISTINCT r.iid) >= ?3)
     SELECT mode, fmt, cls, kind, source, card, offered, picked FROM (
       SELECT *, ROW_NUMBER() OVER (PARTITION BY mode, fmt, cls ORDER BY picked DESC, offered DESC, kind, source, card) AS place FROM cell)
     WHERE place <= ${TOP} ORDER BY mode, fmt, cls, place`)
    .bind(since, MIN_CELL, MIN_PLAYERS).all()).results;
  // Copies count one by one (the app sends one entry per copy, validateEvent keeps duplicates): the i-th offered copy
  // of a card is kept when the hand kept at least i copies of it. A game so keeps min(offered, kept) copies, and a
  // kept list longer than the offer adds nothing. The floor still counts games and installs, not copies.
  const mulligan = (await env.DB.prepare(
    `${windowRecords("$.mull")}, cell AS (
     SELECT r.mode AS mode, r.fmt AS fmt, r.cls AS cls, o.value AS card, COUNT(*) AS offered,
            SUM((SELECT COUNT(*) FROM json_each(r.list, '$.o') p WHERE p.value = o.value AND p.key <= o.key)
             <= (SELECT COUNT(*) FROM json_each(r.list, '$.k') k WHERE k.value = o.value)) AS kept
     FROM r, json_each(r.list, '$.o') o
     GROUP BY r.mode, r.fmt, r.cls, card HAVING COUNT(DISTINCT r.id) >= ?2 AND COUNT(DISTINCT r.iid) >= ?3)
     SELECT mode, fmt, cls, card, offered, kept FROM (
       SELECT *, ROW_NUMBER() OVER (PARTITION BY mode, fmt, cls ORDER BY offered DESC, card) AS place FROM cell)
     WHERE place <= ${TOP} ORDER BY mode, fmt, cls, place`)
    .bind(since, MIN_CELL, MIN_PLAYERS).all()).results;

  // The games come from the day index alone, without finished Arena runs: a run sums up games that came as records of
  // their own. The install count stops at the floor, reading records only until it has found MIN_PLAYERS installs. It
  // reads them by day too (INDEXED BY): by install, the planner's choice, it read every stored record when the window
  // held fewer installs (A3 QA Q5).
  const total = await env.DB.prepare(
    `SELECT (SELECT COUNT(*) FROM e WHERE day >= ?1 AND mode <> 'arena_run') AS games,
            (SELECT COUNT(*) FROM (SELECT DISTINCT iid FROM e INDEXED BY e_by_day WHERE day >= ?1 AND mode <> 'arena_run' LIMIT ?2)) AS installs`)
    .bind(since, MIN_PLAYERS).first();
  const head = {
    rules: SUMMARY_RULES,
    window: WINDOW_DAYS,
    updated: now,
    // Like every other number, from MIN_PLAYERS installs (rule K3 of the record views): a pilot's games are not shown.
    games: (total?.installs ?? 0) >= MIN_PLAYERS ? total.games : null,
    days: days.map((r) => ({ day: r.day, mode: r.mode, fmt: r.fmt ?? null, games: r.games })),
  };
  const group = (r) => [r.mode, r.fmt, r.cls];
  const [discoverRows, mulliganRows] = capRows([
    { key: group, rows: discover.map((r) => ({
      mode: r.mode, fmt: r.fmt ?? null, cls: r.cls ?? null, kind: r.kind, source: r.source ?? null, card: r.card,
      offered: r.offered, picked: r.picked, rate: round(r.picked / r.offered),
    })) },
    { key: group, rows: mulligan.map((r) => ({
      mode: r.mode, fmt: r.fmt ?? null, cls: r.cls ?? null, card: r.card, offered: r.offered, kept: r.kept, rate: round(r.kept / r.offered),
    })) },
  ], BODY_MAX - JSON.stringify({ ...head, discover: [], mulligan: [] }).length);
  const body = JSON.stringify({ ...head, discover: discoverRows, mulligan: mulliganRows });
  const pairs = JSON.stringify(await buildPairs(env, since, today, now));
  // One batch: both views are written, or (a deletion since `revision`) neither.
  const written = await env.DB.batch([
    env.DB.prepare(PUBLISH).bind(last, now, body, "events", revision),
    env.DB.prepare(PUBLISH).bind(last, now, pairs, "mull-pairs", revision),
  ]);
  return written.every((result) => changes(result) === 1) ? body : undefined;
}

// Deletion-sensitive aggregates must never survive a forget in an unpurgeable public cache.
const NO_STORE = { "cache-control": "no-store" };
// Why a view serves no numbers, in the words of the record views' envelope (docs/analytics-records.md): never
// published, or withdrawn by a deletion until the next publication.
const unpublished = (row) => (row ? "rebuilding" : "not_published");

/**
 * GET /v1/events/summary: the summary as published; a read never builds. With none to serve, the same shape with no
 * numbers, `updated` null and a `reason`.
 */
export async function eventsSummary(request, env, ctx, reply) {
  const row = await env.DB.prepare("SELECT body FROM snap WHERE mode = 'events'").first();
  if (row?.body) return reply(row.body, 200, NO_STORE);
  return reply({ rules: SUMMARY_RULES, window: WINDOW_DAYS, updated: null, reason: unpublished(row), games: null, days: [],
    discover: [], mulligan: [] }, 200, NO_STORE);
}

/**
 * GET /v1/events/mulligan-pairs?fmt=standard|wild&cls=<CLASS>: the opening-hand pairs of one format and class (metric
 * mulligan.pair_winrate), from the published table; a read never builds. With none to serve, the same answer with no
 * pairs, `updated` null and a `reason`: the app reads it as a group without pairs.
 */
export async function mulliganPairs(url, env, reply) {
  const fmt = url.searchParams.get("fmt");
  const cls = url.searchParams.get("cls");
  if (!PAIR_FORMATS.has(fmt) || typeof cls !== "string" || !CLASS.test(cls)) {
    return reply({ error: "send fmt=standard|wild and cls=<CLASS>" }, 400, NO_STORE);
  }
  const row = await env.DB.prepare("SELECT body FROM snap WHERE mode = 'mull-pairs'").first();
  const table = row?.body ? JSON.parse(row.body) : null;
  return reply({
    v: 1, metric: "mulligan.pair_winrate", rules: PAIR_RULES, fmt, cls,
    window: table?.window ?? WINDOW_DAYS, updated: table?.updated ?? null, ...(table ? {} : { reason: unpublished(row) }),
    minGames: MIN_PAIR_GAMES, minInstalls: MIN_PLAYERS, pairs: table?.groups[`${fmt}|${cls}`] ?? [],
  }, 200, NO_STORE);
}

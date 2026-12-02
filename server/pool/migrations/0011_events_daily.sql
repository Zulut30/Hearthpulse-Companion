-- The summary and the pair table of the game records publish once a day (TASK-2026-11-26-pro-collection A12,
-- docs/game-stats.md): the triggers 0008 put on `e` took the summary away at every record stored or deleted, for the
-- next run to build it again. Schema only, idempotent; those on `g` and `c` stay. The Node service runs this after 0008
-- at every start; a D1 database that took 0008 takes it before the Worker that publishes once a day.
DROP TRIGGER IF EXISTS e_snap_insert;
DROP TRIGGER IF EXISTS e_snap_delete;
DROP TRIGGER IF EXISTS e_snap_update;

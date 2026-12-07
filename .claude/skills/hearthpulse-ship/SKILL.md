---
name: hearthpulse-ship
description: Use for every Hearthpulse feature or fix request in the coordinating session - on by default, no trigger word needed ("сделай", "добавь", "исправь", "доработай") - to carry it from request to a working feature in the app without confirmations - split into sessions, verify, merge into main, push, build, restart the app, delete the finished sessions. Also "/hearthpulse-ship", "доведи до приложения", "сделай и залей", "без подтверждений". A session started in a wt-* worktree does not run it.
---

# From a task to a working feature in the app

The owner said (2026-10-27): "я даю тебе задачу, ты разделяешь её на сессии, проверяешь всё ли сделано корректно,
делаешь пуш, после чего собираешь приложение и удаляешь сессию — я устал кучу раз подтверждать да коммит да слить".

**Calling this flow is the explicit permission** for: commits on `claude/*` branches, merging them into `main`,
`git push origin main`, rebuilding and restarting the local app, deleting the finished sessions, and removing their
merged worktrees and branches. Do not ask "commit?", "merge?", "push?" along the way. Report once at the end.

Still stop and ask only for:

- a release: version bump, tag `v*`, GitHub release (see [hearthpulse-release](../hearthpulse-release/SKILL.md));
- a `hearthpulse-legal` Blocker the owner has not already accepted;
- a choice that changes what the feature does (two reasonable behaviours, the request does not say which);
- tests or build still red after a real fix attempt; deleting anything that is not merged.

Renders (`--render-ui`, `render.py`) need no question: allowed on a data copy (`HEARTHPULSE_DATA`), both UIs, all
themes, never while `Hearthstone.exe` runs - then skip the render and say so (owner, 2026-10-29). A brief may forbid
them.

Related: [hearthpulse-parallel-work](../hearthpulse-parallel-work/SKILL.md) (how to split by files),
[hearthpulse-review](../hearthpulse-review/SKILL.md), [hearthpulse-testing](../hearthpulse-testing/SKILL.md).

Resolve `$repo` with `git rev-parse --show-toplevel`. Use the worktree path returned by the environment's
orchestrator; only outside such an environment choose a sibling `wt-<name>` yourself.

## Session tools by environment

The steps below name the action; this table names the tool. T3 tools come from the `t3-code` MCP server.

| Action | Native provider | T3 Code |
|---|---|---|
| Run a role | Claude `Agent` with its role type; Codex `spawn_agent` with `task_name` and `message` naming the role file and skills | Use the native agent for the same provider when settings and workspace allow it; otherwise `delegate_task` |
| Separate checkout, other provider or background task | Use the environment's supported isolated-task API | `delegate_task` with `isolation: "worktree"`; call `orchestrator_capabilities` once before the first delegate and use its provider/model ids |
| Receive completion | Follow the native tool's documented completion or wait mechanism | Follow `next` from the delegate; an async completion wakes the coordinator, so end the turn instead of polling |
| A new review or re-check | A new role invocation with the reviewed SHA and brief | A new `delegate_task`, not a message reusing an old review |
| Independent chat explicitly requested by the owner | Use an available thread/session API | `t3_thread_launch` with `workspaceStrategy`; this is not the substitute for a subagent |
| Finish a completed session | Native cleanup only if supported | Archive the completed child with `t3_thread_organize`; do not archive a separate chat the owner is using |

Read the available tool schema before using a name or parameter. Runtime tool instructions override this table.
Do not ask the owner how an API works when its schema is available. Report a missing capability honestly;
do not silently switch a user-selected provider/model. Never create a delegated checkout in the shell when the
environment owns its isolation.

## 1. Split into sessions

- Anything bigger than a small fix: get the task card, packages and design from
  [hearthpulse-team](../hearthpulse-team/SKILL.md) §1-4 - it runs this section with role briefs and QA/review.
- One session per independent area (files do not overlap - see parallel-work §1-3). A small task (a handful of
  edits) is one session; never do the feature in the coordinating session itself.
- Obtain the isolated checkout through the environment's task API (above). Outside an orchestrated environment,
  `git -C $repo worktree add <sibling-path> -b claude/<name> main` is the fallback.
- Start the task in that bound checkout with a fresh context and the brief as its first message. Use the branch
  actually returned by the tool, even if its naming prefix differs from `claude/`.
- Brief: **the skills the session loads first, by name** (`hearthpulse-dev` and the 1-2 rows of the `CLAUDE.md`
  table for its area: a session that is not told skips them), goal in the user's words, owned files, both UIs
  (WPF + Avalonia) when user-facing, scoped checks through
  `tools/dev/check.ps1` for the package, renders through `hearthpulse-visual-check` on a data
  copy and never while `Hearthstone.exe` runs (or "no render" when this task forbids it), **commit to
  `claude/<name>` only, no push, no merge**, final report = commits + test counts + what was not checked.

## 2. Verify each finished session

When a session reports, check it yourself before merging, by the
[hearthpulse-review](../hearthpulse-review/SKILL.md) checklist - its note is not proof:

- `git -C $repo log --oneline main..claude/<name>` and `git -C $repo diff --stat main...claude/<name>`; read the
  diff of the risky parts (shared files, game memory, settings, data).
- Does it do what the user asked, in both UIs? Clutter, debug code, leftover TODOs?
- Missing piece or bug -> write to the session to fix it in its branch, wait for its report, check again.
- Touches game memory, input, third-party data/code, paid features or user data -> run the `hearthpulse-legal` agent.

## 3. Merge, build, test

In `$repo` on `main` (clean tree, `git pull --ff-only` first):

For changes confined to docs, skills or development scripts, exercise the affected tooling and catalogue checks.
The steps below apply to changes to the app or its shipped resources.

```powershell
git merge --no-edit refs/heads/claude/<name>        # one branch at a time, fewest conflicts first
Get-Process Hearthpulse -ErrorAction SilentlyContinue | Stop-Process -Force   # the exe locks bin\
powershell -File tools/dev/check.ps1 -All -Configuration Release  # once on the final integrated tree
```

- For intermediate merges, run the scoped check with `-Base <pre-merge-sha> -Configuration Release` to catch API drift.
  Conflicts: keep both sides' intent; a combination fix is its own commit.
- 0 errors and all tests green, else fix (or send back to the session) - never push red.
- Commit messages: write to a file as UTF-8 **without BOM** (`[IO.File]::WriteAllText($f, $msg,
  (New-Object Text.UTF8Encoding($false)))`), then `git commit -F $f`; no `Co-Authored-By` or other Claude attribution (owner, 2026-11-19).

## 4. Push and check CI

`git push origin main`, then `gh run list --repo Zulut30/Hearthpulse-Companion --branch main -L 3` and
`gh run watch <id> --repo Zulut30/Hearthpulse-Companion --exit-status` in the background. Always pass `--repo`: without it
`gh` picks the `upstream` remote (Dev-NotAqua/HeartLens). Red CI -> find the cause, fix, push again; a CI-only flake is still a bug to fix.

## 5. Restart the app

The owner's app runs on **one** data folder, the same on every restart: `%LOCALAPPDATA%\Hearthpulse-dev`. Never a
fresh scratch copy per task and never a render's copy (`%TEMP%\hpd`, which renders fill with made-up games): what the
app reads from the running game (`collection.json`, `cosmetics.json`, `achievements.json`), its history and replays
stay in the folder it wrote them to, and a restart on another folder shows empty Collection and Achievements pages
(owner, 2026-12-07: "коллекция и достижения не сохраняются" was this; the app had hopped over several scratch folders).

```powershell
$exe = "$repo\src\Hearthpulse.App\bin\Release\net10.0-windows\Hearthpulse.exe"
$env:HEARTHPULSE_DATA = "$env:LOCALAPPDATA\Hearthpulse-dev"   # this call's process only; the app inherits it
Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden
```

Only when that folder does not exist yet: stop the app, then create it from the folder the app ran on, every file
except `account.dat`, `hearthpulse*.log` and `updates\`. Never the real `%APPDATA%\Hearthpulse`.

After ~10 s: the process `Responding`, and the copied data folder's `hearthpulse.log` has no new errors.

## 6. Clean up

For each merged branch:

- delete its session (only after its branch is in pushed `main`);
- `git -C $repo worktree remove <actual-worktree-path>` (refuses a dirty tree - then look, do not force);
- `git -C $repo branch -d claude/<name>` (`-d`, not `-D`: it refuses unmerged work).

## 7. Report (once, in Russian, short)

What now works in the app, the commits on `main`, build/test counts, CI result, what was not checked (e.g. no render,
no live game), and anything left for later. Nothing else to confirm unless one of the stop cases above came up.

## 8. Keep the coordinator's context small

The owner (2026-10-29): `/clear` and `/compact` save the most context, so the coordinating session uses them as a rule.
Those are Claude Code's commands; elsewhere ask for the same thing in words: a fresh conversation, or a compaction.

- **After a merge round** (step 6 done, no session mid-review): write a handoff (the `handoff` skill when the
  session has it) to
  `<repo>/../reference/tasks/HANDOFF-<yyyy-MM-dd-HHmm>.md` if that directory exists, otherwise `<repo>/dist/handoffs/` - open branches and their sessions, task cards in
  progress, owner decisions pending, red or flaky tests - and end the report with one line asking the owner to run
  `/clear`. The coordinator cannot clear itself. A fresh coordinator reads the newest handoff and the "Журнал" of
  each open card before anything else.
- **Mid-task, when the conversation is long**: ask the owner for `/compact` with a focus line, for example
  `/compact keep: open branches and sessions, task card paths, red tests, pending owner decisions`.
- Developer sessions need neither: one package per session, deleted after its merge (step 6).

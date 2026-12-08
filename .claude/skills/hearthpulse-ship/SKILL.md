---
name: hearthpulse-ship
description: Use for every Hearthpulse feature or fix request in the coordinating session - on by default, no trigger word needed ("сделай", "добавь", "исправь", "доработай") - to carry it from request to a working feature in the app without confirmations - do it in a worktree or split it into sessions, verify, merge into main, push, build, restart the app, delete the finished sessions. Also "/hearthpulse-ship", "доведи до приложения", "сделай и залей", "без подтверждений". A session started in a wt-* worktree does not run it.
---

# From a task to a working feature in the app

The owner (2026-10-27): "я даю тебе задачу, ты разделяешь её на сессии, проверяешь всё ли сделано корректно, делаешь
пуш, после чего собираешь приложение и удаляешь сессию — я устал кучу раз подтверждать да коммит да слить". And
(2026-12-08): "мне не нравится, что любое изменение — это час работы". Spend the time on the change, not the process.

**Calling this flow is the explicit permission** for: commits on session branches, merging them into `main`,
`git push origin main`, rebuilding and restarting the local app, deleting the finished sessions, and removing their
merged worktrees and branches. Report once, right after the restart; CI finishes in the background.

Stop and ask only for:

- a release: version bump, tag `v*`, GitHub release ([hearthpulse-release](../hearthpulse-release/SKILL.md));
- a `hearthpulse-legal` Blocker the owner has not already accepted;
- a choice that changes what the feature does (two reasonable behaviours, the request does not say which);
- tests or build still red after a real fix attempt; deleting anything that is not merged.

Renders need no question: on a data copy, both UIs, any theme, never while `Hearthstone.exe` runs (then skip and say
so; owner, 2026-10-29). A brief may forbid them. Resolve `$repo` with `git rev-parse --show-toplevel`.

## 1. Size the task

| Size | Scope | Sessions | Review |
|---|---|---|---|
| **S** | 1-3 files, one area, no [hotspot](../hearthpulse-parallel-work/SKILL.md) file | the coordinator itself, in a worktree of its own; render only the changed group, none for a non-visual change | the coordinator reads its diff |
| **M** | one area, several files | the coordinator itself, as S | the coordinator, by the [hearthpulse-review](../hearthpulse-review/SKILL.md) checklist |
| **L** | several areas | parallel sessions ([hearthpulse-parallel-work](../hearthpulse-parallel-work/SKILL.md)), roles from [hearthpulse-team](../hearthpulse-team/SKILL.md) | reviewer and QA agents |

A session pays for a fresh start: it reads the skills and the code again, then writes a report the coordinator checks.
For one area that costs more than it saves (owner, 2026-12-08), so S and M stay with the coordinator. Start a session
for an M task only when the coordinator has other work to run beside it or its context is nearly full. Related asks of
one owner message go to **one** worktree. Code is written in a worktree, never in the main checkout `$repo`.

**S and M by the coordinator** (no session start and handoff):

```powershell
git -C $repo worktree add "$repo\..\wt-<name>" -b claude/<name> main
# edit in wt-<name>, then there:
powershell -File tools/dev/check.ps1          # scoped against main; exit 0 = 0 warnings, tests green
git commit -F <message file>                  # rules in 4
```

Then merge as in 3; when `main` has not moved since the worktree was made the merge fast-forwards and that check
stands for the merge check.

## 2. Start the sessions

The isolated checkout comes from the environment's task API: in T3 Code `delegate_task` with
`isolation: "worktree"` (`orchestrator_capabilities` once before the first), elsewhere the native agent tool; outside
any orchestrator `git -C $repo worktree add <sibling-path> -b claude/<name> main`. Use the branch the tool returns.
An async completion wakes the coordinator: end the turn instead of polling. A re-check is a new task with the SHA,
never a message to an old one. Archive finished T3 children with `t3_thread_organize`.

The brief is the session's whole context. Fill this in:

```text
Load first: hearthpulse-dev, <1-2 rows of the CLAUDE.md table>, hearthpulse-unslop before the last commit.
Goal (owner's words): "<quote>". Size: <S|M|L>.
Owned files: <paths>. Shared files you may touch: <none | list>. Both UIs (WPF + Avalonia) if the player sees it.
Check: powershell -File tools/dev/check.ps1 (scoped against main; exit 0 = 0 warnings, tests green).
Render: <none | render.py <out> both --only <group>; before frames with --base main into <out>/before>.
A frame of the visual baselines you change on purpose: add its scene to PENDING in tools/visual/visual_check.py.
Commit to <branch> only, no push, no merge; message from a UTF-8 file without BOM, git commit -F; no Claude attribution.
Report: commits, check result per suite (passed/failed/skipped), PNGs looked at, what was not checked.
```

## 3. Merge each branch as it finishes

Check it before the merge; the session's note is not proof:

- `git -C $repo log --oneline main..<branch>`, `git -C $repo diff --stat main...<branch>`, and the diff of the
  risky parts (shared files, game memory, settings, data); both UIs; no debug leftovers.
- A gap -> a new task to the session's branch, then check again.
- Game memory, input, third-party data/code, paid features or user data -> the `hearthpulse-legal` agent.

Then merge right away, in `$repo` on a clean `main`:

```powershell
$pre = git rev-parse HEAD
git merge --no-edit refs/heads/<branch>
powershell -File tools/dev/check.ps1 -Base $pre -Configuration Release
```

`check.ps1` builds into the scratch folder (`<scratch>\hpa-<checkout>`), never into `bin\Release`, where the owner's
app runs from. Conflicts: keep both sides'
intent; a combination fix is its own commit. Red: fix it or send it back; never push red.

## 4. Push, restart, report

When every branch of the batch is merged and its scoped merge check is green: `git push origin main`. CI is the full
check (every suite, ~4 min, in the background): no local `check.ps1 -All` before the push (owner, 2026-12-08; it took
~2.5 min with the game closed and over 10 beside it). The price: a test outside the scoped selection can turn `main`
red for a few minutes, so a red CI run is the coordinator's next task (7). `check.ps1` still runs everything by itself
when shared build settings change (`Directory.Build.*`, `.editorconfig`, the solution). Run `-All` on purpose only to
reproduce a CI failure or before a release.

Then, without waiting for CI: restart the app (5), clean up (6) and report to the owner. CI runs in the background (7).

Commit messages of the coordinator: written to a file as UTF-8 without BOM
(`[IO.File]::WriteAllText($f, $msg, [Text.UTF8Encoding]::new($false))`), `git commit -F $f`, no `Co-Authored-By` or
other Claude attribution (owner, 2026-11-19).

## 5. Restart the app

Beside a running game leave the app alone and restart it after the game ends; say so in the report. The app always
runs on the same data folder, `%LOCALAPPDATA%\Hearthpulse-dev` (owner, 2026-12-07: hopping between scratch folders lost
the collection and achievements), never a render's copy and never the real `%APPDATA%\Hearthpulse`. Only the WPF app
is built, in place (`check.ps1` builds into the scratch folder, not into `bin\Release`); the check already ran the
analyzers on this code, so the build skips them.

```powershell
if (Get-Process Hearthstone -ErrorAction SilentlyContinue) { 'Hearthstone is running: restart deferred' } else {
  Get-Process Hearthpulse -ErrorAction SilentlyContinue | Stop-Process -Force   # the exe locks bin\Release
  dotnet build "$repo\src\Hearthpulse.App" -c Release --source https://api.nuget.org/v3/index.json -p:HEARTHPULSE_FAST=true -nologo -v:q
  $exe = "$repo\src\Hearthpulse.App\bin\Release\net10.0-windows\Hearthpulse.exe"
  $env:HEARTHPULSE_DATA = "$env:LOCALAPPDATA\Hearthpulse-dev"   # this call's process only; the app inherits it
  Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden
}
```

Only when that folder does not exist yet: create it from the folder the app ran on, every file except `account.dat`,
`hearthpulse*.log` and `updates\`. After ~10 s: the process `Responding`, no new errors in its `hearthpulse.log`.

## 6. Clean up and report

For each merged branch, after it is in pushed `main`: delete its session,
`git -C $repo worktree remove <path>` (a dirty tree refuses: look, do not force), `git -C $repo branch -d <branch>`.
Then `powershell -File tools/dev/clean-scratch.ps1`: it deletes the build outputs, data copies and test files of the
scratch folder that nothing touched for 7 days and prints the space freed.

Report right away, in Russian, short: what now works in the app, the commits on `main`, the check result, that CI is
running and you come back only if it goes red, what was not checked (no render, no live game, restart deferred),
anything left for later.

## 7. CI in the background

A push to `main` starts two runs: `CI` (Windows, Linux, coverage, visual baselines) and `CI macOS`. Watch both as
background commands that wake you when they end (the runs appear a few seconds after the push); always pass `--repo`
(without it `gh` picks the `upstream` remote):

```powershell
gh run list --repo Zulut30/Hearthpulse-Companion --commit (git rev-parse HEAD) --json databaseId,workflowName
gh run watch <id> --repo Zulut30/Hearthpulse-Companion --exit-status   # one background command per run
```

Green: nothing to tell the owner. Red: find the cause, fix it (an S fix in a worktree of your own, as in 1), push,
tell the owner in one line; a CI-only flake is a bug too. A job cancelled after ~15 min without a step got no runner
(GitHub's macOS capacity): `runner-retry.yml` re-runs it twice on its own, so watch the run again; red after that,
re-run it by hand once (`gh run rerun <id> --failed --repo ...`) and say so.

Red "Visual baselines" only on frames the batch changed on purpose (their scenes are in `PENDING`): take them in one
step and push.

```powershell
python -B -I tools/visual/visual_check.py accept-ci <run-id>
```

Read the diff sheets it lists, commit `tests/visual/baselines` (and `visual_check.py` when PENDING changed). A frame
that changed without being in PENDING is a regression: fix it instead.

## 8. Keep the coordinator's context small

After a merge round write a handoff to `<repo>/../reference/tasks/HANDOFF-<yyyy-MM-dd-HHmm>.md` when that folder
exists, else `<repo>/dist/handoffs/` (open branches and sessions, cards in progress, pending owner decisions, red or
flaky tests), and end the report with one line asking the owner for `/clear`. Mid-task in a long conversation ask for
`/compact keep: open branches and sessions, task card paths, red tests, pending owner decisions`. A fresh
coordinator reads the newest handoff first.

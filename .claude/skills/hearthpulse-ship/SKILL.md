---
name: hearthpulse-ship
description: Use for every Hearthpulse feature or fix request in the coordinating session - on by default, no trigger word needed ("сделай", "добавь", "исправь", "доработай") - to carry it from request to a working feature in the app without confirmations - split into sessions, verify, merge into main, push, build, restart the app, delete the finished sessions. Also "/hearthpulse-ship", "доведи до приложения", "сделай и залей", "без подтверждений". A session started in a wt-* worktree does not run it.
---

# From a task to a working feature in the app

The owner (2026-10-27): "я даю тебе задачу, ты разделяешь её на сессии, проверяешь всё ли сделано корректно, делаешь
пуш, после чего собираешь приложение и удаляешь сессию — я устал кучу раз подтверждать да коммит да слить". And
(2026-12-08): "мне не нравится, что любое изменение — это час работы". Spend the time on the change, not the process.

**Calling this flow is the explicit permission** for: commits on session branches, merging them into `main`,
`git push origin main`, rebuilding and restarting the local app, deleting the finished sessions, and removing their
merged worktrees and branches. Report once at the end.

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
| **S** | 1-3 files, one area | one session; render only the changed group, none for a non-visual change | the coordinator reads the diff |
| **M** | one area, several files | one session | the coordinator, by the [hearthpulse-review](../hearthpulse-review/SKILL.md) checklist |
| **L** | several areas | parallel sessions ([hearthpulse-parallel-work](../hearthpulse-parallel-work/SKILL.md)), roles from [hearthpulse-team](../hearthpulse-team/SKILL.md) | reviewer and QA agents |

Related small asks of one owner message go to **one** session. The feature is never written in the coordinating
session itself.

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

## 4. Full check once per batch, then push

When every branch of the batch is merged:

```powershell
powershell -File tools/dev/check.ps1 -All -Configuration Release
git push origin main
gh run list --repo Zulut30/Hearthpulse-Companion --branch main -L 3
```

The full check takes about 4 minutes with the game closed, much longer beside it (two workers). Watch the run with
`gh run watch <id> --repo Zulut30/Hearthpulse-Companion --exit-status` in the background; always pass `--repo` (without
it `gh` picks the `upstream` remote). Red CI: find the cause, fix, push again; a CI-only flake is a bug too.

Commit messages of the coordinator: written to a file as UTF-8 without BOM
(`[IO.File]::WriteAllText($f, $msg, [Text.UTF8Encoding]::new($false))`), `git commit -F $f`, no `Co-Authored-By` or
other Claude attribution (owner, 2026-11-19).

## 5. Visual baselines

CI's "Visual baselines" red only on frames the batch changed on purpose (their scenes are in `PENDING`): take them in
one step and push.

```powershell
python -B -I tools/visual/visual_check.py accept-ci <run-id>
```

Read the diff sheets it lists, commit `tests/visual/baselines` (and `visual_check.py` when PENDING changed). A frame
that changed without being in PENDING is a regression: fix it instead.

## 6. Restart the app

Only while Hearthstone is closed (`Get-Process Hearthstone`): beside a running game, leave the app alone and restart
it after the game ends; say so in the report. The app always runs on the same data folder,
`%LOCALAPPDATA%\Hearthpulse-dev` (owner, 2026-12-07: hopping between scratch folders lost the collection and
achievements), never a render's copy and never the real `%APPDATA%\Hearthpulse`.

```powershell
Get-Process Hearthpulse -ErrorAction SilentlyContinue | Stop-Process -Force   # the exe locks bin\Release
dotnet build "$repo\src\Hearthpulse.App" -c Release --source https://api.nuget.org/v3/index.json -nologo -v:q
$exe = "$repo\src\Hearthpulse.App\bin\Release\net10.0-windows\Hearthpulse.exe"
$env:HEARTHPULSE_DATA = "$env:LOCALAPPDATA\Hearthpulse-dev"   # this call's process only; the app inherits it
Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden
```

Only when that folder does not exist yet: create it from the folder the app ran on, every file except `account.dat`,
`hearthpulse*.log` and `updates\`. After ~10 s: the process `Responding`, no new errors in its `hearthpulse.log`.

## 7. Clean up and report

For each merged branch, after it is in pushed `main`: delete its session,
`git -C $repo worktree remove <path>` (a dirty tree refuses: look, do not force), `git -C $repo branch -d <branch>`.
Then `powershell -File tools/dev/clean-scratch.ps1`: it deletes the build outputs, data copies and test files of the
scratch folder that nothing touched for 7 days and prints the space freed.

Report once, in Russian, short: what now works in the app, the commits on `main`, check and CI results, what was not
checked (no render, no live game, restart deferred), anything left for later.

## 8. Keep the coordinator's context small

After a merge round write a handoff to `<repo>/../reference/tasks/HANDOFF-<yyyy-MM-dd-HHmm>.md` when that folder
exists, else `<repo>/dist/handoffs/` (open branches and sessions, cards in progress, pending owner decisions, red or
flaky tests), and end the report with one line asking the owner for `/clear`. Mid-task in a long conversation ask for
`/compact keep: open branches and sessions, task card paths, red tests, pending owner decisions`. A fresh
coordinator reads the newest handoff first.

#!/usr/bin/env python3
"""Visual regression: render the baseline frames of both UIs and compare them with the stored baselines.

Usage (from the repository root, isolated interpreter, needs Pillow with WebP):
  python -B -I tools/visual/visual_check.py render <out-dir> [--ui wpf|ava|both] [--theme <name>]... [--no-build] [--artifacts <dir>]
  python -B -I tools/visual/visual_check.py compare <out-dir> [--ui wpf|ava|both] [--theme <name>]...
  python -B -I tools/visual/visual_check.py update <out-dir> [--ui wpf|ava|both] [--scene <name>]...
  python -B -I tools/visual/visual_check.py accept-ci <run-id> [--ui wpf|ava|both] [--scene <name>]... [--repo <owner/name>]

--theme (Tavern, Frost, Shadow; repeatable) limits render and compare to those themes' frames: CI renders each WPF
theme in a job of its own, since one WPF render run takes about a minute whatever the number of frames kept.

- render: builds the app (Release) unless --no-build, then for each theme of THEMES runs `--render-ui` with render group
  `baseline` (the built executable itself, found by one MSBuild evaluation, or `dotnet run --no-build` when that fails;
  each run's time is printed) on a fresh copy of the fixture data folder tests/visual/data, isolated (HEARTHPULSE_ISOLATED=1: no network, no Hearthstone install), and keeps
  that theme's frames as <out-dir>/<ui>/<theme>-<scene>.png. The real data folder is never read or written. On Windows
  the build and runs hold a check slot (tools/dev/local_check_gate.py, shared with check.ps1). A build past 20 min or a
  theme's run past 10 min is killed with its process tree and fails.
- compare: each kept frame against tests/visual/baselines/<ui>/<theme>-<scene>.webp. A pixel counts as changed when
  one channel moves by more than THRESHOLD; a frame fails when more than MAX_CHANGED of its pixels changed or its size
  changed (boxes in MASKS, such as the app version, are left out). Writes before | after | diff sheets to <out-dir>/diff/<ui>/. Frames listed in PENDING are reported, never
  failed (their screens are being redesigned). Exit 1 on a failure or a missing frame or baseline.
- update: stores the rendered frames as the new baselines (lossless WebP), all of them or only the --scene ones
  (e.g. --scene Tavern-main-overview). Look at the diff sheets first.
- accept-ci: a wanted change in one step: downloads the artifact visual-renders of CI run <run-id> (`gh run download`)
  into a new folder hp-visual-ci-* of the scratch folder, lists its diff sheets, stores its frames as the baselines (as update) and takes the
  scenes whose frames were all stored out of PENDING in this file. Read the listed sheets before committing.

The fixture copies of render and the downloads of accept-ci live in the dev tools' scratch folder
(local_check_gate.scratch(): HEARTHPULSE_SCRATCH, else .hp-cache beside the main checkout).

Baselines are taken from the CI runner's renders (job "Visual baselines", artifact visual-renders): WPF draws text
with the system's fonts, so a PC with other fonts renders other pixels.
"""
import importlib.util
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

from PIL import Image, ImageChops

ROOT = Path(__file__).resolve().parents[2]
FIXTURE = ROOT / "tests/visual/data"
BASELINES = ROOT / "tests/visual/baselines"
PROJECTS = {"wpf": "src/Hearthpulse.App", "ava": "src/Hearthpulse.Desktop"}
NUGET = "https://api.nuget.org/v3/index.json"
REPOSITORY = "Zulut30/Hearthpulse-Companion"
_gate_spec = importlib.util.spec_from_file_location("hearthpulse_local_check_gate", ROOT / "tools/dev/local_check_gate.py")
local_gate = importlib.util.module_from_spec(_gate_spec)
_gate_spec.loader.exec_module(local_gate)

BUILD_SECONDS = 1200  # a build past this is killed with its process tree and fails
RENDER_SECONDS = 600  # the same for one theme's render run
THRESHOLD = 8  # per-channel difference that counts as a change: renders on the same runner differ by less
MAX_CHANGED = 0.0002  # share of changed pixels a frame may have and still pass (0.02 %)

PAGES = ["main-overview", "main-battlegrounds", "main-standard", "main-history", "main-settings"]
OVERLAY = ["overlay-counters-16x9", "overlay-counters-16x10", "overlay-counters-4x3", "overlay-odds-16x9"]
# The default theme gets every frame; two more (a cold one and the darkest) the pages people see first and one overlay.
THEMES = {
    "Tavern": PAGES + OVERLAY,
    "Frost": ["main-overview", "main-settings", "overlay-counters-16x9"],
    "Shadow": ["main-overview", "main-settings", "overlay-counters-16x9"],
}
# Screens being redesigned: compared and reported, never failed, until their baselines are taken again (README).
PENDING: dict[str, str] = {
    "main-battlegrounds": "Cards 24 apart on main-window pages (owner, 2026-12-09)",
    "main-overview": "Cards 24 apart on main-window pages (owner, 2026-12-09)",
    "main-settings": "Cards 24 apart on main-window pages (owner, 2026-12-09)",
    "main-standard": "Cards 24 apart on main-window pages (owner, 2026-12-09)",
}
# Areas left out of the comparison (left, top, right, bottom), by scene prefix: the app version under the sidebar
# changes with every release.
MASKS = {
    "main-": [(16, 800, 140, 832)],
}


def scratch() -> Path:
    """The dev tools' scratch folder (local_check_gate.scratch()), created: render data copies and downloads go there."""
    folder = local_gate.scratch()
    folder.mkdir(parents=True, exist_ok=True)
    return folder


def frames() -> list[str]:
    return [f"{theme}-{scene}" for theme, scenes in THEMES.items() for scene in scenes]


def scene_of(frame: str) -> str:
    return frame.split("-", 1)[1]


def uis(which: str) -> list[str]:
    chosen = ["wpf", "ava"] if which == "both" else [which]
    if sys.platform != "win32" and "wpf" in chosen:
        print("wpf: skipped (Windows only)")
        chosen.remove("wpf")
    return chosen


def launcher(project: str, artifacts: str | None) -> list[str]:
    """The command that starts the built app: the executable `dotnet run` would start (RunCommand, one MSBuild
    evaluation instead of one per run), or `dotnet run --no-build` when it cannot be found."""
    extra = ["--artifacts-path", artifacts] if artifacts else []
    fallback = ["dotnet", "run", "--project", project, "-c", "Release", "--no-build", *extra, "--"]
    query = ["dotnet", "msbuild", project, "-nologo", "-p:Configuration=Release",
             "-getProperty:RunCommand", "-getProperty:RunArguments", "-getProperty:RunWorkingDirectory"]
    if artifacts:
        query.append(f"-p:ArtifactsPath={Path(artifacts).resolve()}")
    try:
        result = subprocess.run(query, capture_output=True, text=True, timeout=120, check=False)
        found = json.loads(result.stdout)["Properties"] if result.returncode == 0 else {}
    except (OSError, subprocess.TimeoutExpired, ValueError, KeyError, TypeError):
        found = {}
    command = found.get("RunCommand", "")
    # Arguments or a working folder of its own would need dotnet run's handling of them; this project has neither.
    if not command or not Path(command).is_file() or found.get("RunArguments") or found.get("RunWorkingDirectory"):
        print(f"{project}: built executable not found, using dotnet run")
        return fallback
    return [command]


def chosen_themes(themes: list[str] | None) -> dict[str, list[str]]:
    """THEMES, or only the named ones (every theme when none is named)."""
    return {theme: scenes for theme, scenes in THEMES.items() if not themes or theme in themes}


def render(out: Path, which: str, build: bool, artifacts: str | None, themes: list[str] | None = None) -> int:
    with local_gate.held("visual_check.py render " + str(out), 3600) as holder:
        return render_queued(out, which, build, artifacts, themes, holder)


def render_queued(out: Path, which: str, build: bool, artifacts: str | None, themes: list[str] | None, holder=None) -> int:
    failed = False
    extra = ["--artifacts-path", artifacts] if artifacts else []
    for ui in uis(which):
        project = PROJECTS[ui]
        if build:
            if local_gate.run(["dotnet", "build", project, "-c", "Release", "--source", NUGET, "-v", "q", *extra],
                              BUILD_SECONDS, holder):
                print(f"{ui}: build failed")
                failed = True
                continue
        start = launcher(project, artifacts)
        target = out / ui
        target.mkdir(parents=True, exist_ok=True)
        for theme, scenes in chosen_themes(themes).items():
            for old in target.glob(f"{theme}-*.png"):
                old.unlink()
            with tempfile.TemporaryDirectory(prefix="hp-visual-", dir=scratch()) as temporary:
                data, staging = Path(temporary) / "data", Path(temporary) / "frames"
                shutil.copytree(FIXTURE, data)
                env = dict(os.environ, HEARTHPULSE_DATA=str(data), HEARTHPULSE_ISOLATED="1",
                           HEARTHPULSE_RENDER_ONLY="baseline", HEARTHPULSE_THEME=theme)
                log = out / f"{ui}-{theme}-render.log"
                began = time.monotonic()
                with open(log, "w", encoding="utf-8") as handle:
                    code = local_gate.run([*start, "--render-ui", str(staging)], RENDER_SECONDS, holder,
                                          env=env, stdout=handle, stderr=subprocess.STDOUT)
                seconds = time.monotonic() - began
                # The app's own log (timestamps of start-up, loading and each frame) goes away with the data copy.
                app_log = data / "hearthpulse.log"
                if app_log.is_file():
                    shutil.copy2(app_log, out / f"{ui}-{theme}-app.log")
                kept = 0
                for scene in scenes:
                    source = staging / f"{scene}.png"
                    if source.is_file() and source.stat().st_size > 0:
                        shutil.copy2(source, target / f"{theme}-{scene}.png")
                        kept += 1
                print(f"{ui} {theme}: exit {code}, {kept}/{len(scenes)} frames, {seconds:.1f} s (log {log})")
                failed |= code != 0 or kept != len(scenes)
    return 1 if failed else 0


def masks(scene: str) -> list[tuple[int, int, int, int]]:
    return [box for prefix, boxes in MASKS.items() if scene.startswith(prefix) for box in boxes]


def difference(baseline: Image.Image, rendered: Image.Image, ignored=()) -> tuple[float, Image.Image | None]:
    """Share of changed pixels and the mask of them, leaving out the ignored boxes; a size change counts as all changed."""
    a, b = baseline.convert("RGBA"), rendered.convert("RGBA")
    if a.size != b.size:
        return 1.0, None
    for box in ignored:
        a.paste((0, 0, 0, 0), box)
        b.paste((0, 0, 0, 0), box)
    channels = ImageChops.difference(a, b).split()
    maximum = channels[0]
    for channel in channels[1:]:
        maximum = ImageChops.lighter(maximum, channel)
    mask = maximum.point(lambda v: 255 if v > THRESHOLD else 0)
    return mask.histogram()[255] / (a.width * a.height), mask


def sheet(baseline: Image.Image, rendered: Image.Image, mask: Image.Image | None, path: Path) -> None:
    """before | after | changed pixels in red over a dimmed after."""
    width, height = max(baseline.width, rendered.width), max(baseline.height, rendered.height)
    shown = []
    for image in (baseline, rendered):
        canvas = Image.new("RGBA", (width, height), (30, 30, 30, 255))
        canvas.alpha_composite(image.convert("RGBA"))
        shown.append(canvas.convert("RGB"))
    diff = Image.blend(Image.new("RGB", (width, height)), shown[1], 0.35)
    if mask is not None:
        diff.paste(Image.new("RGB", (width, height), (255, 40, 40)), mask=mask)
    result = Image.new("RGB", (width * 3 + 20, height), (30, 30, 30))
    for i, image in enumerate((*shown, diff)):
        result.paste(image, (i * (width + 10), 0))
    if result.width > 3000:
        result = result.resize((3000, int(result.height * 3000 / result.width)))
    path.parent.mkdir(parents=True, exist_ok=True)
    result.save(path)


def compare(out: Path, which: str, themes: list[str] | None = None) -> int:
    failed = []
    for ui in uis(which):
        for frame in frames():
            if themes and frame.split("-", 1)[0] not in themes:
                continue
            rendered_path = out / ui / f"{frame}.png"
            baseline_path = BASELINES / ui / f"{frame}.webp"
            pending = PENDING.get(scene_of(frame))
            if not rendered_path.is_file() or not baseline_path.is_file():
                what = "not rendered" if not rendered_path.is_file() else "no baseline"
                print(f"{ui}/{frame}: {what}" + (f" (pending {pending})" if pending else ""))
                if not pending:
                    failed.append(f"{ui}/{frame}")
                continue
            with Image.open(baseline_path) as b, Image.open(rendered_path) as r:
                baseline, rendered = b.copy(), r.copy()
            changed, mask = difference(baseline, rendered, masks(scene_of(frame)))
            if changed == 0:
                continue
            sheet(baseline, rendered, mask, out / "diff" / ui / f"{frame}.png")
            over = changed > MAX_CHANGED
            note = "size changed" if mask is None else f"changed {changed:.2%}"
            verdict = "FAIL" if over and not pending else ("pending " + pending if pending else "within tolerance")
            print(f"{ui}/{frame}: {note} - {verdict}")
            if over and not pending:
                failed.append(f"{ui}/{frame}")
    if failed:
        print(f"{len(failed)} frame(s) differ from the baselines; diff sheets in {out / 'diff'}")
        return 1
    print("visual baselines: all frames match")
    return 0


def store(out: Path, which: str, only: list[str]) -> tuple[list[str], list[str]]:
    """Writes the rendered frames as baselines; returns the frames written and those not rendered (as <ui>/<frame>)."""
    written, missing = [], []
    for ui in uis(which):
        (BASELINES / ui).mkdir(parents=True, exist_ok=True)
        for frame in frames():
            if only and frame not in only:
                continue
            source = out / ui / f"{frame}.png"
            if not source.is_file():
                print(f"{ui}/{frame}: not rendered, kept as it was")
                missing.append(f"{ui}/{frame}")
                continue
            with Image.open(source) as image:
                image.save(BASELINES / ui / f"{frame}.webp", "WEBP", lossless=True, quality=100, method=6)
            written.append(f"{ui}/{frame}")
    print(f"{len(written)} baseline(s) written to {BASELINES}")
    return written, missing


def update(out: Path, which: str, only: list[str]) -> int:
    store(out, which, only)
    return 0


PENDING_BLOCK = re.compile(r"^PENDING: dict\[str, str\] = \{.*?\}$", re.M | re.S)


def without_pending(source: str, scenes: set[str]) -> str:
    """This script's text with those scenes taken out of the PENDING literal (the rest kept in order)."""
    block = PENDING_BLOCK.search(source)
    if block is None:
        raise ValueError("PENDING literal not found")
    entries = [(k, v) for k, v in re.findall(r'"([^"]+)":\s*"([^"]*)"', block.group()) if k not in scenes]
    body = "{}" if not entries else "{\n" + "".join(f'    "{k}": "{v}",\n' for k, v in entries) + "}"
    return source[:block.start()] + "PENDING: dict[str, str] = " + body + source[block.end():]


def accept_ci(run_id: str, which: str, only: list[str], repo: str | None) -> int:
    if not run_id.isdigit():
        print(f"accept-ci takes the numeric id of a CI run (gh run list --workflow ci.yml), not {run_id!r}")
        return 2
    folder = Path(tempfile.mkdtemp(prefix="hp-visual-ci-", dir=scratch()))
    # Always a repository: without -R gh picks the checkout's `upstream` remote, which has no such run.
    command = ["gh", "run", "download", run_id, "-n", "visual-renders", "-D", str(folder), "-R", repo or REPOSITORY]
    try:
        result = subprocess.run(command, capture_output=True, text=True, timeout=600, check=False)
    except (OSError, subprocess.TimeoutExpired) as error:
        print(f"gh run download failed: {error}")
        return 1
    if result.returncode != 0:
        print(f"gh run download failed: {(result.stderr or result.stdout).strip()}\n"
              "The artifact exists only for a run with a difference or a manual one: gh workflow run ci.yml --ref <branch>")
        return 1
    sheets = sorted((folder / "diff").rglob("*.png"))
    print(f"run {run_id}: {len(sheets)} diff sheet(s) in {folder / 'diff'}")
    for sheet_path in sheets:
        print(f"  {sheet_path.relative_to(folder)}")
    written, missing = store(folder, which, only)
    if not written:
        return 1
    taken = {scene_of(f.split("/", 1)[1]) for f in written} - {scene_of(f.split("/", 1)[1]) for f in missing}
    cleared = sorted(taken & PENDING.keys())
    if cleared:
        script = Path(__file__)
        script.write_text(without_pending(script.read_text(encoding="utf-8"), set(cleared)), encoding="utf-8")
        for scene in cleared:
            del PENDING[scene]
        print(f"taken out of PENDING: {', '.join(cleared)}")
    print("Commit tests/visual/baselines" + (" and tools/visual/visual_check.py" if cleared else "") + " with the change.")
    return 0


def main(argv: list[str]) -> int:
    if len(argv) < 2 or argv[0] not in ("render", "compare", "update", "accept-ci"):
        print(__doc__)
        return 2
    command, target, rest = argv[0], argv[1], argv[2:]
    which, build, artifacts, only, themes, repo = "both", True, None, [], [], None
    while rest:
        flag = rest.pop(0)
        if not rest and flag != "--no-build":
            print(f"{flag} takes a value")
            return 2
        if flag == "--ui":
            which = rest.pop(0)
        elif flag == "--theme":
            themes.append(rest.pop(0))
        elif flag == "--no-build":
            build = False
        elif flag == "--artifacts":
            artifacts = rest.pop(0)
        elif flag == "--scene":
            only.append(rest.pop(0))
        elif flag == "--repo" and command == "accept-ci":
            repo = rest.pop(0)
        else:
            print(f"unknown option {flag}")
            return 2
    if which not in ("wpf", "ava", "both"):
        print("--ui is wpf, ava or both")
        return 2
    if unknown := [theme for theme in themes if theme not in THEMES]:
        print(f"--theme is one of {', '.join(THEMES)}, not {', '.join(unknown)}")
        return 2
    if command == "accept-ci":
        return accept_ci(target, which, only, repo)
    out = Path(target).resolve()
    if command == "render":
        return render(out, which, build, artifacts, themes)
    if command == "compare":
        return compare(out, which, themes)
    return update(out, which, only)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

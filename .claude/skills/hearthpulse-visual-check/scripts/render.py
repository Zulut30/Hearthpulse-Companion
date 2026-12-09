#!/usr/bin/env python3
"""Render Hearthpulse UI scenes to PNG on a COPY of the data folder.

Usage (from the repository root, isolated interpreter):
  python -I .claude/skills/hearthpulse-visual-check/scripts/render.py <out-dir> [wpf|ava|both] [--only GROUP[,GROUP]]
      [--pages PAGE[,PAGE]] [--width PX] [--theme NAME] [--base REV] [--timeout MIN]
      [--data <data-copy-dir>] [--artifacts <short-build-dir>]

- Copies settings.json, history.db, cache/ and what was read from the game client (collection.json, cosmetics.json,
  achievements.json) from the real data folder into <data-copy-dir> once (default <scratch>/hpd-<checkout>, one per
  checkout); account.dat (the signed-in session), logs, backups and updates are never copied. Delete the copy to
  refresh it.
- Sets HEARTHPULSE_DATA to the copy for the child process only, so the real folder is never written.
- --only sets HEARTHPULSE_RENDER_ONLY (render groups, e.g. `brawl,history`), --pages HEARTHPULSE_RENDER_PAGES,
  --width HEARTHPULSE_RENDER_WIDTH. With either filter success is at least one PNG instead of the mandatory set.
- --theme sets HEARTHPULSE_THEME for both UIs (a preset name from ThemePalette.Presets, e.g. Frost); one theme a run,
  the default colours without it.
- --base REV renders REV (e.g. `main`) instead of this checkout, for "before" frames: once per commit, data copy and
  options, kept under <scratch>/hp-base-renders/<sha>/ and reused by every session; REV is checked out (detached) in
  the shared checkout <scratch>/hpm and built into <scratch>/hpma. <out-dir> gets a copy.
- --artifacts must be a SHORT path (default <scratch>/hpa-<checkout>): a long one breaks loading of e_sqlite3.dll.
- <scratch> is the dev tools' scratch folder (local_check_gate.scratch(): HEARTHPULSE_SCRATCH, else .hp-cache beside
  the main checkout), on the repository's drive; tools/dev/clean-scratch.ps1 removes what is days old.
- Writes <out-dir>/wpf and/or <out-dir>/ava plus a render log per UI.
- Each render starts in an empty temporary folder; exit zero alone is not success: without a filter the six main
  pages and overlay-layout must be present and nonempty. Optional log-dependent scenes may be absent.
- Each UI is built (20 min limit) and then rendered (--timeout, default 10 min): past a limit its process tree is
  killed and the UI fails.
- On Windows the whole run holds a check slot (tools/dev/local_check_gate.py, shared with tools/dev/check.ps1): renders
  draw off-screen and never take the focus, so they run beside other worktrees' checks and renders.
"""
import hashlib
import importlib.util
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

PROJECTS = {"wpf": "src/Hearthpulse.App", "ava": "src/Hearthpulse.Desktop"}
NUGET = "https://api.nuget.org/v3/index.json"
REQUIRED_SCENES = frozenset({
    "main-overview.png", "main-battlegrounds.png", "main-standard.png", "main-wild.png",
    "main-history.png", "main-settings.png", "main-constructed-full.png", "overlay-layout.png",
})
OPTIONS = {"--only": "HEARTHPULSE_RENDER_ONLY", "--pages": "HEARTHPULSE_RENDER_PAGES",
           "--width": "HEARTHPULSE_RENDER_WIDTH", "--theme": "HEARTHPULSE_THEME"}
VALUED = {*OPTIONS, "--data", "--artifacts", "--base", "--timeout"}
BUILD_MINUTES = 20
KEEP_BASES = 3  # commits whose base renders stay in the cache


def load_gate():
    path = Path(__file__).resolve().parents[4] / "tools/dev/local_check_gate.py"
    spec = importlib.util.spec_from_file_location("hearthpulse_local_check_gate", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


local_gate = load_gate()


def real_data_dir() -> Path:
    if sys.platform == "win32":
        return Path(os.environ["APPDATA"]) / "Hearthpulse"
    if sys.platform == "darwin":
        return Path.home() / "Library" / "Application Support" / "Hearthpulse"
    return Path.home() / ".local" / "share" / "Hearthpulse"


def ensure_copy(target: Path) -> None:
    source = real_data_dir().resolve()
    if target.resolve().is_relative_to(source):
        raise ValueError("--data must be a scratch copy outside the real Hearthpulse data folder")
    if (target / "settings.json").exists():
        return
    target.mkdir(parents=True, exist_ok=True)
    # The client-read files exist only where the app ran while the game did; a copy without them shows empty
    # Collection and Achievements pages until the next read (the owner's report of 2026-12-07).
    for name in ("settings.json", "history.db", "collection.json", "cosmetics.json", "achievements.json"):
        if (source / name).exists():
            shutil.copy2(source / name, target / name)
    if (source / "cache").is_dir():
        shutil.copytree(source / "cache", target / "cache", dirs_exist_ok=True)
    print(f"data copy: {source} -> {target}")


def missing_scenes(folder: Path) -> list[str]:
    """Mandatory scenes are independent of history/log availability in both renderers."""
    return sorted(name for name in REQUIRED_SCENES
                  if not (folder / name).is_file() or (folder / name).stat().st_size == 0)


def publish_scenes(source: Path, target: Path, out: Path) -> list[str]:
    """Keep the latest run's partial output for diagnosis, without leaving stale scenes in the result."""
    if not target.resolve().is_relative_to(out.resolve()):
        raise ValueError("render output must stay inside --out-dir")
    target.mkdir(parents=True, exist_ok=True)
    for previous in target.glob("*.png"):
        if previous.is_file() or previous.is_symlink():
            previous.unlink()
    pngs = sorted(source.glob("*.png"))
    for png in pngs:
        shutil.copy2(png, target / png.name)
    return [p.name for p in pngs]


def parse(args: list[str]) -> tuple[Path, str, dict[str, str]] | None:
    if not args or args[0].startswith("--"):
        return None
    out, rest = Path(args[0]).resolve(), args[1:]
    which = rest.pop(0) if rest and rest[0] in ("wpf", "ava", "both") else "both"
    opts: dict[str, str] = {}
    while rest:
        flag = rest.pop(0)
        if flag not in VALUED or not rest:
            print(f"unknown option or missing value: {flag}")
            return None
        opts[flag] = rest.pop(0)
    return out, which, opts


def main() -> int:
    parsed = parse(sys.argv[1:])
    if parsed is None:
        print(__doc__)
        return 2
    out, which, opts = parsed
    temp = local_gate.scratch()
    # Each checkout its own build output and data copy: renders of several worktrees run at once (a render writes
    # settings, history and caches into its data copy).
    tag = hashlib.sha256(str(Path(__file__).resolve().parents[4]).lower().encode()).hexdigest()[:6]
    data = Path(opts.get("--data", temp / f"hpd-{tag}")).resolve()
    timeout = float(opts.get("--timeout", 10)) * 60
    with local_gate.held("render.py " + " ".join(sys.argv[1:]), 2 * (BUILD_MINUTES * 60 + timeout)) as holder:
        if "--base" in opts:
            return render_base(out, which, data, opts, timeout, holder)
        artifacts = Path(opts.get("--artifacts", temp / f"hpa-{tag}"))
        return render(out, which, data, artifacts, opts, timeout, holder)


def base_key(sha: str, which: str, data: Path, opts: dict[str, str]) -> str:
    """The cache folder name for one base render: the commit, the UIs, the options and the data copy's state."""
    state = [str(data.resolve())] + [f"{name}={(data / name).stat().st_mtime_ns}" for name in ("settings.json", "history.db")
                                      if (data / name).exists()]
    chosen = sorted(f"{k}={v}" for k, v in opts.items() if k in OPTIONS)
    digest = hashlib.sha256("\n".join([which, *chosen, *state]).encode()).hexdigest()[:12]
    return f"{sha[:12]}/{which}-{digest}"


def git(*args: str, cwd: Path | None = None) -> str:
    return subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True, check=True, timeout=600).stdout.strip()


def render_base(out: Path, which: str, data: Path, opts: dict[str, str], timeout: float, holder) -> int:
    temp = local_gate.scratch()
    sha = git("rev-parse", "--verify", opts["--base"] + "^{commit}")
    cache = temp / "hp-base-renders" / base_key(sha, which, data, opts)
    with local_gate.exclusive("base"):  # the base checkout, its build output and the cache are shared
        return base_frames(sha, cache, out, which, data, opts, timeout, holder)


def base_frames(sha: str, cache: Path, out: Path, which: str, data: Path, opts: dict[str, str], timeout: float,
                holder) -> int:
    temp = local_gate.scratch()
    if not (cache / "done").is_file():
        checkout = temp / "hpm"
        if (checkout / ".git").exists():
            git("checkout", "--detach", "--force", sha, cwd=checkout)
        else:
            temp.mkdir(parents=True, exist_ok=True)
            # --force: a base checkout whose folder was deleted by hand is still registered under this path.
            git("worktree", "add", "--force", "--detach", str(checkout), sha)
        if cache.exists():
            shutil.rmtree(cache)
        code = render(cache, which, data, temp / "hpma", opts, timeout, holder, repo=checkout)
        if code:
            return code
        (cache / "done").write_text(sha, encoding="utf-8")
        for old in sorted((temp / "hp-base-renders").iterdir(), key=lambda p: p.stat().st_mtime)[:-KEEP_BASES]:
            shutil.rmtree(old, ignore_errors=True)
    else:
        print(f"base {sha[:12]}: reusing {cache}")
    for ui in ("wpf", "ava"):
        if (cache / ui).is_dir():
            publish_scenes(cache / ui, out / ui, out)
    print(f"base {sha[:12]} frames in {out}")
    return 0


def render(out: Path, which: str, data: Path, artifacts: Path, opts: dict[str, str], timeout: float, holder=None,
           repo: Path = Path(".")) -> int:
    ensure_copy(data)
    env = dict(os.environ, HEARTHPULSE_DATA=str(data))
    env.update({name: opts[flag] for flag, name in OPTIONS.items() if flag in opts})
    filtered = "--only" in opts or "--pages" in opts

    failed = False
    ran = False
    for ui in (["wpf", "ava"] if which == "both" else [which]):
        if ui == "wpf" and sys.platform != "win32":
            print("wpf: skipped (Windows only)")
            continue
        project = str(repo / PROJECTS[ui])
        target = out / ui
        out.mkdir(parents=True, exist_ok=True)
        log = out / f"{ui}-render.log"
        # A process can exit before rendering, or render only a few scenes. Files from an earlier run must not
        # disguise that failure; timestamp comparison would still accept files on coarse-resolution filesystems.
        scratch = local_gate.scratch()
        scratch.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(prefix="hp-render-", dir=scratch) as temporary, \
                open(log, "w", encoding="utf-8") as handle:
            staging = Path(temporary)
            code = local_gate.run(["dotnet", "build", project, "--source", NUGET, "--artifacts-path", str(artifacts),
                                   "-nologo", "-v:q", "-clp:NoSummary"], BUILD_MINUTES * 60, holder,
                                  stdout=handle, stderr=subprocess.STDOUT)
            if code == 0:
                code = local_gate.run(["dotnet", "run", "--project", project, "--no-build", "--artifacts-path",
                                       str(artifacts), "--", "--render-ui", str(staging)], timeout, holder,
                                      env=env, stdout=handle, stderr=subprocess.STDOUT)
            missing = [] if filtered else missing_scenes(staging)
            pngs = publish_scenes(staging, target, out)
        ran = True
        print(f"{ui}: exit {code}{' (timed out)' if code == local_gate.TIMED_OUT else ''}, {len(pngs)} PNG in {target} (log {log})")
        if missing:
            print(f"{ui}: missing or empty required scenes: {', '.join(missing)}")
        failed |= code != 0 or bool(missing) or (filtered and not pngs)
    return 1 if failed or not ran else 0


if __name__ == "__main__":
    sys.exit(main())

#!/usr/bin/env python3
"""Refresh tools/dev/test-durations-ci.json, the seconds per test class that CI's Windows jobs deal their parts by.

Usage (repository root):
  python -B -I tools/dev/update-test-durations.py <run-id> [<run-id> ...]   # CI runs of ci.yml, any branch
  python -B -I tools/dev/update-test-durations.py --from <folder> [...]       # artifacts downloaded before

Why a table of its own: CI runs the Windows suites under coverlet on 4-core runners, where a class costs something
else than on a developer's 16 cores (a simulator class 2 s locally, 35 s there; a layout class 120 s locally, 49 s
there). Dealt by the local table, the core-suite parts ran 3.4 / 4.9 / 6.0 min (Dec 2026).

The script downloads the artifacts test-results-windows-* of each run with `gh run download` (read access is
enough), reads the shard results <suite>-<n>.trx (timing.trx and other names are left out) and sums each class's
test time per run. A class's new value is the mean over the given runs, averaged with the value already in the table
(runner speed varies from run to run; one slow run moves a class half way). Classes no run measured keep their value.
"""
import argparse
import importlib.util
import json
import re
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
TABLE = HERE / "test-durations-ci.json"
REPOSITORY = "Zulut30/Hearthpulse-Companion"
ARTIFACTS = "test-results-windows-*"
SHARD = re.compile(r"^(?P<suite>.+)-\d+\.trx$")

_spec = importlib.util.spec_from_file_location("hearthpulse_test_shards", HERE / "test_shards.py")
test_shards = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(test_shards)


def measure(folder: Path) -> dict[str, dict[str, float]]:
    """Seconds per class per suite from every shard .trx under one run's folder."""
    table: dict[str, dict[str, float]] = {}
    for trx in sorted(folder.rglob("*.trx")):
        match = SHARD.match(trx.name)
        if not match:
            continue
        suite = table.setdefault(match["suite"], {})
        for name, seconds in test_shards.trx_summary(trx)["seconds"].items():
            suite[name] = suite.get(name, 0.0) + seconds
    return table


def merge(old: dict[str, dict[str, float]], runs: list[dict[str, dict[str, float]]]) -> dict[str, dict[str, float]]:
    """The table after these runs: per class the mean of the runs that measured it, averaged with the old value."""
    seen: dict[tuple[str, str], list[float]] = {}
    for run in runs:
        for suite, classes in run.items():
            for name, seconds in classes.items():
                seen.setdefault((suite, name), []).append(seconds)
    result = {suite: dict(classes) for suite, classes in old.items()}
    for (suite, name), values in seen.items():
        new = sum(values) / len(values)
        before = result.setdefault(suite, {}).get(name)
        result[suite][name] = round(new if before is None else (before + new) / 2, 2)
    return {suite: dict(sorted(classes.items())) for suite, classes in sorted(result.items())}


def download(run_id: str, into: Path, repository: str) -> Path:
    folder = into / run_id
    subprocess.run(["gh", "run", "download", run_id, "--repo", repository, "--pattern", ARTIFACTS, "--dir", str(folder)],
                   check=True)
    return folder


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("runs", nargs="*", help="ids of ci.yml runs")
    parser.add_argument("--from", dest="folders", action="append", default=[], help="a run's downloaded artifacts")
    parser.add_argument("--repo", default=REPOSITORY)
    parser.add_argument("--table", default=str(TABLE))
    args = parser.parse_args(argv)
    if not args.runs and not args.folders:
        parser.error("give run ids or --from folders")
    if any(not run.isdigit() for run in args.runs):
        parser.error("a run id is a number (gh run list --workflow ci.yml)")
    with tempfile.TemporaryDirectory(prefix="hp-ci-durations-") as temp:
        folders = [Path(f) for f in args.folders] + [download(run, Path(temp), args.repo) for run in args.runs]
        runs = [measure(folder) for folder in folders]
    if not any(runs):
        print("no shard .trx found: nothing changed")
        return 1
    table = Path(args.table)
    merged = merge(test_shards.load_durations(table), runs)
    table.write_text(json.dumps(merged, indent=1) + "\n", encoding="utf-8")
    counts = ", ".join(f"{suite} {sum(len(run.get(suite, {})) for run in runs)}" for suite in merged)
    print(f"{table}: {len(runs)} run(s) measured ({counts} class results)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

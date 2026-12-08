#!/usr/bin/env python3
"""Run built test suites as parallel `dotnet test` processes over disjoint sets of test classes.

Usage (repository root, isolated interpreter; tools/dev/check.ps1 calls it):
  python -B -I tools/dev/test_shards.py run --suite <test.csproj> <filter> [--suite ...] --configuration Release
      --jobs 32 --results <dir> [--timeout 1800] [--part 1/2] [--coverage] [--hang-timeout 5m] [--durations <json>]
  python -B -I tools/dev/test_shards.py durations <results-dir>...   # rewrite DURATIONS from the .trx files

Why processes and not threads: a suite's serialized parts (the Avalonia Headless session, the nonparallel
collections, the Windows suite as a whole: DisableTestParallelization) run one at a time in one process, whatever
MaxParallelThreads says. Split by class over N processes they run side by side.

- The tests are listed with the suite's filter (`dotnet test <dll> --list-tests`), grouped by class and dealt to
  shards longest first by DURATIONS (seconds per class from earlier runs; an unknown class counts DEFAULT_SECONDS per
  test), always the same way for the same input; a class longer than a process's share is dealt by method. Each shard
  runs `(<filter>)&(FullyQualifiedName~<class>.|FullyQualifiedName=<class>.<method>|...)`, so every listed test runs
  exactly once.
- Shards and threads per suite come from plan(): the parallel suite gets SHARD_THREADS threads per process, the
  serial one a process per shard; a small selection runs as one process. With --jobs 4 or more every suite runs at
  once, with fewer one suite after another.
- CI (.github/workflows/ci.yml) splits a suite over runners with --part K/N: whole classes dealt longest first by
  the wall time they add (a class of a serialized collection all of it, a parallel one its share of the threads), the
  same on every runner of a commit, so the parts are disjoint and together the whole listing; each runner then shards
  its part as above. The Windows coverage jobs pass --durations test-durations-ci.json, measured on CI's runners
  under coverlet (tools/dev/update-test-durations.py). --coverage collects coverlet's cobertura report per shard
  (generated sources left out, as tools/coverage/coverage_ratchet.py leaves them out), --hang-timeout names a hung
  test (--blame-hang).
- The tests' temporary files (TEMP, TMP, TMPDIR of each shard) go to tmp/ of the scratch folder
  (local_check_gate.scratch()), not to the system drive.
- Every shard writes <results>/<suite>-<n>.log and .trx; a shard still running at --timeout is killed with its
  process tree. Exit 1 when a shard fails, times out or leaves no result.
"""
import argparse
import importlib.util
import json
import math
import os
import re
import shutil
import subprocess
import sys
import time
import xml.etree.ElementTree as ET
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[2]
DURATIONS = Path(__file__).with_name("test-durations.json")
DEFAULT_SECONDS = 0.05  # per test of a class missing from DURATIONS
SHARD_THREADS = 2  # xUnit threads per process of a parallel suite: 2 beat 1 and 4 on 16 cores (2026-12-08)
MIN_SHARD_SECONDS = 20.0  # less predicted work than this per extra process is not worth a process start
SERIAL_SUITES = {"Hearthpulse.Presentation.Tests"}  # DisableTestParallelization: one test at a time per process
# Suites whose WPF and Avalonia tests watch animations by the wall clock: starved beside other checks' Idle work they
# missed mid-fade frames (2026-12-08, three full checks at once), so they run at BelowNormal - still below the game.
RAISED_SUITES = {"Hearthpulse.Presentation.Tests"}
BELOW_NORMAL_PRIORITY_CLASS = 0x4000
COVERAGE_SKIPS = "**/obj/**,**/*.g.cs"  # coverage_ratchet.locate() leaves these out of every module
SHARD_COPIES = "shard-bin"  # the scratch folder's copies of the test folders for coverage shards
TRX = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"

_gate_spec = importlib.util.spec_from_file_location("hearthpulse_local_check_gate", Path(__file__).with_name("local_check_gate.py"))
local_gate = importlib.util.module_from_spec(_gate_spec)
_gate_spec.loader.exec_module(local_gate)


def split_name(test: str) -> tuple[str, str]:
    """Hearthpulse.Tests.FooTests.Method(x: "a.b") -> (Hearthpulse.Tests.FooTests, Method)."""
    cls, method = test.split("(", 1)[0].rsplit(".", 1)
    return cls, method


def parse_listing(output: str) -> dict[str, dict[str, int]]:
    """Cases per method per class from `dotnet test --list-tests` (the names are indented by four spaces)."""
    classes: dict[str, dict[str, int]] = {}
    for line in output.splitlines():
        if line.startswith("    ") and line.strip():
            cls, method = split_name(line.strip())
            methods = classes.setdefault(cls, {})
            methods[method] = methods.get(method, 0) + 1
    return classes


def class_weights(classes: dict[str, dict[str, int]], known: dict[str, float]) -> dict[str, float]:
    return {cls: known.get(cls, DEFAULT_SECONDS * sum(methods.values())) for cls, methods in classes.items()}


def plan(suite: str, total: float, classes: int, jobs: int) -> tuple[int, int]:
    """(processes, xUnit threads per process) for a suite with this predicted work on `jobs` logical cores."""
    serial = suite in SERIAL_SUITES
    threads = 1 if serial else min(SHARD_THREADS, jobs)
    # A serial process does one second of work per second, a parallel one about `threads`.
    by_work = math.floor(total / (MIN_SHARD_SECONDS * threads)) or 1
    by_cores = max(1, jobs // threads) if not serial else max(1, jobs // 4)
    return max(1, min(by_work, by_cores, classes)), threads


def units(classes: dict[str, dict[str, int]], measured: dict[str, float], weight: dict[str, float],
          target: float) -> list[tuple[str, float]]:
    """Filter terms with the wall time they add to a process: a class, or the methods of a class whose own run (its
    tests run one after another) is longer than `target`, dealt into chunks for different processes."""
    result = []
    for cls in sorted(classes):
        methods = classes[cls]
        chunks = min(len(methods), math.ceil(2 * measured[cls] / target)) if target > 0 else 1
        if chunks <= 1:
            # `Class.` cannot match a longer class name or a nested class (Outer+Inner).
            result.append((f"FullyQualifiedName~{cls}.", weight[cls]))
            continue
        names, cases = sorted(methods), sum(methods.values())
        for chunk in range(chunks):
            part = names[chunk::chunks]
            result.append(("|".join(f"FullyQualifiedName={cls}.{m}" for m in part),
                           weight[cls] * sum(methods[m] for m in part) / cases))
    return result


def split(work: list[tuple[str, float]], shards: int) -> list[list[str]]:
    """Heaviest unit first onto the lightest shard; ties by term, so the same input gives the same shards."""
    loads = [0.0] * shards
    result: list[list[str]] = [[] for _ in range(shards)]
    for term, seconds in sorted(work, key=lambda unit: (-unit[1], unit[0])):
        lightest = min(range(shards), key=lambda i: (loads[i], i))
        loads[lightest] += seconds
        result[lightest].append(term)
    return [sorted(terms) for terms in result if terms]


def shard_filter(base: str, terms: list[str]) -> str:
    """The suite's filter narrowed to these classes and methods."""
    return f"({base})&({'|'.join(terms)})" if base else f"({'|'.join(terms)})"


def serial_classes(folder: Path) -> set[str]:
    """Short names of the classes in a DisableParallelization collection: they run one at a time after the rest."""
    sources = {path: path.read_text(encoding="utf-8", errors="replace") for path in folder.rglob("*.cs")
               if "obj" not in path.parts and "bin" not in path.parts}
    collections = {m for text in sources.values()
                   for m in re.findall(r"CollectionDefinition\((?:nameof\()?\"?(\w+)\"?\)?,\s*DisableParallelization\s*=\s*true", text)}
    member = re.compile(r"\[Collection\((?:nameof\()?\"?(\w+)\"?\)?\)\]\s*(?:\[[^\]]*\]\s*)*(?:public |internal )?(?:sealed |static |abstract )*(?:partial )?class (\w+)")
    return {cls for text in sources.values() for name, cls in member.findall(text) if name in collections}


def shards_of(suite: str, classes: dict[str, dict[str, int]], known: dict[str, float], jobs: int,
              serial: set[str] = frozenset()) -> tuple[list[list[str]], int, float]:
    """The filter terms of each process, the threads per process and the predicted seconds of the longest process."""
    measured = class_weights(classes, known)
    processes, threads = plan(suite, sum(measured.values()), len(classes), jobs)
    # Seconds of wall time each class adds to its process: a class of a parallel suite shares the process with
    # `threads` others, a class of a serialized collection has it to itself.
    weight = {c: w if threads == 1 or c.rsplit(".", 1)[-1].split("+")[0] in serial else w / threads
              for c, w in measured.items()}
    target = sum(weight.values()) / processes
    work = units(classes, measured, weight, target) if processes > 1 else [(f"FullyQualifiedName~{c}.", weight[c]) for c in sorted(classes)]
    groups = split(work, processes)
    seconds = dict(work)
    return groups, threads, max(sum(seconds[t] for t in g) for g in groups)


def part_of(classes: dict[str, dict[str, int]], known: dict[str, float], part: int, parts: int,
            serial: set[str] = frozenset(), threads: int = 1) -> dict[str, dict[str, int]]:
    """The classes of part `part` (from 1) of `parts`: whole classes, heaviest first onto the lightest part, each
    weighed by the wall time it adds to its process (as in shards_of)."""
    if parts <= 1:
        return classes
    weight = {c: w if threads == 1 or c.rsplit(".", 1)[-1].split("+")[0] in serial else w / threads
              for c, w in class_weights(classes, known).items()}
    groups = split([(cls, weight[cls]) for cls in classes], parts)
    mine = set(groups[part - 1]) if part <= len(groups) else set()
    return {cls: methods for cls, methods in classes.items() if cls in mine}


def runsettings(test_filter: str, threads: int, coverage: bool = False) -> str:
    # The filter goes in the settings file: a few hundred classes would pass the command line's length limit.
    # coverlet skips instrumenting and reporting the generated files the coverage ratchet does not count anyway.
    collector = ("<DataCollectionRunSettings><DataCollectors><DataCollector friendlyName=\"XPlat code coverage\">"
                 "<Configuration><ExcludeByFile>" + COVERAGE_SKIPS + "</ExcludeByFile></Configuration>"
                 "</DataCollector></DataCollectors></DataCollectionRunSettings>") if coverage else ""
    return ("<RunSettings><RunConfiguration><TestCaseFilter>" + escape(test_filter) + "</TestCaseFilter>"
            "</RunConfiguration><xUnit><MaxParallelThreads>" + str(threads) + "</MaxParallelThreads></xUnit>"
            + collector + "</RunSettings>\n")


def assembly(project: Path, configuration: str, artifacts: str | None) -> Path:
    """The built test assembly (newest when several target folders exist)."""
    name = project.stem
    pattern = (Path(artifacts) / "bin" / name, f"{configuration.lower()}*/{name}.dll") if artifacts \
        else (project.parent / "bin" / configuration, f"*/{name}.dll")
    found = sorted(pattern[0].glob(pattern[1]), key=lambda p: p.stat().st_mtime, reverse=True)
    if not found:
        raise FileNotFoundError(f"{name}.dll not built under {pattern[0]} (build {configuration} first)")
    return found[0]


def shard_copy(dll: Path, name: str) -> Path:
    """The test assembly in a copy of its build folder of its own, under the scratch folder."""
    folder = local_gate.scratch(SHARD_COPIES, name)
    shutil.rmtree(folder, ignore_errors=True)
    shutil.copytree(dll.parent, folder)
    return folder / dll.name


def coverage_collector(project: Path) -> Path:
    """coverlet.collector's folder in the NuGet packages, at the version the project references: `dotnet test <dll>`
    finds the collector only through --test-adapter-path (for a project its build targets add the folder)."""
    reference = re.search(r'Include="coverlet\.collector" Version="([^"]+)"', project.read_text(encoding="utf-8"))
    if not reference:
        raise RuntimeError(f"{project.name} does not reference coverlet.collector")
    packages = Path(os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget" / "packages")
    folder = packages / "coverlet.collector" / reference[1].lower() / "build" / "netstandard2.0"
    if not folder.is_dir():
        raise FileNotFoundError(f"{folder} is missing: restore {project.name} first")
    return folder


def start_listing(dll: Path, test_filter: str) -> subprocess.Popen:
    command = ["dotnet", "test", str(dll), "--list-tests", "--nologo"] + (["--filter", test_filter] if test_filter else [])
    return subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8",
                            errors="replace")


def finish_listing(process: subprocess.Popen, dll: Path) -> dict[str, dict[str, int]]:
    try:
        output, _ = process.communicate(timeout=600)
    except subprocess.TimeoutExpired:
        local_gate.kill_tree(process)
        raise RuntimeError(f"listing the tests of {dll.name} took over 10 min") from None
    if process.returncode != 0:
        raise RuntimeError(f"listing the tests of {dll.name} failed:\n{output[-3000:]}")
    return parse_listing(output)


def load_durations(path: Path = DURATIONS) -> dict[str, dict[str, float]]:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}


def trx_summary(path: Path) -> dict:
    """Counters, failed tests with the first line of their message, and seconds per class from one .trx file."""
    root = ET.parse(path).getroot()
    counters = root.find(f"{TRX}ResultSummary/{TRX}Counters")
    classes = {d.get("id"): d.find(f"{TRX}TestMethod").get("className") for d in root.iter(f"{TRX}UnitTest")}
    seconds: dict[str, float] = {}
    failed = []
    for result in root.iter(f"{TRX}UnitTestResult"):
        h, m, s = (result.get("duration") or "0:0:0").split(":")
        name = classes.get(result.get("testId"), "?")
        seconds[name] = seconds.get(name, 0.0) + int(h) * 3600 + int(m) * 60 + float(s)
        if result.get("outcome") == "Failed":
            message = result.find(f"{TRX}Output/{TRX}ErrorInfo/{TRX}Message")
            first = (message.text or "").strip().splitlines()[:1] if message is not None else []
            failed.append(f"{result.get('testName')}: {first[0] if first else ''}")
    count = (lambda key: int(counters.get(key, 0))) if counters is not None else (lambda key: 0)
    return {"total": count("total"), "passed": count("passed"), "failed": count("failed"),
            "skipped": count("total") - count("executed"), "failures": failed, "seconds": seconds}


def run(args) -> int:
    known = load_durations(Path(args.durations))
    results = Path(args.results).resolve()
    results.mkdir(parents=True, exist_ok=True)
    began = time.monotonic()
    listings = []
    for project, test_filter in args.suite:
        dll = assembly(ROOT / project, args.configuration, args.artifacts)
        listings.append((project, test_filter, dll, start_listing(dll, test_filter)))
    hang = ["--blame-hang-timeout", args.hang_timeout, "--blame-hang-dump-type", "none"] if args.hang_timeout else []
    batches = []
    for project, test_filter, dll, listing in listings:
        suite, classes = dll.stem, finish_listing(listing, dll)
        serial = serial_classes((ROOT / project).parent)
        threads = 1 if suite in SERIAL_SUITES else min(SHARD_THREADS, args.jobs)
        classes = part_of(classes, known.get(suite, {}), *args.part, serial, threads)
        if not classes:
            print(f"{suite}: no test matches {test_filter}" + (f" in part {args.part[0]}/{args.part[1]}" if args.part[1] > 1 else ""))
            continue
        coverage = ["--collect:XPlat Code Coverage", "--test-adapter-path", str(coverage_collector(ROOT / project))] \
            if args.coverage else []
        groups, threads, predicted = shards_of(suite, classes, known.get(suite, {}), args.jobs, serial)
        print(f"{suite}: {len(classes)} classes in {len(groups)} process(es) x {threads} thread(s), "
              f"predicted {predicted:.0f} s", flush=True)
        batch = []
        for number, terms in enumerate(groups, 1):
            name = f"{suite}-{number}"
            settings = results / f"{name}.runsettings"
            settings.write_text(runsettings(shard_filter(test_filter, terms), threads, args.coverage), encoding="utf-8")
            # coverlet instruments the assemblies of the test's folder in place: two shards collecting coverage from one
            # folder break each other's loads (run 48081368598), so every shard but the first runs a copy.
            target = shard_copy(dll, name) if args.coverage and number > 1 else dll
            batch.append((name, suite in RAISED_SUITES, ["dotnet", "test", str(target), "--settings", str(settings), "--nologo",
                                 "--logger", f"trx;LogFileName={name}.trx", "--results-directory", str(results)]
                          + coverage + hang))
        batches.append(batch)
    if args.jobs >= 4:
        batches = [[shard for batch in batches for shard in batch]]  # every suite at once
    temp = local_gate.scratch("tmp")
    temp.mkdir(parents=True, exist_ok=True)
    env = dict(os.environ, TEMP=str(temp), TMP=str(temp), TMPDIR=str(temp))
    deadline = time.monotonic() + args.timeout
    failed, count = False, 0
    for batch in batches:
        started = []
        for name, raised, command in batch:
            log = open(results / f"{name}.log", "w", encoding="utf-8")
            flags = BELOW_NORMAL_PRIORITY_CLASS if raised and sys.platform == "win32" else 0
            started.append((name, subprocess.Popen(command, stdout=log, stderr=subprocess.STDOUT, creationflags=flags,
                                                     env=env), log))
        for name, process, log in started:
            try:
                code = process.wait(max(1.0, deadline - time.monotonic()))
            except subprocess.TimeoutExpired:
                local_gate.kill_tree(process)
                process.wait()
                code = local_gate.TIMED_OUT
            log.close()
            failed |= report(name, code, results)
        count += len(started)
    shutil.rmtree(local_gate.scratch(SHARD_COPIES), ignore_errors=True)
    print(f"tests: {time.monotonic() - began:.0f} s wall, {count} process(es)")
    return 1 if failed else 0


def report(name: str, code: int, results: Path) -> bool:
    """Prints one shard's line (and its failures); True when the shard failed."""
    trx = results / f"{name}.trx"
    if code == local_gate.TIMED_OUT:
        print(f"{name}: TIMED OUT, process tree killed; log {results / name}.log")
        return True
    if not trx.is_file():
        print(f"{name}: exit {code} without a result; log {results / name}.log")
        return True
    summary = trx_summary(trx)
    print(f"{name}: {summary['passed']} passed, {summary['failed']} failed, {summary['skipped']} skipped"
          + ("" if code == 0 else f", exit {code}"))
    for line in summary["failures"]:
        print(f"  FAILED {line}")
    return code != 0 or summary["failed"] > 0


def durations(folders: list[str]) -> int:
    """Rewrites DURATIONS from the .trx files of one or more runs: each class's summed test time, averaged over the
    runs that ran it."""
    runs: dict[tuple[str, str], list[float]] = {}
    for folder in folders:
        per_run: dict[tuple[str, str], float] = {}
        for trx in sorted(Path(folder).glob("*.trx")):
            suite = trx.stem.rsplit("-", 1)[0]
            for name, seconds in trx_summary(trx)["seconds"].items():
                per_run[(suite, name)] = per_run.get((suite, name), 0.0) + seconds
        for key, seconds in per_run.items():
            runs.setdefault(key, []).append(seconds)
    table: dict[str, dict[str, float]] = {}
    for (suite, name), values in sorted(runs.items()):
        table.setdefault(suite, {})[name] = round(sum(values) / len(values), 2)
    DURATIONS.write_text(json.dumps(table, indent=1) + "\n", encoding="utf-8")
    print(f"{DURATIONS}: {sum(len(c) for c in table.values())} classes from {len(folders)} run(s)")
    return 0


def part_argument(text: str) -> tuple[int, int]:
    match = re.fullmatch(r"(\d+)/(\d+)", text)
    if not match or not 1 <= int(match[1]) <= int(match[2]):
        raise argparse.ArgumentTypeError(f"--part takes K/N with 1 <= K <= N, not {text!r}")
    return int(match[1]), int(match[2])


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    commands = parser.add_subparsers(dest="command", required=True)
    runner = commands.add_parser("run")
    runner.add_argument("--suite", nargs=2, action="append", required=True, metavar=("PROJECT", "FILTER"))
    runner.add_argument("--configuration", default="Debug")
    runner.add_argument("--jobs", type=int, default=2)
    runner.add_argument("--results", required=True)
    runner.add_argument("--timeout", type=float, default=1800)
    runner.add_argument("--artifacts")
    runner.add_argument("--part", type=part_argument, default=(1, 1), metavar="K/N")
    runner.add_argument("--coverage", action="store_true")
    runner.add_argument("--hang-timeout")
    runner.add_argument("--durations", default=str(DURATIONS), help="seconds per class to deal by (default: local)")
    table = commands.add_parser("durations")
    table.add_argument("folders", nargs="+")
    args = parser.parse_args(argv)
    return run(args) if args.command == "run" else durations(args.folders)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

"""Checks for what keeps CI short: the CI table of test durations (tools/dev/update-test-durations.py), how
test_shards.py deals parts by it, and the re-run of runs whose jobs got no runner (.github/ci/runner_retry.py). No
network and no gh: the downloads and API calls are replaced.

Run from the repository root: python -B -I -m unittest discover -s tools/skill_checks -v
"""
import importlib.util
import json
import tempfile
import unittest
import xml.etree.ElementTree as ET
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


shards = load("hp_test_shards_timing", ROOT / "tools/dev/test_shards.py")
update = load("hp_update_test_durations", ROOT / "tools/dev/update-test-durations.py")
retry = load("hp_runner_retry", ROOT / ".github/ci/runner_retry.py")
ratchet = load("hp_coverage_ratchet_timing", ROOT / "tools/coverage/coverage_ratchet.py")

NS = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"


def trx(results: list[tuple[str, str, float]]) -> str:
    """A .trx with one passed result per (class, method, seconds)."""
    rows = "".join(f'<UnitTestResult testId="{i}" testName="{c}.{m}" duration="00:00:{s:010.7f}" outcome="Passed" />'
                   for i, (c, m, s) in enumerate(results))
    tests = "".join(f'<UnitTest id="{i}"><TestMethod className="{c}" name="{m}" /></UnitTest>'
                    for i, (c, m, _) in enumerate(results))
    return (f'<TestRun xmlns="{NS}"><Results>{rows}</Results><TestDefinitions>{tests}</TestDefinitions>'
            f'<ResultSummary><Counters total="{len(results)}" executed="{len(results)}" passed="{len(results)}" />'
            "</ResultSummary></TestRun>")


class CiDurationsTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="hp-ci-durations-test-")
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)

    def artifacts(self, name: str, files: dict[str, list[tuple[str, str, float]]]) -> Path:
        """A run's downloaded artifacts: <run>/<artifact>/<suite folder>/<file>.trx."""
        for path, results in files.items():
            target = self.folder / name / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(trx(results), encoding="utf-8")
        return self.folder / name

    def test_shard_results_are_summed_per_class_and_the_timing_run_is_left_out(self):
        run = self.artifacts("run1", {
            "test-results-windows-1/tests/Hearthpulse.Tests-1.trx": [("A.X", "One", 2.0), ("A.Y", "One", 1.0)],
            "test-results-windows-2/tests/Hearthpulse.Tests-2.trx": [("A.X", "Two", 3.0)],
            "test-results-windows-1/timing/timing.trx": [("A.Timing", "Slow", 9.0)],
            "test-results-windows-presentation-1/presentation/Hearthpulse.Presentation.Tests-1.trx": [("P.Z", "A", 4.0)],
        })
        self.assertEqual({"Hearthpulse.Tests": {"A.X": 5.0, "A.Y": 1.0}, "Hearthpulse.Presentation.Tests": {"P.Z": 4.0}},
                         update.measure(run))

    def test_a_merge_averages_the_runs_then_moves_each_class_half_way_and_keeps_the_unmeasured(self):
        old = {"S": {"A": 10.0, "Gone": 3.0}}
        runs = [{"S": {"A": 20.0, "New": 4.0}}, {"S": {"A": 30.0}}, {"T": {"B": 1.0}}]
        self.assertEqual({"S": {"A": 17.5, "Gone": 3.0, "New": 4.0}, "T": {"B": 1.0}}, update.merge(old, runs))

    def test_the_table_is_written_from_downloaded_runs_and_from_gh(self):
        table = self.folder / "ci.json"
        table.write_text(json.dumps({"Hearthpulse.Tests": {"A.X": 1.0}}), encoding="utf-8")
        here = self.artifacts("here", {"test-results-windows-1/tests/Hearthpulse.Tests-1.trx": [("A.X", "One", 3.0)]})

        def download(run_id, into, repository):
            self.assertEqual(("48102067158", "Zulut30/Hearthpulse-Companion"), (run_id, repository))
            return self.artifacts("gh", {"test-results-windows-2/tests/Hearthpulse.Tests-1.trx": [("A.X", "One", 5.0)]})

        with patch.object(update, "download", download), redirect_stdout(StringIO()):
            self.assertEqual(0, update.main(["48102067158", "--from", str(here), "--table", str(table)]))
        # (3 + 5) / 2 = 4 measured, half way from 1.
        self.assertEqual({"Hearthpulse.Tests": {"A.X": 2.5}}, json.loads(table.read_text(encoding="utf-8")))

    def test_a_run_id_is_a_number_and_a_run_without_results_changes_nothing(self):
        with redirect_stdout(StringIO()), patch("sys.stderr", StringIO()):
            with self.assertRaises(SystemExit):
                update.main(["main; rm -rf /"])
            empty = self.folder / "empty"
            empty.mkdir()
            self.assertEqual(1, update.main(["--from", str(empty), "--table", str(self.folder / "none.json")]))
        self.assertFalse((self.folder / "none.json").exists())

    def test_the_checked_in_ci_table_names_classes_of_both_suites(self):
        table = shards.load_durations(ROOT / "tools/dev/test-durations-ci.json")
        self.assertGreater(len(table.get("Hearthpulse.Tests", {})), 100)
        self.assertGreater(len(table.get("Hearthpulse.Presentation.Tests", {})), 20)

    def test_the_windows_coverage_jobs_deal_by_the_ci_table(self):
        workflow = (ROOT / ".github/workflows/ci.yml").read_text(encoding="utf-8")
        commands = [line for line in workflow.splitlines() if "test_shards.py run" in line and "--coverage" in line]
        self.assertEqual(2, len(commands))
        for command in commands:
            self.assertIn("--durations tools/dev/test-durations-ci.json", command)


class PartTests(unittest.TestCase):
    def test_a_serialized_class_weighs_its_whole_time_and_a_parallel_one_its_share_of_the_threads(self):
        classes = {f"N.{name}": {"M": 1} for name in ("Serial", "P1", "P2", "P3")}
        known = {"N.Serial": 24.0, "N.P1": 20.0, "N.P2": 20.0, "N.P3": 8.0}
        # By raw seconds the parts are 32 and 40. Weighed by wall time (the serialized class 24, the parallel ones
        # 10 / 10 / 4 with two threads), 24 and 24: the serialized class gets a part of its own.
        raw = [sorted(shards.part_of(classes, known, k, 2)) for k in (1, 2)]
        timed = [sorted(shards.part_of(classes, known, k, 2, {"Serial"}, 2)) for k in (1, 2)]
        self.assertEqual([["N.P3", "N.Serial"], ["N.P1", "N.P2"]], raw)
        self.assertEqual([["N.Serial"], ["N.P1", "N.P2", "N.P3"]], timed)

    def test_coverage_shards_leave_out_what_the_ratchet_leaves_out(self):
        root = ET.fromstring(shards.runsettings("(A)", 2, coverage=True))
        collector = root.find("DataCollectionRunSettings/DataCollectors/DataCollector")
        self.assertEqual("XPlat code coverage", collector.get("friendlyName"))
        skips = collector.find("Configuration/ExcludeByFile").text.split(",")
        self.assertEqual(["**/obj/**", "**/*.g.cs"], skips)
        self.assertIsNone(ratchet.locate("src/Hearthpulse.Core/obj/Release/X.cs"))
        self.assertIsNone(ratchet.locate("src/Hearthpulse.Core/CardPool/CardPoolTables.g.cs"))
        self.assertIsNone(ET.fromstring(shards.runsettings("(A)", 2)).find("DataCollectionRunSettings"))


def job(name, conclusion="success", runner="GitHub Actions 1", steps=1, queued="2026-12-08T15:00:00Z",
        done="2026-12-08T15:05:00Z"):
    return {"name": name, "conclusion": conclusion, "runner_name": runner, "steps": [{}] * steps,
            "created_at": queued, "completed_at": done}


def stall(name="macOS"):
    return job(name, "cancelled", runner=None, steps=0, queued="2026-12-08T15:07:05Z", done="2026-12-08T15:22:07Z")


class RunnerRetryTests(unittest.TestCase):
    RUN = {"id": 100, "run_attempt": 1, "event": "pull_request", "head_branch": "feature"}

    def decide(self, jobs, attempt=1, newer=(), **run):
        return retry.decide(self.RUN | {"run_attempt": attempt} | run, attempt, list(jobs), list(newer))

    def test_a_run_whose_only_failures_got_no_runner_is_re_run(self):
        rerun, why = self.decide([job("Linux"), stall("macOS"), stall("macOS 2")])
        self.assertTrue(rerun)
        self.assertEqual("no runner for: macOS, macOS 2", why)

    def test_a_job_that_ran_and_failed_keeps_the_run_red(self):
        for other in (job("Linux", "failure"), job("Windows", "cancelled"), job("Tests", "timed_out", steps=8),
                      # cancelled before 14 min in the queue: a person or a newer push, not GitHub giving up
                      job("macOS", "cancelled", runner=None, steps=0, done="2026-12-08T15:03:00Z")):
            with self.subTest(other=other["name"]):
                rerun, why = self.decide([stall(), other])
                self.assertFalse(rerun)
                self.assertIn(other["name"], why)

    def test_re_runs_stop_after_three_attempts_and_when_someone_re_ran_already(self):
        self.assertTrue(self.decide([stall()], attempt=2)[0])
        self.assertFalse(self.decide([stall()], attempt=3)[0])
        self.assertFalse(retry.decide(self.RUN | {"run_attempt": 2}, 1, [stall()], [])[0])
        self.assertFalse(self.decide([job("Linux")])[0])

    def test_a_branch_run_replaced_by_a_newer_one_is_left_but_a_push_to_main_is_not(self):
        newer = [{"id": 101, "event": "pull_request"}, {"id": 99, "event": "pull_request"}]
        self.assertFalse(self.decide([stall()], newer=newer)[0])
        self.assertTrue(self.decide([stall()], newer=[{"id": 99, "event": "pull_request"}])[0])
        main = [{"id": 101, "event": "push"}]
        self.assertTrue(self.decide([stall()], newer=main, event="push", head_branch="main")[0])

    def test_the_script_re_runs_through_gh_only_with_numeric_ids(self):
        calls = []
        answers = {f"repos/o/r/actions/runs/100": self.RUN | {"name": "CI macOS", "workflow_id": 7},
                   f"repos/o/r/actions/workflows/7/runs": {"workflow_runs": []}}

        def gh(*args):
            calls.append(args)
            if args[0] == "run":
                return ""
            path = next(a for a in args if a.startswith("repos/"))
            return json.dumps([{"jobs": [stall()]}]) if "/jobs" in path else json.dumps(answers[path])

        with patch.object(retry, "gh", gh), redirect_stdout(StringIO()) as printed:
            with patch.dict("os.environ", RUN_ID="100", ATTEMPT="1", GITHUB_REPOSITORY="o/r"):
                self.assertEqual(0, retry.main([]))
                self.assertIn(("run", "rerun", "100", "--failed", "--repo", "o/r"), calls)
                calls.clear()
                self.assertEqual(0, retry.main(["--dry-run"]))
                self.assertFalse([c for c in calls if c[0] == "run"])
            with patch.dict("os.environ", RUN_ID="100; echo", ATTEMPT="1", GITHUB_REPOSITORY="o/r"):
                calls.clear()
                self.assertEqual(2, retry.main([]))
                self.assertEqual([], calls)
        self.assertIn("re-run - no runner for: macOS", printed.getvalue())

    def test_the_retry_workflow_writes_only_actions_on_its_one_job(self):
        workflow = (ROOT / ".github/workflows/runner-retry.yml").read_text(encoding="utf-8")
        self.assertIn("permissions: {}", workflow)
        self.assertEqual(1, workflow.count("actions: write"))
        self.assertIn("persist-credentials: false", workflow)
        self.assertNotIn("${{ github.event.workflow_run.head", workflow)
        self.assertIn("workflows: [CI, CI macOS]", workflow)
        for name, file in (("CI", "ci.yml"), ("CI macOS", "macos.yml")):
            self.assertIn(f"\nname: {name}\n", (ROOT / ".github/workflows" / file).read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()

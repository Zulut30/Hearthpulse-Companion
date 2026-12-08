"""Checks for the local check tools in tools/dev: the check slots (local_check_gate.py and LocalCheckGate.psm1), the
time limits and the test shards (test_shards.py), without building or running .NET.

Run from the repository root: python -B -I -m unittest discover -s tools/skill_checks -v
The slot tests use mutexes and holder files of their own name and folder, never the real ones.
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
import unittest
import uuid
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


gate = load("hp_local_check_gate", ROOT / "tools/dev/local_check_gate.py")
shards = load("hp_test_shards", ROOT / "tools/dev/test_shards.py")


class FakeKernel32:
    """The slot mutexes, logged: WaitForSingleObject(0) grants the slots in `free`, WaitForMultipleObjects answers
    from `waits`."""

    def __init__(self, log, free=(0,), waits=()):
        self.log, self.free, self.waits, self.names = log, set(free), list(waits), []

    def CreateMutexW(self, security, owned, name):
        self.names.append(name)
        self.log.append(("create", name.rsplit(".", 1)[1]))
        return len(self.names)

    def WaitForSingleObject(self, handle, milliseconds):
        return gate.WAIT_OBJECT_0 if handle - 1 in self.free else gate.WAIT_TIMEOUT

    def WaitForMultipleObjects(self, count, handles, wait_all, milliseconds):
        self.log.append(("wait-any", count))
        return self.waits.pop(0)

    def ReleaseMutex(self, handle):
        self.log.append(("release", handle - 1))
        return 1

    def CloseHandle(self, handle):
        return 1


class SlotTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="hp-gate-test-")
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.name = f"Hearthpulse.LocalCheck.test-{uuid.uuid4().hex[:8]}"
        for patcher in (patch.object(gate, "NAME", self.name), patch.object(gate, "SLOTS", 3),
                        patch.object(gate, "SLICE_MS", 1), patch.object(gate, "game_running", return_value=False),
                        patch.object(gate.tempfile, "gettempdir", return_value=str(self.folder))):
            patcher.start()
            self.addCleanup(patcher.stop)

    def hold(self, kernel, **kwargs):
        printed, seen = StringIO(), {}
        with patch.object(gate, "kernel32", return_value=kernel), redirect_stdout(printed):
            with gate.held("check.ps1 -All", 600, **kwargs) as holder:
                seen = {"slot": holder.slot, "workers": holder.workers,
                        "record": gate.read_record(holder.slot) if holder.slot is not None else None}
        return seen, printed.getvalue()

    def other_holder(self, slot, deadline_in=600):
        record = {"pid": os.getpid(), "worktree": "C:/wt/other", "command": "render.py out both",
                  "started": time.time() - 60, "deadline": time.time() + deadline_in, "workers": 8}
        gate.write_record(slot, record)

    def test_a_free_slot_is_taken_at_once_and_its_holder_recorded_until_the_end(self):
        log = []
        seen, printed = self.hold(FakeKernel32(log, free=(1, 2)))
        self.assertEqual(1, seen["slot"])
        self.assertEqual("", printed)
        self.assertEqual((os.getpid(), "check.ps1 -All"), (seen["record"]["pid"], seen["record"]["command"]))
        self.assertGreater(seen["record"]["deadline"], time.time() + 500)
        self.assertIsNone(gate.read_record(1))
        self.assertEqual([("create", "0"), ("create", "1"), ("create", "2"), ("release", 1)], log)

    def test_with_every_slot_held_the_waiter_prints_the_holders_once_and_takes_the_first_released(self):
        for slot in range(3):
            self.other_holder(slot)
        for answer, slot in ((gate.WAIT_OBJECT_0 + 2, 2), (gate.WAIT_ABANDONED + 1, 1)):
            with self.subTest(answer=answer):
                log = []
                seen, printed = self.hold(FakeKernel32(log, free=(), waits=[gate.WAIT_TIMEOUT, answer]))
                self.assertEqual(slot, seen["slot"])
                self.assertEqual(1, printed.count("Waiting for a free check slot"))
                self.assertEqual(3, printed.count("render.py out both"))
                self.assertEqual([("wait-any", 3), ("wait-any", 3)], [e for e in log if e[0] == "wait-any"])
                self.other_holder(slot)

    def test_a_holder_past_its_deadline_does_not_block_and_is_not_released_by_the_waiter(self):
        self.other_holder(0)
        self.other_holder(1, deadline_in=-gate.GRACE - 60)
        self.other_holder(2)
        log = []
        seen, printed = self.hold(FakeKernel32(log, free=(), waits=[gate.WAIT_TIMEOUT]))
        self.assertIsNone(seen["slot"])
        self.assertIn("past its deadline", printed)
        self.assertNotIn("release", [e[0] for e in log])
        self.assertEqual(os.getpid(), gate.read_record(1)["pid"])  # the stale holder's record stays for the next waiter

    def test_holders_without_a_record_are_waited_for_only_up_to_the_limit(self):
        self.assertIsNone(gate.stale([None, None], time.time(), gate.UNRECORDED_LIMIT - 1))
        self.assertIn("no record", gate.stale([None, None], time.time(), gate.UNRECORDED_LIMIT))
        live = {"pid": 1, "deadline": time.time() + 60}
        self.assertIsNone(gate.stale([live, live], time.time(), gate.UNRECORDED_LIMIT * 2))

    def test_the_record_of_an_ended_process_is_no_holder(self):
        ended = subprocess.Popen([sys.executable, "-c", "pass"])
        ended.wait()
        gate.write_record(0, {"pid": ended.pid, "deadline": time.time() + 600})
        self.other_holder(1)
        self.assertEqual([None, os.getpid(), None], [r and r["pid"] for r in gate.live_records(3)])

    def test_each_check_gets_every_core_and_beside_the_game_two(self):
        self.assertEqual([32, 2, 1], [gate.share(False, 32), gate.share(True, 32), gate.share(True, 1)])
        self.other_holder(2)
        seen, _ = self.hold(FakeKernel32([], free=(0,)))
        self.assertEqual(os.cpu_count(), seen["workers"])
        seen, _ = self.hold(FakeKernel32([], free=(0,)), workers=5)
        self.assertEqual(5, seen["workers"])

    def test_beside_the_game_only_the_first_slot_is_handed_out_with_two_workers(self):
        log = []
        with patch.object(gate, "game_running", return_value=True):
            seen, _ = self.hold(FakeKernel32(log, free=(0, 1, 2)))
        self.assertEqual((0, 2), (seen["slot"], seen["workers"]))
        self.assertEqual([("create", "0"), ("release", 0)], log)

    def test_a_failed_wait_raises_without_releasing_a_slot_it_does_not_own(self):
        log = []
        kernel = FakeKernel32(log, free=())
        kernel.WaitForSingleObject = lambda handle, ms: 0xFFFFFFFF
        with patch.object(gate, "kernel32", return_value=kernel), self.assertRaises(OSError):
            with gate.held():
                pass
        self.assertNotIn("release", [e[0] for e in log])

    def test_the_slots_are_a_no_op_off_windows(self):
        with patch.object(gate.sys, "platform", "linux"):
            self.assertIsNone(gate.kernel32())
            with gate.held() as holder:
                self.assertIsNone(holder.slot)

    def test_a_step_past_its_limit_is_killed_with_the_processes_it_started(self):
        pid_file = self.folder / "grandchild.pid"
        child = ("import subprocess, sys, time; p = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(60)']);"
                 f" open(r'{pid_file}', 'w').write(str(p.pid)); time.sleep(60)")
        holder = gate.Holder(0, "test", 2)
        began = time.monotonic()
        with redirect_stdout(StringIO()) as printed:
            code = gate.run([sys.executable, "-c", child], 3, holder)
        self.assertEqual(gate.TIMED_OUT, code)
        self.assertLess(time.monotonic() - began, 30)
        self.assertIn("process tree killed", printed.getvalue())
        self.assertGreater(gate.read_record(0)["deadline"], time.time())
        if sys.platform == "win32":
            self.assertFalse(gate.pid_alive(int(pid_file.read_text())))
        self.assertEqual(0, gate.run([sys.executable, "-c", "pass"], 30))

    @unittest.skipUnless(sys.platform == "win32" and shutil.which("powershell"), "the PowerShell module is Windows only")
    def test_powershell_and_python_share_the_slots_and_the_records(self):
        module = ROOT / "tools/dev/LocalCheckGate.psm1"
        env = dict(os.environ, HEARTHPULSE_GATE=self.name, TEMP=str(self.folder), TMP=str(self.folder))
        script = (f"Import-Module '{module}'; $g = Enter-LocalCheckGate 'ps-test' 120 4; "
                  "[Console]::Out.WriteLine(\"slot $($g.Slot) workers $($g.Workers)\"); [Console]::Out.Flush(); "
                  "[void][Console]::In.ReadLine(); Exit-LocalCheckGate $g")
        shell = subprocess.Popen(["powershell", "-NoProfile", "-NonInteractive", "-Command", script], env=env,
                                 stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
        try:
            self.assertEqual("slot 0 workers 4", shell.stdout.readline().strip())
            record = gate.read_record(0)
            self.assertEqual(("ps-test", shell.pid, 4), (record["command"], record["pid"], record["workers"]))
            with gate.held("python") as holder:
                self.assertEqual(1, holder.slot)
            shell.stdin.write("\n")
            shell.stdin.flush()
            self.assertEqual(0, shell.wait(60))
            self.assertIsNone(gate.read_record(0))
        finally:
            shell.kill()
            shell.stdin.close()
            shell.stdout.close()
        checks = (f"Import-Module '{module}'; (Get-WorkerShare $false 32), (Get-WorkerShare $true 32), "
                  "[bool](Get-StaleReason @([pscustomobject]@{ pid = 1; deadline = 0 }) 0), "
                  "[bool](Get-StaleReason @($null) 10), [bool](Get-StaleReason @($null) 3600)")
        result = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", checks], env=env,
                                capture_output=True, text=True, timeout=120)
        self.assertEqual(["32", "2", "True", "False", "True"], result.stdout.split())


def matches(term: str, test: str) -> bool:
    """VSTest's filter terms as test_shards writes them: ~ contains, = equals."""
    field, op, value = term[:18], term[18], term[19:]
    assert field == "FullyQualifiedName"
    return value in test if op == "~" else test == value


class ShardTests(unittest.TestCase):
    LISTING = "\n".join([
        "Test run for C:\\x\\Hearthpulse.Tests.dll (.NETCoreApp,Version=v10.0)",
        "The following Tests are available:",
        "    Hearthpulse.Tests.CountersTests.Counts(id: \"a.b(c)\", n: 1)",
        "    Hearthpulse.Tests.CountersTests.Counts(id: \"x\", n: 2)",
        "    Hearthpulse.Tests.CountersTests.Modes",
        "    Hearthpulse.Tests.BattlegroundsCountersTests.Counts",
        "    Hearthpulse.Tests.Sim.CountersTests.Same_short_name",
        "    Hearthpulse.Tests.Outer+Inner.Nested",
        "    Hearthpulse.Tests.Outer.Plain",
    ] + [f"    Hearthpulse.Tests.LocBindingTests.Binding_{i}" for i in range(12)])

    def listed(self):
        return [line.strip().split("(", 1)[0] for line in self.LISTING.splitlines() if line.startswith("    ")]

    def test_the_listing_is_grouped_by_class_and_method(self):
        classes = shards.parse_listing(self.LISTING)
        self.assertEqual({"Counts": 2, "Modes": 1}, classes["Hearthpulse.Tests.CountersTests"])
        self.assertEqual({"Nested": 1}, classes["Hearthpulse.Tests.Outer+Inner"])
        self.assertEqual(12, len(classes["Hearthpulse.Tests.LocBindingTests"]))

    def test_every_listed_test_runs_in_exactly_one_process_and_the_split_is_repeatable(self):
        classes = shards.parse_listing(self.LISTING)
        known = {"Hearthpulse.Tests.LocBindingTests": 120.0, "Hearthpulse.Tests.CountersTests": 30.0}
        for jobs in (2, 8, 32):
            with self.subTest(jobs=jobs):
                groups, threads, _ = shards.shards_of("Hearthpulse.Tests", classes, known, jobs, {"LocBindingTests"})
                for test in self.listed():
                    owners = [i for i, terms in enumerate(groups) if any(matches(t, test) for term in terms for t in term.split("|"))]
                    self.assertEqual(1, len(owners), test)
                self.assertEqual(groups, shards.shards_of("Hearthpulse.Tests", classes, known, jobs, {"LocBindingTests"})[0])
        # The long serialized class is dealt by method over several processes.
        groups, _, _ = shards.shards_of("Hearthpulse.Tests", classes, known, 32, {"LocBindingTests"})
        self.assertGreater(sum(any("LocBindingTests." in t for t in terms) for terms in groups), 1)

    def test_few_workers_or_little_work_run_as_one_process_and_the_windows_suite_one_test_at_a_time(self):
        self.assertEqual((1, 2), shards.plan("Hearthpulse.Tests", 600.0, 400, 2))
        self.assertEqual((1, 2), shards.plan("Hearthpulse.Tests", 5.0, 3, 32))
        self.assertEqual((16, 2), shards.plan("Hearthpulse.Tests", 1600.0, 400, 32))
        self.assertEqual((8, 1), shards.plan("Hearthpulse.Presentation.Tests", 500.0, 96, 32))

    def test_the_settings_file_carries_the_filter_and_the_threads(self):
        test_filter = shards.shard_filter("(FullyQualifiedName~A|FullyQualifiedName~B)&Category!=Timing",
                                          ["FullyQualifiedName~Hearthpulse.Tests.ATests."])
        root = ET.fromstring(shards.runsettings(test_filter, 2))
        self.assertEqual(test_filter, root.find("RunConfiguration/TestCaseFilter").text)
        self.assertEqual("2", root.find("xUnit/MaxParallelThreads").text)
        self.assertTrue(test_filter.startswith("((FullyQualifiedName~A"))

    def test_serialized_collections_are_found_in_the_sources(self):
        with tempfile.TemporaryDirectory(prefix="hp-shard-test-") as folder:
            (Path(folder) / "Lang.cs").write_text(
                "[CollectionDefinition(nameof(GlobalLanguage), DisableParallelization = true)]\n"
                "public sealed class GlobalLanguage;\n"
                "[CollectionDefinition(nameof(Shared))]\npublic sealed class Shared;\n", encoding="utf-8")
            (Path(folder) / "A.cs").write_text(
                "[Collection(nameof(GlobalLanguage))]\n[Trait(\"x\", \"y\")]\npublic sealed partial class LocTests\n{}\n"
                "[Collection(nameof(Shared))]\npublic sealed class SharedTests\n{}\n", encoding="utf-8")
            self.assertEqual({"LocTests"}, shards.serial_classes(Path(folder)))

    def test_results_and_durations_come_from_the_trx_files(self):
        ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
        trx = f"""<TestRun xmlns="{ns}"><Results>
  <UnitTestResult testId="1" testName="A.ATests.One" duration="00:00:01.5000000" outcome="Passed" />
  <UnitTestResult testId="2" testName="A.ATests.Two" duration="00:01:00" outcome="Failed">
    <Output><ErrorInfo><Message>Assert.Equal() Failure
more</Message></ErrorInfo></Output></UnitTestResult>
  <UnitTestResult testId="3" testName="A.BTests.Skip" duration="00:00:00" outcome="NotExecuted" />
</Results><TestDefinitions>
  <UnitTest id="1"><TestMethod className="A.ATests" /></UnitTest>
  <UnitTest id="2"><TestMethod className="A.ATests" /></UnitTest>
  <UnitTest id="3"><TestMethod className="A.BTests" /></UnitTest>
</TestDefinitions><ResultSummary><Counters total="3" executed="2" passed="1" failed="1" /></ResultSummary></TestRun>"""
        with tempfile.TemporaryDirectory(prefix="hp-shard-test-") as folder:
            for run, name in ((1, "Hearthpulse.Tests-1.trx"), (2, "Hearthpulse.Tests-3.trx")):
                (Path(folder) / f"run{run}").mkdir()
                (Path(folder) / f"run{run}" / name).write_text(trx, encoding="utf-8")
            summary = shards.trx_summary(Path(folder) / "run1" / "Hearthpulse.Tests-1.trx")
            self.assertEqual((3, 1, 1, 1), (summary["total"], summary["passed"], summary["failed"], summary["skipped"]))
            self.assertEqual(["A.ATests.Two: Assert.Equal() Failure"], summary["failures"])
            table = Path(folder) / "durations.json"
            with patch.object(shards, "DURATIONS", table), redirect_stdout(StringIO()):
                shards.durations([str(Path(folder) / "run1"), str(Path(folder) / "run2")])
            self.assertEqual({"Hearthpulse.Tests": {"A.ATests": 61.5, "A.BTests": 0.0}}, json.loads(table.read_text()))

    def test_the_parts_of_ci_runners_are_disjoint_whole_classes_covering_the_listing(self):
        classes = shards.parse_listing(self.LISTING)
        known = {"Hearthpulse.Tests.LocBindingTests": 120.0, "Hearthpulse.Tests.CountersTests": 30.0}
        for parts in (1, 2, 3):
            with self.subTest(parts=parts):
                chosen = [shards.part_of(classes, known, k, parts) for k in range(1, parts + 1)]
                self.assertEqual(sorted(classes), sorted(c for part in chosen for c in part))
                self.assertEqual(len(classes), sum(len(part) for part in chosen))
                for part in chosen:
                    for cls, methods in part.items():
                        self.assertEqual(classes[cls], methods)
                self.assertEqual(chosen, [shards.part_of(classes, known, k, parts) for k in range(1, parts + 1)])
        # The heaviest class has a part to itself; a part beyond the classes is empty, not an error.
        self.assertEqual(["Hearthpulse.Tests.LocBindingTests"], list(shards.part_of(classes, known, 1, 2)))
        self.assertEqual({}, shards.part_of({"A.B": {"C": 1}}, {}, 2, 2))
        self.assertEqual((2, 3), shards.part_argument("2/3"))
        for wrong in ("0/2", "3/2", "1", "a/b"):
            with self.assertRaises(shards.argparse.ArgumentTypeError):
                shards.part_argument(wrong)

    def test_processes_override_the_plan(self):
        classes = shards.parse_listing(self.LISTING)
        groups, threads, _ = shards.shards_of("Hearthpulse.Presentation.Tests", classes, {}, 4, processes=2)
        self.assertEqual((2, 1), (len(groups), threads))
        self.assertEqual(1, len(shards.shards_of("Hearthpulse.Presentation.Tests", classes, {}, 4)[0]))

    def test_shards_run_with_coverage_hang_names_and_temp_files_in_the_scratch_folder(self):
        classes = shards.parse_listing(self.LISTING)
        commands, envs, present = [], [], []

        class Done:
            def __init__(self, command, **kwargs):
                commands.append(command)
                envs.append(kwargs["env"])
                present.append(Path(command[2]).is_file())

            def wait(self, timeout=None):
                return 0

        with tempfile.TemporaryDirectory(prefix="hp-shard-test-") as folder, \
                patch.dict(os.environ, HEARTHPULSE_SCRATCH=str(Path(folder) / "scratch"),
                           NUGET_PACKAGES=str(Path(folder) / "nuget")), \
                patch.object(shards, "assembly", return_value=Path(folder) / "bin" / "Hearthpulse.Tests.dll"), \
                patch.object(shards, "start_listing"), patch.object(shards, "finish_listing", return_value=classes), \
                patch.object(shards, "report", return_value=False), patch.object(shards.subprocess, "Popen", Done), \
                redirect_stdout(StringIO()):
            # The collector's folder at the version the test project references.
            version = re.search(r'"coverlet\.collector" Version="([^"]+)"',
                                (ROOT / "tests/Hearthpulse.Tests/Hearthpulse.Tests.csproj").read_text(encoding="utf-8"))[1]
            collector = Path(folder) / "nuget" / "coverlet.collector" / version / "build" / "netstandard2.0"
            collector.mkdir(parents=True)
            (Path(folder) / "bin").mkdir()
            (Path(folder) / "bin" / "Hearthpulse.Tests.dll").write_bytes(b"dll")
            code = shards.main(["run", "--suite", "tests/Hearthpulse.Tests/Hearthpulse.Tests.csproj", "Category!=Timing",
                                "--jobs", "4", "--processes", "2", "--part", "2/2", "--coverage", "--hang-timeout", "5m",
                                "--results", str(Path(folder) / "results")])
            temp = Path(folder) / "scratch" / "tmp"
            self.assertEqual(0, code)
            self.assertTrue(temp.is_dir())
            # Part 2 of 2: the heavy LocBindingTests went to part 1.
            settings = "".join(p.read_text() for p in (Path(folder) / "results").glob("*.runsettings"))
            self.assertIn("CountersTests", settings)
            self.assertNotIn("LocBindingTests", settings)
            # coverlet instruments a test folder in place: the second shard runs a copy, removed after the run.
            copies = Path(folder) / "scratch" / "shard-bin"
            self.assertEqual([str(Path(folder) / "bin" / "Hearthpulse.Tests.dll"),
                              str(copies / "Hearthpulse.Tests-2" / "Hearthpulse.Tests.dll")], [c[2] for c in commands])
            self.assertEqual([True, True], present)
            self.assertFalse(copies.exists())
        for command, env in zip(commands, envs):
            self.assertIn("--collect:XPlat Code Coverage", command)
            self.assertEqual(str(collector), command[command.index("--test-adapter-path") + 1])
            self.assertEqual(["--blame-hang-timeout", "5m"], command[command.index("--blame-hang-timeout"):][:2])
            self.assertEqual((str(temp),) * 3, (env["TEMP"], env["TMP"], env["TMPDIR"]))

    def test_the_checked_in_durations_name_classes_of_both_suites(self):
        table = shards.load_durations()
        self.assertGreater(len(table.get("Hearthpulse.Tests", {})), 100)
        self.assertGreater(len(table.get("Hearthpulse.Presentation.Tests", {})), 20)


if __name__ == "__main__":
    unittest.main()

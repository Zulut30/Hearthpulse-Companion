"""Checks for the dev tools' scratch folder (local_check_gate.scratch(), Get-ScratchPath) and tools/dev/clean-scratch.ps1,
on temporary folders only: the real scratch folder and %TEMP% are never cleaned here.

Run from the repository root: python -B -I -m unittest discover -s tools/skill_checks -v
"""
import importlib.util
import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
WINDOWS_POWERSHELL = sys.platform == "win32" and shutil.which("powershell")


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


gate = load("hp_scratch_gate", ROOT / "tools/dev/local_check_gate.py")


def main_checkout() -> Path:
    common = subprocess.run(["git", "-C", str(ROOT), "rev-parse", "--path-format=absolute", "--git-common-dir"],
                            capture_output=True, text=True, check=True).stdout.strip()
    return Path(common).resolve().parent


def powershell(script: str, env: dict) -> subprocess.CompletedProcess:
    return subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", script], env=env,
                          capture_output=True, text=True, timeout=300)


class ScratchFolderTests(unittest.TestCase):
    def test_the_default_is_beside_the_main_checkout_for_every_worktree(self):
        with patch.dict(os.environ):
            os.environ.pop("HEARTHPULSE_SCRATCH", None)
            self.assertEqual(main_checkout().parent / ".hp-cache", gate.scratch())
            self.assertEqual(main_checkout().parent / ".hp-cache" / "hpa-x", gate.scratch("hpa-x"))

    def test_the_variable_overrides_it(self):
        with tempfile.TemporaryDirectory(prefix="hp-scratch-test-") as folder, \
                patch.dict(os.environ, HEARTHPULSE_SCRATCH=folder):
            self.assertEqual(Path(folder).resolve() / "tmp", gate.scratch("tmp"))

    @unittest.skipUnless(WINDOWS_POWERSHELL, "the PowerShell module runs on Windows")
    def test_powershell_names_the_same_folder(self):
        module = ROOT / "tools/dev/LocalCheckGate.psm1"
        env = dict(os.environ)
        env.pop("HEARTHPULSE_SCRATCH", None)
        result = powershell(f"Import-Module '{module}'; Get-ScratchPath; Get-ScratchPath hpt-x", env)
        self.assertEqual([str(gate.scratch()), str(gate.scratch("hpt-x"))], result.stdout.split("\n")[:2])
        with tempfile.TemporaryDirectory(prefix="hp-scratch-test-") as folder:
            result = powershell(f"Import-Module '{module}'; Get-ScratchPath tmp", dict(env, HEARTHPULSE_SCRATCH=folder))
            self.assertEqual(str(Path(folder) / "tmp"), result.stdout.strip())


@unittest.skipUnless(WINDOWS_POWERSHELL, "clean-scratch.ps1 is a Windows PowerShell script")
class CleanScratchTests(unittest.TestCase):
    DAY = 24 * 3600

    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="hp-clean-test-")
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.scratch = self.folder / "scratch"
        self.temp = self.folder / "temp"

    def make(self, path: Path, days_old: float, size: int = 1000) -> Path:
        """A folder with one file of `size` bytes, everything last written `days_old` days ago."""
        path.mkdir(parents=True)
        (path / "sub").mkdir()
        (path / "sub" / "file.bin").write_bytes(b"x" * size)
        stamp = time.time() - days_old * self.DAY
        for item in (path / "sub" / "file.bin", path / "sub", path):
            os.utime(item, (stamp, stamp))
        return path

    def clean(self, *arguments: str) -> str:
        env = dict(os.environ, TEMP=str(self.temp), TMP=str(self.temp))
        result = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-File",
                                 str(ROOT / "tools/dev/clean-scratch.ps1"), "-Root", str(self.scratch), *arguments],
                                env=env, capture_output=True, text=True, timeout=300)
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        return result.stdout

    def test_old_entries_go_new_ones_stay_and_the_freed_space_is_reported(self):
        old = self.make(self.scratch / "hpa-gone", 10, 2 * 1024 * 1024)
        new = self.make(self.scratch / "hpa-kept", 2)
        old_test = self.make(self.scratch / "tmp" / "hearthpulse-tests-1", 10)
        new_test = self.make(self.scratch / "tmp" / "hearthpulse-tests-2", 0)
        # A folder whose top is old but which holds a fresh file is in use.
        mixed = self.make(self.scratch / "hpd-mixed", 10)
        (mixed / "sub" / "fresh.txt").write_text("now")
        output = self.clean("-Days", "7")
        self.assertFalse(old.exists())
        self.assertFalse(old_test.exists())
        self.assertTrue(new.exists() and new_test.exists() and mixed.exists())
        self.assertTrue((self.scratch / "tmp").is_dir())
        self.assertIn("2 entries, freed 0.00 GB", output)
        self.assertIn("hpa-gone", output)

    def test_what_if_deletes_nothing_and_the_last_hour_is_kept_even_at_zero_days(self):
        old = self.make(self.scratch / "hpa-old", 10)
        fresh = self.make(self.scratch / "hpa-fresh", 0)
        output = self.clean("-Days", "0", "-WhatIf")
        self.assertTrue(old.exists())
        self.assertIn("would delete", output)
        self.clean("-Days", "0")
        self.assertFalse(old.exists())
        self.assertTrue(fresh.exists())

    def test_include_temp_takes_only_the_tools_folders_from_temp(self):
        ours = [self.make(self.temp / name, 10) for name in ("hpa-main", "hpd-x", "hp-render-abc", "hearthpulse-tests-9")]
        others = [self.make(self.temp / name, 10) for name in ("hp-app-data", "hpA-check1", "Hearthpulse-dev")]
        (self.temp / "hpa-log.txt").write_text("a file, not a tool's folder")
        self.clean("-Days", "7")
        self.assertTrue(all(p.exists() for p in ours))
        self.clean("-Days", "7", "-IncludeTemp")
        self.assertFalse(any(p.exists() for p in ours))
        self.assertTrue(all(p.exists() for p in others))
        self.assertTrue((self.temp / "hpa-log.txt").exists())


if __name__ == "__main__":
    unittest.main()

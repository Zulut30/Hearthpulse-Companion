"""Checks for .github/ci/code-changed.sh, which tells CI which jobs a change needs, on throwaway git repositories (a
pull request against a base commit, so no GitHub API call is made).

Run from the repository root: python -B -I -m unittest discover -s tools/skill_checks -v
"""
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / ".github/ci/code-changed.sh"


def find_bash() -> str | None:
    """bash as the CI runners have it; on Windows Git for Windows' bash.exe, never the WSL launcher of System32 and
    WindowsApps, which PATH may name first (it waits for a distribution)."""
    if sys.platform != "win32":
        return shutil.which("bash")
    git = shutil.which("git")
    if not git:
        return None
    for root in Path(git).resolve().parents[:3]:
        candidate = root / "bin" / "bash.exe"
        if candidate.is_file():
            return str(candidate)
    return None


BASH = find_bash()


@unittest.skipUnless(BASH and shutil.which("git"), "needs bash and git")
class CodeChangedTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="hp-ci-test-")
        self.addCleanup(temp.cleanup)
        self.repo = Path(temp.name) / "repo"
        self.repo.mkdir()
        self.git("init", "-q")
        self.git("remote", "add", "origin", self.repo.resolve().as_uri())
        self.base = self.first = self.commit(["src/Hearthpulse.Core/A.cs", "docs/a.md"])

    def git(self, *args: str) -> str:
        env = dict(os.environ, GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t",
                   GIT_COMMITTER_EMAIL="t@t")
        return subprocess.run(["git", "-c", "core.autocrlf=false", *args], cwd=self.repo, env=env, capture_output=True,
                              text=True, check=True).stdout.strip()

    def commit(self, files: list[str]) -> str:
        for name in files:
            path = self.repo / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(path.read_text() + "x" if path.exists() else "x")
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "change")
        return self.git("rev-parse", "HEAD")

    def outputs(self, files: list[str]) -> dict[str, str]:
        """The script's outputs for one commit of `files` on top of the base."""
        self.git("reset", "-q", "--hard", self.first)
        self.commit(files)
        output = self.repo.parent / "output.txt"
        output.write_text("")
        env = dict(os.environ, GITHUB_EVENT_NAME="pull_request", BASE_SHA=self.base, GITHUB_OUTPUT=str(output))
        script = SCRIPT.read_text(encoding="utf-8").replace("\r\n", "\n")
        result = subprocess.run([BASH, "-c", script], cwd=self.repo, env=env, capture_output=True, text=True, timeout=120)
        self.assertEqual(0, result.returncode, result.stderr)
        return dict(line.split("=", 1) for line in output.read_text().split())

    def test_documentation_and_agent_material_skip_the_net_jobs_and_the_visual_baselines(self):
        changed = ["docs/b.md", "README.md", ".claude/skills/x/SKILL.md", ".claude/skills/x/scripts/x.py",
                   ".agents/skills/x/SKILL.md", "tools/skill_checks/test_x.py", "twitch-extension/src/a.js"]
        self.assertEqual({"run": "false", "visual": "false"}, self.outputs(changed))

    def test_tests_tools_and_server_skip_only_the_visual_baselines(self):
        for changed in (["tests/Hearthpulse.Tests/ATests.cs"], ["tests/Hearthpulse.Presentation.Tests/B.cs"],
                        ["tools/dev/test_shards.py", "server/pool/src/a.js"], ["tools/Hearthpulse.Bench/A.cs", "x.md"]):
            with self.subTest(changed=changed):
                self.assertEqual({"run": "true", "visual": "false"}, self.outputs(changed))

    def test_what_the_baselines_render_runs_everything(self):
        for changed in (["src/Hearthpulse.Core/A.cs"], ["tests/visual/baselines/wpf/a.webp"], ["tools/visual/visual_check.py"],
                        [".github/workflows/ci.yml"], ["Directory.Build.props"], ["docs/c.md", "src/Hearthpulse.App/B.xaml"]):
            with self.subTest(changed=changed):
                self.assertEqual({"run": "true", "visual": "true"}, self.outputs(changed))

    def test_a_documentation_push_asks_its_own_workflow_whether_the_commit_before_passed(self):
        self.git("reset", "-q", "--hard", self.first)
        self.commit(["docs/b.md"])
        fake = self.repo.parent / "bin"
        fake.mkdir()
        asked = self.repo.parent / "asked.txt"
        (fake / "gh").write_text(f'#!/bin/bash\necho "$*" >> "{asked.as_posix()}"\necho 1\n', newline="\n")
        (fake / "gh").chmod(0o755)
        # The fake gh first on bash's PATH (a POSIX path under Git for Windows' bash).
        posix = subprocess.run([BASH, "-c", 'cygpath -u "$1" 2>/dev/null || echo "$1"', "_", fake.as_posix()],
                               capture_output=True, text=True).stdout.strip()
        script = f'PATH="{posix}:$PATH"\n' + SCRIPT.read_text(encoding="utf-8").replace("\r\n", "\n")
        for ref, workflow in (("o/r/.github/workflows/macos.yml@refs/heads/main", "macos.yml"), ("", "ci.yml")):
            with self.subTest(workflow=workflow):
                output = self.repo.parent / "output.txt"
                output.write_text("")
                asked.write_text("")
                env = dict(os.environ, GITHUB_EVENT_NAME="push", BEFORE=self.first, GITHUB_OUTPUT=str(output),
                           GITHUB_REPOSITORY="o/r", GITHUB_WORKFLOW_REF=ref)
                result = subprocess.run([BASH, "-c", script], cwd=self.repo, env=env, capture_output=True, text=True,
                                        timeout=120)
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertIn(f"repos/o/r/actions/workflows/{workflow}/runs?head_sha={self.first}", asked.read_text())
                self.assertIn("run=false", output.read_text())

    def test_an_unknown_base_runs_everything(self):
        self.base = "0" * 40
        self.assertEqual({"run": "true", "visual": "true"}, self.outputs(["docs/b.md"]))


if __name__ == "__main__":
    unittest.main()

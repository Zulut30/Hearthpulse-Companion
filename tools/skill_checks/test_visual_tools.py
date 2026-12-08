"""Behavior checks for the visual-check skill, without starting .NET, a UI or a network request.

Run from the repository root: python -B -I -m unittest discover -s tools/skill_checks -v
Requires Pillow, the dependency used by png_diff.py itself.
"""
import contextlib
import importlib.util
import os
import tempfile
import unittest
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / ".claude/skills/hearthpulse-visual-check/scripts"


def load(name):
    spec = importlib.util.spec_from_file_location(name, SCRIPTS / f"{name}.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


png_diff = load("png_diff")
render = load("render")


def fake_slot(log):
    """local_check_gate.held, logged: the render's steps must run between "held" and "released"."""
    @contextlib.contextmanager
    def held(command="", timeout=0, workers=None):
        log.append("held")
        try:
            yield SimpleNamespace(slot=0, workers=2, extend=lambda seconds: None)
        finally:
            log.append("released")
    return held


class VisualToolsTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="hp-skill-test-")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def compare(self, before, after):
        before.save(self.root / "before.png")
        after.save(self.root / "after.png")
        return png_diff.compare(self.root / "before.png", self.root / "after.png", self.root / "diff")

    def test_every_rgb_channel_detects_a_large_change(self):
        for channel in range(3):
            with self.subTest(channel=channel):
                changed = [0, 0, 0]
                changed[channel] = 200
                self.assertEqual("changed 100.0%", self.compare(
                    Image.new("RGB", (10, 10), (0, 0, 0)), Image.new("RGB", (10, 10), tuple(changed))))

    def test_alpha_changes_are_detected_and_the_preview_sheet_is_written(self):
        self.assertEqual("changed 100.0%", self.compare(
            Image.new("RGBA", (10, 10), (0, 0, 0, 255)), Image.new("RGBA", (10, 10), (0, 0, 0, 0))))
        with Image.open(self.root / "diff/before.png") as sheet:
            self.assertEqual((50, 10), sheet.size)
            self.assertNotEqual(sheet.getpixel((0, 0)), sheet.getpixel((20, 0)))

    def test_noise_at_the_threshold_is_ignored_but_the_next_value_is_detected(self):
        before = Image.new("RGB", (2, 1), (0, 0, 0))
        after = Image.new("RGB", (2, 1), (24, 24, 24))
        self.assertEqual("same", self.compare(before, after))
        after.putpixel((0, 0), (0, 0, 25))
        self.assertEqual("changed 50.0%", self.compare(before, after))

    def test_a_size_change_is_reported_even_when_the_pixels_are_transparent(self):
        result = self.compare(Image.new("RGBA", (1, 1)), Image.new("RGBA", (2, 1)))
        self.assertIn("size 1x1 -> 2x1", result)
        self.assertTrue((self.root / "diff/before.png").is_file())

    def run_render(self, scenes, code=0, fail_build=False, options=()):
        self.gate_log = []
        self.envs = []
        self.commands = []

        def run(command, timeout, holder=None, **kwargs):
            self.gate_log.append(command[1])
            self.commands.append(command)
            if command[1] == "build":
                return 1 if fail_build else 0
            staging = Path(command[-1])
            self.assertEqual([], list(staging.iterdir()))
            self.envs.append(kwargs["env"])
            for name in scenes:
                Image.new("RGB", (2, 2), (20, 30, 40)).save(staging / name)
            return code

        with patch.object(render.sys, "argv", ["render.py", str(self.root / "out"), "ava", *options]), \
                patch.dict(os.environ, HEARTHPULSE_SCRATCH=str(self.root / "scratch")), \
                patch.object(render, "ensure_copy"), patch.object(render.local_gate, "run", side_effect=run), \
                patch.object(render.local_gate, "held", fake_slot(self.gate_log)), redirect_stdout(StringIO()):
            return render.main()

    def test_the_render_builds_and_runs_inside_a_check_slot(self):
        self.assertEqual(0, self.run_render(render.REQUIRED_SCENES))
        self.assertEqual(["held", "build", "run", "released"], self.gate_log)

    def test_the_build_output_data_copy_and_staging_live_in_the_scratch_folder(self):
        self.assertEqual(0, self.run_render(render.REQUIRED_SCENES))
        scratch = (self.root / "scratch").resolve()
        build, launch = self.commands
        artifacts = Path(build[build.index("--artifacts-path") + 1])
        staging = Path(launch[-1])
        data = Path(self.envs[0]["HEARTHPULSE_DATA"])
        self.assertEqual((scratch,) * 3, (artifacts.parent, data.parent, staging.parent))
        self.assertEqual(("hpa-", "hpd-", "hp-render-"), (artifacts.name[:4], data.name[:4], staging.name[:10]))
        self.assertFalse(staging.exists())

    def test_a_failed_or_timed_out_render_fails_and_releases_the_slot(self):
        for code in (1, render.local_gate.TIMED_OUT):
            with self.subTest(code=code):
                self.assertEqual(1, self.run_render(render.REQUIRED_SCENES, code=code))
                self.assertEqual(["held", "build", "run", "released"], self.gate_log)

    def test_a_failed_build_is_not_rendered_and_releases_the_slot(self):
        self.assertEqual(1, self.run_render(render.REQUIRED_SCENES, fail_build=True))
        self.assertEqual(["held", "build", "released"], self.gate_log)

    def test_render_groups_pages_width_and_theme_reach_the_app_and_one_frame_is_enough(self):
        options = ("--only", "brawl,history", "--pages", "Overview", "--width", "1040", "--theme", "Frost")
        self.assertEqual(0, self.run_render(["main-brawl.png"], options=options))
        env = self.envs[0]
        self.assertEqual(("brawl,history", "Overview", "1040", "Frost"), (env["HEARTHPULSE_RENDER_ONLY"],
                         env["HEARTHPULSE_RENDER_PAGES"], env["HEARTHPULSE_RENDER_WIDTH"], env["HEARTHPULSE_THEME"]))
        self.assertEqual(1, self.run_render([], options=("--only", "brawl")))
        with redirect_stdout(StringIO()):
            self.assertIsNone(render.parse(["out", "ava", "--only"]))
            self.assertIsNone(render.parse(["out", "--colour", "red"]))

    def test_base_frames_are_cached_per_commit_options_and_data_copy(self):
        data = self.root / "data"
        data.mkdir()
        (data / "settings.json").write_text("{}")
        key = render.base_key("a" * 40, "both", data, {"--only": "brawl", "--base": "main"})
        self.assertEqual(key, render.base_key("a" * 40, "both", data, {"--base": "main", "--only": "brawl"}))
        self.assertTrue(key.startswith("aaaaaaaaaaaa/both-"))
        self.assertNotEqual(key, render.base_key("a" * 40, "both", data, {"--only": "home"}))
        self.assertNotEqual(key, render.base_key("b" * 40, "both", data, {"--only": "brawl"}))
        os.utime(data / "settings.json", ns=(1, 1))
        self.assertNotEqual(key, render.base_key("a" * 40, "both", data, {"--only": "brawl"}))

    def test_a_cached_base_render_is_copied_without_building(self):
        cache = self.root / "cache"
        (cache / "ava").mkdir(parents=True)
        Image.new("RGB", (2, 2)).save(cache / "ava" / "main-brawl.png")
        (cache / "done").write_text("sha")
        with patch.object(render, "render") as build, redirect_stdout(StringIO()):
            self.assertEqual(0, render.base_frames("a" * 40, cache, self.root / "out", "ava", self.root, {}, 60, None))
        build.assert_not_called()
        self.assertTrue((self.root / "out/ava/main-brawl.png").is_file())

    def test_success_requires_current_mandatory_scenes_but_not_optional_log_scenes(self):
        self.assertEqual(0, self.run_render(render.REQUIRED_SCENES))
        self.assertEqual(render.REQUIRED_SCENES, {p.name for p in (self.root / "out/ava").glob("*.png")})

    def test_exit_zero_without_scenes_fails_and_old_scenes_cannot_mask_it(self):
        target = self.root / "out/ava"
        target.mkdir(parents=True)
        for name in render.REQUIRED_SCENES:
            Image.new("RGB", (2, 2)).save(target / name)
        self.assertEqual(1, self.run_render([]))
        self.assertEqual([], list(target.glob("*.png")))

    def test_missing_mandatory_scene_fails_but_preserves_partial_output_for_review(self):
        scenes = render.REQUIRED_SCENES - {"overlay-layout.png"}
        self.assertEqual(1, self.run_render(scenes))
        self.assertEqual(scenes, {p.name for p in (self.root / "out/ava").glob("*.png")})

    def test_nonzero_process_exit_fails_even_with_every_required_scene(self):
        self.assertEqual(1, self.run_render(render.REQUIRED_SCENES, code=1))

    def test_an_empty_file_is_not_a_rendered_scene(self):
        for name in render.REQUIRED_SCENES:
            (self.root / name).write_bytes(b"image")
        (self.root / "overlay-layout.png").write_bytes(b"")
        self.assertEqual(["overlay-layout.png"], render.missing_scenes(self.root))

    def test_publish_does_not_write_outside_the_output_directory(self):
        outside = self.root / "outside"
        outside.mkdir()
        original = outside / "old.png"
        original.write_bytes(b"keep")
        with self.assertRaises(ValueError):
            render.publish_scenes(self.root, outside, self.root / "out")
        self.assertEqual(b"keep", original.read_bytes())

    def test_data_copy_excludes_credentials_and_rejects_the_live_directory(self):
        source = self.root / "live"
        source.mkdir()
        (source / "settings.json").write_text("{}")
        (source / "account.dat").write_bytes(b"synthetic credentials")
        with patch.object(render, "real_data_dir", return_value=source), redirect_stdout(StringIO()):
            with self.assertRaises(ValueError):
                render.ensure_copy(source)
            with self.assertRaises(ValueError):
                render.ensure_copy(source / "subfolder")
            render.ensure_copy(self.root / "scratch")
        self.assertTrue((self.root / "scratch/settings.json").is_file())
        self.assertFalse((self.root / "scratch/account.dat").exists())

    def test_data_copy_carries_what_was_read_from_the_client(self):
        source = self.root / "live"
        source.mkdir()
        (source / "settings.json").write_text("{}")
        for name in ("collection.json", "cosmetics.json", "achievements.json"):
            (source / name).write_text('{"version":1}')
        with patch.object(render, "real_data_dir", return_value=source), redirect_stdout(StringIO()):
            render.ensure_copy(self.root / "scratch")
        for name in ("collection.json", "cosmetics.json", "achievements.json"):
            self.assertEqual('{"version":1}', (self.root / "scratch" / name).read_text(), name)


if __name__ == "__main__":
    unittest.main()

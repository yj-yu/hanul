"""Exercise the real export smoke script with a stand-in for the packaged client."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

SCRIPT = Path(__file__).with_name("smoke-linux.sh").resolve()


class LinuxSmokeTests(unittest.TestCase):
    def run_smoke(self, *, status=0, screenshot=True, message="booted", stale=False):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            build = root / "build"
            linux = build / "linux"
            linux.mkdir(parents=True)
            (linux / "Hanul.x86_64").touch()
            if stale:
                (build / "smoke.png").write_text("old screenshot")
            # No Godot or display server needed; real timeout, tee and grep still run.
            stub = root / "xvfb-run"
            stub.write_text('#!/bin/bash\nif [ "$SCREENSHOT" = 1 ]; then echo frame > ../smoke.png; fi\necho "$MESSAGE"\nexit "$STATUS"\n')
            stub.chmod(0o755)
            result = subprocess.run(["bash", str(SCRIPT)], cwd=root, capture_output=True, text=True,
                                    env={**os.environ, "PATH": f"{root}{os.pathsep}{os.environ['PATH']}",
                                         "SCREENSHOT": str(int(screenshot)), "MESSAGE": message,
                                         "STATUS": str(status)})
            self.assertIn(message, (build / "smoke.log").read_text())
            return result.returncode

    def test_clean_boot(self):
        self.assertEqual(0, self.run_smoke())

    def test_crash_after_screenshot(self):
        self.assertEqual(42, self.run_smoke(status=42))

    def test_timeout_after_screenshot(self):
        self.assertEqual(124, self.run_smoke(status=124))

    def test_missing_asset(self):
        self.assertNotEqual(0, self.run_smoke(message="Missing music"))

    def test_missing_screenshot(self):
        self.assertNotEqual(0, self.run_smoke(screenshot=False))

    def test_stale_screenshot_is_not_success(self):
        self.assertNotEqual(0, self.run_smoke(screenshot=False, stale=True))


if __name__ == "__main__":
    unittest.main()

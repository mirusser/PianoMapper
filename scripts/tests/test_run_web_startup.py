import os
from pathlib import Path
import subprocess
import tempfile
import unittest


RUN_WEB = Path(__file__).resolve().parents[1] / "run-web.sh"
FAKE_COMMAND = """#!/usr/bin/env python3
import os
from pathlib import Path
import sys
import time

state = Path(os.environ["TEST_STATE"])
command = Path(sys.argv[0]).name
args = sys.argv[1:]
with (state / "calls").open("a") as calls:
    calls.write(command + " " + " ".join(args) + "\\n")

def wait_for(name):
    deadline = time.monotonic() + 3
    while not (state / name).exists():
        if time.monotonic() >= deadline:
            sys.exit(90)
        time.sleep(0.01)

if command == "docker" and args[:2] == ["compose", "up"]:
    (state / "postgres-started").touch()
    if os.environ.get("TEST_DOCKER_FAIL"):
        sys.exit(1)
    if os.environ.get("TEST_REQUIRE_READY"):
        wait_for("build-started")
    (state / "postgres-ready").touch()
elif command == "dotnet" and args[0] == "build":
    (state / "build-started").touch()
    wait_for("postgres-started")
    if os.environ.get("TEST_BUILD_FAIL"):
        sys.exit(1)
    (state / "build-ready").touch()
elif command == "dotnet" and args[0] == "run":
    if os.environ.get("TEST_REQUIRE_READY") and not all(
        (state / name).exists() for name in ("postgres-ready", "build-ready")
    ):
        sys.exit(91)
"""


class RunWebStartupTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.state = Path(self.temporary.name)
        for name in ("docker", "dotnet"):
            command = self.state / name
            command.write_text(FAKE_COMMAND)
            command.chmod(0o755)
        self.environment = os.environ.copy()
        self.environment.update({
            "PATH": f"{self.state}:{os.environ['PATH']}",
            "TEST_STATE": str(self.state),
            "TEST_REQUIRE_READY": "1",
            "XDG_CONFIG_HOME": str(self.state),
            "AiScoreReview__Enabled": "false",
            "Omr__AudiverisExecutable": "/bin/true",
        })
        self.environment.pop("ConnectionStrings__PianoMapper", None)

    def run_script(self, *args):
        return subprocess.run(
            [str(RUN_WEB), *args], env=self.environment, capture_output=True,
            text=True, timeout=10,
        )

    def calls(self):
        path = self.state / "calls"
        return path.read_text().splitlines() if path.exists() else []

    def test_build_and_postgres_overlap_and_both_finish_before_run(self):
        result = self.run_script()
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("dotnet run --project PianoMapper.Server/PianoMapper.Server.csproj --no-build", self.calls())

    def test_postgres_failure_does_not_run_app(self):
        self.environment["TEST_DOCKER_FAIL"] = "1"
        result = self.run_script()
        self.assertNotEqual(0, result.returncode)
        self.assertFalse(any(call.startswith("dotnet run") for call in self.calls()))

    def test_build_failure_does_not_run_app(self):
        self.environment["TEST_BUILD_FAIL"] = "1"
        result = self.run_script()
        self.assertNotEqual(0, result.returncode)
        self.assertFalse(any(call.startswith("dotnet run") for call in self.calls()))

    def test_custom_connection_and_arguments_keep_dotnet_run_behavior(self):
        self.environment["ConnectionStrings__PianoMapper"] = "custom connection"
        self.environment.pop("TEST_REQUIRE_READY")
        result = self.run_script("--no-build", "--", "--example")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(
            ["dotnet run --project PianoMapper.Server/PianoMapper.Server.csproj --no-build -- --example"],
            self.calls(),
        )

    def test_arguments_with_docker_are_forwarded_to_dotnet_run(self):
        self.environment.pop("TEST_REQUIRE_READY")
        result = self.run_script("--no-build", "--", "--example")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn(
            "dotnet run --project PianoMapper.Server/PianoMapper.Server.csproj --no-build -- --example",
            self.calls(),
        )
        self.assertFalse(any(call.startswith("dotnet build") for call in self.calls()))


if __name__ == "__main__":
    unittest.main()

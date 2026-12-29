import os
from pathlib import Path
import shutil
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
elif command == "curl":
    if os.environ.get("TEST_CURL_FAIL"):
        sys.exit(22)
    Path(args[args.index("--output") + 1]).write_text("downloaded")
elif command == "dotnet" and args[0] == "run":
    (state / "tessdata-prefix").write_text(os.environ.get("TESSDATA_PREFIX", ""))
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
        # The script installs tools next to itself, so a copy keeps the tests out of the repository's .tools.
        self.script = self.state / "repo" / "scripts" / RUN_WEB.name
        self.script.parent.mkdir(parents=True)
        shutil.copy(RUN_WEB, self.script)
        self.tools = self.state / "repo" / ".tools"
        for name in ("docker", "dotnet", "curl"):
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
            "Omr__PdfRendererClassPath": "/test/pdfbox.jar",
        })
        self.environment.pop("ConnectionStrings__PianoMapper", None)
        self.environment.pop("TESSDATA_PREFIX", None)

    def run_script(self, *args):
        return subprocess.run(
            [str(self.script), *args], env=self.environment, capture_output=True,
            text=True, timeout=10,
        )

    def calls(self):
        path = self.state / "calls"
        return path.read_text().splitlines() if path.exists() else []

    def downloads(self):
        return [call for call in self.calls() if call.startswith("curl")]

    def tessdata_prefix(self):
        return (self.state / "tessdata-prefix").read_text()

    def test_build_and_postgres_overlap_and_both_finish_before_run(self):
        result = self.run_script()
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("dotnet run --project Pianoer.Server/Pianoer.Server.csproj --no-build", self.calls())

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
            [
                "dotnet dev-certs https --quiet",
                "dotnet run --project Pianoer.Server/Pianoer.Server.csproj --no-build -- --example",
            ],
            [call for call in self.calls() if not call.startswith("curl")],
        )

    def test_arguments_with_docker_are_forwarded_to_dotnet_run(self):
        self.environment.pop("TEST_REQUIRE_READY")
        result = self.run_script("--no-build", "--", "--example")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn(
            "dotnet run --project Pianoer.Server/Pianoer.Server.csproj --no-build -- --example",
            self.calls(),
        )
        self.assertFalse(any(call.startswith("dotnet build") for call in self.calls()))

    def test_https_certificate_is_ensured_before_run(self):
        result = self.run_script()
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(
            [
                "dotnet dev-certs https --quiet",
                "dotnet run --project Pianoer.Server/Pianoer.Server.csproj --no-build",
            ],
            self.calls()[-2:],
        )

    def test_text_data_is_downloaded_once_and_passed_to_the_app(self):
        checksum = self.state / "sha256sum"
        checksum.write_text("#!/bin/sh\nexit 0\n")
        checksum.chmod(0o755)
        for _ in range(2):
            result = self.run_script()
            self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(1, len(self.downloads()))
        self.assertEqual("downloaded", (Path(self.tessdata_prefix()) / "eng.traineddata").read_text())

    def test_text_data_with_wrong_checksum_is_not_kept_and_app_still_runs(self):
        result = self.run_script()
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual("", self.tessdata_prefix())
        self.assertEqual([], [path for path in self.tools.rglob("*") if path.is_file()])

    def test_failed_text_data_download_does_not_stop_the_app(self):
        self.environment["TEST_CURL_FAIL"] = "1"
        result = self.run_script()
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual("", self.tessdata_prefix())
        self.assertIn("without reading printed words", result.stderr)

    def test_existing_tessdata_prefix_is_kept_without_a_download(self):
        self.environment["TESSDATA_PREFIX"] = "/my/tessdata"
        result = self.run_script()
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual("/my/tessdata", self.tessdata_prefix())
        self.assertEqual([], self.downloads())


if __name__ == "__main__":
    unittest.main()

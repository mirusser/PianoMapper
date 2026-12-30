from fnmatch import fnmatch
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest


REPOSITORY = Path(__file__).resolve().parents[2]
TEMPLATE = REPOSITORY / "deploy" / "aws" / "site.yaml"
SERVER_IMAGE = REPOSITORY / "deploy" / "aws" / "server" / "Dockerfile"
SERVER_SETUP = REPOSITORY / "deploy" / "home" / "setup-vm.sh"
SITE = "https://d111111abcdef8.cloudfront.net"
BUCKET = "pianomapper-sitebucket-example"
FAKE_AWS = """#!/usr/bin/env python3
import json
import os
from pathlib import Path
import shutil
import sys

state = Path(os.environ["TEST_STATE"])
args = sys.argv[1:]
with (state / "calls").open("a") as calls:
    calls.write(json.dumps(args) + "\\n")

command = " ".join(args[:2])
if command == "sts get-caller-identity":
    print("111122223333")
elif command == "cloudformation describe-stacks":
    query = args[args.index("--query") + 1]
    if "StackStatus" in query:
        status = os.environ.get("TEST_STACK_STATUS")
        if not status:
            print("Stack with id pianomapper does not exist", file=sys.stderr)
            sys.exit(254)
        print(status)
    elif "BucketName" in query:
        print("None" if os.environ.get("TEST_NO_BUCKET") else "BUCKET")
    elif "SiteUrl" in query:
        print("SITE")
elif command == "s3api head-bucket":
    sys.exit(254 if os.environ.get("TEST_BUCKET_GONE") else 0)
elif command == "cloudformation describe-stack-resource":
    sys.exit(0 if os.environ.get("TEST_STACK_OWNS_PROVIDER") else 254)
elif command == "iam get-open-id-connect-provider":
    sys.exit(0 if os.environ.get("TEST_PROVIDER_EXISTS") else 254)
elif command in ("s3 cp", "s3 sync"):
    # Keeps what each upload would send: the script removes its own copy of the site afterwards.
    number = len(list(state.glob("sent-[0-9]*")))
    shutil.copytree(args[2], state / f"sent-{number}")
"""
for name in ("BUCKET", "SITE"):
    FAKE_AWS = FAKE_AWS.replace(f'"{name}"', f'"{globals()[name]}"')


REVALIDATED = "no-cache"
PERMANENT = "public, max-age=31536000, immutable"


class DeployAwsTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.state = Path(self.temporary.name)
        self.repository = self.state / "repo"
        self.script = self.repository / "scripts" / "deploy-aws.sh"
        self.script.parent.mkdir(parents=True)
        shutil.copy(REPOSITORY / "scripts" / "deploy-aws.sh", self.script)
        programs = self.state / "bin"
        programs.mkdir()
        (programs / "aws").write_text(FAKE_AWS)
        (programs / "aws").chmod(0o755)
        self.environment = {
            "PATH": f"{programs}:{os.environ['PATH']}",
            "TEST_STATE": str(self.state),
            "TMPDIR": str(self.state),
            "SERVER_DOMAIN": "pianomapper.example.ts.net",
            "PROXY_SECRET": "0123456789abcdef" * 4,
        }

    def run_script(self, *args, answer=""):
        return subprocess.run(
            [str(self.script), *args], env=self.environment, input=answer, capture_output=True, text=True, timeout=20,
        )

    def calls(self, command):
        path = self.state / "calls"
        calls = [json.loads(line) for line in path.read_text().splitlines()] if path.exists() else []
        return [call for call in calls if call[:len(command.split())] == command.split()]

    def publish(self, files):
        site = self.repository / "Pianoer.Server/bin/Release/net11.0/publish-aot/wwwroot"
        for name, content in {"index.html": "page", "audio/salamander/a0.mp3": "sample", **files}.items():
            path = site / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content)

    def uploads(self):
        """What the bucket would hold: per key, the content and the headers of its last upload."""
        uploads = {}
        for number, call in enumerate(call for call in self.calls("s3 cp") if "--recursive" in call):
            directory = self.state / f"sent-{number}"
            options = {flag: call[call.index(flag) + 1] for flag in call if flag.startswith("--c")}
            filters = [(flag, call[index + 1]) for index, flag in enumerate(call) if flag in ("--include", "--exclude")]
            for path in directory.rglob("*"):
                key = str(path.relative_to(directory))
                included = True
                for flag, pattern in filters:
                    if fnmatch(key, pattern):
                        included = flag == "--include"
                if path.is_file() and included:
                    uploads[key] = {
                        "content": path.read_text(),
                        "cache": options.get("--cache-control"),
                        "encoding": options.get("--content-encoding"),
                        "type": options.get("--content-type"),
                    }
        return uploads

    def parameters(self):
        [deploy] = self.calls("cloudformation deploy")
        return deploy[deploy.index("--parameter-overrides") + 1:]

    def test_setup_creates_the_free_plan_stack_in_us_east_1(self):
        result = self.run_script("setup", answer="yes\n")

        self.assertEqual(0, result.returncode, result.stderr)
        [deploy] = self.calls("cloudformation deploy")
        self.assertEqual("us-east-1", deploy[deploy.index("--region") + 1])
        self.assertEqual("pianomapper", deploy[deploy.index("--stack-name") + 1])
        self.assertIn("CreateGitHubOidcProvider=true", self.parameters())

    def test_first_setup_connects_the_server_at_home(self):
        self.run_script("setup", answer="yes\n")

        self.assertIn("ServerDomainName=pianomapper.example.ts.net", self.parameters())
        self.assertIn("ProxySecret=" + "0123456789abcdef" * 4, self.parameters())

    def test_first_setup_without_the_server_s_address_or_secret_changes_nothing(self):
        for missing in ("SERVER_DOMAIN", "PROXY_SECRET"):
            for status in (None, "ROLLBACK_COMPLETE"):
                with self.subTest(missing=missing, status=status):
                    environment = dict(self.environment)
                    self.environment[missing] = ""
                    if status:
                        self.environment["TEST_STACK_STATUS"] = status

                    result = self.run_script("setup", answer="yes\n")

                    self.assertNotEqual(0, result.returncode)
                    self.assertIn("deploy/home/README.md", result.stderr)
                    self.assertEqual([], self.calls("cloudformation deploy") + self.calls("cloudformation delete-stack"))
                    self.environment = environment

    def test_setup_passes_only_the_settings_that_are_set(self):
        for name in ("SERVER_DOMAIN", "PROXY_SECRET"):
            del self.environment[name]
        self.environment.update({"TEST_STACK_STATUS": "UPDATE_COMPLETE", "PRICING_PLAN": "pay-as-you-go", "DOMAIN_NAME": ""})

        self.run_script("setup", answer="yes\n")

        self.assertIn("PricingPlan=pay-as-you-go", self.parameters())
        self.assertIn("DomainName=", self.parameters())
        self.assertFalse([value for value in self.parameters()
                          if value.startswith(("HostedZoneId", "AlertEmail", "ServerDomainName", "ProxySecret"))])

    def test_setup_without_a_yes_changes_nothing(self):
        for answer in ("", "\n", "no\n"):
            with self.subTest(answer=answer):
                result = self.run_script("setup", answer=answer)

                self.assertNotEqual(0, result.returncode)
                self.assertIn("111122223333", result.stdout)
                self.assertEqual([], self.calls("cloudformation"))

    def test_setup_uses_a_github_identity_provider_that_something_else_created(self):
        self.environment["TEST_PROVIDER_EXISTS"] = "1"

        self.run_script("setup", answer="yes\n")

        self.assertIn("CreateGitHubOidcProvider=false", self.parameters())

    def test_setup_again_keeps_its_own_github_identity_provider(self):
        self.environment.update({"TEST_PROVIDER_EXISTS": "1", "TEST_STACK_OWNS_PROVIDER": "1"})

        self.run_script("setup", answer="yes\n")

        self.assertIn("CreateGitHubOidcProvider=true", self.parameters())

    def test_setup_after_a_failed_one_starts_over(self):
        self.environment["TEST_STACK_STATUS"] = "ROLLBACK_COMPLETE"

        self.run_script("setup", answer="yes\n")

        self.assertEqual(1, len(self.calls("cloudformation delete-stack")))
        self.assertEqual(1, len(self.calls("cloudformation wait stack-delete-complete")))
        self.assertEqual(1, len(self.calls("cloudformation deploy")))

    def test_setup_of_a_running_site_never_deletes_it(self):
        self.environment["TEST_STACK_STATUS"] = "UPDATE_COMPLETE"

        self.run_script("setup", answer="yes\n")

        self.assertEqual([], self.calls("cloudformation delete-stack"))

    def test_upload_sends_the_published_brotli_copy_of_fingerprinted_framework_files(self):
        self.publish({
            "_framework/dotnet.native.8zm5sspjd0.wasm": "large",
            "_framework/dotnet.native.8zm5sspjd0.wasm.br": "small",
            "_framework/dotnet.native.8zm5sspjd0.wasm.gz": "medium",
            "_framework/dotnet.runtime.er77secmon.js": "script",
            "_framework/dotnet.runtime.er77secmon.js.br": "script-br",
            "_framework/icudt_EFIGS.xyuimhy3ww.dat": "data",
            "_framework/icudt_EFIGS.xyuimhy3ww.dat.br": "data-br",
        })

        result = self.run_script("upload")

        self.assertEqual(0, result.returncode, result.stderr)
        uploads = self.uploads()
        self.assertEqual(
            {"content": "small", "cache": PERMANENT, "encoding": "br", "type": "application/wasm"},
            uploads["_framework/dotnet.native.8zm5sspjd0.wasm"])
        self.assertEqual(
            {"content": "script-br", "cache": PERMANENT, "encoding": "br", "type": "text/javascript"},
            uploads["_framework/dotnet.runtime.er77secmon.js"])
        self.assertEqual(
            {"content": "data-br", "cache": PERMANENT, "encoding": "br", "type": "application/octet-stream"},
            uploads["_framework/icudt_EFIGS.xyuimhy3ww.dat"])
        self.assertFalse([key for key in uploads if key.endswith((".br", ".gz"))])

    def test_upload_makes_browsers_ask_for_every_other_file_again(self):
        self.publish({
            "index.html.br": "page-br",
            "manifest.webmanifest": "manifest",
            "service-worker.js": "worker",
            "js/audio-clock.js": "clock",
            "audio/piano/salamander-attribution.txt": "attribution",
            "audio/salamander/ATTRIBUTION.txt": "other attribution",
            "fonts/pianoer-title.woff2": "font",
            "_framework/blazor.webassembly.js": "loader",
            "_framework/blazor.webassembly.js.br": "loader-br",
        })

        self.run_script("upload")

        uploads = self.uploads()
        self.assertEqual(PERMANENT, uploads["audio/salamander/a0.mp3"]["cache"])
        for key, content in (
            ("index.html", "page"), ("manifest.webmanifest", "manifest"), ("service-worker.js", "worker"),
            ("js/audio-clock.js", "clock"), ("fonts/pianoer-title.woff2", "font"), ("_framework/blazor.webassembly.js", "loader"),
            ("audio/piano/salamander-attribution.txt", "attribution"), ("audio/salamander/ATTRIBUTION.txt", "other attribution"),
        ):
            with self.subTest(key=key):
                self.assertEqual(content, uploads[key]["content"])
                self.assertEqual(REVALIDATED, uploads[key]["cache"])
                self.assertIsNone(uploads[key]["encoding"])
        self.assertEqual("application/manifest+json", uploads["manifest.webmanifest"]["type"])
        self.assertEqual("font/woff2", uploads["fonts/pianoer-title.woff2"]["type"])
        self.assertFalse([key for key in uploads if key.endswith((".br", ".gz"))])

    def test_upload_deletes_files_of_earlier_versions_last(self):
        self.publish({
            "_framework/dotnet.native.8zm5sspjd0.wasm": "large",
            "_framework/dotnet.native.8zm5sspjd0.wasm.br": "small",
        })

        self.run_script("upload")

        [sync] = self.calls("s3 sync")
        self.assertEqual(sync, self.calls("s3")[-1])
        self.assertIn("--delete", sync)
        self.assertIn("--size-only", sync)
        [kept] = sorted(self.state.glob("sent-[0-9]*"))[-1:]
        self.assertEqual(
            {key: upload["content"] for key, upload in self.uploads().items()},
            {str(path.relative_to(kept)): path.read_text() for path in kept.rglob("*") if path.is_file()})

    def test_upload_without_a_build_changes_nothing(self):
        result = self.run_script("upload")

        self.assertNotEqual(0, result.returncode)
        self.assertIn("make publish-release", result.stderr)
        self.assertEqual([], self.calls("s3"))

    def test_remove_empties_the_bucket_before_deleting_the_stack(self):
        result = self.run_script("remove", answer="yes\n")

        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(
            ["s3 rm", "cloudformation delete-stack", "cloudformation wait"],
            [" ".join(call[:2]) for call in self.calls("") if call[1] in ("rm", "delete-stack", "wait")])
        [emptied] = self.calls("s3 rm")
        self.assertEqual(f"s3://{BUCKET}", emptied[2])

    def test_remove_again_finishes_what_the_first_one_left(self):
        self.environment["TEST_BUCKET_GONE"] = "1"

        result = self.run_script("remove", answer="yes\n")

        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual([], self.calls("s3"))
        self.assertEqual(1, len(self.calls("cloudformation delete-stack")))

    def test_remove_after_a_failed_setup_deletes_only_the_stack(self):
        self.environment["TEST_NO_BUCKET"] = "1"

        self.run_script("remove", answer="yes\n")

        self.assertEqual([], self.calls("s3"))
        self.assertEqual(1, len(self.calls("cloudformation delete-stack")))

    def test_remove_without_a_yes_changes_nothing(self):
        result = self.run_script("remove", answer="no\n")

        self.assertNotEqual(0, result.returncode)
        self.assertEqual([], self.calls("s3"))
        self.assertEqual([], self.calls("cloudformation"))

    def test_server_image_has_the_recognition_tools_of_make(self):
        pins = re.compile(r'^(?:readonly|ARG) ((?:audiveris|pdfbox|jbig2|tessdata)_(?:version|sha256|sha512)=".*")$', re.MULTILINE)
        local = pins.findall((REPOSITORY / "scripts" / "run-web.sh").read_text())

        self.assertEqual(8, len(local))
        self.assertCountEqual(local, pins.findall(SERVER_IMAGE.read_text()))

    # A wrong name here would go unnoticed: the server would take every visitor for the same one, or refuse them all.
    def test_template_speaks_the_import_line_s_language(self):
        template = TEMPLATE.read_text()
        contract = (REPOSITORY / "Pianoer.Core" / "Scores" / "ScoreImageApi.cs").read_text()
        headers = dict(re.findall(r'const string (VisitorAddressHeader|ProxySecretHeader) = "(.*)";', contract))
        self.assertIn(f'headers["{headers["VisitorAddressHeader"].lower()}"] = {{ value: event.viewer.ip }};', template)
        self.assertRegex(
            template, rf"HeaderName: {headers['ProxySecretHeader']}\n\s+HeaderValue: !Ref ProxySecret\n")

        options = (REPOSITORY / "Pianoer.Server" / "Omr" / "ScoreImportOptions.cs").read_text()
        [section] = re.findall(r'SectionName = "(.*)"', options)
        [parameters] = re.findall(r"record ScoreImportOptions\(([^)]*)\)", options)
        settings = {
            f"{section}__{name}{'Seconds' if kind == 'TimeSpan' else ''}"
            for kind, name in (parameter.split() for parameter in parameters.split(","))}
        self.assertIn(f"target={section}__ProxySecret\n", SERVER_SETUP.read_text())
        self.assertLessEqual({f"{section}__ProxySecret", *re.findall(rf"\b({section}__\w+)=", SERVER_IMAGE.read_text())}, settings)

    # Every server that visitors share needs them.
    def test_image_limits_what_one_import_may_use(self):
        dockerfile = SERVER_IMAGE.read_text()
        program = (REPOSITORY / "Pianoer.Server" / "Program.cs").read_text()
        for name in re.findall(r"\bOmr__(\w+)=", dockerfile):
            with self.subTest(name=name):
                self.assertIn(f'"Omr:{name}"', program)

        settings = dict(re.findall(r"\b(\w+)=(\d+)\b", dockerfile))
        self.assertIn("Omr__MemoryLimitMegabytes", settings)
        time_limit = int(settings["ScoreImports__TimeLimitSeconds"])
        self.assertGreaterEqual(int(settings["Omr__TimeoutSeconds"]), time_limit, "one reading may need all of it")
        self.assertGreaterEqual(int(settings["ASPNETCORE_SHUTDOWNTIMEOUTSECONDS"]), time_limit, "a new version waits for it")

    def test_template_s_firewall_fits_the_free_plan(self):
        firewall = re.search(r"^  WebAcl:\n(.*?)^  \w+:\n", TEMPLATE.read_text(), re.M | re.S)[1]
        rules = re.findall(r"^        - Name: ", firewall, re.M)
        statements = set(re.findall(r"\b(\w+Statement):", firewall))

        self.assertIn(len(rules), range(1, 6))
        # AWS refuses the plan for a rule that looks at the path, and names only the firewall, not the rule.
        self.assertEqual({"RateBasedStatement"}, statements)

    def test_template_has_the_security_policy_of_the_server(self):
        policy = re.compile(r"default-src 'self';[^\"]*")
        program = (REPOSITORY / "Pianoer.Server" / "Program.cs").read_text()
        [server] = policy.findall(re.sub(r'" \+\s+"', "", program))

        self.assertEqual([server], policy.findall(TEMPLATE.read_text()))


if __name__ == "__main__":
    unittest.main()

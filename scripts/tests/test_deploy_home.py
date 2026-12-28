import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import threading
import unittest


REPOSITORY = Path(__file__).resolve().parents[2]
CREATE_VM = REPOSITORY / "deploy" / "home" / "proxmox-vm.sh"
SETUP_VM = REPOSITORY / "deploy" / "home" / "setup-vm.sh"
MEASURE = REPOSITORY / "deploy" / "home" / "measure.sh"
SERVER_IMAGE = REPOSITORY / "deploy" / "aws" / "server" / "Dockerfile"
IMAGE = b"a disk image"
PUBLIC_KEY = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIO6RIZIddIaT1Xyl8m8/kniPHs59CWXbUY0sZWc6Ug1U test"

# Stands in for every command that would look at or change a Proxmox host. deploy/home/README.md says how the script was
# tried on a real one.
FAKE_HOST = """#!/usr/bin/env python3
import json
import os
from pathlib import Path
import sys

state = Path(os.environ["TEST_STATE"])
name, args = Path(sys.argv[0]).name, sys.argv[1:]
with (state / "calls").open("a") as calls:
    calls.write(json.dumps([name, *args]) + "\\n")

command = " ".join([name, *args[:1]])
vm = state / "vm"
if name == "id":
    print(os.environ.get("TEST_USER_ID", "0"))
elif name == "pveversion":
    print("pve-manager/8.2.2/9355359cd7afbae4 (running kernel: 6.8.4-2-pve)")
elif name == "pve-firewall":
    print("Status: disabled/running")
elif name == "free":
    print("               total        used        free      shared  buff/cache   available")
    print("Mem:           24000        4000       19000          20        1000       " + os.environ.get("TEST_FREE", "19500"))
elif command == "qm list":
    print("      VMID NAME                 STATUS     MEM(MB)    BOOTDISK(GB) PID")
    print("       200 files                stopped    8192              40.00 0")
    print("       201 development          running    8192              80.00 1500")
elif command == "qm config":
    if args[1] == "201":
        print("name: development")
    elif vm.exists():
        print("name: pianomapper")
    else:
        sys.exit(2)
elif command == "qm create":
    if os.environ.get("TEST_CREATE_FAILS"):
        sys.exit(1)
    vm.touch()
elif command == "qm destroy":
    vm.unlink()
elif name == "pvesh":
    print("202")
elif name == "pvesm":
    print("Name             Type     Status           Total            Used       Available        %")
    print("local             dir     active        100000000        60000000        40000000   60.00%")
    print("local-lvm     lvmthin     active      900000000       300000000       600000000   33.33%")
    print("usb               dir   inactive               0               0               0    0.00%")
elif command == "ip -4":
    if "get" in args:
        print("1.1.1.1 via 198.51.100.1 dev wlan0 src 198.51.100.11 uid 0")
    elif os.environ.get("TEST_ROUTE", "none") in args[-1]:
        print(args[-1] + " dev vmbr7 proto kernel scope link")
    elif "match" in args:
        print("default via 198.51.100.1 dev wlan0")
elif name == "sysctl":
    print(os.environ.get("TEST_FORWARDING", "1"))
elif name == "iptables-legacy-save":
    print("*nat")
    print("-A POSTROUTING -s 203.0.113.0/24 -o wlan0 -j MASQUERADE")
    print("*filter")
    print(":FORWARD " + os.environ.get("TEST_FORWARD_POLICY", "ACCEPT") + " [0:0]")
elif name == "ss":
    if os.environ.get("TEST_PORT_USED"):
        print("LISTEN 0 128 0.0.0.0:2222 0.0.0.0:*")
elif name == "curl":
    Path(args[args.index("--output") + 1]).write_bytes(b"a disk image")
elif name == "ssh-keyscan":
    print("# " + args[-1] + ":22 SSH-2.0-OpenSSH_10.0p2")
    print(args[-1] + " ssh-ed25519 AAAAHOSTKEY")
elif name == "nft" and args[0] == "list" and args[1] == "table":
    sys.exit(0 if os.environ.get("TEST_RULES_LOADED") else 1)
"""
FAKE_COMMANDS = ("id pveversion pve-firewall free qm pvesh pvesm ip sysctl iptables-legacy-save ss curl ssh-keyscan nft "
                 "systemctl").split()


class ProxmoxVmTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        commands = self.root / "commands"
        commands.mkdir()
        for name in FAKE_COMMANDS:
            (commands / name).write_text(FAKE_HOST)
            (commands / name).chmod(0o755)
        self.environment = {
            **os.environ,
            "PATH": f"{commands}:{os.environ['PATH']}",
            "TEST_STATE": str(self.root),
        }
        self.key = self.root / "key.pub"
        self.key.write_text(PUBLIC_KEY + "\n")

        # The same script, except for where it writes and which image it expects.
        self.files = self.root / "files"
        self.service = self.root / "network.service"
        text = CREATE_VM.read_text()
        for name, value in (("files", self.files), ("service", self.service),
                            ("image_sha512", hashlib.sha512(IMAGE).hexdigest())):
            text, count = re.subn(rf'^readonly {name}=".*"$', f'readonly {name}="{value}"', text, flags=re.MULTILINE)
            self.assertEqual(count, 1, name)
        self.script = self.root / "proxmox-vm.sh"
        self.script.write_text(text)

    def run_script(self, *arguments, answer="", **environment):
        return subprocess.run(["bash", self.script, *arguments], env={**self.environment, **environment}, input=answer,
                              text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)

    def calls(self, *names):
        calls = self.root / "calls"
        lines = calls.read_text().splitlines() if calls.exists() else []
        return [call for call in map(json.loads, lines) if call[0] in names]

    def assert_nothing_changed(self):
        self.assertFalse(self.files.exists())
        self.assertFalse(self.service.exists())
        self.assertEqual(self.calls("curl", "systemctl"), [])
        self.assertLessEqual({call[1] for call in self.calls("qm")}, {"list", "config"})
        self.assertLessEqual({call[1] for call in self.calls("nft")}, {"list"})
        self.assertLessEqual({call[1] for call in self.calls("ip")}, {"-4"})

    def create(self, **environment):
        result = self.run_script("create", str(self.key), answer="yes\n", **environment)
        self.assertEqual(result.returncode, 0, result.stdout)
        return result

    def test_check_shows_what_it_finds_and_plans_and_changes_nothing(self):
        result = self.run_script("check")

        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertIn("pve-manager/8.2.2", result.stdout)
        self.assertIn("-A POSTROUTING -s 203.0.113.0/24 -o wlan0 -j MASQUERADE", result.stdout)
        self.assertRegex(result.stdout, r"VM 202\b.*local-lvm")
        self.assertIn("Nothing was changed", result.stdout)
        self.assert_nothing_changed()

    def test_check_names_everything_that_is_in_the_way(self):
        for environment, message in (
            ({"TEST_USER_ID": "1000"}, "as root"),
            ({"TEST_FREE": "7000"}, "memory"),
            ({"STORAGE": "usb"}, "usb"),
            ({"TEST_FORWARDING": "0"}, "forward"),
            ({"TEST_FORWARD_POLICY": "DROP"}, "forward"),
            ({"TEST_PORT_USED": "1"}, "2222"),
        ):
            with self.subTest(environment):
                result = self.run_script("check", **environment)

                self.assertNotEqual(result.returncode, 0, result.stdout)
                self.assertIn(message, result.stdout)
                self.assert_nothing_changed()

    def test_another_network_on_the_host_is_never_used_again(self):
        first = re.search(r"address (\d+\.\d+\.\d+)\.", self.run_script("check").stdout)[1]

        result = self.run_script("check", TEST_ROUTE=first)

        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertNotIn(first, result.stdout)

    def test_create_needs_a_public_key(self):
        private = self.root / "private"
        private.write_text("-----BEGIN OPENSSH PRIVATE KEY-----\n")
        for arguments in ([], [str(self.root / "missing")], [str(private)]):
            with self.subTest(arguments):
                result = self.run_script("create", *arguments, answer="yes\n")

                self.assertNotEqual(result.returncode, 0)
                self.assertIn("public SSH key", result.stdout)
                self.assert_nothing_changed()

    def test_create_changes_nothing_without_a_yes_or_with_a_problem(self):
        for answer, environment in (("", {}), ("no\n", {}), ("yes\n", {"TEST_FORWARDING": "0"})):
            with self.subTest(answer=answer, environment=environment):
                result = self.run_script("create", str(self.key), answer=answer, **environment)

                self.assertNotEqual(result.returncode, 0)
                self.assertIn("Nothing was changed", result.stdout)
                self.assert_nothing_changed()

    def test_create_stops_at_a_wrong_image(self):
        self.script.write_text(self.script.read_text().replace(hashlib.sha512(IMAGE).hexdigest(), "0" * 128))

        result = self.run_script("create", str(self.key), answer="yes\n")

        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(self.service.exists())
        self.assertNotIn("create", {call[1] for call in self.calls("qm")})
        self.assertNotIn("undo", result.stdout)

    def test_a_create_that_stops_halfway_tells_how_to_undo_it(self):
        result = self.run_script("create", str(self.key), answer="yes\n", TEST_CREATE_FAILS="1")

        self.assertNotEqual(result.returncode, 0)
        self.assertIn("undo", result.stdout)
        self.assertEqual(self.run_script("remove", answer="yes\n").returncode, 0)
        self.assertFalse(self.service.exists())

    def test_create_makes_a_vm_that_is_alone_on_its_bridge(self):
        result = self.create()

        create = next(call for call in self.calls("qm") if call[1] == "create")
        options = dict(zip(create[3::2], create[4::2]))
        self.assertEqual(create[2], "202")
        bridge = re.fullmatch(r"virtio,bridge=(\w+)", options["--net0"])[1]
        self.assertNotIn("vmbr", bridge)
        self.assertIn(f"ip link add {bridge} type bridge", self.service.read_text())
        self.assertEqual(options["--sshkeys"], str(self.key))
        self.assertRegex(options["--scsi0"], r"^local-lvm:0,import-from=.*\.qcow2")
        self.assertEqual(result.stdout.splitlines()[-1], "[198.51.100.11]:2222 ssh-ed25519 AAAAHOSTKEY")
        self.assertTrue(all("202" in call for call in self.calls("qm") if call[1] != "list"), self.calls("qm"))

    def test_the_network_exists_before_the_vm_and_starts_before_it_after_a_reboot(self):
        self.create()

        order = [call for call in self.calls("systemctl", "qm") if call[1] in ("enable", "create")]
        self.assertEqual([call[0] for call in order], ["systemctl", "qm"])
        service = self.service.read_text()
        self.assertIn("Before=pve-guests.service", service)
        # Starting nftables.service deletes all rules, so this one has to follow every time.
        self.assertRegex(service, r"(?m)^After=.*\bnftables\.service")
        self.assertRegex(service, r"(?m)^WantedBy=.*\bnftables\.service")
        self.assertNotIn("RemainAfterExit", service)
        # A bridge without the rules would connect the VM to the host, so the rules come first.
        self.assertLess(service.index("network.nft"), service.index("ip link add"))

    @unittest.skipIf(subprocess.run(["unshare", "--map-root-user", "--net", "nft", "list", "ruleset"],
                                    capture_output=True).returncode if shutil.which("nft") and shutil.which("unshare") else 1,
                     "needs nft in a network namespace")
    def test_the_rules_are_valid_and_can_be_loaded_twice(self):
        self.create()

        rules = self.files / "network.nft"
        result = subprocess.run(["unshare", "--map-root-user", "--net", "sh", "-c",
                                 f"nft --file {rules} && nft --file {rules} && nft list ruleset"], capture_output=True, text=True)

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout.count("hook forward"), 1)

    def test_a_second_create_is_refused_and_check_tells_the_state(self):
        self.create()

        again = self.run_script("create", str(self.key), answer="yes\n")
        self.assertNotEqual(again.returncode, 0)
        self.assertEqual(sum(call[1] == "create" for call in self.calls("qm")), 1)
        self.assertEqual(self.run_script("check", TEST_RULES_LOADED="1").returncode, 0)
        unprotected = self.run_script("check")
        self.assertNotEqual(unprotected.returncode, 0)
        self.assertIn("systemctl restart", unprotected.stdout)

    def test_remove_deletes_only_what_create_made(self):
        self.create()

        self.assertNotEqual(self.run_script("remove", answer="no\n").returncode, 0)
        self.assertTrue(self.service.exists())
        result = self.run_script("remove", answer="yes\n")

        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertFalse(self.files.exists())
        self.assertFalse(self.service.exists())
        destroyed = [call for call in self.calls("qm") if call[1] in ("stop", "destroy")]
        self.assertEqual([call[1:3] for call in destroyed], [["stop", "202"], ["destroy", "202"]])
        self.assertIn(["nft", "delete", "table", "inet", "pianomapper"], self.calls("nft"))

    def test_remove_never_deletes_another_vm(self):
        self.create()
        (self.files / "vm-id").write_text("201\n")

        result = self.run_script("remove", answer="yes\n")

        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn("destroy", {call[1] for call in self.calls("qm")})
        self.assertTrue(self.service.exists())

    def test_remove_cleans_up_after_a_create_that_stopped_before_the_vm(self):
        self.create()
        (self.root / "vm").unlink()

        result = self.run_script("remove", answer="yes\n")

        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertFalse(self.files.exists())


# Stands in for what sets up and runs the server. Every command succeeds, unless a test says otherwise.
FAKE_VM = """#!/usr/bin/env python3
import json
import os
from pathlib import Path
import sys

state = Path(os.environ["TEST_STATE"])
name, args = Path(sys.argv[0]).name, sys.argv[1:]
with (state / "calls").open("a") as calls:
    calls.write(json.dumps([name, *args]) + "\\n")

command = " ".join([name, *args[:1]])
if name == "id":
    print("0")
elif name == "ip":
    print("default via 192.0.2.1 dev eth0")
elif name == "timeout":
    sys.exit(0 if args[-1] == "</dev/tcp/192.0.2.1/" + os.environ.get("TEST_OPEN_PORT", "none") else 1)
elif name == "curl" and args[-1].startswith("http://127.0.0.1:8080"):
    print("200" if any("Proxy-Secret" in arg for arg in args) else os.environ.get("TEST_STATUS_WITHOUT_SECRET", "403"), end="")
elif command == "tailscale status":
    print("100.64.0.1   pianomapper   tagged-devices linux   -")
    print("100.64.0.2   desktop       owner@         linux   idle")
    print("100.64.0.3   phone         owner@         android offline")
elif command == "tailscale ping":
    sys.exit(0 if args[-1] == os.environ.get("TEST_REACHABLE_DEVICE") else 1)
"""


class SetupVmTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        commands = self.root / "commands"
        commands.mkdir()
        for name in ("id ip timeout curl apparmor_parser tailscale apt-get systemctl podman install fallocate mkswap swapon chmod cloud-init sleep").split():
            (commands / name).write_text(FAKE_VM)
            (commands / name).chmod(0o755)
        self.environment = {**os.environ, "PATH": f"{commands}:{os.environ['PATH']}", "TEST_STATE": str(self.root)}

        # The same script, except that it writes below a temporary directory.
        self.script = self.root / "setup-vm.sh"
        self.script.write_text(re.sub(r"(?<![\w.])/(?=etc/|swapfile)", f"{self.root}/vm/", SETUP_VM.read_text()))
        for name in ("apt/apt.conf.d", "systemd/system", "apparmor.d/disable"):
            (self.root / "vm" / "etc" / name).mkdir(parents=True)

    def run_script(self, *arguments, **environment):
        return subprocess.run(["bash", self.script, *arguments], env={**self.environment, **environment}, text=True,
                              stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)

    def calls(self, *names):
        lines = (self.root / "calls").read_text().splitlines()
        return [call for call in map(json.loads, lines) if call[0] in names]

    def container(self, name):
        return (self.root / "vm" / "etc" / "containers" / "systemd" / f"{name}.container").read_text().splitlines()

    def test_nothing_is_installed_in_a_vm_that_reaches_its_host(self):
        result = self.run_script("server", "example.org/server:latest", TEST_OPEN_PORT="8006")

        self.assertNotEqual(result.returncode, 0)
        self.assertIn("8006", result.stdout)
        self.assertEqual(self.calls("apt-get", "podman", "systemctl"), [])

    def test_the_server_is_locked_down_and_only_reachable_from_the_vm(self):
        result = self.run_script("server", "example.org/server:latest")

        self.assertEqual(result.returncode, 0, result.stdout)
        server = self.container("pianomapper-server")
        self.assertIn("Image=example.org/server:latest", server)
        self.assertIn("AutoUpdate=registry", server)
        # At least what deploy/aws/site.yaml has.
        self.assertIn("DropCapability=all", server)
        self.assertIn("NoNewPrivileges=true", server)
        self.assertEqual([line for line in server if line.startswith("PublishPort")], ["PublishPort=127.0.0.1:8080:8080"])
        self.assertFalse([line for line in self.container("pianomapper-database") if line.startswith("PublishPort")])

    def test_running_imports_may_finish_before_a_new_version_starts(self):
        self.run_script("server", "example.org/server:latest")

        seconds = re.search(r"SHUTDOWNTIMEOUTSECONDS=(\d+)", SERVER_IMAGE.read_text())[1]
        self.assertIn(f"StopTimeout={seconds}", self.container("pianomapper-server"))

    def test_the_proxy_secret_is_made_once_and_not_shown(self):
        result = self.run_script("server", "example.org/server:latest")

        self.assertIn("Secret=pianomapper-proxy-secret,type=env,target=ScoreImports__ProxySecret", self.container("pianomapper-server"))
        # The stand-in for podman says that the secret exists.
        self.assertFalse([call for call in self.calls("podman") if call[1:3] == ["secret", "create"]])
        self.assertNotIn("secret=", result.stdout.lower())

    def test_a_server_that_answers_without_the_secret_is_reported(self):
        result = self.run_script("server", "example.org/server:latest", TEST_STATUS_WITHOUT_SECRET="200")

        self.assertNotEqual(result.returncode, 0)

    def test_funnel_passes_headers_on_unchanged(self):
        result = self.run_script("funnel")

        self.assertEqual(result.returncode, 0, result.stdout)
        # Tailscale's web mode would replace the X-Forwarded-Host that the server's same-origin check needs.
        self.assertIn(["tailscale", "funnel", "--bg", "--tls-terminated-tcp=443", "tcp://127.0.0.1:8080"], self.calls("tailscale"))
        self.assertTrue([call for call in self.calls("tailscale") if call[1] == "up" and "--advertise-tags=tag:pianomapper" in call])

    def test_funnel_stays_closed_while_the_vm_reaches_another_tailscale_device(self):
        result = self.run_script("funnel", TEST_REACHABLE_DEVICE="100.64.0.2")

        self.assertNotEqual(result.returncode, 0)
        self.assertIn("desktop", result.stdout)
        calls = [call[1] for call in self.calls("tailscale")]
        self.assertNotIn("funnel", calls)
        self.assertEqual(calls[-1], "down")


class MeasureTests(unittest.TestCase):
    def setUp(self):
        test = self
        self.requests = []
        # What the server answers an import that took longer than 20 seconds with.
        self.import_answer = (200, "application/vnd.pianomapper.delayed-answer+json", b'   {"statusCode":200,"headers":{},"body":""}')

        class Handler(BaseHTTPRequestHandler):
            def answer(self, status, content_type="text/plain", body=b""):
                self.send_response(status)
                self.send_header("Content-Type", content_type)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)

            def do_GET(self):
                self.answer(200 if self.headers["X-PianoMapper-Proxy-Secret"] == "a-secret" else 403)

            def do_POST(self):
                body = self.rfile.read(int(self.headers["Content-Length"]))
                test.requests.append((self.headers, body))
                if body.startswith(b"%PDF-"):
                    self.answer(*test.import_answer)
                else:
                    self.answer(422)

            def log_message(self, *arguments):
                pass

        server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        self.address = f"http://127.0.0.1:{server.server_port}"
        self.pdf = REPOSITORY / "PianoMapper.Tests" / "Fixtures" / "ai-score-import" / "clean.pdf"

    def measure(self, secret="a-secret"):
        return subprocess.run(["bash", MEASURE, self.address, self.pdf], env={**os.environ, "PROXY_SECRET": secret}, text=True,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT)

    def test_it_times_a_10_mb_upload_and_an_import(self):
        result = self.measure()

        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertRegex(result.stdout, r"10 MB upload: .*Mbit/s")
        self.assertRegex(result.stdout, r"clean\.pdf: .*seconds")
        self.assertEqual([len(body) for _, body in self.requests], [10 * 1024 * 1024, self.pdf.stat().st_size])
        for headers, _ in self.requests:
            self.assertEqual(headers["CloudFront-Forwarded-Proto"], "https")

    def test_it_never_shows_the_secret_or_passes_it_on_a_command_line(self):
        self.assertNotIn("a-secret", self.measure().stdout)
        self.assertNotRegex(MEASURE.read_text(), r"--header \"[^\"]*\$\{?PROXY_SECRET")

    def test_a_failed_import_is_not_a_time(self):
        for answer in ((504, "text/plain", b""),
                       (200, "application/vnd.pianomapper.delayed-answer+json", b' {"statusCode":504,"headers":{},"body":""}')):
            with self.subTest(answer):
                self.import_answer = answer

                self.assertNotEqual(self.measure().returncode, 0)

    def test_a_wrong_secret_is_reported_before_the_upload(self):
        result = self.measure(secret="wrong")

        self.assertNotEqual(result.returncode, 0)
        self.assertIn("403", result.stdout)
        self.assertEqual(self.requests, [])


if __name__ == "__main__":
    unittest.main()

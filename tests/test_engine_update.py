"""Offline updater checks. The optional Windows smoke test uses a local wheel."""
import base64
import contextlib
import csv
import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zipfile


ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("EngineUpdate", ROOT / "scripts" / "EngineUpdate.py")
update = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(update)


def wheel_record(version, data=b"fixture", yanked=False):
    name = "steam_monitor-" + version + "-py3-none-any.whl"
    return {"filename": name, "url": "https://files.pythonhosted.org/packages/" + name,
            "digests": {"sha256": hashlib.sha256(data).hexdigest()},
            "yanked": yanked, "packagetype": "bdist_wheel"}


def record_row(name, data):
    digest = base64.urlsafe_b64encode(hashlib.sha256(data).digest()).decode().rstrip("=")
    return [name, "sha256=" + digest, str(len(data))]


class EngineTests(unittest.TestCase):
    def setUp(self):
        base = ROOT / "artifacts" / "engine-update-tests"
        base.mkdir(parents=True, exist_ok=True)
        temporary = tempfile.TemporaryDirectory(dir=base)
        self.addCleanup(temporary.cleanup)
        self.work = Path(temporary.name)
        self.config = self.work / "candidate.conf"
        self.config.write_text("TARGET_STEAM_ID = '12345'\nGAMES_LIBRARY_CHECK = True\n"
                               "CSV_FILE = 'activity.csv'\nPROFILE_CSV_FILE = 'profile.csv'\n", encoding="utf-8")
        self.root = self.work / "updates"
        self.exe = self.work / "installed" / "Scripts" / "steam_monitor.exe"
        self.exe.parent.mkdir(parents=True)
        self.exe.write_bytes(b"fake")
        self.site = self.exe.parents[1] / "Lib" / "site-packages"
        self.info = self.site / "steam_monitor-2.2.dist-info"
        self.info.mkdir(parents=True)
        (self.info / "INSTALLER").write_text("pip\n", encoding="utf-8")
        (self.info / "RECORD").write_bytes(b"")
        self.args = ["--executable", str(self.exe), "--config", str(self.config), "--work", str(self.work),
                     "--root", str(self.root)]

    def test_stable_release_selection_and_numeric_order(self):
        versions = ("2.2", "2.10", "3.0", "2.99rc1", "2.11b1", "80.0.dev0", "2.11+fork")
        index = {"releases": {v: [wheel_record(v, yanked=v == "3.0")] for v in versions}}
        index["releases"]["4.0"] = [dict(wheel_record("4.0"), packagetype="sdist")]
        with patch.object(update, "download", return_value=json.dumps(index).encode()):
            self.assertEqual(set(update.releases()), {"2.2", "2.10"})
        self.assertGreater(update.version_key("2.10"), update.version_key("2.9"))
        self.assertEqual(update.version_key("2.2"), update.version_key("2.2.0"))

    def test_untrusted_redirects_are_blocked_before_request(self):
        handler = update.SafeRedirect()
        for url in ("http://pypi.org/x", "https://pypi.org.invalid/x", "https://example.org/x",
                    "file:///example", "https://pypi.org@other.invalid/x", "https://files.pythonhosted.org:42/x"):
            with self.subTest(url=url), self.assertRaisesRegex(update.UpdateError, "integrity"):
                handler.redirect_request(None, None, 302, "", {}, url)
        self.assertTrue(update.allowed_url(update.INDEX))

    def test_wrong_download_hash_is_rejected(self):
        with patch.object(update, "download", return_value=b"tampered"), self.assertRaisesRegex(
                update.UpdateError, "integrity"):
            update.wheel_bytes(wheel_record("2.2"))

    def test_current_is_metadata_only_and_never_starts_the_exe(self):
        with patch.object(update, "download", side_effect=AssertionError), patch.object(
                subprocess, "Popen", side_effect=AssertionError):
            result = update.execute(["current", "--executable", str(self.exe)])
        self.assertEqual(result["current"], "2.2")
        self.assertFalse(self.root.exists())

    def write_launcher(self, python, entry=None, stub=b"MZ fixture"):
        """A deliberately non-runnable PE prefix for offline validation tests."""
        vendor = self.site / "pip" / "_vendor" / "distlib"
        vendor.mkdir(parents=True, exist_ok=True)
        (vendor / "t64.exe").write_bytes(b"MZ fixture")
        (self.site / "steam_monitor.py").write_text("raise AssertionError('must not import')", encoding="utf-8")
        buffer = io.BytesIO()
        buffer.write(stub + b'#!' + ('"' + str(python) + '"\n').encode())
        with zipfile.ZipFile(buffer, "w") as archive:
            archive.writestr("__main__.py", entry or (
                "import sys\nfrom steam_monitor import main\nif __name__ == '__main__':\n"
                "    sys.argv[0] = sys.argv[0].removesuffix('.exe')\n    sys.exit(main())\n"))
        data = buffer.getvalue()
        self.exe.write_bytes(data)
        with (self.info / "RECORD").open("w", encoding="utf-8", newline="") as stream:
            csv.writer(stream).writerow(record_row("../../Scripts/steam_monitor.exe", data))

    def test_launch_uses_bound_interpreter_without_network_or_update_consent(self):
        prefix = self.exe.parents[1]
        (self.info / "direct_url.json").write_text('{"vcs_info":{"vcs":"git"}}', encoding="utf-8")
        for python in (prefix / "python.exe", self.exe.parent / "python.exe"):
            if python.parent == self.exe.parent:
                (prefix / "pyvenv.cfg").touch()
            python.touch()
            self.write_launcher(python)
            before = self.exe.read_bytes()
            with patch.object(update, "download", side_effect=AssertionError), patch.object(
                    subprocess, "Popen", side_effect=AssertionError):
                self.assertEqual(update.launch_plan(self.exe), dict(ok=True, python=str(python), userSite=""))
                with self.assertRaisesRegex(update.UpdateError, "unofficial"):
                    update.execute(["check"] + self.args)
            self.assertEqual(before, self.exe.read_bytes())

    def test_launch_rejects_path_entry_stub_record_and_module_mismatches(self):
        python = self.exe.parent / "python.exe"
        python.touch()
        self.write_launcher(python)
        with self.assertRaises(update.UpdateError):  # a sibling python.exe is insufficient
            update.launch_plan(self.exe)
        (self.exe.parents[1] / "pyvenv.cfg").touch()
        other = self.work / "python.exe"
        other.touch()
        for arguments in ((other,), (python, "print('unexpected entry')"), (python, None, b"MZ other")):
            self.write_launcher(*arguments)
            with self.assertRaises(update.UpdateError):
                update.launch_plan(self.exe)
        self.write_launcher(python)
        self.exe.write_bytes(self.exe.read_bytes() + b"changed")
        with self.assertRaises(update.UpdateError):
            update.launch_plan(self.exe)
        self.write_launcher(python)
        (self.site / "steam_monitor").mkdir()
        with self.assertRaises(update.UpdateError):
            update.launch_plan(self.exe)

    def test_git_editable_and_directory_installs_are_skipped_before_network(self):
        for source in ({"url": "file:///dev", "dir_info": {"editable": True}},
                       {"url": "https://example.invalid", "vcs_info": {"vcs": "git"}}):
            (self.info / "direct_url.json").write_text(json.dumps(source), encoding="utf-8")
            with patch.object(update, "download", side_effect=AssertionError), self.assertRaisesRegex(
                    update.UpdateError, "unofficial"):
                update.execute(["check"] + self.args)

    def test_rejects_unrelated_exe_even_with_an_installer_label(self):
        with patch.object(update, "releases", return_value={"2.2": wheel_record("2.2")}), patch.object(
                update, "download", return_value=b"fixture"), self.assertRaisesRegex(update.UpdateError, "unofficial"):
            update.execute(["check"] + self.args)

    def test_official_local_wheel_hash_and_unmodified_module_are_required(self):
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, "w") as archive:
            for path in (self.site / "steam_monitor.py", self.info / "METADATA", self.info / "entry_points.txt"):
                path.write_bytes(b"fixture")
                archive.writestr(path.relative_to(self.site).as_posix(), path.read_bytes())
        record = wheel_record("2.2", stream.getvalue())
        for digest in ("0" * 64, record["digests"]["sha256"]):
            source = {"url": "file:///local.whl", "archive_info": {"hashes": {"sha256": digest}}}
            (self.info / "direct_url.json").write_text(json.dumps(source), encoding="utf-8")
            with patch.object(update, "verify_launcher"):
                if digest == "0" * 64:
                    with self.assertRaisesRegex(update.UpdateError, "unofficial"):
                        update.verify_source(self.exe, self.info, record, stream.getvalue())
                else:
                    update.verify_source(self.exe, self.info, record, stream.getvalue())
                    (self.site / "steam_monitor.py").write_bytes(b"local patch")
                    with self.assertRaisesRegex(update.UpdateError, "unofficial"):
                        update.verify_source(self.exe, self.info, record, stream.getvalue())

    def test_prepare_refuses_downgrade_reinstall_and_stale_target(self):
        for version in ("2.1", "2.2", "2.2.0", "3.0rc1", "../other"):
            with patch.object(update, "download", side_effect=AssertionError), self.assertRaises(update.UpdateError):
                update.execute(["prepare"] + self.args + ["--version", version])
        with patch.object(update, "releases", return_value={"2.2": wheel_record("2.2"), "2.4": wheel_record("2.4")}), \
                patch.object(update, "download", return_value=b"fixture"), patch.object(update, "verify_source"), \
                self.assertRaisesRegex(update.UpdateError, "no_release"):
            update.execute(["prepare"] + self.args + ["--version", "2.3"])
        self.assertFalse(self.root.exists())

    def test_pip_settings_and_secrets_are_not_inherited(self):
        with patch.dict(os.environ, {"PIP_INDEX_URL": "custom", "PIP_CONFIG_FILE": "custom",
                                     "PYTHONPATH": "custom", "STEAM_API_KEY": "placeholder"}):
            env = update.isolated_environment()
        self.assertEqual(env["PIP_CONFIG_FILE"], os.devnull)
        self.assertFalse({"PIP_INDEX_URL", "PYTHONPATH", "STEAM_API_KEY"} & set(env))

    def test_dependency_integrity_and_directory_boundaries(self):
        info = self.site / "steam-1.4.4.dist-info"
        info.mkdir()
        (self.site / "steam").mkdir()
        (self.site / "steam" / "module.py").write_bytes(b"local")
        for path in ("steam/module.py", "steam/../../elsewhere", "injected.pth", "steam/../injected.pth"):
            with (info / "RECORD").open("w", newline="", encoding="utf-8") as stream:
                csv.writer(stream).writerow(record_row(path, b"original"))
            with self.assertRaisesRegex(update.UpdateError, "incompatible"):
                update.copy_dependencies(self.site, self.root)
        self.assertFalse(self.root.exists())

    def test_failed_install_removes_only_its_new_directory(self):
        self.root.mkdir()
        (self.root / "old").mkdir()
        wheel = io.BytesIO()
        with zipfile.ZipFile(wheel, "w") as archive:
            archive.writestr("steam_monitor.py", b"fixture")
        with patch.object(update, "download", return_value=wheel.getvalue()), patch.object(
                update, "run", side_effect=update.UpdateError("install")), self.assertRaises(update.UpdateError):
            update.prepare(self.root, self.info, wheel_record("2.4", wheel.getvalue()), "2.4", self.config, self.work)
        self.assertEqual(list(self.root.iterdir()), [self.root / "old"])
        self.assertEqual(self.exe.read_bytes(), b"fake")

    def test_unexpected_wheel_payload_is_rejected_before_install(self):
        wheel = io.BytesIO()
        with zipfile.ZipFile(wheel, "w") as archive:
            archive.writestr("steam_monitor.py", b"fixture")
            archive.writestr("other.pth", b"unexpected")
        with patch.object(update, "download", return_value=wheel.getvalue()), patch.object(
                update, "run", side_effect=AssertionError), self.assertRaisesRegex(update.UpdateError, "integrity"):
            update.prepare(self.root, self.info, wheel_record("2.4", wheel.getvalue()), "2.4", self.config, self.work)
        self.assertFalse(self.root.exists())

    def test_errors_are_one_json_object_without_private_values(self):
        for arguments in (["--help"], ["check"] + self.args, ["_launcher", str(self.exe)]):
            stdout, stderr = io.StringIO(), io.StringIO()
            with contextlib.redirect_stdout(stdout), contextlib.redirect_stderr(stderr), patch.object(
                    update, "download", side_effect=OSError("private-placeholder")):
                self.assertEqual(update.main(arguments), 1)
            self.assertFalse(json.loads(stdout.getvalue())["ok"])
            self.assertEqual(len(stdout.getvalue().splitlines()), 1)
            self.assertNotIn("private-placeholder", stdout.getvalue())
            self.assertNotIn(str(self.work), stdout.getvalue())
            self.assertEqual(stderr.getvalue(), "")

    @unittest.skipUnless(os.name == "nt" and os.environ.get("SMT_TEST_WHEEL")
                         and os.environ.get("SMT_TEST_EXE"), "Requires an offline wheel and a matching pip installation")
    def test_real_wheel_preparation(self):
        """Use a matching local installation, simulating only the prior release number and network."""
        exe = Path(os.environ["SMT_TEST_EXE"])
        wheel = Path(os.environ["SMT_TEST_WHEEL"])
        installed = update.installed_info
        version, info = installed(exe)
        data = wheel.read_bytes()
        record = wheel_record(version, data)
        self.assertEqual(wheel.name, record["filename"])
        self.args[1] = str(exe)
        (self.work / "activity.csv").write_text("Date,Status,Game name,Game ID\n", encoding="utf-8")
        (self.work / "profile.csv").write_text(
            "Date,Event,OldValue,NewValue,Delta,FriendSteamID,FriendPersona,FriendRealName\n", encoding="utf-8")
        (self.work / "steam_12345_games.json").write_text('{"game_count":1,"appids":[123]}', encoding="utf-8")
        (self.work / "steam_12345_last_status.json").write_text("[20000,0,10000]", encoding="utf-8")
        before = {p: p.read_bytes() for p in self.work.iterdir() if p.is_file()}
        index = {"releases": {"0.1": [dict(record, filename=wheel_record("0.1")["filename"],
                                           url=wheel_record("0.1")["url"])], version: [record]}}
        with patch.object(update, "installed_info", side_effect=lambda p: ("0.1", info) if p == exe else installed(p)), \
                patch.object(update, "download", side_effect=lambda url: json.dumps(index).encode()
                             if url == update.INDEX else data):
            result = update.execute(["prepare"] + self.args + ["--version", version])
        candidate = Path(result["executable"])
        self.assertTrue(candidate.is_relative_to(self.root))
        self.assertEqual(installed(candidate)[0], version)
        self.assertEqual(Path(update.launch_plan(candidate)["python"]), candidate.parent / "python.exe")
        self.assertTrue(all(p.read_bytes() == original for p, original in before.items()))


if __name__ == "__main__":
    unittest.main()

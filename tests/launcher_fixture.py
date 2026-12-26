"""Build a local-only console fixture. No real monitor, package index or profile is used."""
import argparse
import base64
import csv
import hashlib
import io
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import zipfile


MODULE = r'''"""Synthetic console writer for SteamMonitorTray integration tests."""
import ast
import ctypes as c
from ctypes import wintypes as w
from importlib.metadata import version
import json
import os
from pathlib import Path
import sys
import threading
import time


# Small, offline contracts exercised by ColorProbe and EngineUpdate._validate.
VERSION = version("steam_monitor")
ST_LOGFILE = "steam_monitor"
COLORED_OUTPUT = False
COLOR_ENABLED = False
csvfieldnames = ["Date", "Status", "Game name", "Game ID"]
profile_csvfieldnames = ["Date", "Event", "OldValue", "NewValue", "Delta",
                         "FriendSteamID", "FriendPersona", "FriendRealName"]


def init_color_output(stream):
    global COLOR_ENABLED
    if not COLORED_OUTPUT or not stream.isatty() or os.getenv("NO_COLOR") or os.getenv("TERM") == "dumb":
        COLOR_ENABLED = False
        return
    kernel = c.WinDLL("kernel32")
    kernel.GetStdHandle.restype = w.HANDLE
    kernel.GetConsoleMode.argtypes = [w.HANDLE, c.POINTER(w.DWORD)]
    kernel.SetConsoleMode.argtypes = [w.HANDLE, w.DWORD]
    output = kernel.GetStdHandle(-11)
    mode = w.DWORD()
    COLOR_ENABLED = bool(kernel.GetConsoleMode(output, c.byref(mode))
                         and kernel.SetConsoleMode(output, mode.value | 0x0004))


def colorize(style, text):
    return "\x1b[32m" + text + "\x1b[0m" if COLOR_ENABLED and style == "status_online" else text


def parse_config_content(content):
    values = {}
    for node in ast.parse(content).body:
        if not isinstance(node, ast.Assign) or len(node.targets) != 1 or not isinstance(node.targets[0], ast.Name):
            raise ValueError("Only literal assignments in test profiles")
        values[node.targets[0].id] = ast.literal_eval(node.value)
    return values


def build_log_path(base, suffix):
    return base if Path(base).suffix else base + "_" + suffix + ".log"


def default_status_file(target):
    return "steam_" + target + "_last_status.json"


def default_games_file(target):
    return "steam_" + target + "_games.json"


def read_status_record(path):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    if not isinstance(data, list) or len(data) != 3:
        raise ValueError("Invalid fixture status")
    return data


def games_library_snapshot(data, saved=False):
    if not saved or len(set(data["appids"])) != data["game_count"]:
        raise ValueError("Invalid fixture library")
    return data["game_count"], set(data["appids"])
'''


IDENTITY = r'''
import ctypes as c
from ctypes import wintypes as w
import os
from pathlib import Path
import sys


def image(pid):
    kernel = c.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
    kernel.OpenProcess.restype = w.HANDLE
    kernel.QueryFullProcessImageNameW.argtypes = [w.HANDLE, w.DWORD, w.LPWSTR, c.POINTER(w.DWORD)]
    kernel.CloseHandle.argtypes = [w.HANDLE]
    handle = kernel.OpenProcess(0x1000, False, pid)
    if not handle:
        return ""
    try:
        buffer = c.create_unicode_buffer(32768)
        length = w.DWORD(len(buffer))
        return buffer.value if kernel.QueryFullProcessImageNameW(handle, 0, buffer, c.byref(length)) else ""
    finally:
        kernel.CloseHandle(handle)


def identity(expected):
    # Inspect the executable images in this dedicated console. The embedded
    # interpreter's sys.executable intentionally differs from the process image.
    processes = (w.DWORD * 64)()
    count = c.windll.kernel32.GetConsoleProcessList(processes, len(processes))
    if not 0 < count <= len(processes):
        raise RuntimeError("Cannot enumerate the fixture console")
    console = {pid: image(pid) for pid in processes[:count]}
    if not all(console.values()) or os.getpid() not in console:
        raise RuntimeError("Cannot query console process images")
    names = {pid: Path(path).name.casefold() for pid, path in console.items()}
    launchers = sum(name == "steam_monitor.exe" for name in names.values())
    interpreters = sum(name in ("python.exe", "pythonw.exe") for name in names.values())
    workers = ",".join(str(pid) for pid, name in names.items() if name == "steammonitortray.monitor.exe")
    return [os.getpid(), console[os.getpid()], sys.executable, launchers, expected, workers,
            interpreters, sys.prefix, sys.argv[0]], console


def exclusive(fields):
    return fields[3] == 0 and fields[6] == 0 and fields[5] == str(fields[0])
'''


MODULE += IDENTITY + r'''


def color_output():
    kernel = c.WinDLL("kernel32")
    kernel.GetStdHandle.restype = w.HANDLE
    kernel.SetConsoleTextAttribute.argtypes = [w.HANDLE, w.WORD]
    handle = kernel.GetStdHandle(-11)
    kernel.SetConsoleTextAttribute(handle, 10)
    print("Synthetic monitor running. Ctrl+C completes cleanup.", flush=True)
    kernel.SetConsoleTextAttribute(handle, 11)
    print("测试输出。", flush=True)
    kernel.SetConsoleTextAttribute(handle, 7)


def main():
    release = VERSION
    if "--config-file" not in sys.argv:
        if "--version" in sys.argv:
            print("steam_monitor " + release)
            return 0
        return 41
    environment = Path(__file__).resolve().parents[2]
    expected = environment / "Scripts" / "steam_monitor.exe"
    if (Path(sys.prefix).resolve() != environment or Path(sys.executable) != expected.with_name("python.exe")
            or Path(sys.argv[0]) != expected.with_suffix("")):
        return 40
    root = Path((environment / "fixture-only.txt").read_text(encoding="utf-8"))
    config = Path(sys.argv[sys.argv.index("--config-file") + 1]).resolve()
    work = config.parent
    if not config.is_relative_to(root) or Path.cwd().resolve() != work or config.suffix != ".conf":
        return 41

    def append(name, line):
        with (work / ("fixture." + name)).open("a", encoding="utf-8") as stream:
            stream.write(line + "\n")

    done = threading.Event()
    interrupts = []

    @c.WINFUNCTYPE(w.BOOL, w.DWORD)
    def control(kind):
        if kind != 0:
            return False
        interrupts.append(kind)
        done.set()
        return True

    native_interrupt = "--fixture-keyboard" in sys.argv
    if not native_interrupt and not c.windll.kernel32.SetConsoleCtrlHandler(control, True):
        return 43
    try:
        fields, console = identity(expected)
        append("console", "\t".join(str(pid) + "=" + path for pid, path in console.items()))
        append("images", "\t".join(map(str, fields)))
        append("calls", json.dumps(dict(
            pid=fields[0], image=fields[1], python=fields[2], launcher_count=fields[3],
            workers=fields[5], python_count=fields[6], prefix=fields[7],
            argv=sys.argv, cwd=os.getcwd(), version=release,
            config=sys.argv[sys.argv.index("--config-file") + 1],
            env=sys.argv[sys.argv.index("--env-file") + 1] if "--env-file" in sys.argv else "",
        )))
        if not exclusive(fields):
            return 45
        if "--version" in sys.argv:
            print("steam_monitor " + release)
            return 0
        if "--fixture-exit" in sys.argv:
            return int(sys.argv[sys.argv.index("--fixture-exit") + 1])
        # An exclusive writer marker exposes even a short overlap at handover.
        active = work / "fixture.active"
        try:
            with active.open("x", encoding="utf-8") as stream:
                stream.write(str(os.getpid()))
        except FileExistsError:
            append("overlap", str(os.getpid()))
            return 44
        try:
            append("starts", "start")
            color_output()
            if (Path(sys.prefix) / "Scripts" / "fail.fixture").exists() or "TEST_FAIL" in config.read_text(
                    encoding="utf-8-sig"):
                return 42
            # The native case uses CPython's own SIGINT handling throughout.
            # Keep it separate from the Win32 callback cleanup contract.
            started = time.monotonic()
            if native_interrupt:
                try:
                    append("keyboard-ready", str(os.getpid()))
                    while time.monotonic() - started < 35:
                        time.sleep(0.05)
                    return 47
                except KeyboardInterrupt:
                    append("keyboard", str(os.getpid()))
                    interrupts.append("KeyboardInterrupt")
            else:
                # A bounded lifetime prevents leaks if the test runner stops.
                while not done.wait(0.5):
                    sample, _ = identity(expected)
                    elapsed = time.monotonic() - started
                    append("samples", f"{sample[0]}\t{elapsed:.2f}\t{sample[1]}\t{sample[5]}\t{sample[6]}\t{sample[3]}")
                    if not exclusive(sample) or elapsed > 180:
                        return 46
            time.sleep(0.2)
            event = "KeyboardInterrupt" if native_interrupt else "CTRL_C_EVENT"
            (work / "fixture.cleanup").write_text(
                event + "\ncount=" + str(len(interrupts)) + "\ncleanup-complete", encoding="utf-8")
            append("stops", str(os.getpid()))
            print("Fixture cleanup complete.", flush=True)
            return 0
        finally:
            active.unlink()
    finally:
        if not native_interrupt:
            c.windll.kernel32.SetConsoleCtrlHandler(control, False)


if __name__ == "__main__":
    sys.exit(main())
'''


def make_wheel(directory, version):
    prefix = "steam_monitor-" + version
    info = prefix + ".dist-info/"
    members = {
        "steam_monitor.py": MODULE,
        info + "METADATA": ("Metadata-Version: 2.1\nName: steam_monitor\nVersion: " + version +
                            "\nSummary: Offline SteamMonitorTray test fixture only\n\n"),
        info + "WHEEL": "Wheel-Version: 1.0\nGenerator: launcher_fixture\nRoot-Is-Purelib: true\nTag: py3-none-any\n",
        info + "entry_points.txt": "[console_scripts]\nsteam_monitor = steam_monitor:main\n",
    }
    records = io.StringIO()
    writer = csv.writer(records)
    wheel = directory / (prefix + "-py3-none-any.whl")
    with zipfile.ZipFile(wheel, "x") as archive:
        for name, text in members.items():
            payload = text.encode("utf-8")
            digest = base64.urlsafe_b64encode(hashlib.sha256(payload).digest()).rstrip(b"=").decode("ascii")
            writer.writerow([name, "sha256=" + digest, str(len(payload))])
            archive.writestr(name, payload)
        writer.writerow([info + "RECORD", "", ""])
        archive.writestr(info + "RECORD", records.getvalue())
    return wheel


def create_user_fixture(roaming):
    """Build the --user layout under a synthetic APPDATA, without pip install --user."""
    from pip._vendor.distlib.scripts import ScriptMaker
    env = dict(os.environ, APPDATA=str(roaming))
    output = subprocess.check_output([sys.executable, "-I", "-B", "-c",
                                      "import site;print(site.getusersitepackages().encode().hex())"], env=env)
    packages = Path(bytes.fromhex(output.decode().strip()).decode()).resolve()
    if roaming not in packages.parents:
        raise ValueError("Synthetic user site must stay under the fixture")
    info = packages / "steam_monitor-2.1.dist-info"
    info.mkdir(parents=True)
    scripts = packages.parent / "Scripts"
    scripts.mkdir()
    maker = ScriptMaker(None, str(scripts))
    maker.variants = {""}
    maker.make("steam_monitor = steam_monitor:main")
    launcher = scripts / "steam_monitor.exe"
    data = launcher.read_bytes()
    digest = base64.urlsafe_b64encode(hashlib.sha256(data).digest()).rstrip(b"=").decode("ascii")
    (info / "INSTALLER").write_text("pip\n", encoding="utf-8")
    (info / "RECORD").write_text("../Scripts/steam_monitor.exe,sha256=" + digest + "," + str(len(data)) + "\n",
                                  encoding="utf-8")
    (packages / "steam_monitor.py").write_text(
        IDENTITY +
        "def main():\n"
        "    path = c.create_unicode_buffer(32768)\n"
        "    assert c.windll.kernel32.GetModuleFileNameW(None, path, len(path))\n"
        f"    launcher = Path({str(launcher)!r})\n"
        f"    assert Path(sys.executable) == Path({sys.executable!r})\n"
        f"    assert Path(sys.prefix) == Path({sys.prefix!r})\n"
        "    assert sys.argv[-1] == '--version' and Path(sys.argv[0]) == launcher.with_suffix('')\n"
        "    fields, _ = identity(launcher)\n"
        "    assert exclusive(fields) and Path(path.value) == Path(fields[1])\n"
        f"    Path({str(roaming / 'user-image.tsv')!r}).write_text('\\t'.join(map(str, fields)), encoding='utf-8')\n"
        "    print('user fixture 2.1 ' + Path(path.value).name)\n", encoding="utf-8")


def create(directory, version, with_user=False):
    project = Path(__file__).resolve().parents[1]
    directory = directory.resolve()
    if os.name != "nt" or sys.prefix != sys.base_prefix or sys.version_info < (3, 9):
        raise ValueError("Use a Windows base Python 3.9+ interpreter")
    if not re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,3}", version):
        raise ValueError("Invalid fixture version")
    if project not in directory.parents or (directory.exists() and any(directory.iterdir())):
        raise ValueError("Choose an empty test directory under the project")
    directory.mkdir(parents=True, exist_ok=True)
    env = {k: v for k, v in os.environ.items()
           if k.upper() in ("SYSTEMROOT", "SYSTEMDRIVE", "WINDIR", "COMSPEC", "USERPROFILE", "APPDATA", "LOCALAPPDATA")}
    with tempfile.TemporaryDirectory(dir=directory.parent) as temp:
        env.update(TEMP=temp, TMP=temp, PIP_CONFIG_FILE=os.devnull)
        subprocess.run([sys.executable, "-I", "-B", "-m", "venv", str(directory)], check=True, timeout=120,
                       cwd=temp, env=env)
        wheel = make_wheel(directory, version)
        python = directory / "Scripts" / "python.exe"
        subprocess.run([str(python), "-I", "-B", "-m", "pip", "--isolated", "--disable-pip-version-check",
                        "--no-input", "--no-cache-dir", "install", "--no-index", "--no-deps", "--no-compile",
                        "--quiet", str(wheel)], check=True, timeout=90, cwd=temp, env=env)
    info = directory / "Lib" / "site-packages" / ("steam_monitor-" + version + ".dist-info")
    launcher = directory / "Scripts" / "steam_monitor.exe"
    with (info / "RECORD").open(encoding="utf-8", newline="") as stream:
        entries = [row for row in csv.reader(stream) if (info.parent / row[0]).resolve() == launcher]
    digest = base64.urlsafe_b64encode(hashlib.sha256(launcher.read_bytes()).digest()).rstrip(b"=").decode("ascii")
    if not (directory / "pyvenv.cfg").is_file() or len(entries) != 1 or entries[0][1] != "sha256=" + digest:
        raise RuntimeError("Missing or invalid pip launcher")
    (directory / "fixture-only.txt").write_text(str(project), encoding="utf-8")
    if with_user:
        create_user_fixture(directory / "roaming")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--version", default="2.2")
    parser.add_argument("--with-user", action="store_true")
    args = parser.parse_args()
    create(args.directory, args.version, args.with_user)

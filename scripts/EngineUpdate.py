"""Check a PyPI installation and prepare an independent Windows runtime.

There is no activation code here. Only the tray can hand a running profile over
to a prepared executable. Never run an executable supplied by a profile.
"""
import argparse
import base64
import csv
import hashlib
import io
import json
import os
from pathlib import Path
import re
import runpy
import shutil
import site
import subprocess
import sys
import tempfile
import time
import urllib.parse
import urllib.request
import zipfile


INDEX = "https://pypi.org/pypi/steam-monitor/json"
VERSION = re.compile(r"(?:0|[1-9][0-9]{0,7})(?:\.(?:0|[1-9][0-9]{0,7})){1,3}")
HASH = re.compile(r"[0-9a-f]{64}")
MAX_BYTES = 8 * 1024 * 1024


class UpdateError(Exception):
    pass


def require(condition, code):
    if not condition:
        raise UpdateError(code)


def version_key(value):
    require(isinstance(value, str) and VERSION.fullmatch(value), "invalid")
    numbers = tuple(map(int, value.split(".")))
    return numbers + (0,) * (4 - len(numbers))


def allowed_url(url):
    parsed = urllib.parse.urlsplit(url)
    return (parsed.scheme == "https" and parsed.netloc in ("pypi.org", "files.pythonhosted.org")
            and not parsed.fragment and not parsed.query and "\\" not in url)


class SafeRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, message, headers, newurl):
        require(allowed_url(newurl), "integrity")
        return super().redirect_request(request, fp, code, message, headers, newurl)


def download(url):
    require(allowed_url(url), "integrity")
    deadline = time.monotonic() + 25
    try:
        opener = urllib.request.build_opener(SafeRedirect)
        with opener.open(url, timeout=12) as response:
            require(allowed_url(response.geturl()), "integrity")
            data = bytearray()
            while True:
                require(time.monotonic() < deadline, "timeout")
                chunk = response.read1(65536)
                if not chunk:
                    return bytes(data)
                data.extend(chunk)
                require(len(data) <= MAX_BYTES, "integrity")
    except UpdateError:
        raise
    except Exception:
        raise UpdateError("network") from None


def releases():
    try:
        data = json.loads(download(INDEX))
        result = {}
        for version, files in data["releases"].items():
            if not VERSION.fullmatch(version):
                continue
            for file in files:
                if (file.get("packagetype") != "bdist_wheel" or file.get("yanked") is not False
                        or file["filename"] != f"steam_monitor-{version}-py3-none-any.whl"):
                    continue
                url = file["url"]
                require(allowed_url(url) and urllib.parse.urlsplit(url).path.endswith("/" + file["filename"])
                        and HASH.fullmatch(file["digests"]["sha256"]), "integrity")
                result[version] = file
        require(result, "no_release")
        return result
    except UpdateError:
        raise
    except Exception:
        raise UpdateError("integrity") from None


def wheel_bytes(file):
    data = download(file["url"])
    require(hashlib.sha256(data).hexdigest() == file["digests"]["sha256"], "integrity")
    return data


def matches_record(data, digest, size):
    encoded = base64.urlsafe_b64encode(hashlib.sha256(data).digest()).rstrip(b"=").decode("ascii")
    return digest == "sha256=" + encoded and size == str(len(data))


def record(info):
    with (info / "RECORD").open(encoding="utf-8", newline="") as stream:
        yield from csv.reader(stream)


def launcher_info(exe):
    """Locate one installation. A local build can run without being updatable."""
    require(exe.is_absolute() and exe.name.lower() == "steam_monitor.exe"
            and exe.parent.name.lower() == "scripts" and exe.is_file(), "unofficial")
    prefix = exe.parent.parent
    matches = [info for site in (prefix / "Lib" / "site-packages", prefix / "site-packages")
               for info in site.glob("steam_monitor-*.dist-info")]
    require(len(matches) == 1, "unofficial")
    return matches[0]


def installed_info(exe):
    """Read metadata only, even for the offline version display."""
    info = launcher_info(exe)
    version = info.name[len("steam_monitor-"):-len(".dist-info")]
    require(VERSION.fullmatch(version), "unofficial")
    return version, info


def verify_launcher(exe, info):
    """Check pip's recorded executable, native stub, interpreter and entry point."""
    require(not exe.is_symlink() and exe.stat().st_size <= MAX_BYTES, "unofficial")
    binary = exe.read_bytes()
    records = [(digest, size) for name, digest, size in record(info)
               if Path(name).name.lower() == "steam_monitor.exe" and (info.parent / name).resolve() == exe]
    require(len(records) == 1 and matches_record(binary, *records[0]), "unofficial")
    with zipfile.ZipFile(io.BytesIO(binary)) as launcher:
        require(launcher.namelist() == ["__main__.py"], "unofficial")
        main = launcher.getinfo("__main__.py")
        require(main.file_size < 2048, "unofficial")
        source = launcher.read(main).decode("utf-8").replace("\r\n", "\n")
        # pip's newer distlib imports the entry point inside the guard.
        header = "# -*- coding: utf-8 -*-\nimport re\nimport sys\n"
        entry = "from steam_monitor import main\n"
        guard = "if __name__ == '__main__':\n"
        tail = "    sys.argv[0] = re.sub(r'(-script\\.pyw|\\.exe)?$', '', sys.argv[0])\n    sys.exit(main())\n"
        compact = "import sys\n" + entry + guard + "    sys.argv[0] = sys.argv[0].removesuffix('.exe')\n    sys.exit(main())\n"
        require(source in (header + entry + guard + tail, header + guard + "    " + entry + tail, compact), "unofficial")
        stub, sep, shebang = binary[:main.header_offset].rpartition(b"#!")
    require(sep and stub.startswith(b"MZ"), "unofficial")
    python = Path(shebang.decode("utf-8").strip().strip('"'))
    prefix = exe.parent.parent
    sites = {info.parent, Path(sys.base_prefix) / "Lib" / "site-packages"}
    if info.parent == prefix / "site-packages":  # pip install --user
        require(python == Path(sys.base_prefix) / "python.exe", "unofficial")
    else:
        expected = exe.parent if (prefix / "pyvenv.cfg").is_file() else prefix
        require(python == expected / "python.exe", "unofficial")
    require(python.is_file() and any(path.read_bytes() == stub for site in sites
                                    for path in (site / "pip" / "_vendor" / "distlib").glob("t*.exe")), "unofficial")
    return python


def runtime_library(python):
    """Ask that interpreter for its own loaded DLL, never search PATH or the profile folder."""
    if sys.platform != "win32":
        return ""
    probe = """import ctypes, json, sys
buffer = ctypes.create_unicode_buffer(32768)
length = ctypes.windll.kernel32.GetModuleFileNameW(ctypes.c_void_p(sys.dllhandle), buffer, len(buffer))
print(json.dumps([sys.executable, sys.base_prefix, buffer.value if length else '', sys.winver,
                  ctypes.sizeof(ctypes.c_void_p), sys.implementation.name]))
"""
    try:
        raw = subprocess.check_output([str(python), "-I", "-B", "-c", probe],
                                      stdin=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                      timeout=10, cwd=str(python.parent))
        executable, base, library, version, width, implementation = json.loads(raw)
        expected = Path(base) / ("python" + version.replace(".", "") + ".dll")
        if (Path(executable) == python and implementation == "cpython" and width == 8
                and re.fullmatch(r"3\.\d{1,2}", version) and Path(library) == expected
                and expected.is_absolute() and expected.is_file()):
            return str(expected)
    except (ValueError, OSError, subprocess.SubprocessError):
        pass
    return ""


def launch_plan(exe):
    """Offline only. Never import the monitor or execute the profile's EXE here."""
    info = launcher_info(exe)
    require((info / "INSTALLER").read_text(encoding="utf-8").strip() == "pip", "unofficial")
    python = verify_launcher(exe, info)
    packages = info.parent
    module = packages / "steam_monitor.py"
    require(module.is_file() and not module.is_symlink() and not (packages / "steam_monitor").exists(),
            "unofficial")
    user_site = ""
    if packages == exe.parent.parent / "site-packages":
        # -I normally hides user packages. Allow only this interpreter's own
        # user site, never a directory inferred solely from a chosen EXE.
        require(packages == Path(site.getusersitepackages()), "unofficial")
        user_site = str(packages)
    return dict(ok=True, python=str(python), userSite=user_site)


def direct_digest(info):
    path = info / "direct_url.json"
    if not path.exists():
        return None
    data = json.loads(path.read_text(encoding="utf-8"))
    archive = data.get("archive_info", {})
    digest = archive.get("hashes", {}).get("sha256") or archive.get("hash", "").removeprefix("sha256=")
    url = data.get("url", "")
    parsed = urllib.parse.urlsplit(url)
    require(not ("vcs_info" in data or "dir_info" in data)
            and (parsed.scheme == "file" or allowed_url(url))
            and parsed.path.endswith(".whl") and HASH.fullmatch(digest), "unofficial")
    return digest


def verify_source(exe, info, file, data):
    """A pip installer label or a version number alone cannot identify a fork."""
    try:
        require((info / "INSTALLER").read_text(encoding="utf-8").strip() == "pip", "unofficial")
        verify_launcher(exe, info)
        digest = direct_digest(info)
        require(digest is None or digest == file["digests"]["sha256"], "unofficial")
        require(not (info.parent / "steam_monitor").exists(), "unofficial")
        with zipfile.ZipFile(io.BytesIO(data)) as wheel:
            for path in [info.parent / "steam_monitor.py", info / "METADATA", info / "entry_points.txt"]:
                name = path.relative_to(info.parent).as_posix()
                require(not path.is_symlink() and path.stat().st_size < MAX_BYTES
                        and wheel.getinfo(name).file_size < MAX_BYTES
                        and path.read_bytes() == wheel.read(name), "unofficial")
    except Exception:
        raise UpdateError("unofficial") from None


# Keep the working dependency set, including Steam's source-only distribution.
# Only the runtime imports are needed. Never copy Python startup files, scripts,
# unrelated packages from a shared interpreter or generated bytecode.
DEPENDENCIES = {
    "cachetools": "cachetools", "certifi": "certifi", "charset_normalizer": "charset_normalizer",
    "colorama": "colorama", "idna": "idna", "pycryptodomex": "Cryptodome", "python_dateutil": "dateutil",
    "python_dotenv": "dotenv", "requests": "requests", "six": "six.py", "steam": "steam",
    "tzdata": "tzdata", "urllib3": "urllib3", "vdf": "vdf", "pillow": "PIL",
}


def copy_dependencies(site, destination):
    for package, directory in DEPENDENCIES.items():
        source = site
        candidates = list(source.glob(package + "-*.dist-info"))
        # A --user installation can have some dependencies in the base interpreter.
        if not candidates and site.parent.name.lower() != "lib":
            source = Path(sys.base_prefix) / "Lib" / "site-packages"
            candidates = list(source.glob(package + "-*.dist-info"))
        if not candidates:
            continue
        require(len(candidates) == 1, "incompatible")
        info = candidates[0]
        rows = []
        for name, digest, size in record(info):
            if name.startswith("../") or name.endswith(".pyc") or name == info.name + "/RECORD":
                continue
            require(name.split("/")[0] in (directory, info.name) and "\\" not in name
                    and ":" not in name and ".." not in name.split("/"), "incompatible")
            src = source / name
            require(src.resolve().is_relative_to(source.resolve()), "incompatible")
            contents = src.read_bytes()
            require(matches_record(contents, digest, size), "incompatible")
            target = destination / name
            target.parent.mkdir(parents=True, exist_ok=True)
            with target.open("xb") as stream:
                stream.write(contents)
            rows.append((name, digest, size))
        with (destination / info.name / "RECORD").open("x", encoding="utf-8", newline="") as stream:
            csv.writer(stream).writerows(rows + [(info.name + "/RECORD", "", "")])


def isolated_environment():
    env = {key: value for key, value in os.environ.items()
           if key.upper() in ("SYSTEMROOT", "WINDIR", "COMSPEC", "TEMP", "TMP", "USERPROFILE",
                              "LOCALAPPDATA", "APPDATA", "HOMEDRIVE", "HOMEPATH", "SYSTEMDRIVE")}
    env["PIP_CONFIG_FILE"] = os.devnull
    return env


def run(directory, python, arguments, timeout, code="install"):
    process = subprocess.Popen([str(python), "-I", "-B"] + arguments, cwd=directory,
                               env=isolated_environment(), stdin=subprocess.DEVNULL,
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                               creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    try:
        require(process.wait(timeout=timeout) == 0, code)
    except subprocess.TimeoutExpired:
        if os.name == "nt":
            # venv can have a live ensurepip child, and Windows uses a Python redirector.
            killer = Path(os.environ["SYSTEMROOT"]) / "System32" / "taskkill.exe"
            try:
                subprocess.run([str(killer), "/PID", str(process.pid), "/T", "/F"], timeout=8,
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                               creationflags=subprocess.CREATE_NO_WINDOW)
            except (OSError, subprocess.TimeoutExpired):
                pass
        if process.poll() is None:
            process.kill()
        process.wait(timeout=5)
        raise UpdateError("timeout") from None


def validate_offline(config, work, version):
    """Run only in the candidate interpreter. No CLI main, dotenv or Doctor."""
    def deny_network(event, args):
        if event in ("socket.connect", "socket.getaddrinfo", "socket.sendto", "subprocess.Popen"):
            raise PermissionError()

    sys.addaudithook(deny_network)
    import steam_monitor as engine
    require(engine.VERSION == version and callable(engine.main)
            and Path(engine.__file__).resolve().is_relative_to(Path(sys.prefix).resolve()), "incompatible")
    inspector = Path(__file__).with_name("InspectConfig.py")
    # Load the bundled helper by absolute path under -I, never via the profile's folder.
    inspect = runpy.run_path(str(inspector))["inspect"]
    static = inspect(config, work)
    spec = engine.parse_config_content(config.read_text(encoding="utf-8-sig"))

    def value(name):
        return spec.get(name, getattr(engine, name, None))

    def output(path):
        return os.path.normcase(os.path.realpath(work / Path(path).expanduser()))

    target = value("TARGET_STEAM_ID")
    paths = []
    if not value("DISABLE_LOGGING"):
        paths.append(engine.build_log_path(value("ST_LOGFILE"), value("FILE_SUFFIX") or target))
    for key in ("CSV_FILE", "PROFILE_CSV_FILE"):
        if value(key):
            paths.append(value(key))
    status = value("STEAM_STATUS_FILE") or engine.default_status_file(target)
    paths.append(status)
    if Path(output(status)).is_file():
        engine.read_status_record(output(status))
    if value("GAMES_LIBRARY_CHECK"):
        games = engine.default_games_file(target)
        paths.append(games)
        if (work / games).is_file():
            engine.games_library_snapshot(json.loads((work / games).read_text(encoding="utf-8")), saved=True)
    require([output(path) for path in paths] == static["outputs"], "incompatible")
    for key, fields in (("CSV_FILE", "csvfieldnames"), ("PROFILE_CSV_FILE", "profile_csvfieldnames")):
        if value(key):
            path = Path(output(value(key)))
            if path.is_file() and path.stat().st_size:
                with path.open(encoding="utf-8-sig", newline="") as stream:
                    require(next(csv.reader(stream)) == list(getattr(engine, fields)), "incompatible")


def prepare(root, info, file, version, config, work):
    require(root.is_absolute() and config.is_absolute() and config.is_file()
            and work.is_absolute() and work.is_dir(), "invalid")
    data = wheel_bytes(file)
    # Reject changes to the single-module layout before pip can install startup hooks.
    metadata = f"steam_monitor-{version}.dist-info/"
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        names = archive.namelist()
        require(len(names) == len(set(names)) and "steam_monitor.py" in names
                and all(name == "steam_monitor.py" or (name.startswith(metadata)
                        and "\\" not in name and ".." not in name.split("/")) for name in names), "integrity")
    root.mkdir(parents=True, exist_ok=True)
    root = root.resolve()
    candidate = Path(tempfile.mkdtemp(prefix=version + "-", dir=root))
    try:
        run(candidate, sys.executable, ["-m", "venv", str(candidate)], 100)
        python = candidate / "Scripts" / "python.exe"
        exe = candidate / "Scripts" / "steam_monitor.exe"
        wheel = candidate / file["filename"]
        wheel.write_bytes(data)
        pip = ["-m", "pip", "--isolated", "--disable-pip-version-check", "--no-input", "--no-cache-dir"]
        run(candidate, python, pip + ["install", "--no-index", "--no-deps", str(wheel)], 90)
        found, new_info = installed_info(exe)
        require(found == version, "integrity")
        verify_source(exe, new_info, file, data)
        copy_dependencies(info.parent, new_info.parent)
        run(candidate, python, pip + ["check"], 40, "incompatible")
        run(candidate, python, [str(Path(__file__).resolve()), "_validate", str(config), str(work), version],
            40, "incompatible")
        return exe
    except BaseException:
        if candidate.parent == root and not candidate.is_symlink():
            shutil.rmtree(candidate, ignore_errors=True)
        raise


class Arguments(argparse.ArgumentParser):
    def error(self, message):
        raise UpdateError("invalid")


def execute(argv):
    parser = Arguments(add_help=False, allow_abbrev=False)
    parser.add_argument("command", choices=("current", "check", "prepare"))
    parser.add_argument("--executable", required=True, type=Path)
    for option in ("--root", "--config", "--work"):
        parser.add_argument(option, type=Path)
    parser.add_argument("--version", default="")
    args = parser.parse_args(argv)
    exe = args.executable
    current, info = installed_info(exe)
    latest = ""
    if args.command != "current":
        require(args.root and args.config and args.work, "invalid")
        if args.command == "prepare":
            require(version_key(args.version) > version_key(current), "not_newer")
        try:
            direct_digest(info)
        except Exception:
            raise UpdateError("unofficial") from None
        files = releases()
        require(current in files, "unofficial")
        verify_source(exe, info, files[current], wheel_bytes(files[current]))
        latest = max(files, key=version_key)
        if version_key(latest) == version_key(current):
            latest = current
        if args.command == "prepare":
            require(latest == args.version, "no_release")
            exe = prepare(args.root, info, files[latest], latest, args.config, args.work)
    return dict(ok=True, current=current, latest=latest, executable=str(exe), error="")


def main(argv):
    try:
        if argv[:1] == ["_validate"]:
            validate_offline(Path(argv[1]), Path(argv[2]), argv[3])
            return 0
        if argv[:1] == ["_launcher"] and len(argv) == 2:
            result = launch_plan(Path(argv[1]))
            result["library"] = runtime_library(Path(result["python"]))
        else:
            result = execute(argv)
    except Exception as error:
        result = dict(ok=False, current="", latest="", executable="",
                      error=str(error) if isinstance(error, UpdateError) else "failed")
    print(json.dumps(result, ensure_ascii=True))
    return 0 if result["ok"] else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

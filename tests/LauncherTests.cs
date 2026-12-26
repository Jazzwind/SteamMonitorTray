using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using SteamMonitorTray;

// Exercise the real PowerShell prompt against an isolated, local-only wheel.
// Only the synthetic process IDs reported by this console are inspected.
internal static class LauncherTests {
    [DataContract]
    private sealed class Call {
        [DataMember(Name="pid")] public int Pid { get; set; }
        [DataMember(Name="image")] public string Image { get; set; }
        [DataMember(Name="python")] public string Python { get; set; }
        [DataMember(Name="launcher_count")] public int Launchers { get; set; }
        [DataMember(Name="workers")] public string Workers { get; set; }
        [DataMember(Name="python_count")] public int Interpreters { get; set; }
        [DataMember(Name="prefix")] public string Prefix { get; set; }
        [DataMember(Name="argv")] public string[] Args { get; set; }
        [DataMember(Name="cwd")] public string Directory { get; set; }
        [DataMember(Name="version")] public string Version { get; set; }
        [DataMember(Name="config")] public string Config { get; set; }
        [DataMember(Name="env")] public string Env { get; set; }
    }
    private static void Check(bool ok, string label) {
        if (!ok) throw new Exception("Launcher test failed: " + label);
        Console.WriteLine("PASS " + label);
    }
    private static void Wait(Func<bool> ready, string label, int seconds) {
        Stopwatch clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds) {
            Application.DoEvents();
            if (ready()) return;
            Thread.Sleep(30);
        }
        throw new Exception("Launcher test timed out: " + label);
    }
    private static string[] Lines(string work, string name) {
        string path = Path.Combine(work, "fixture." + name);
        return UpdateTests.ReadFixture(path);
    }
    private static bool Same(string left, string right) {
        return String.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
    }
    private static void Input(SessionClient client, string line) {
        bool interrupt = line == null;
        string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(interrupt ? "" : line + "\n"));
        ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Files.Bin, "InputDriver.exe"),
            client.Process.Id + (interrupt ? " ctrlc " : " text ") + Native.Quote(payload));
        info.UseShellExecute = false; info.CreateNoWindow = true;
        using (Process driver = Process.Start(info)) {
            if (!driver.WaitForExit(10000)) throw new Exception("Fixture input timed out");
            if (driver.ExitCode != 0) throw new Exception("Fixture input failed: " + driver.ExitCode);
        }
    }
    private static Call Verify(Profile profile, string python, int index, string config, string env, params string[] expected) {
        string work = profile.WorkingDirectory;
        var call = Json.ReadText<Call>(Lines(work, "calls")[index]);
        Check(call.Pid > 0 && call.Workers == call.Pid.ToString() && call.Launchers == 0 && call.Interpreters == 0 &&
            Same(call.Image, UpdateTests.MonitorPath) && Same(call.Python, python) && call.Version == "2.2" &&
            Same(call.Prefix, Path.GetDirectoryName(Path.GetDirectoryName(python))),
            "single built monitor host and isolated embedded Python at call " + index);
        Check(Same(call.Directory, work) && Same(call.Args[0], Path.ChangeExtension(profile.Executable, null)) &&
            call.Config == config && call.Env == env && call.Args.Skip(1).SequenceEqual(expected),
            "working folder, config, environment and exact arguments at call " + index);
        return call;
    }
    private static bool Gone(int pid) {
        try { using (Process process = Process.GetProcessById(pid)) return process.HasExited; }
        catch (ArgumentException) { return true; }
    }
    private static void AssertWorkerExited(string work, int index) {
        string[] row = Lines(work, "images")[index].Split('\t');
        Check(UpdateTests.SingleWorker(row), "console image inventory at call " + index);
        Wait(delegate { return Gone(Int32.Parse(row[0])); }, "residual monitor host after call " + index, 5);
    }
    private static void CheckCleanup(string work, int count, int pid, string signal = "CTRL_C_EVENT") {
        string[] stops = Lines(work, "stops");
        Check(stops.Length == count && stops.Last() == pid.ToString() &&
            Lines(work, "cleanup").SequenceEqual(new[] { signal, "count=1", "cleanup-complete" }) &&
            !File.Exists(Path.Combine(work, "fixture.active")), "single Ctrl+C and complete cleanup for writer " + count);
    }
    private static string Quote(string argument) { return "'" + argument.Replace("'", "''") + "'"; }

    public static void Run(string root) {
        Settings settings = Settings.Defaults();
        string systemPython = Environment.GetEnvironmentVariable("SMT_FIXTURE_PYTHON") ?? settings.PythonPath;
        string venv = Path.Combine(root, "中文 venv");
        string executable = UpdateTests.InstallFixture(systemPython, venv, "2.2", true);
        string python = Path.Combine(venv, "Scripts", "python.exe");
        string work = Path.Combine(root, "测试 会话"), data = Path.Combine(root, "launcher-data");
        Check(File.Exists(Path.Combine(venv, "fixture-only.txt")) && Same(executable, Path.Combine(venv, "Scripts", "steam_monitor.exe"))
            && File.Exists(python), "isolated synthetic installation");
        Directory.CreateDirectory(work); Directory.CreateDirectory(data);
        Profile profile = new Profile {
            Name = "Synthetic prompt", AutoStart = false, Executable = executable, WorkingDirectory = work, LogDirectory = work,
            ConfigFile = Path.Combine(work, "默认 配置.conf"), EnvFile = Path.Combine(work, "默认 环境.env")
        };
        string altConfig = Path.Combine(work, "其他 配置.conf"), altEnv = Path.Combine(work, "其他 环境.env");
        const string config = "TARGET_STEAM_ID='fixture'\nFILE_SUFFIX='fixture'\nSTEAM_STATUS_FILE='state.json'\n";
        File.WriteAllText(profile.ConfigFile, config); File.WriteAllText(altConfig, config + "# alternate\n");
        File.WriteAllText(profile.EnvFile, "FIXTURE_ONLY=default\n"); File.WriteAllText(altEnv, "FIXTURE_ONLY=alternate\n");
        File.WriteAllText(Path.Combine(work, "steam_monitor.py"),
            "from pathlib import Path\nPath('fixture.shadow').touch()\nraise RuntimeError('workspace module loaded')\n");
        settings.Profiles.Add(profile); settings.PythonPath = systemPython;
        settings.Language = "zh-Hans"; settings.LaunchMode = "AlwaysTray";
        settings.AutomaticRestart = true; settings.RetrySeconds = new[] { 2, 2, 2 };
        var startup = new StartupRegistration(Path.Combine(data, "test.lnk"), Path.Combine(Files.Bin, "SteamMonitorTray.exe"),
            @"Software\SteamMonitorTray\Tests\" + Guid.NewGuid().ToString("N"), "test.lnk");
        var tray = new TrayContext(settings, true, data, startup);
        bool exited = false;
        tray.ThreadExit += delegate { exited = true; };
        var events = new ConcurrentQueue<Wire>();
        int retryPid = 0;
        try {
            var map = (Dictionary<string, Runtime>)typeof(TrayContext).GetField("runtimes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tray);
            Runtime runtime = map[profile.Id];
            tray.OpenProfileWindow(profile.Id);
            runtime.RestoreVisible = false;
            Wait(delegate { return runtime.Alive && runtime.Prompt; }, "PowerShell prompt", 30);
            SessionClient client = runtime.Client;
            client.Message += events.Enqueue;
            string[] defaults = { "--config-file", profile.ConfigFile, "--env-file", profile.EnvFile };
            string versionFile = Path.Combine(work, "version.txt"), codeFile = Path.Combine(work, "exit.txt");
            Input(client, "steam_monitor --version | Set-Content -Encoding UTF8 -LiteralPath .\\version.txt; " +
                "Set-Content -Encoding ASCII -LiteralPath .\\exit.txt -Value $LASTEXITCODE");
            Wait(delegate { return runtime.Prompt && events.Any(m => m.Kind == "Prompt") && File.Exists(codeFile); }, "version command", 20);
            Check(File.ReadAllText(versionFile).Trim() == "steam_monitor 2.2" && File.ReadAllText(codeFile).Trim() == "0"
                && !events.Any(m => m.Kind == "Started" || m.Kind == "Stopped") && !runtime.Running, "one-shot version output and exit status");
            Verify(profile, python, 0, profile.ConfigFile, profile.EnvFile, defaults.Concat(new[] { "--version" }).ToArray());
            AssertWorkerExited(work, 0);

            // Exercise the alias only after confirming it resolves to the wrapper.
            // Switch the test shell's in-memory profile, never the real PATH or user site.
            string roaming = Path.Combine(venv, "roaming");
            string userExe = Directory.GetFiles(roaming, "steam_monitor.exe", SearchOption.AllDirectories).Single();
            string invalid = Path.Combine(work, "steam_monitor.exe");
            File.WriteAllText(invalid, "not an executable");
            string probe = "$p = $global:SmtSession.Profile; $old = $p.Executable; $saved = $env:APPDATA\n" +
                "try {\n" +
                "  if ((Get-Alias steam_monitor.exe).Definition -ne 'steam_monitor') { throw 'missing alias' }\n" +
                "  $env:APPDATA = " + Quote(roaming) + "; $p.Executable = " + Quote(userExe) + "\n" +
                "  steam_monitor.exe --version | Set-Content -Encoding UTF8 .\\user.txt\n" +
                "  $p.Executable = " + Quote(invalid) + "\n" +
                "  steam_monitor --version\n" +
                "  Set-Content -Encoding ASCII .\\invalid.txt -Value $LASTEXITCODE\n" +
                "} finally { $p.Executable = $old; $env:APPDATA = $saved }\n";
            File.WriteAllText(Path.Combine(work, "user.ps1"), probe, new UTF8Encoding(true));
            Input(client, "& .\\user.ps1");
            Wait(delegate { return runtime.Prompt && File.Exists(Path.Combine(work, "invalid.txt")); }, "user and invalid launcher probes", 15);
            Check(File.ReadAllText(Path.Combine(work, "user.txt")).Trim().Equals("user fixture 2.1 SteamMonitorTray.Monitor.exe", StringComparison.OrdinalIgnoreCase),
                "bare EXE alias runs only the synthetic user site in the dedicated host");
            string[] user = File.ReadAllText(Path.Combine(roaming, "user-image.tsv")).Split('\t');
            Check(UpdateTests.SingleWorker(user) && Same(user[2],systemPython) && Same(user[4],userExe) &&
                Same(user[8],Path.ChangeExtension(userExe,null)), "user installation retains its interpreter and entry point");
            Wait(delegate { return Gone(Int32.Parse(user[0])); }, "user monitor host exits", 5);
            Check(File.ReadAllText(Path.Combine(work, "invalid.txt")).Trim() == "1" && Lines(work, "calls").Length == 1,
                "unrecognized same-name launcher rejected without reusing the previous plan");

            Input(client, "steam_monitor");
            Wait(delegate { return runtime.Running && Lines(work, "starts").Length == 1; }, "manual start", 20);
            Call live = Verify(profile, python, 1, profile.ConfigFile, profile.EnvFile, defaults);
            using (Process writer = Process.GetProcessById(live.Pid)) {
                Check(Same(writer.MainModule.FileName, UpdateTests.MonitorPath), "live PID matches the built Windows process image");
                tray.CreateMenuSnapshot().Items.First(item => item.Key == "StartAll").Invoke();
                Stopwatch stable = Stopwatch.StartNew();
                while (stable.Elapsed.TotalSeconds < 30) {
                    Application.DoEvents();
                    if (writer.HasExited || !runtime.Running || !client.Alive) throw new Exception("Fixture did not remain running");
                    Thread.Sleep(100);
                }
                Check(Lines(work, "starts").Length == 1 && Lines(work, "calls").Length == 2 && !File.Exists(Path.Combine(work, "fixture.overlap")),
                    "single stable writer for 30 seconds, including repeated tray start");
                string[] samples = Lines(work, "samples");
                Check(samples.Length >= 30 && samples.All(s => s.StartsWith(live.Pid + "\t") &&
                    s.EndsWith("\t" + UpdateTests.MonitorPath + "\t" + live.Pid + "\t0\t0", StringComparison.OrdinalIgnoreCase)),
                    samples.Length + " console samples with one original host and no python.exe or steam_monitor.exe");
                Input(client, null);
                Wait(delegate { return writer.HasExited && runtime.Prompt && !runtime.Running; }, "Ctrl+C and original prompt", 20);
            }
            CheckCleanup(work, 1, live.Pid); AssertWorkerExited(work, 1);
            Check(!runtime.Desired && runtime.RetryAt == DateTime.MinValue && client.Alive, "manual Ctrl+C stops retries and preserves shell");

            // This invocation registers no Win32 callback in the synthetic module.
            // CPython must deliver the interrupt to its main thread on its own.
            Input(client, "steam_monitor --fixture-keyboard");
            Wait(delegate { return runtime.Running && Lines(work,"keyboard-ready").Length == 1; }, "native interrupt ready", 20);
            Call native = Verify(profile, python, 2, profile.ConfigFile, profile.EnvFile, defaults.Concat(new[] { "--fixture-keyboard" }).ToArray());
            Input(client, null);
            Wait(delegate { return runtime.Prompt && !runtime.Running && Gone(native.Pid); }, "Python KeyboardInterrupt and prompt", 20);
            Check(Lines(work, "keyboard").SequenceEqual(new[] { native.Pid.ToString() }) &&
                !runtime.Desired && runtime.RetryAt == DateTime.MinValue, "native KeyboardInterrupt reached Python without a fixture handler");
            CheckCleanup(work, 2, native.Pid, "KeyboardInterrupt"); AssertWorkerExited(work, 2);

            string[] custom = { "--config-file", altConfig, "--env-file", altEnv, "--label", "中文 参数", "O'Brien", "$name & value", "--fixture-exit", "37" };
            // Keep the injected line short. The script is parsed by the same PowerShell
            // with a BOM so the test driver cannot alter non-ASCII keystrokes.
            File.WriteAllText(Path.Combine(work, "custom.ps1"), "steam_monitor " + String.Join(" ", custom.Select(Quote)) +
                "; Set-Content -Encoding ASCII -LiteralPath .\\exit.txt -Value $LASTEXITCODE", new UTF8Encoding(true));
            Input(client, ". .\\custom.ps1");
            Wait(delegate { return runtime.Prompt && runtime.RetryAt != DateTime.MinValue && events.Any(m => m.Kind == "Stopped" && m.Code == 37); },
                "nonzero exit and scheduled retry", 20);
            Check(File.ReadAllText(codeFile).Trim() == "37", "PowerShell and tray both receive the original exit code");
            Verify(profile, python, 3, altConfig, altEnv, custom); AssertWorkerExited(work, 3);
            Wait(delegate { return runtime.Running && Lines(work, "starts").Length == 3; }, "normal retry after failure", 20);
            Call retry = Verify(profile, python, 4, profile.ConfigFile, profile.EnvFile, defaults);
            retryPid = retry.Pid;
            Check(runtime.Retry.Used == 1 && runtime.Client == client && !Gone(retryPid), "one retry in the original PowerShell");
        } finally {
            tray.CreateMenuSnapshot().Items.First(item => item.Key == "Quit").Invoke();
            Wait(delegate { return exited; }, "graceful tray quit", 40);
        }
        CheckCleanup(work, 3, retryPid); AssertWorkerExited(work, 4);
        Check(events.Count(m => m.Kind == "Started") == 4 && events.Count(m => m.Kind == "Stopped") == 4
            && Lines(work, "calls").Length == 5 && Lines(work, "starts").Length == 3
            && !File.Exists(Path.Combine(work, "fixture.shadow")) && !File.Exists(Path.Combine(work, "fixture.overlap"))
            && !Directory.GetFiles(Path.Combine(data, "sessions"), "*.json").Any(),
            "no duplicate launches, shadow module imports, remaining writers or session records");
    }
}

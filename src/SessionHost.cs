using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;

namespace SteamMonitorTray {
    internal static class SessionHost {
        private static NamedPipeServerStream controller, shell;
        private static StreamWriter controllerWriter, shellWriter;
        private static readonly object controllerGate = new object(), shellGate = new object();
        private static Native.ControlHandler handler;
        private static IntPtr window;
        private static volatile bool monitored, exiting, trialLost;
        private static Process powerShell;
        private static SessionSpec spec;
        private static Timer minimizeTimer;
        private static readonly object consoleGate = new object();
        private static bool ResumeConsole(bool reportFailure = true) {
            bool resumed;
            lock (consoleGate) resumed = Native.ResumeConsole(window);
            if (!resumed && reportFailure) Send(new Wire("Fault", "ConsoleResumeFailed"));
            return resumed;
        }
        private static void HideConsole() {
            Native.ShowWindow(window, 0); ResumeConsole(); Send(new Wire("Hidden", ""));
        }
        private static void Send(Wire message) {
            lock (controllerGate) {
                try { if (controllerWriter != null) controllerWriter.WriteLine(Json.Text(message)); }
                catch (IOException) { } catch (ObjectDisposedException) { }
            }
        }
        private static void ToShell(string command) {
            lock (shellGate) {
                if (shellWriter == null) { Send(new Wire("Busy", "ShellNotReady")); return; }
                try { shellWriter.WriteLine(Json.Text(new Wire(command, ""))); }
                catch (IOException) { Send(new Wire("Fault", "ShellDisconnected")); }
            }
        }
        private static bool OnControl(uint kind) {
            if (kind == 0) { Send(new Wire("Interrupted", "")); return true; }
            return false;
        }
        private static void ReadShell() {
            try {
                shell.WaitForConnection();
                using (StreamReader reader = Pipes.Reader(shell)) {
                    Wire hello = Json.ReadText<Wire>(reader.ReadLine());
                    if (hello.Kind != "Hello" || hello.Value != spec.Token) return;
                    shellWriter = Pipes.Writer(shell);
                    string line;
                    while ((line = reader.ReadLine()) != null) {
                        Wire message = Json.ReadText<Wire>(line);
                        if (message.Kind == "Started") { monitored = true; Native.AllowClose(window, false); }
                        if (trialLost && message.Kind == "Started") Native.GenerateConsoleCtrlEvent(0, 0);
                        if (trialLost && message.Kind == "Prompt") ToShell("Exit");
                        if (message.Kind == "Stopped") { monitored = false; Native.AllowClose(window, true); }
                        if (message.Kind == "ExitRequested") exiting = true;
                        Send(message);
                    }
                }
            } catch (IOException) { } catch (ObjectDisposedException) { }
        }
        private static void ReadController() {
            try {
                using (StreamReader reader = Pipes.Reader(controller)) {
                    string line;
                    while ((line = reader.ReadLine()) != null) {
                        Wire message = Json.ReadText<Wire>(line);
                        switch (message.Kind) {
                            case "Accepted": spec.Trial = false; break;
                            case "Start": if (ResumeConsole()) ToShell("Start"); break;
                            case "Exit":
                                if (!ResumeConsole()) break;
                                if (monitored) Send(new Wire("Busy", "MonitorRunning")); else ToShell("Exit");
                                break;
                            case "Stop":
                                if (!ResumeConsole()) break;
                                if (monitored && !Native.GenerateConsoleCtrlEvent(0, 0)) Send(new Wire("Fault", "CtrlCFailed"));
                                break;
                            case "Show": Native.ShowWindow(window, message.Value == "NoActivate" ? 4 : 9); if (message.Value != "NoActivate") Native.SetForegroundWindow(window); Send(new Wire("Visible", "")); break;
                            case "Hide": HideConsole(); break;
                        }
                    }
                }
            } catch (IOException) { } catch (ObjectDisposedException) { }
            // A provisional engine must not keep writing after its supervisor is lost.
            // Ordinary sessions retain the original show-and-continue behavior.
            if (spec.Trial) {
                trialLost = true;
                if (monitored && ResumeConsole(false)) Native.GenerateConsoleCtrlEvent(0, 0);
                else if (!monitored) ToShell("Exit");
            }
            Native.ShowWindow(window, 9); Native.AllowClose(window, true);
        }
        public static int Main(string[] args) {
            try {
                if (args.Length != 1) return 2;
                spec = Json.Read<SessionSpec>(args[0]); L.SetLanguage(spec.Language); window = Native.GetConsoleWindow();
                if (window == IntPtr.Zero) return 3;
                Console.Title = "SteamMonitorTray — " + spec.Profile.Name;
                handler = OnControl; Native.SetConsoleCtrlHandler(handler, true);
                using (controller = Pipes.Server(spec.ControllerPipe))
                using (shell = Pipes.Server(spec.ShellPipe)) {
                    IAsyncResult connection = controller.BeginWaitForConnection(null, null);
                    if (!connection.AsyncWaitHandle.WaitOne(15000)) return 4;
                    controller.EndWaitForConnection(connection);
                    StreamReader authentication = Pipes.Reader(controller);
                    Wire hello = Json.ReadText<Wire>(authentication.ReadLine());
                    if (hello.Kind != "Hello" || hello.Value != spec.Token) return 5;
                    // The authentication line is the only line sent before Welcome; the reader cannot buffer subsequent commands.
                    controllerWriter = Pipes.Writer(controller);
                    Send(new Wire("Welcome", "") { Handle = window.ToInt64() });
                    Thread shellThread = new Thread(ReadShell); shellThread.IsBackground = true; shellThread.Start();
                    ProcessStartInfo info = new ProcessStartInfo(spec.ShellPath,
                        "-NoLogo -NoProfile -NoExit -ExecutionPolicy Bypass -File " + Native.Quote(Path.Combine(Files.Bin, "Session.ps1")) + " -SessionFile " + Native.Quote(args[0]));
                    info.UseShellExecute = false; info.WorkingDirectory = spec.Profile.WorkingDirectory;
                    Native.PrepareShellEnvironment(info);
                    powerShell = Process.Start(info);
                    Thread controlThread = new Thread(ReadController); controlThread.IsBackground = true; controlThread.Start();
                    minimizeTimer = new Timer(delegate {
                        // A hidden console may remain iconic. Hide/report only a visible minimized window.
                        if (Native.IsWindowVisible(window) && Native.IsIconic(window)) HideConsole();
                        // A late mouse-selection event can arrive after the hide.
                        // Visible windows keep normal selection/copy behavior.
                        else if (!Native.IsWindowVisible(window)) ResumeConsole(false);
                    }, null, 100, 100);
                    powerShell.WaitForExit();
                    Send(new Wire("SessionEnded", exiting ? "Requested" : "UserExit") { Code = powerShell.ExitCode });
                    minimizeTimer.Dispose(); powerShell.Dispose();
                }
                return 0;
            } catch (Exception ex) {
                try { if (args.Length == 1) File.WriteAllText(args[0] + ".error", ex.GetType().Name + " " + ex.HResult); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                // Keep diagnostics with the owning tray, including isolated test sessions.
                if (spec != null) Files.Log("session", ex.GetType().Name, Path.GetDirectoryName(Path.GetDirectoryName(args[0])));
                Send(new Wire("Fault", ex.GetType().Name)); return 1;
            }
        }
    }
}

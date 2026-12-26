using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

[assembly: AssemblyTitle("SteamMonitorTray Monitor")]
[assembly: AssemblyDescription("SteamMonitorTray monitoring session")]

namespace SteamMonitorTray {
    // One console, one interpreter, one process. The child hosts CPython's normal
    // main loop rather than starting a second, generically named Python worker.
    internal static class MonitorHost {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryExW(string name, IntPtr file, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int PythonMain(int argc, IntPtr argv);

        private static int Run(PythonMain main, string[] arguments) {
            // Py_Main can rearrange pointers. Keep the original allocations for cleanup.
            IntPtr[] strings = new IntPtr[arguments.Length + 1];
            IntPtr vector = Marshal.AllocHGlobal(strings.Length * IntPtr.Size);
            try {
                for (int i = 0; i < arguments.Length; ++i)
                    strings[i] = Marshal.StringToHGlobalUni(arguments[i]);
                Marshal.Copy(strings, 0, vector, strings.Length);
                return main(arguments.Length, vector);
            } finally {
                foreach (IntPtr item in strings) if (item != IntPtr.Zero) Marshal.FreeHGlobal(item);
                Marshal.FreeHGlobal(vector);
            }
        }

        // Verify the interpreter identity before importing any monitoring code.
        // Let distlib normalize argv[0] exactly as it does for a pip installation.
        private const string Bootstrap = @"import importlib.util, runpy, sys
from pathlib import Path
python, mode, launcher = sys.argv[1:4]
prefix = Path(launcher).parents[1]
if Path(sys.executable) != Path(python):
    raise SystemExit('SteamMonitorTray: Python executable mismatch')
sys._base_executable = str(Path(sys.base_prefix) / 'python.exe')
if mode == 'user':
    import site
    packages = prefix / 'site-packages'
    if Path(site.getusersitepackages()) != packages:
        raise SystemExit('SteamMonitorTray: user site mismatch')
    sys.path.insert(0, str(packages))
else:
    packages = prefix / 'Lib' / 'site-packages'
    if Path(sys.prefix) != prefix:
        raise SystemExit('SteamMonitorTray: Python prefix mismatch')
spec = importlib.util.find_spec('steam_monitor')
if not spec or not spec.origin or Path(spec.origin) != packages / 'steam_monitor.py':
    raise SystemExit('SteamMonitorTray: monitor location mismatch')
del sys.argv[:3]
runpy.run_path(launcher, run_name='__main__')";

        public static int Main(string[] args) {
            if (args.Length < 4 || (args[2] != "standard" && args[2] != "user") ||
                !String.Equals(Path.GetFileName(args[3]), "steam_monitor.exe", StringComparison.OrdinalIgnoreCase)) return 2;
            string library = args[0], python = args[1];
            if (Path.GetFullPath(library) != library || Path.GetFullPath(python) != python ||
                !Regex.IsMatch(Path.GetFileName(library), @"^python3[0-9]{1,2}\.dll$", RegexOptions.IgnoreCase) ||
                !String.Equals(Path.GetFileName(python), "python.exe", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(python)) return 2;

            // Use the same per-process interpreter hint as the Windows venv redirector.
            // The DLL was identified by the selected interpreter, never from PATH.
            Environment.SetEnvironmentVariable("__PYVENV_LAUNCHER__", python);
            const uint DllDirectory = 0x100, System32 = 0x800;
            IntPtr module = LoadLibraryExW(library, IntPtr.Zero, DllDirectory | System32);
            IntPtr entry = module == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(module, "Py_Main");
            if (entry == IntPtr.Zero) {
                Console.Error.WriteLine("SteamMonitorTray.Monitor: CPython runtime unavailable.");
                return 1;
            }
            string[] argv = new string[args.Length + 4];
            argv[0] = python; argv[1] = "-I"; argv[2] = "-B";
            argv[3] = "-c"; argv[4] = Bootstrap;
            Array.Copy(args, 1, argv, 5, args.Length - 1);
            return Run((PythonMain)Marshal.GetDelegateForFunctionPointer(entry, typeof(PythonMain)), argv);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;

namespace SteamMonitorTray {
    internal sealed class UpdateView {
        public string Mode, Current, Latest, Previous, Status, LastCheck;
        public bool Busy, CanInstall, CanRollback, CanCheck;
    }

    [DataContract]
    internal sealed class EngineResult {
        [DataMember(Name="ok")] public bool Ok { get; set; }
        [DataMember(Name="current")] public string Current { get; set; }
        [DataMember(Name="latest")] public string Latest { get; set; }
        [DataMember(Name="executable")] public string Executable { get; set; }
        [DataMember(Name="error")] public string Error { get; set; }
        public static EngineResult Failure(string code) { return new EngineResult { Error = code }; }
    }

    // Isolate preference and recovery data from the tray v2 settings format.
    [DataContract]
    internal sealed class UpdateRecord {
        [DataMember] public string Id, Executable, Mode = "manual", Current, Latest, Previous, PreviousVersion, Blocked;
        [DataMember] public string Pending, PendingVersion, Result;
        [DataMember] public long LastAttempt, LastCheck;
        [DataMember] public bool Reverting;

        internal bool Due(DateTime now) {
            return (Mode == "notify" || Mode == "auto") &&
                (LastAttempt <= 0 || LastAttempt > now.Ticks || now.Ticks - LastAttempt >= TimeSpan.TicksPerDay);
        }
        internal bool Available { get { return EngineUpdates.Newer(Latest, Current); } }
        internal bool MayAutoInstall { get { return Mode == "auto" && Available && Blocked != Latest; } }
        public void Stage(string next, string version, bool revert) {
            Pending = next; PendingVersion = version; Reverting = revert;
        }
        public void Complete() {
            Previous = Executable; PreviousVersion = Current;
            Executable = Pending; Current = PendingVersion;
            Blocked = Reverting ? PreviousVersion : null;
            Result = Reverting ? "reverted" : "installed";
            Pending = PendingVersion = null; Reverting = false;
        }
        public void Reject() {
            if (!Reverting) Blocked = PendingVersion;
            Result = "aborted"; Pending = PendingVersion = null; Reverting = false;
        }
    }

    internal sealed class EngineUpdates {
        readonly string path;
        readonly List<UpdateRecord> records;
        internal readonly string Root;
        internal readonly string Backup;
        internal bool Available { get; private set; }
        public EngineUpdates(string directory) {
            Root = Path.Combine(directory, "engines");
            Backup = Path.Combine(directory, "settings.before-update.json");
            path = Path.Combine(directory, "engine-updates.json");
            records = new List<UpdateRecord>();
            try {
                if (File.Exists(path)) {
                    records.AddRange(Json.Read<List<UpdateRecord>>(path));
                    if (records.Any(r => r == null || String.IsNullOrEmpty(r.Id)) || records.Select(r => r.Id).Distinct().Count() != records.Count)
                        throw new InvalidDataException();
                }
                Available = true;
            } catch (Exception) {
                // Never overwrite an unreadable file or infer auto-update consent.
                records.Clear();
            }
        }
        public static bool Newer(string left, string right) {
            if (!Valid(left) || !Valid(right)) return false;
            int[] a = left.Split('.').Select(x => Int32.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            int[] b = right.Split('.').Select(x => Int32.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            for (int i=0; i<Math.Max(a.Length,b.Length); i++) {
                int diff = a.ElementAtOrDefault(i) - b.ElementAtOrDefault(i);
                if (diff != 0) return diff > 0;
            }
            return false;
        }
        public static bool Valid(string version) {
            return version != null && Regex.IsMatch(version, @"\A[0-9]{1,8}(\.[0-9]{1,8}){1,3}\z");
        }
        public static bool Same(string a, string b) {
            return !String.IsNullOrEmpty(a) && String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        }
        // settings.json is the commit point. A crash before its atomic replace leaves
        // the old executable active. A crash afterwards only needs bookkeeping.
        public UpdateRecord Find(Profile p) {
            UpdateRecord r = records.FirstOrDefault(item => item.Id == p.Id);
            if (r != null && Same(r.Executable,p.Executable)) return r;
            if (r != null) records.Remove(r);
            r = new UpdateRecord { Id = p.Id, Executable = p.Executable };
            records.Add(r); return r;
        }
        public void Recover(IEnumerable<Profile> profiles) {
            if (!Available || profiles==null) return;
            bool dirty = false;
            foreach (Profile p in profiles) {
                UpdateRecord item = records.FirstOrDefault(r => r.Id == p.Id);
                if (item == null) continue;
                if (!String.IsNullOrEmpty(item.Pending)) {
                    if (Same(item.Pending,p.Executable)) item.Complete();
                    else item.Reject();
                    dirty = true;
                }
                if (!Same(item.Executable,p.Executable)) { records.Remove(item); dirty = true; }
            }
            dirty |= records.RemoveAll(r => !profiles.Any(p => p.Id == r.Id)) > 0;
            if (dirty) Save();
        }
        public bool Save() {
            if (!Available) return false;
            try { Json.Save(path,records); return true; }
            catch (Exception) { return false; }
        }
        public bool Candidate(string executable) {
            if (String.IsNullOrEmpty(executable) || !File.Exists(executable)) return false;
            string full = Path.GetFullPath(executable);
            return full.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && full.EndsWith(@"\Scripts\steam_monitor.exe", StringComparison.OrdinalIgnoreCase);
        }
        public EngineResult Run(string action, string python, Profile profile, string version) {
            try {
                string args = "-I -B " + Native.Quote(Path.Combine(Files.Bin,"EngineUpdate.py")) + " " + action +
                    " --executable " + Native.Quote(profile.Executable) + " --root " + Native.Quote(Root) +
                    " --config " + Native.Quote(profile.ConfigFile) + " --work " + Native.Quote(profile.WorkingDirectory);
                if (action == "prepare") args += " --version " + Native.Quote(version);
                ProcessStartInfo info = new ProcessStartInfo(python,args) {
                    WorkingDirectory = Files.Bin, CreateNoWindow = true, UseShellExecute = false,
                    RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, RedirectStandardError = true
                };
                using (Process process = new Process { StartInfo = info }) {
                    process.Start();
                    process.BeginErrorReadLine();
                    var output = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(action == "prepare" ? 600000 : 120000)) {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        return EngineResult.Failure("timeout");
                    }
                    if (!output.Wait(5000)) return EngineResult.Failure("timeout");
                    EngineResult result = Json.ReadText<EngineResult>(output.Result);
                    if (!result.Ok) return result;
                    if (process.ExitCode != 0 || !Valid(result.Current) || (action != "current" && !Valid(result.Latest)))
                        return EngineResult.Failure("invalid");
                    if (action == "prepare" && (result.Latest != version || !Newer(version,result.Current) || !Candidate(result.Executable)))
                        return EngineResult.Failure("invalid");
                    return result;
                }
            } catch (Exception) { return EngineResult.Failure("failed"); }
        }
    }
}

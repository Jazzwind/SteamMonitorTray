using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

namespace SteamMonitorTray {
    internal sealed partial class TrayContext {
        private EngineUpdates updates;
        private UpdateForm updateWindow;
        private DateTime nextUpdateCheck;
        private readonly HashSet<string> probed = new HashSet<string>();
        private string jobId, jobOperation;
        private Trial trial;
        // Tests supply a synthetic backend and clock. The shipping defaults use
        // only the bundled helper and the system clock.
        internal Func<string,string,Profile,string,EngineResult> EngineJob;
        internal Func<DateTime> UpdateClock = delegate { return DateTime.UtcNow; };
        private enum Stage { Drain, Launch, Assess, Recover }
        private sealed class Trial {
            public Runtime Owner;
            public Profile Original;
            public UpdateRecord Record;
            public Stage Phase;
            public DateTime Deadline, BeforeWrite;
            public string Snapshot;
            public bool Visible, Failed, Notified, Cancel;
        }
        private void InitUpdates() {
            updates = new EngineUpdates(dataRoot);
            EngineJob = updates.Run;
            nextUpdateCheck = UpdateClock().AddSeconds(20);
        }
        private bool Switching(Runtime r) { return trial != null && trial.Owner == r; }
        private bool Eligible(Runtime r) {
            return !quitting && settingsForm == null && !settingsEditing && pendingSwitch == null &&
                batchStarts.Count == 0 && r.Alive && r.Running && r.LaunchedByTray && r.Desired && !r.Stopping && !r.ExitSent;
        }
        private void OpenUpdates() {
            if (quitting) return;
            if (settingsForm != null) { Notice("请先关闭设置窗口。"); return; }
            if (updateWindow == null || updateWindow.IsDisposed) {
                updateWindow = new UpdateForm(settings, ReadUpdate, UpdateCommand);
                updateWindow.FormClosed += delegate { updateWindow = null; };
                updateWindow.Show();
            }
            Native.ShowWindow(updateWindow.Handle,9);
            updateWindow.BringToFront(); updateWindow.Activate(); Native.SetForegroundWindow(updateWindow.Handle);
        }
        private string UpdateStatus(UpdateRecord row, Runtime r) {
            if (!updates.Available) return L.Text("无法保存更新设置，请检查本地目录。");
            if (Switching(r)) {
                if (trial.Notified) return L.Text("切换已暂停，请检查专用会话。");
                if (trial.Phase == Stage.Recover) return L.Text("正在恢复上一版本…");
                if (trial.Phase == Stage.Assess)
                    return L.Text("正在验证新版本，还需 {0} 秒。", Math.Max(0, (int)Math.Ceiling((trial.Deadline - UpdateClock()).TotalSeconds)));
                return L.Text("正在切换版本…");
            }
            if (jobId == row.Id && jobOperation != "current") return jobOperation == "check" ? L.Text("正在检查正式版…") : L.Text("正在安装并验证独立环境，当前监测继续运行。");
            switch (row.Result) {
                case "storage": return L.Text("无法保存更新设置，请检查本地目录。");
                case "unofficial": return L.Text("仅支持官方 PyPI 安装，已跳过自定义版本。");
                case "failed": return L.Text("检查失败，请确认网络和 Python 环境。");
                case "install_failed": return L.Text("安装或兼容性检查失败，原版本未变。");
                case "aborted": return L.Text("上次更新中断，已保留原版本。");
                case "installed": return L.Text("已更新到 {0}。",row.Current);
                case "reverted": return L.Text("已恢复到 {0}，不会自动重试 {1}。",row.Current,row.Blocked);
            }
            if (row.Available) {
                if (!Eligible(r)) return L.Text("请先启动此配置的监测。");
                return row.Blocked == row.Latest ? L.Text("此版本已回退，可手动重试。") : L.Text("发现新版本 {0}。",row.Latest);
            }
            return String.IsNullOrEmpty(row.Latest) ? L.Text("点击“检查更新”以查询正式版。") : L.Text("已是最新正式版。");
        }
        internal UpdateView ReadUpdate(string id) {
            Runtime r;
            if (!runtimes.TryGetValue(id,out r)) return new UpdateView { Mode="manual", Busy=true };
            UpdateRecord row = updates.Find(Switching(r) ? trial.Original : r.Profile);
            if (row.Current == null && jobId == null && trial == null && !quitting && probed.Add(id))
                QueueJob(r,row,"current",false);
            bool busy = jobId != null || trial != null || quitting || !updates.Available;
            bool running = !busy && Eligible(r);
            return new UpdateView {
                Mode = row.Mode, Current = row.Current, Latest = row.Latest, Previous = row.PreviousVersion,
                LastCheck = row.LastCheck > 0 && row.LastCheck <= DateTime.MaxValue.Ticks ?
                    new DateTime(row.LastCheck,DateTimeKind.Utc).ToLocalTime().ToString("g") : "",
                Status = UpdateStatus(row,r), Busy = busy, CanCheck = !busy,
                CanInstall = running && row.Available && row.Result != "unofficial" && row.Result != "failed",
                CanRollback = running && !String.IsNullOrEmpty(row.Previous) && File.Exists(row.Previous)
            };
        }
        internal void UpdateCommand(string id,string action) {
            Runtime r;
            if (quitting || trial != null || jobId != null || !updates.Available || !runtimes.TryGetValue(id,out r)) return;
            UpdateRecord row = updates.Find(r.Profile);
            if (action == "auto" || action == "notify" || action == "manual") {
                string prior = row.Mode;
                row.Mode=action; row.LastAttempt=0;
                if (!updates.Save()) { row.Mode=prior; row.Result="storage"; return; }
                nextUpdateCheck = UpdateClock().AddSeconds(2);
            } else if (action == "check") QueueJob(r,row,"check",false);
            else if (Eligible(r) && action == "install" && row.Available) QueueJob(r,row,"prepare",false);
            else if (Eligible(r) && action == "rollback") {
                if (!File.Exists(row.Previous)) { Notice("找不到上一版本的程序。"); return; }
                BeginTrial(r,row,row.Previous,row.PreviousVersion,true);
            }
        }
        private void QueueJob(Runtime r,UpdateRecord row,string operation,bool scheduled) {
            Profile profile=r.Profile.Copy();
            string python=settings.PythonPath, version=row.Latest;
            SessionClient owner=r.Client;
            jobId=row.Id; jobOperation=operation;
            if (operation=="check") {
                row.LastAttempt=UpdateClock().Ticks;
                if (!updates.Save()) { jobId=null; row.Result="storage"; return; }
            }
            ThreadPool.QueueUserWorkItem(delegate {
                EngineResult result;
                try { result=EngineJob(operation,python,profile,version); }
                catch (Exception) { result=EngineResult.Failure("failed"); }
                try {
                    dispatcher.BeginInvoke((Action)delegate {
                        jobId=null;
                        if (quitting || dispatcher.IsDisposed || !runtimes.ContainsKey(row.Id) || r.Profile.Id != row.Id ||
                            r.Profile.Executable != profile.Executable || r.Profile.ConfigFile != profile.ConfigFile ||
                            r.Profile.EnvFile != profile.EnvFile || r.Profile.WorkingDirectory != profile.WorkingDirectory ||
                            settings.PythonPath != python || updates.Find(r.Profile)!=row) return;
                        if (operation=="current") {
                            if (result.Ok) row.Current=result.Current;
                            return;
                        }
                        if (!result.Ok) {
                            row.Result = result.Error == "unofficial" ? "unofficial" : operation=="prepare" ? "install_failed" : "failed";
                            if (operation=="check") row.Latest=null;
                            else if (result.Error!="network" && result.Error!="timeout") row.Blocked=version;
                            Files.Log(row.Id,"EngineUpdate."+row.Result);
                            updates.Save();
                            if (operation=="prepare" || (scheduled && row.Result=="unofficial")) Notice(UpdateStatus(row,r));
                            return;
                        }
                        if (operation=="check") {
                            row.Current=result.Current; row.Latest=result.Latest; row.LastCheck=UpdateClock().Ticks;
                            row.Result="checked";
                            if (!updates.Save()) { row.Result="storage"; return; }
                            if (scheduled && row.MayAutoInstall && Eligible(r) && r.Client==owner)
                                QueueJob(r,row,"prepare",true);
                            else if (scheduled && row.Available && row.Latest!=row.Blocked)
                                Notice(L.Text("发现新版本 {0}。",row.Latest));
                        } else if (Eligible(r) && r.Client==owner && result.Current==row.Current && result.Latest==version &&
                                   updates.Candidate(result.Executable)) {
                            BeginTrial(r,row,result.Executable,version,false);
                        } else { row.Result="install_failed"; updates.Save(); Notice(UpdateStatus(row,r)); }
                    });
                } catch (InvalidOperationException) { }
            });
        }
        private void BeginTrial(Runtime r,UpdateRecord row,string exe,string version,bool revert) {
            try {
                if (!Eligible(r) || !File.Exists(exe) || !File.Exists(r.Profile.Executable) || !EngineUpdates.Valid(version) ||
                    EngineUpdates.Same(exe,r.Profile.Executable)) throw new InvalidDataException();
                Inspection original=Validation.Inspect(r.Profile,settings.PythonPath);
                Json.Save(updates.Backup,settings);
                row.Stage(exe,version,revert);
                if (!updates.Save()) { row.Reject(); row.Result="storage"; Notice(UpdateStatus(row,r)); return; }
                trial=new Trial { Owner=r, Original=r.Profile, Record=row, Phase=Stage.Drain,
                    Snapshot=original.Outputs.FirstOrDefault(p => p.EndsWith("_games.json",StringComparison.OrdinalIgnoreCase)),
                    Visible=Native.IsWindowVisible(r.Client.Window) && !Native.IsIconic(r.Client.Window),
                    Deadline=UpdateClock().AddSeconds(settings.StopTimeoutSeconds) };
                Stop(r);
            } catch (Exception) {
                if (trial != null) { trial.Failed=true; return; }
                row.Result="install_failed"; updates.Save(); Notice(UpdateStatus(row,r));
            }
        }
        private void UpdateTraffic(Runtime r,Wire message) {
            if (!Switching(r)) return;
            if (trial.Phase == Stage.Assess || trial.Phase == Stage.Launch) {
                // Never turn a user's explicit Ctrl+C into a silent restart.
                if (message.Kind=="Interrupted") trial.Cancel=true;
                if (message.Kind=="Stopped" || message.Kind=="SessionEnded" || message.Kind=="Fault" ||
                    message.Kind=="Busy" || message.Kind=="Interrupted") trial.Failed=true;
            }
            if (message.Kind=="Busy") trial.Deadline=UpdateClock();
        }
        private void StopRequested(Runtime r) {
            if (Switching(r)) {
                trial.Cancel=true;
                trial.Notified=false;
                trial.Deadline=UpdateClock().AddSeconds(settings.StopTimeoutSeconds);
            }
            Stop(r);
        }
        private void RestoreEngine(Trial t) {
            Runtime r=t.Owner;
            t.Record.Reject(); updates.Save();
            r.Profile=t.Original; trial=null;
            if (!t.Cancel && !quitting) {
                r.RestoreVisible=t.Visible; Start(r,true);
                Notice(L.Text("上次更新中断，已保留原版本。"));
            }
            Files.Log(r.Profile.Id,"EngineUpdate.Reverted");
        }
        private void FinishTrial(Trial t) {
            // Keep persistent settings on the last known good path for the entire trial.
            string old=t.Original.Executable;
            t.Original.Executable=t.Record.Pending;
            try { SaveSettings(); }
            catch (Exception) { t.Original.Executable=old; t.Failed=true; return; }
            t.Owner.Profile=t.Original;
            t.Record.Complete(); trial=null;
            if (!updates.Save()) Notice("无法保存更新设置，请检查本地目录。");
            t.Owner.Client.Send("Accepted");
            Files.Log(t.Record.Id,"EngineUpdate.Committed");
            Notice(UpdateStatus(t.Record,t.Owner));
        }
        private void ProgressTrial(Trial t,DateTime now) {
            Runtime r=t.Owner;
            if (t.Phase==Stage.Launch || t.Phase==Stage.Assess) {
                if (!r.Alive || t.Cancel || !r.Desired) t.Failed=true;
                if (!t.Failed && t.Phase==Stage.Launch) {
                    if (r.Running) { t.Phase=Stage.Assess; t.Deadline=now.AddSeconds(120); }
                    else if (now>=t.Deadline) t.Failed=true;
                }
                if (!t.Failed && t.Phase==Stage.Assess && now>=t.Deadline) {
                    if (r.Running && !r.Stopping && (t.Snapshot==null || File.GetLastWriteTimeUtc(t.Snapshot)>t.BeforeWrite))
                        FinishTrial(t);
                    else t.Failed=true;
                }
                if (!t.Failed) return;
                t.Phase=Stage.Recover; t.Deadline=now.AddSeconds(settings.StopTimeoutSeconds);
                Stop(r);
            }
            if (r.Alive) {
                if (!r.Running && !r.StartSent && r.Prompt && !r.ExitSent && !t.Notified)
                    r.ExitSent=r.Client.Send("Exit");
                if (now>=t.Deadline && !t.Notified) {
                    // A busy shell or unsent input belongs to the user. Never kill it
                    // or launch a competing writer. Resume only once it has exited.
                    t.Notified=true; t.Failed=true; r.Client.Send("Show"); Notice("切换已暂停，请检查专用会话。");
                }
                return;
            }
            if (t.Phase==Stage.Recover || t.Cancel || t.Failed) { RestoreEngine(t); return; }
            t.Phase=Stage.Launch;
            t.Deadline=now.AddSeconds(Math.Max(45,settings.StopTimeoutSeconds));
            if (t.Snapshot!=null) t.BeforeWrite=File.GetLastWriteTimeUtc(t.Snapshot);
            r.Profile=t.Original.Copy(); r.Profile.Executable=t.Record.Pending;
            r.RestoreVisible=t.Visible; Start(r,true);
        }
        private void TickUpdates() {
            if (quitting) return;
            DateTime now=UpdateClock();
            if (trial!=null) {
                try { ProgressTrial(trial,now); }
                catch (Exception) { if (trial!=null) trial.Failed=true; }
                return;
            }
            if (!updates.Available || jobId!=null || settingsForm!=null || now<nextUpdateCheck) return;
            nextUpdateCheck=now.AddMinutes(1);
            foreach (Runtime r in Ordered) {
                UpdateRecord item=updates.Find(r.Profile);
                if (item.Due(now) && (item.Mode!="auto" || Eligible(r))) {
                    QueueJob(r,item,"check",true); break;
                }
            }
        }
    }
}

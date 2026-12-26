using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using SteamMonitorTray;

internal static class UpdateTests {
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception("Update test: " + name);
        Console.WriteLine("PASS "+name);
    }
    static void Wait(Func<bool> done, string name) {
        Stopwatch sw=Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds<50) {
            Application.DoEvents();
            if (done()) { Check(true,name); return; }
            Thread.Sleep(25);
        }
        throw new Exception("Timed out: "+name);
    }
    public static void Offline(string root) {
        Check(EngineUpdates.Newer("2.10","2.9") && EngineUpdates.Newer("3.0","2.10.1"),"numeric version order");
        Check(!EngineUpdates.Newer("2.2.0","2.2") && !EngineUpdates.Newer("2.3rc1","2.2") &&
            !EngineUpdates.Newer("2.3","3.1") && !EngineUpdates.Newer("x","3.1"),"exclude downgrade, prerelease and invalid");
        var dir=Path.Combine(root,"metadata");
        var p=new Profile { Executable="first" };
        var updates=new EngineUpdates(dir);
        UpdateRecord row=updates.Find(p);
        DateTime now=DateTime.UtcNow;
        Check(!row.Due(now),"no implicit checks");
        row.Mode="notify"; row.LastAttempt=now.Ticks;
        Check(!row.Due(now.AddHours(23)) && row.Due(now.AddHours(24)),"daily interval across restarts");
        row.Mode="auto"; row.Current="2.2"; row.Latest="2.3";
        Check(row.MayAutoInstall,"opted in");
        row.Stage("second","2.3",false);
        Check(updates.Save(),"persist pending trial");
        var interrupted=new EngineUpdates(dir); interrupted.Recover(new[]{p});
        row=interrupted.Find(p);
        Check(row.Current=="2.2" && row.Blocked=="2.3" && !row.MayAutoInstall && row.Pending==null,"pre-commit interruption blocks retrial");
        row.Latest="2.4";
        Check(row.MayAutoInstall,"new release is eligible after failure");
        row.Stage("third","2.4",false); interrupted.Save();
        p.Executable="third";
        var committed=new EngineUpdates(dir); committed.Recover(new[]{p});
        row=committed.Find(p);
        Check(row.Current=="2.4" && row.Previous=="first" && row.PreviousVersion=="2.2" && row.Pending==null,"post-commit recovery retains fallback");
        row.Stage(row.Previous,row.PreviousVersion,true); row.Complete();
        Check(row.Current=="2.2" && row.Blocked=="2.4" && !row.MayAutoInstall,"rollback cannot trigger upgrade loop");
        p.Executable="custom";
        Check(committed.Find(p).Mode=="manual","external change resets consent");
        File.WriteAllText(Path.Combine(dir,"engine-updates.json"),"not json");
        var broken=new EngineUpdates(dir);
        Check(!broken.Available && !broken.Save() && File.ReadAllText(Path.Combine(dir,"engine-updates.json"))=="not json","preserve unreadable settings");
        string outside=Path.Combine(root,"test.exe"); File.WriteAllText(outside,"");
        Check(!updates.Candidate(outside),"candidate outside isolated root rejected");
    }

    internal static string InstallFixture(string python, string target, string version, bool withUser = false) {
        DirectoryInfo folder = new DirectoryInfo(Files.Bin);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "tests", "launcher_fixture.py")))
            folder = folder.Parent;
        if (folder == null) throw new Exception("Missing tests/launcher_fixture.py");
        string script = Path.Combine(folder.FullName, "tests", "launcher_fixture.py");
        var info = new ProcessStartInfo(python, "-I -B " + Native.Quote(script) + " " +
            Native.Quote(target) + " --version " + version + (withUser ? " --with-user" : "")) {
            UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=folder.FullName
        };
        using (Process process = Process.Start(info)) {
            if (!process.WaitForExit(240000) || process.ExitCode != 0)
                throw new Exception("Failed to install synthetic wheel " + version);
        }
        string path = Path.Combine(target, "Scripts", "steam_monitor.exe");
        Check(File.Exists(path) && File.Exists(Path.Combine(target, "pyvenv.cfg")) &&
            File.Exists(Path.Combine(target, "Lib", "site-packages", "steam_monitor-"+version+".dist-info", "RECORD")),
            "offline pip fixture " + version);
        return path;
    }
    static bool Alive(int id) {
        try { using (Process process = Process.GetProcessById(id)) return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }
    static string[][] Images(string work) {
        return File.ReadAllLines(Path.Combine(work, "fixture.images")).Select(line => line.Split('\t')).ToArray();
    }
    // Don't deny write access when the next worker opens its append-only log.
    internal static string[] ReadFixture(string path) {
        if (!File.Exists(path)) return new string[0];
        using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(stream))
            return reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }
    internal static readonly string MonitorPath = Path.Combine(Files.Bin, "SteamMonitorTray.Monitor.exe");
    internal static bool SingleWorker(string[] row) {
        // Columns 3 and 6 count standalone launchers and Python images.
        // Column 5 lists every monitor PID attached to this console.
        return row.Length == 9 && row[3] == "0" && row[6] == "0" && row[5] == row[0] &&
            EngineUpdates.Same(row[1], MonitorPath);
    }
    static bool MatchesEnvironment(string[] row, string expected) {
        return SingleWorker(row) && EngineUpdates.Same(row[4], expected) &&
            EngineUpdates.Same(row[2], Path.Combine(Path.GetDirectoryName(expected), "python.exe")) &&
            EngineUpdates.Same(row[7], Path.GetDirectoryName(Path.GetDirectoryName(expected))) &&
            EngineUpdates.Same(row[8], Path.ChangeExtension(expected, null));
    }
    static void CheckWriter(string work, int number, string expected) {
        string[][] rows = Images(work);
        Check(rows.Length == number && !File.Exists(Path.Combine(work,"fixture.overlap")),
            "exclusive fixture writer " + number);
        string[] current = rows.Last();
        int pid = Int32.Parse(current[0]);
        Check(MatchesEnvironment(current, expected),
            "one built monitor host, bound interpreter, prefix and original entry point " + number);
        using (Process process = Process.GetProcessById(pid)) {
            Check(EngineUpdates.Same(process.MainModule.FileName,MonitorPath) &&
                File.ReadAllText(Path.Combine(work,"fixture.active")) == current[0],
                "writer image independently confirmed for PID " + pid);
        }
        Check(!rows.Take(number-1).Select(row=>Int32.Parse(row[0])).Where(id=>id!=pid).Any(Alive),
            "no surviving monitor hosts from previous trials");
    }

    // Exercise dedicated consoles, Ctrl+C, file leases and the real session bridge.
    // Two pip installations provide genuine launcher metadata. Only release selection,
    // trial time and the remote update backend are simulated.
    public static void Sessions(string root) {
        string dir=Path.Combine(root,"tray"), work=Path.Combine(root,"fixture");
        Directory.CreateDirectory(work);
        Settings s=Settings.Defaults();
        s.PythonPath=Environment.GetEnvironmentVariable("SMT_FIXTURE_PYTHON") ?? s.PythonPath;
        s.LaunchMode="AlwaysTray"; s.Language="zh-Hans";
        string config=Path.Combine(work,"fixture.conf");
        string original="TARGET_STEAM_ID='fixture'\nFILE_SUFFIX='fixture'\nSTEAM_STATUS_FILE='state.json'\n";
        File.WriteAllText(config,original);
        string first=InstallFixture(s.PythonPath, Path.Combine(root,"original"), "2.2");
        string engine=InstallFixture(s.PythonPath, Path.Combine(dir,"engines","candidate"), "2.3");
        Profile p=new Profile { Name="Synthetic", WorkingDirectory=work, ConfigFile=config, EnvFile="", Executable=first };
        s.Profiles.Add(p);
        string save=Path.Combine(dir,"settings.json"), starts=Path.Combine(work,"fixture.starts");
        var updates=new EngineUpdates(dir);
        Profile candidate=p.Copy(); candidate.Executable=engine;
        Check(updates.Run("current",s.PythonPath,p,null).Current=="2.2" &&
            updates.Run("current",s.PythonPath,candidate,null).Current=="2.3" &&
            updates.Candidate(engine) && !updates.Candidate(first), "offline updater still identifies both original pip paths");
        Check(updates.Run("prepare",s.PythonPath,p,"2.2").Error=="not_newer",
            "updater rejects same-version preparation before network access");
        var startup=new StartupRegistration(Path.Combine(dir,"test.lnk"),Path.Combine(Files.Bin,"SteamMonitorTray.exe"),
            @"Software\SteamMonitorTray\Tests","test.lnk");
        var context=new TrayContext(s,true,dir,startup);
        Func<int> count=delegate { return ReadFixture(starts).Length; };
        TimeSpan offset=TimeSpan.Zero;
        context.UpdateClock=delegate { return DateTime.UtcNow.Add(offset); };
        int checks=0,prepares=0;
        bool incompatible=false;
        string latest="2.3";
        context.EngineJob=delegate(string action,string python,Profile profile,string version) {
            if (action=="check") Interlocked.Increment(ref checks);
            if (action=="prepare") Interlocked.Increment(ref prepares);
            if (action=="prepare" && incompatible) return EngineResult.Failure("incompatible");
            return new EngineResult { Ok=true, Current=profile.Executable==first?"2.2":"2.3", Latest=latest, Executable=action=="prepare"?engine:profile.Executable };
        };
        Func<UpdateView> read=delegate { return context.ReadUpdate(p.Id); };
        Func<string> persisted=delegate { return Json.Read<Settings>(save).Profiles[0].Executable; };
        Func<bool> assessing=delegate { return read().Status.Contains("120") || read().Status.Contains("119") || read().Status.Contains("118"); };
        try {
            Wait(delegate {return count()==1 && !read().Busy;},"started original without automatic checks");
            CheckWriter(work,1,first);
            Check(checks==0 && context.CreateMenuSnapshot().Items.Any(x=>x.Key=="EngineUpdates"),"manual default and menu");
            context.UpdateCommand(p.Id,"notify"); offset+=TimeSpan.FromSeconds(5);
            Wait(delegate {return checks==1 && read().CanInstall;},"notify mode checks, never installs");
            Check(prepares==0 && count()==1,"read-only check");
            context.UpdateCommand(p.Id,"auto"); offset+=TimeSpan.FromSeconds(5);
            Wait(delegate {return count()==2 && assessing();},"automatic handover starts trial");
            CheckWriter(work,2,engine);
            Check(persisted()==first && File.ReadAllText(Path.Combine(work,"fixture.cleanup")).Contains("count=1"),"old setting retained and previous writer drained");
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return !read().Busy && persisted()==engine && read().CanRollback;},"healthy trial committed");
            context.UpdateCommand(p.Id,"rollback");
            Wait(delegate {return count()==3 && assessing();},"manual rollback starts previous executable");
            CheckWriter(work,3,first);
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return !read().Busy && persisted()==first;},"manual rollback committed");
            offset+=TimeSpan.FromDays(2);
            Wait(delegate {return checks==3 && !read().Busy;},"daily recheck");
            Check(prepares==1 && count()==3,"rolled back release suppressed");
            latest="2.4";
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(engine),"fail.fixture"),"");
            offset+=TimeSpan.FromDays(2);
            Wait(delegate {return count()>=5 && !read().Busy && read().CanInstall;},"early exit restores previous monitor");
            CheckWriter(work,5,first);
            Check(persisted()==first && File.ReadAllText(config)==original && count()==5,"one recovery, config unchanged");
            offset+=TimeSpan.FromDays(2);
            Wait(delegate {return checks==5 && !read().Busy;},"failed release checked without installation");
            Check(prepares==2 && count()==5,"automatic retry loop prevented");
            latest="2.5"; incompatible=true; offset+=TimeSpan.FromDays(2);
            Wait(delegate {return checks==6 && prepares==3 && !read().Busy;},"incompatible candidate rejected");
            offset+=TimeSpan.FromDays(2);
            Wait(delegate {return checks==7 && !read().Busy;},"later check after incompatibility");
            Check(prepares==3 && count()==5,"no disruption or repeated incompatible installation");
            string bad=Path.Combine(Path.GetDirectoryName(engine),"fail.fixture");
            File.Delete(bad);
            incompatible=false; latest="2.6";
            File.WriteAllText(config,"TARGET_STEAM_ID='12345'\nGAMES_LIBRARY_CHECK=True\n");
            offset+=TimeSpan.FromDays(2);
            Wait(delegate {return count()==6 && assessing();},"trial with games tracking enabled");
            CheckWriter(work,6,engine);
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return count()==7 && !read().Busy && read().CanInstall;},"missing snapshot triggers live rollback");
            CheckWriter(work,7,first);
            Check(persisted()==first,"old executable still selected after stale snapshot");
            latest="2.7"; offset+=TimeSpan.FromDays(2);
            Wait(delegate {return count()==8 && assessing();},"fresh candidate after failed trial");
            CheckWriter(work,8,engine);
            File.WriteAllText(Path.Combine(work,"steam_12345_games.json"),"{\"appids\":[],\"game_count\":0}");
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return !read().Busy && persisted()==engine;},"updated snapshot accepts candidate");
            context.UpdateCommand(p.Id,"rollback");
            Wait(delegate {return count()==9 && assessing();},"rollback trial before explicit stop");
            CheckWriter(work,9,first);
            context.CreateMenuSnapshot().Items.First(x=>x.Key=="StopAll").Invoke();
            Wait(delegate {return !read().Busy && !read().CanInstall && !read().CanRollback;},"explicit stop cancels trial");
            Check(persisted()==engine && count()==9,"user stop did not restart either version");
        } finally {
            context.CreateMenuSnapshot().Items.First(x=>x.Key=="Quit").Invoke();
            Wait(delegate { return !Directory.GetFiles(Path.Combine(dir,"sessions"),"*.json").Any(); },"no leftover update sessions");
        }
        string[][] images=Images(work);
        Wait(delegate {return !images.Select(row=>Int32.Parse(row[0])).Any(Alive);},"all fixture monitor hosts exited");
        string[] expected = { first, engine, first, engine, first, engine, first, engine, first };
        Check(images.Length==expected.Length && images.Select((row,i)=>MatchesEnvironment(row,expected[i])).All(ok=>ok),
            "every launch used the built monitor host and correct environment, including the early failure");
        Check(!File.Exists(Path.Combine(work,"fixture.active")) && !File.Exists(Path.Combine(work,"fixture.overlap")) &&
            File.ReadAllLines(Path.Combine(work,"fixture.stops")).SequenceEqual(
                images.Where((row,index)=>index!=3).Select(row=>row[0])),
            "no duplicate writer, no surviving writer and Ctrl+C cleanup for every normal stop");
        Check(persisted()==engine && updates.Run("current",s.PythonPath,p,null).Current=="2.3",
            "committed path still resolves through actual pip metadata after trial cancellation");
    }
}

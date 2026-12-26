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

    // Real tray, dedicated consoles, Ctrl+C, file leases and session bridge.
    // Only PyPI, package installation and elapsed trial time are simulated.
    public static void Sessions(string root) {
        string dir=Path.Combine(root,"tray"), work=Path.Combine(root,"fixture");
        Directory.CreateDirectory(work);
        Settings s=Settings.Defaults();
        s.LaunchMode="AlwaysTray"; s.Language="zh-Hans";
        string config=Path.Combine(work,"fixture.conf");
        string original="TARGET_STEAM_ID='fixture'\nFILE_SUFFIX='fixture'\nSTEAM_STATUS_FILE='state.json'\n";
        File.WriteAllText(config,original);
        string fake=Path.Combine(Files.Bin,"FakeMonitor.exe");
        Profile p=new Profile { Name="Synthetic", WorkingDirectory=work, ConfigFile=config, EnvFile="", Executable=fake };
        s.Profiles.Add(p);
        string save=Path.Combine(dir,"settings.json"), starts=Path.Combine(work,"fixture.starts");
        string engine=Path.Combine(dir,"engines","candidate","Scripts","steam_monitor.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(engine)); File.Copy(fake,engine);
        var startup=new StartupRegistration(Path.Combine(dir,"test.lnk"),fake,@"Software\SteamMonitorTray\Tests","test.lnk");
        var context=new TrayContext(s,true,dir,startup);
        Func<int> count=delegate { return File.Exists(starts) ? File.ReadAllLines(starts).Length : 0; };
        TimeSpan offset=TimeSpan.Zero;
        context.UpdateClock=delegate { return DateTime.UtcNow.Add(offset); };
        int checks=0,prepares=0;
        bool incompatible=false;
        string latest="2.3";
        context.EngineJob=delegate(string action,string python,Profile profile,string version) {
            if (action=="check") Interlocked.Increment(ref checks);
            if (action=="prepare") Interlocked.Increment(ref prepares);
            if (action=="prepare" && incompatible) return EngineResult.Failure("incompatible");
            return new EngineResult { Ok=true, Current=profile.Executable==fake?"2.2":"2.3", Latest=latest, Executable=action=="prepare"?engine:profile.Executable };
        };
        Func<UpdateView> read=delegate { return context.ReadUpdate(p.Id); };
        Func<string> persisted=delegate { return Json.Read<Settings>(save).Profiles[0].Executable; };
        Func<bool> assessing=delegate { return read().Status.Contains("120") || read().Status.Contains("119") || read().Status.Contains("118"); };
        try {
            Wait(delegate {return count()==1 && !read().Busy;},"started original without automatic checks");
            Check(checks==0 && context.CreateMenuSnapshot().Items.Any(x=>x.Key=="EngineUpdates"),"manual default and menu");
            context.UpdateCommand(p.Id,"notify"); offset+=TimeSpan.FromSeconds(5);
            Wait(delegate {return checks==1 && read().CanInstall;},"notify mode checks, never installs");
            Check(prepares==0 && count()==1,"read-only check");
            context.UpdateCommand(p.Id,"auto"); offset+=TimeSpan.FromSeconds(5);
            Wait(delegate {return count()==2 && assessing();},"automatic handover starts trial");
            Check(persisted()==fake && File.Exists(Path.Combine(work,"fixture.cleanup")),"old setting retained and previous writer drained");
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return !read().Busy && persisted()==engine && read().CanRollback;},"healthy trial committed");
            context.UpdateCommand(p.Id,"rollback");
            Wait(delegate {return count()==3 && assessing();},"manual rollback starts previous executable");
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return !read().Busy && persisted()==fake;},"manual rollback committed");
            offset+=TimeSpan.FromDays(2);
            Wait(delegate {return checks==3 && !read().Busy;},"daily recheck");
            Check(prepares==1 && count()==3,"rolled back release suppressed");
            latest="2.4";
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(engine),"fail.fixture"),"");
            offset+=TimeSpan.FromDays(2);
            Wait(delegate {return count()>=5 && !read().Busy && read().CanInstall;},"early exit restores previous monitor");
            Check(persisted()==fake && File.ReadAllText(config)==original && count()==5,"one recovery, config unchanged");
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
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return count()==7 && !read().Busy && read().CanInstall;},"missing snapshot triggers live rollback");
            Check(persisted()==fake,"old executable still selected after stale snapshot");
            latest="2.7"; offset+=TimeSpan.FromDays(2);
            Wait(delegate {return count()==8 && assessing();},"fresh candidate after failed trial");
            File.WriteAllText(Path.Combine(work,"steam_12345_games.json"),"{\"appids\":[],\"game_count\":0}");
            offset+=TimeSpan.FromSeconds(121);
            Wait(delegate {return !read().Busy && persisted()==engine;},"updated snapshot accepts candidate");
            context.UpdateCommand(p.Id,"rollback");
            Wait(delegate {return count()==9 && assessing();},"rollback trial before explicit stop");
            context.CreateMenuSnapshot().Items.First(x=>x.Key=="StopAll").Invoke();
            Wait(delegate {return !read().Busy && !read().CanInstall && !read().CanRollback;},"explicit stop cancels trial");
            Check(persisted()==engine && count()==9,"user stop did not restart either version");
        } finally {
            context.CreateMenuSnapshot().Items.First(x=>x.Key=="Quit").Invoke();
            Wait(delegate { return !Directory.GetFiles(Path.Combine(dir,"sessions"),"*.json").Any(); },"no leftover update sessions");
        }
    }
}

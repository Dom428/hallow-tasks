// Hallow Tasks 1.8 tests: Services in plain words. Everything here runs on made-up services (FakeServices) and a stand-in for the
// elevated helper that only records what it was asked and runs the helper's own code on the made-up services - never a real UAC
// prompt, and no real service is ever started, stopped or changed. The real service list is only READ (and compared before / after).
// The built-in table, the protected lists (Windows' core and security, anti-cheat, needed by running services), the recommendations,
// the filters, startup type changes, Undo and Put everything back (one elevated request each), the changes file, the helper's
// checks, the dialogs' wording and the dialogs themselves (Tasks' own windows, Cancel first), and the test copy's pipe.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace HallowTasks.Tests
{
    public static partial class Run
    {
        static void V18()
        {
            var before = RealServicesSnapshot();
            V18Catalog(); V18Guard(); V18Badges(); V18Desk(); V18Helper(); V18Dialogs(); V18Copy(); V18Real();
            Ok(RealServicesSnapshot() == before, "1.8: every real service's startup type is exactly as before (read-only check)");
        }
        static string RealServicesSnapshot()
        {
            try { return string.Join("\n", new WindowsServices().List().Select(s => s.Name + "|" + s.StartCode + "|" + s.Delayed)); } catch (Exception e) { return e.Message; }
        }
        static ServiceInfo Svc(List<ServiceInfo> l, string n) { return l.First(x => x.Name == n); }

        static void V18Catalog()
        {
            var all = ServiceCatalog.All.ToList();
            Ok(ServiceCatalog.Count >= 300, "the built-in table knows " + ServiceCatalog.Count + " services (at least 300)");
            Ok(all.All(e => !string.IsNullOrWhiteSpace(e.Friendly) && !string.IsNullOrWhiteSpace(e.What) && "cmwalp".Contains(e.Kind) && e.Kind.Length == 1), "every entry has a friendly name, a line on what it does and a kind");
            Ok(all.GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).All(gr => gr.Count() == 1), "no service is in the table twice");
            Ok(all.Where(e => e.Kind == "p" || e.Kind == "l").All(e => e.App != null), "third-party entries name their app");
            Ok(all.All(e => e.What.Length <= 100 && !e.What.EndsWith(".")), "the lines are short, one line each");
            var p = ServiceCatalog.Find("CDPUserSvc_4a1b2"); Ok(p != null && p.Friendly.StartsWith("Connected Devices"), "per-user services (\"_4a1b2\") are found");
            var g = ServiceCatalog.Find("GoogleUpdaterService141.0.7340.0"); Ok(g != null && g.Kind == "m" && g.App == "Google Chrome", "updaters with a version in the name are found");
            Ok(ServiceCatalog.Find("rpcss") != null && ServiceCatalog.Find("rpcss").Kind == "c", "names match without case");
            Ok(ServiceCatalog.Find("SomethingMadeUp") == null, "an unknown service isn't guessed");
            // unknown services keep their own name and the first sentence of their own description
            var l = new List<ServiceInfo> { new ServiceInfo { Name = "ContosoSvc", Display = "Contoso Helper", Description = "Keeps Contoso's widgets in sync with the cloud. It also does other things that are long." } };
            ServiceCatalog.Enrich(l);
            Ok(l[0].Friendly == "Contoso Helper" && l[0].What == "Keeps Contoso's widgets in sync with the cloud", "an unknown service: its own name and the first sentence of its description (" + l[0].What + ")");
            Ok(ServiceCatalog.ShortCompany("NVIDIA Corporation") == "NVIDIA" && ServiceCatalog.ShortCompany("Electronic Arts, Inc.") == "Electronic Arts" && ServiceCatalog.ShortCompany("Razer USA Ltd.") == "Razer USA", "publishers in short");
            Ok(ServiceRules.ExePath("\"C:\\Program Files\\A B\\x.exe\" /svc") == @"C:\Program Files\A B\x.exe" && ServiceRules.ExePath(@"C:\Windows\system32\svchost.exe -k netsvcs -p").EndsWith(@"system32\svchost.exe"), "the program of a service's command line");
            Ok(!ServiceRules.IsMicrosoft(@"C:\Windows\System32\DriverStore\FileRepository\nv_dispi\NVDisplay.Container.exe", null), "drivers' own services in DriverStore aren't Microsoft's by their folder");
        }

        static void V18Guard()
        {
            var f = new FakeServices(); var l = f.List(); ServiceCatalog.Enrich(l);
            // Windows' core and security: always refused, whatever Settings says
            foreach (var n in new[] { "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "WinDefend", "mpssvc", "BFE", "EventLog", "Winmgmt", "CryptSvc", "wuauserv", "BITS", "UsoSvc", "TrustedInstaller", "Appinfo", "Dnscache", "AudioSrv", "SecurityHealthService", "wscsvc", "WdNisSvc", "SamSs", "Power", "PlugPlay" })
            {
                var s = new ServiceInfo { Name = n, Microsoft = true, Status = "Stopped" }; ServiceCatalog.Enrich(new List<ServiceInfo> { s });
                Ok(ServiceGuard.IsCore(s) && ServiceGuard.WhyNot(s, true) != null && ServiceGuard.WhyNot(s, true).StartsWith("Windows needs this"), "Windows' core / security, refused even with Settings' switch on: " + n);
            }
            Ok(ServiceGuard.Hard(new ServiceInfo { Name = "ContosoAV", LaunchProtected = true }) != null, "anything Windows launches protected (antimalware) is refused");
            // anti-cheat: by name, by its program, by the table
            foreach (var n in new[] { "EasyAntiCheat", "EasyAntiCheat_EOS", "EasyAntiCheat_Game123", "BEService", "BEService_dayz", "vgc", "vgk", "AntiCheatExpert Service", "ACE-BASE", "FACEIT", "FACEITService", "PnkBstrA", "ESEADriver2", "EAAntiCheatService", "mhyprot2", "xhunter1" })
            {
                var s = new ServiceInfo { Name = n, Status = "Running" }; ServiceCatalog.Enrich(new List<ServiceInfo> { s });
                Ok(ServiceGuard.WhyNot(s, true) != null && ServiceGuard.WhyNot(s, true).StartsWith("That's anti-cheat"), "anti-cheat, refused: " + n);
            }
            var byExe = new ServiceInfo { Name = "SomeGameProtect", Program = "\"C:\\Program Files\\AntiCheatExpert\\SGuard\\x64\\SGuardSvc64.exe\"" }; ServiceCatalog.Enrich(new List<ServiceInfo> { byExe });
            Ok(ServiceGuard.Hard(byExe) != null && ServiceGuard.Hard(byExe).StartsWith("That's anti-cheat"), "an unknown service whose program is anti-cheat (SGuardSvc64.exe): refused");
            // needed by running services: refused, with who needs it; once they stop, it's fine
            var razer = Svc(l, "Razer Synapse Service");
            var why = ServiceGuard.WhyNot(razer, true);
            Ok(why != null && why.Contains("Razer Chroma SDK") && why.StartsWith("Other services need it and are running"), "a running service that a running service needs: refused, says who - " + why);
            Ok(ServiceGuard.WhyNot(Svc(l, "Razer Chroma SDK Service"), false) == null, "...the one that needs it may be changed");
            f.Stop("Razer Chroma SDK Service"); var l2 = f.List(); ServiceCatalog.Enrich(l2);
            Ok(ServiceGuard.WhyNot(Svc(l2, "Razer Synapse Service"), false) == null && Svc(l2, "Razer Synapse Service").Dependents.Contains("Razer Chroma SDK Service"), "...and once that one is stopped, it isn't refused any more (still listed as needed by it)");
            // Microsoft's own: only the ones the table calls safe to set to Manual, unless Settings says all
            Ok(ServiceGuard.WhyNot(Svc(l, "Spooler"), false) == ServiceGuard.MicrosoftWhy && ServiceGuard.WhyNot(Svc(l, "Spooler"), true) == null, "Microsoft's Print Spooler: leave alone, unless Settings lets you change Microsoft's services");
            Ok(ServiceGuard.WhyNot(Svc(l, "DiagTrack"), false) == null && ServiceGuard.WhyNot(Svc(l, "MapsBroker"), false) == null, "Microsoft's ones marked Safe to set to Manual may be changed with the switch off");
            Ok(ServiceGuard.WhyNot(Svc(l, "Steam Client Service"), false) == null && ServiceGuard.WhyNot(Svc(l, "NVDisplay.ContainerLocalSystem"), false) == null, "third-party services may be changed");
            // one action at a time
            var obs = Svc(l, "OBS Virtual Camera");
            Ok(ServiceGuard.Op(obs, "start", null).StartsWith("It's disabled") && ServiceGuard.Op(obs, "type", "disabled").StartsWith("It's already Disabled") && ServiceGuard.Op(obs, "type", "manual") == null, "a disabled service: Start off (set its startup type first), Disabled already, Manual allowed");
            Ok(ServiceGuard.Op(obs, "stop", null) == "It isn't running." && ServiceGuard.Op(Svc(l, "LGHUBUpdaterService"), "start", null) == "It's already running.", "stop when stopped / start when running: off");
            Ok(ServiceGuard.Op(obs, "type", "fast") != null && ServiceGuard.Op(obs, "delete", null) != null, "only the four startup types; nothing but start / stop / restart / startup type");
            Ok(ServiceGuard.Op(new ServiceInfo { Name = "x", StartCode = 0, Status = "Running" }, "type", "manual") != null, "boot / system drivers: never");
        }

        static void V18Badges()
        {
            var l = new FakeServices().List(); ServiceCatalog.Enrich(l);
            Func<string, string> B = n => ServiceCatalog.Badge(Svc(l, n)).Id;
            Func<string, string> T = n => ServiceCatalog.Badge(Svc(l, n)).Text;
            Ok(T("RpcSs") == "Windows needs this - leave it" && T("WinDefend") == "Windows needs this - leave it", "Windows needs this - leave it");
            Ok(T("vgc") == "Anti-cheat - leave it" && T("AntiCheatExpert Service") == "Anti-cheat - leave it" && T("EasyAntiCheat_EOS") == "Anti-cheat - leave it" && T("BEService") == "Anti-cheat - leave it", "Anti-cheat - leave it");
            Ok(T("DiagTrack") == "Safe to set to Manual" && T("MapsBroker") == "Safe to set to Manual" && T("LGHUBUpdaterService") == "Safe to set to Manual" && T("edgeupdate") == "Safe to set to Manual", "Safe to set to Manual (only while it starts with Windows)");
            Ok(B("XblAuthManager") != "manual", "...not for one that's already Manual");
            Ok(T("Steam Client Service") == "Game launcher" && T("EABackgroundService") == "Game launcher", "Game launcher");
            Ok(T("NVDisplay.ContainerLocalSystem") == "Belongs to NVIDIA graphics driver" && T("Razer Synapse Service") == "Belongs to Razer Synapse", "Belongs to <app> (from the table)");
            Ok(T("OBS Virtual Camera") == null || T("OBS Virtual Camera").StartsWith("Belongs") || T("OBS Virtual Camera") == "Not signed", "an unknown third-party one: who made it (or Not signed) - " + T("OBS Virtual Camera"));
            var unknown = new ServiceInfo { Name = "ContosoSync", Publisher = "Contoso Ltd.", Signed = true }; ServiceCatalog.Enrich(new List<ServiceInfo> { unknown });
            Ok(ServiceCatalog.Badge(unknown).Text == "Belongs to Contoso", "Belongs to <publisher> for a service the table doesn't know");
            Ok(B("Spooler") == "none" && B("WSearch") == "none", "a normal Windows service: no badge (calm)");
            // the filters
            Func<string, string, List<string>> F = (flt, q) => l.Where(s => MainWindow.SvcShows(s, flt, q, x => ServiceGuard.WhyNot(x, false))).Select(s => s.Name).ToList();
            Ok(F("Running", "").All(n => Svc(l, n).Running) && F("Running", "").Count == l.Count(s => s.Running), "filter Running");
            Ok(F("Automatic", "").All(n => Svc(l, n).StartCode == 2) && F("Automatic", "").Contains("WSearch"), "filter Automatic (delayed counts)");
            Ok(F("Third-party", "").All(n => !Svc(l, n).Microsoft) && F("Third-party", "").Contains("Steam Client Service") && !F("Third-party", "").Contains("Spooler"), "filter Third-party");
            var man = F("Can be set to Manual", "");
            Ok(man.Contains("DiagTrack") && man.Contains("LGHUBUpdaterService") && !man.Contains("RpcSs") && !man.Contains("vgc") && !man.Contains("XblAuthManager"), "filter Can be set to Manual: " + string.Join(", ", man));
            Ok(F("All", "telemetry").SequenceEqual(new[] { "DiagTrack" }) && F("All", "nvidia").Contains("NVDisplay.ContainerLocalSystem") && F("All", "2412").SequenceEqual(new[] { "AudioSrv" }), "search: what it does, publisher / app, PID");
        }

        // a stand-in for the elevated helper: records the request, then runs the helper's own code on the made-up services
        class StandInElevator
        {
            public readonly List<string> Asked = new List<string>(); readonly FakeServices f; public bool SayNo;
            public StandInElevator(FakeServices fake) { f = fake; }
            public string Run(string[] parts)
            {
                Asked.Add(ServiceRules.HelperLine(parts));
                if (SayNo) return "You said no in the Windows prompt, so nothing changed.";
                f.Admin = true; try { var code = ServiceHelper.Run(f, new[] { "--svc" }.Concat(parts).ToArray(), 1); return code == 0 ? null : "helper exit " + code; } finally { f.Admin = false; }
            }
        }

        static void V18Desk()
        {
            var file = Path.Combine(Dir, "svc18", "service-changes.json"); Directory.CreateDirectory(Path.GetDirectoryName(file));
            var f = new FakeServices(); var el = new StandInElevator(f); var logs = new List<string>();
            var d = new ServiceDesk(f, file, el.Run, logs.Add);
            // no admin needed (the fake says so): done directly, written down
            Ok(d.Do("LGHUBUpdaterService", "type", "manual") == null && Svc(d.Read(), "LGHUBUpdaterService").TypeWord == "manual" && el.Asked.Count == 0, "Logitech G HUB Updater set to Manual (no admin needed: no helper)");
            var c1 = d.Changes.Last(); Ok(c1.Op == "type" && c1.To == "manual" && c1.Before == "auto" && c1.WasRunning && d.CanUndo(c1), "...written down: Automatic -> Manual, running, with Undo");
            // admin needed: exactly one elevated request per change
            Ok(d.Do("DiagTrack", "type", "manual") == null && Svc(d.Read(), "DiagTrack").TypeWord == "manual", "Telemetry set to Manual through the helper");
            Ok(el.Asked.Count == 1 && el.Asked[0] == "--svc set \"DiagTrack\" \"manual\"", "...one elevated request (one UAC prompt): " + string.Join(" | ", el.Asked));
            Ok(d.Do("DiagTrack", "stop", null) == null && !Svc(d.Read(), "DiagTrack").Running && el.Asked.Count == 2 && el.Asked[1] == "--svc stop \"DiagTrack\"", "Telemetry stopped: one more request");
            // refused ones never reach the source or the helper
            int calls = f.Calls.Count, asked = el.Asked.Count;
            Ok(d.Do("RpcSs", "stop", null).StartsWith("Windows needs this") && d.Do("WinDefend", "type", "disabled").StartsWith("Windows needs this") && d.Do("vgc", "type", "disabled").StartsWith("That's anti-cheat") && d.Do("Razer Synapse Service", "stop", null).StartsWith("Other services need it"), "core, Defender, Vanguard, a needed one: refused");
            Ok(d.Do("Spooler", "stop", null) == ServiceGuard.MicrosoftWhy, "Microsoft's Print Spooler: refused with the switch off");
            Ok(f.Calls.Count == calls && el.Asked.Count == asked && d.Changes.Count == 3, "...nothing was asked of the services or the helper, nothing written down");
            Ok(d.Do("bad\"name", "stop", null) != null && d.Do("NoSuchService", "stop", null) != null && d.Do("Steam Client Service", "type", "turbo") != null, "odd names, unknown services and types: refused");
            // You said no in the Windows prompt: nothing written down
            el.SayNo = true; Ok(d.Do("MapsBroker", "type", "manual").StartsWith("You said no") && d.Changes.Count == 3, "No in the UAC prompt: nothing changed, nothing written down"); el.SayNo = false;
            // Undo: only the newest change of a service; it puts back exactly that
            var cType = d.Changes.First(x => x.Name == "DiagTrack" && x.Op == "type"); var cStop = d.Changes.First(x => x.Name == "DiagTrack" && x.Op == "stop");
            Ok(!d.CanUndo(cType) && d.CanUndo(cStop) && d.Undo(cType.Id).StartsWith("Undo the newer change"), "Undo: the newer change of a service first");
            asked = el.Asked.Count;
            Ok(d.Undo(cStop.Id) == null && Svc(d.Read(), "DiagTrack").Running && Svc(d.Read(), "DiagTrack").TypeWord == "manual" && cStop.Undone, "Undo the stop: running again, still Manual");
            Ok(el.Asked.Count == asked + 1 && el.Asked.Last() == "--svc restore \"DiagTrack\" \"-\" \"running\"", "...one elevated request: " + el.Asked.Last());
            Ok(d.Undo(cType.Id) == null && Svc(d.Read(), "DiagTrack").TypeWord == "auto" && cType.Undone && !d.CanUndo(cType), "Undo the type: Automatic again");
            Ok(d.Undo(cType.Id) == "It's already put back.", "undone twice: says so");
            // restart: written down, nothing to put back
            Ok(d.Do("Steam Client Service", "start", null) == null && d.Do("Steam Client Service", "restart", null) == null, "Steam Client Service started, restarted");
            var rs = d.Changes.Last(); Ok(rs.Op == "restart" && !rs.Undoable && !d.Active.Contains(rs), "a restart is listed, without Undo");
            // Put everything back: each service to how it was before Tasks FIRST changed it, ONE elevated request for all
            Ok(d.Do("MozillaMaintenance", "type", "disabled") == null && d.Do("MozillaMaintenance", "type", "auto") == null && d.Do("edgeupdate", "type", "disabled") == null && d.Do("MapsBroker", "type", "manual") == null, "a few more changes (Firefox's updater twice, Edge Update, Maps)");
            asked = el.Asked.Count; int done, total;
            var pb = d.PutAllBack(out done, out total);
            var now = d.Read();
            Ok(pb == null && done == total && total == 5, "Put everything back: " + done + " of " + total + (pb != null ? " - " + pb : ""));
            Ok(Svc(now, "LGHUBUpdaterService").TypeWord == "auto" && Svc(now, "MozillaMaintenance").TypeWord == "manual" && Svc(now, "edgeupdate").TypeWord == "delayed" && Svc(now, "MapsBroker").TypeWord == "delayed" && !Svc(now, "Steam Client Service").Running, "...each back to how it was before (Firefox's updater Manual, not the in-between Disabled; Steam's service stopped)");
            Ok(el.Asked.Count == asked + 1 && el.Asked.Last().StartsWith("--svc restore ") && el.Asked.Last().Contains("\"edgeupdate\" \"delayed\" \"-\"") && el.Asked.Last().Contains("\"MapsBroker\" \"delayed\" \"-\""), "...admin ones in ONE elevated request: " + el.Asked.Last());
            Ok(d.Active.Count == 0 && d.Changes.Where(x => x.Undoable).All(x => x.Undone), "...every change marked put back");
            Ok(d.PutAllBack(out done, out total) == null && total == 0, "nothing left to put back: nothing asked");
            Ok(logs.Count > 0 && logs.All(x => x.StartsWith("service ")), "log lines: " + logs.Count);
            // the changes file: read again by a new desk (Tasks restarted); a broken file doesn't stop anything
            var d2 = new ServiceDesk(f, file, el.Run, null);
            Ok(d2.Changes.Count == d.Changes.Count && d2.Changes.Select(x => x.Id + x.Name + x.Op + x.Undone).SequenceEqual(d.Changes.Select(x => x.Id + x.Name + x.Op + x.Undone)), "the changes are kept in service-changes.json (" + d2.Changes.Count + ") and read back");
            d.Do("LGHUBUpdaterService", "type", "disabled"); var d3 = new ServiceDesk(f, file, el.Run, null);
            Ok(d3.Active.Count == 1 && d3.Undo(d3.Active[0].Id) == null && Svc(d3.Read(), "LGHUBUpdaterService").TypeWord == "auto", "Undo works after a restart of Tasks");
            File.WriteAllText(file, "{not json"); Ok(new ServiceDesk(f, file, el.Run, null).Changes.Count == 0, "a broken changes file: an empty list, no crash");
            var mem = new ServiceDesk(f, null, el.Run, null); mem.Do("LGHUBUpdaterService", "type", "manual"); Ok(mem.Changes.Count == 1 && mem.Undo(1) == null, "--snap's desk keeps changes in memory only");
            // with Settings' switch on, Microsoft's Print Spooler may be stopped (through the helper)
            var dm = new ServiceDesk(f, null, el.Run, null) { AllowMicrosoft = () => true };
            Ok(dm.Do("Spooler", "stop", null) == null && !Svc(dm.Read(), "Spooler").Running && dm.Undo(1) == null && Svc(dm.Read(), "Spooler").Running, "Settings' switch on: Print Spooler stopped and put back");
        }

        static void V18Helper()
        {
            var f = new FakeServices();
            Func<string[], int> H = a => ServiceHelper.Run(f, new[] { "--svc" }.Concat(a).ToArray(), 1);
            int before = f.Calls.Count; f.Admin = true;
            Ok(H(new[] { "stop", "RpcSs" }) == 3 && H(new[] { "set", "WinDefend", "disabled" }) == 3 && H(new[] { "set", "vgc", "disabled" }) == 3 && H(new[] { "stop", "Razer Synapse Service" }) == 3, "the helper itself refuses Windows' core, Defender, anti-cheat and a needed service (exit 3)");
            Ok(H(new[] { "restore", "LGHUBUpdaterService", "manual", "-", "AudioSrv", "disabled", "-" }) == 3 && Svc(f.List(), "LGHUBUpdaterService").TypeWord == "auto", "...one protected service in a request: nothing in it is done");
            Ok(f.Calls.Count == before, "...nothing was asked of the services");
            Ok(H(new[] { "set", "Spooler", "turbo" }) == 2 && H(new[] { "restore", "Spooler", "manual" }) == 2 && H(new[] { "format", "Spooler" }) == 2 && H(new[] { "set", "a\"b", "manual" }) == 2 && H(new string[0]) == 2, "bad requests: exit 2, nothing touched");
            Ok(H(new[] { "set", "MapsBroker", "manual" }) == 0 && Svc(f.List(), "MapsBroker").TypeWord == "manual", "a good request: done (exit 0)");
            Ok(H(new[] { "restore", "MapsBroker", "delayed", "-", "Steam Client Service", "-", "running" }) == 0 && Svc(f.List(), "MapsBroker").TypeWord == "delayed" && Svc(f.List(), "Steam Client Service").Running, "restore: several services in one request");
            Ok(H(new[] { "restore", "MapsBroker", "delayed", "-" }) == 0, "restore twice: nothing more to do, still fine");
            f.Admin = false;
            bool threw = false; try { ServiceRules.HelperLine("set", "a\" & calc", "manual"); } catch (ArgumentException) { threw = true; }
            Ok(threw && ServiceRules.HelperLine("set", "Steam Client Service", "manual") == "--svc set \"Steam Client Service\" \"manual\"", "the helper's command line: every word checked, names quoted");
            Ok(WindowsServices.RunHelper(new[] { "--svc", "set", "Spooler", "turbo" }, 1) == 2 && WindowsServices.RunHelper(new[] { "--svc", "restore", "x" }, 1) == 2, "the real helper refuses bad requests before it reads or touches anything");
        }

        static void V18Dialogs()
        {
            var l = new FakeServices().List(); ServiceCatalog.Enrich(l);
            var w = MainWindow.SvcConfirm(Svc(l, "DiagTrack"), "type", "manual", true);
            Ok(w[0] == "Set Connected User Experiences and Telemetry to Manual?" && w[1].StartsWith("Now Automatic. Manual: it starts only when") && w[1].Contains("Nothing starts or stops right now") && w[1].Contains("undo it under Changes") && w[1].EndsWith("Windows asks you for admin (UAC) once.") && w[2] == "Set to Manual" && w[3] == "0", "confirm: Set to Manual - what it means, nothing stops now, Undo, one UAC prompt");
            w = MainWindow.SvcConfirm(Svc(l, "DiagTrack"), "type", "disabled", false);
            Ok(w[2] == "Set to Disabled" && w[3] == "1" && w[1].Contains("can't start at all") && !w[1].Contains("UAC"), "confirm: Disabled is the red button and says what breaks");
            w = MainWindow.SvcConfirm(Svc(l, "Steam Client Service"), "stop", null, false); Ok(w[0] == "Stop Steam Client Service?" && w[3] == "1" && w[1].Contains("stays Manual"), "confirm: Stop");
            w = MainWindow.SvcConfirm(Svc(l, "Steam Client Service"), "start", null, false); Ok(w[0] == "Start Steam Client Service?" && w[2] == "Start" && w[3] == "0", "confirm: Start");
            var act = new List<ServiceChange> { new ServiceChange { Name = "DiagTrack", Display = "Telemetry", Op = "type" }, new ServiceChange { Name = "DiagTrack", Display = "Telemetry", Op = "stop" }, new ServiceChange { Name = "MapsBroker", Display = "Downloaded Maps Manager", Op = "type" } };
            Ok(MainWindow.PutBackText(act) == "Every service changed from Hallow Tasks goes back to how it was before: Telemetry, Downloaded Maps Manager. Windows asks you for admin (UAC) once for all of it.", "Put everything back: lists each service once, one UAC prompt");
            Ok(new ServiceChange { Op = "type", To = "manual", Before = "delayed" }.Text() == "Set to Manual (was Automatic (delayed))" && new ServiceChange { Op = "stop" }.Text() == "Stopped (it was running)", "the changes list's words");
            // the dialogs are Hallow Tasks' own windows (never a MessageBox): built off-screen on a UI thread, Cancel first and focused
            string res = null;
            var t = new Thread(() =>
            {
                try
                {
                    var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    // the app's own theme (the test build is another assembly, so its converters are looked up there)
                    string x; using (var s = typeof(Program).Assembly.GetManifestResourceStream("HallowTasks.Theme.xaml")) using (var r = new StreamReader(s)) x = r.ReadToEnd();
                    x = x.Replace("assembly=HallowTasks", "assembly=" + typeof(Program).Assembly.GetName().Name);
                    app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(Accent.ApplyTo(x, Accent.Default)));
                    var cw = MainWindow.SvcConfirm(Svc(l, "DiagTrack"), "type", "manual", true);
                    var win = Dialogs.ConfirmWindow(cw[0], cw[1], cw[2], false, null);
                    var sp = (StackPanel)win.Content; var row = (WrapPanel)sp.Children[sp.Children.Count - 1];
                    res = ((TextBlock)sp.Children[0]).Text + "|" + row.Children.Count + "|" + ((Button)row.Children[0]).Content + "|" + ((Button)row.Children[1]).Content + "|" + win.Title + "|" + win.ResizeMode;
                    win.Close();
                }
                catch (Exception e) { res = "error " + e.Message; }
            });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(20000);
            Ok(res == "Set Connected User Experiences and Telemetry to Manual?|2|Cancel|Set to Manual|Hallow Tasks|NoResize", "the confirm is Tasks' own dialog: title, Cancel, Set to Manual - " + res);
        }

        // the test copy (made-up processes and services) over its pipe: what the window would do
        static void V18Copy()
        {
            var exe = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location)), "HallowTasks.exe");
            if (!File.Exists(exe)) { Ok(false, "HallowTasks.exe is built"); return; }
            var dir = Path.Combine(Dir, "svc18copy"); Directory.CreateDirectory(dir);
            var app = StartCopy(exe, dir, true);
            try
            {
                Ok(Pipe(dir, "test-svcwhy RpcSs").StartsWith("ok Windows needs this") && Pipe(dir, "test-svcwhy vgc").StartsWith("ok That's anti-cheat") && Pipe(dir, "test-svcwhy Razer Synapse Service").StartsWith("ok Other services need it"), "copy: core, anti-cheat, needed: refused with the reason");
                Ok(Pipe(dir, "test-svcwhy DiagTrack") == "ok -|manual" && Pipe(dir, "test-svcwhy Steam Client Service") == "ok -|launcher", "copy: Telemetry safe to set to Manual, Steam a game launcher");
                Ok(Pipe(dir, "test-svctype manual LGHUBUpdaterService") == "ok [\"type LGHUBUpdaterService manual\"]", "copy: a startup type change (fake controller)");
                Ok(Pipe(dir, "test-svctype manual DiagTrack").StartsWith("error needs admin (the test copy never asks"), "copy: admin needed - the test copy never asks Windows (no UAC)");
                Ok(Pipe(dir, "test-svctype disabled RpcSs").StartsWith("error Windows needs this") && Pipe(dir, "test-svctype disabled vgc").StartsWith("error That's anti-cheat"), "copy: never core or anti-cheat");
                var ch = Pipe(dir, "test-svcchanges"); Ok(ch == "ok [\"1|LGHUBUpdaterService|type|manual|auto|running|undo\"]", "copy: the change is written down with Undo: " + ch);
                Ok(File.Exists(Path.Combine(dir, "service-changes.json")), "copy: kept in the test folder's service-changes.json");
                Ok(Pipe(dir, "test-svcundo 1").StartsWith("ok") && Pipe(dir, "test-svcchanges").Contains("|undone"), "copy: Undo");
                Pipe(dir, "test-svctype disabled MozillaMaintenance"); Pipe(dir, "test-svc start Steam Client Service");
                Ok(Pipe(dir, "test-svcputback") == "ok 2/2" && !Pipe(dir, "test-svcchanges").Contains("|undo\""), "copy: Put everything back");
                Ok(Pipe(dir, "test-svcms on") == "ok" && Pipe(dir, "test-svcwhy Spooler") == "ok -|none" && Pipe(dir, "test-svcms off") == "ok" && Pipe(dir, "test-svcwhy Spooler").StartsWith("ok It's one of Windows' own"), "copy: Settings' switch for Microsoft's services");
                Ok(Pipe(dir, "quit") == "ok" && app.WaitForExit(8000), "1.8 copy quits");
            }
            finally { try { if (!app.HasExited) app.Kill(); } catch { } }
        }

        // this PC's real services, READ only: the table and the plain words on the real list
        static void V18Real()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); var l = new WindowsServices().List(); ServiceCatalog.Enrich(l); var ms = sw.ElapsedMilliseconds;
            int known = l.Count(s => s.Kind != null), core = l.Count(s => ServiceGuard.IsCore(s));
            Ok(l.Count > 50 && known > l.Count / 3, "real services, read-only: " + l.Count + ", " + known + " in the table, " + core + " Windows needs (" + ms + " ms)");
            Ok(l.All(s => !string.IsNullOrEmpty(s.Friendly)) && l.Count(s => s.What != null) > l.Count * 3 / 4, "real services: every one has a name, most a line on what it does");
            var rpc = l.FirstOrDefault(s => s.Name == "RpcSs"); Ok(rpc != null && ServiceGuard.Hard(rpc) != null, "real RpcSs: refused");
            Ok(l.Where(s => s.Name.StartsWith("CDPUserSvc_")).All(s => s.Kind == "w"), "real per-user services are recognised");
            var some = l.Where(s => s.Program != null).Take(12).ToList(); ServicePublishers.Fill(some);
            Ok(some.Count(s => s.Publisher != null) >= some.Count / 2, "publishers from signatures (12 read): " + string.Join(", ", some.Select(s => s.Publisher ?? "?").Distinct().Take(4)));
        }
    }
}

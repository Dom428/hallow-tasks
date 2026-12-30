// Hallow Tasks 1.10 tests: "What was that?" (Recent.cs: the last 30 minutes in memory) and the memory growth watch (Growth.cs), on
// made-up samples with made-up times only. No real process is opened, ended or changed, nothing is sampled faster, and the test copy
// runs with made-up processes in a temp folder. The panel is checked on a window that is never shown.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace HallowTasks.Tests
{
    public static partial class Run
    {
        static readonly DateTime R0 = new DateTime(2026, 11, 21, 12, 0, 0);
        static void V110() { V110Store(); V110Limits(); var ui = new Thread(V110Graph); ui.SetApartmentState(ApartmentState.STA); ui.Start(); ui.Join(20000); V110Growth(); V110Shapes(); V110Words(); V110Window(); V110Copy(); }

        static AppGroup G(string key, string title, double cpu, int ramMb = 100, double gpu = 0, double disk = 0, int pid = 50, bool game = false)
        {
            var g = new AppGroup { Key = key, Title = title, Category = "Apps", IsGame = game }; g.Members.Add(P(pid, 1, title + ".exe", @"C:\Apps\" + title + ".exe", cpu, ramMb, gpu, true, 1, 0, disk)); g.Sum(); return g;
        }
        static SysStats Sys(double cpu, double disk = 0) { return new SysStats { Cpu = cpu, GpuKnown = true, RamTotal = 100, RamUsed = 50, DiskRead = disk }; }

        static void V110Store()
        {
            var s = new RecentStore();
            Ok(s.Count == 0 && s.Bytes() == 0 && s.At(R0, TimeSpan.Zero, TimeSpan.FromMinutes(1), By.Cpu) == null && s.Top(R0, By.Cpu, 5).Count == 0 && s.Series("cpu", R0, R0.AddMinutes(1), 10).Count == 0 && s.Oldest == null, "recent: empty at first, takes no memory, answers nothing");
            for (int i = 0; i < 600; i++)
            {
                var l = new List<AppGroup> { G("chrome", "Chrome", 5 + (i == 300 ? 60 : 0), 900), G("idle", "Idle", 90), G("exe:game", "MyGame", 30, 7000, 80, 0, 60, true) };
                if (i >= 100 && i < 130) l.Add(G("exe:installer", "Installer", 70, 300, 0, 90e6, 77));
                s.Add(R0.AddSeconds(i), Sys(i >= 100 && i < 130 ? 95 : i == 300 ? 90 : 30, i >= 100 && i < 130 ? 90e6 : 0), l, null);
            }
            var m = s.At(R0.AddSeconds(110), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), By.Cpu); var top = RecentStore.Top(m, By.Cpu, 5);
            Ok(top.Count == 3 && top[0].Title == "Installer" && Math.Abs(top[0].Cpu - 70) < 0.01 && top[1].Title == "MyGame" && top[1].Kind == 1, "recent: at 110 s the installer led by CPU, then the game (" + string.Join(", ", top.Select(a => a.Title)) + ")");
            Ok(!m.Apps.Any(a => a.Key == "idle"), "recent: the idle time is never an app");
            Ok(RecentText.Note(top[0], new[] { "chrome", "exe:game" }) == "closed since" && RecentText.Note(top[1], new[] { "chrome", "exe:game" }) == "game" && RecentText.Note(top[1], new[] { "chrome" }) == "game, closed since", "recent: an app that has closed is still there and says so");
            Ok(RecentStore.Top(m, By.Disk, 5).Single().Title == "Installer" && RecentStore.Top(m, By.Ram, 5)[0].Title == "MyGame" && RecentStore.Top(m, By.Gpu, 5).Single().Title == "MyGame", "recent: by disk, memory and GPU too");
            Ok(s.At(R0.AddSeconds(302), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), By.Cpu).At == R0.AddSeconds(300), "recent: a wide point picks the peak you see there");
            Ok(s.At(R0.AddSeconds(605), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8), By.Cpu).At == R0.AddSeconds(599) && s.At(R0.AddSeconds(620), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8), By.Cpu) == null && s.At(R0.AddSeconds(-30), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8), By.Cpu) == null, "recent: the nearest one a few seconds away, and nothing when nothing was recorded");
            var big = s.Top(R0, By.Cpu, 3);
            Ok(big.Count == 3 && big[0].App.Title == "Installer" && big[1].App.Title == "Chrome" && Math.Abs(big[1].Value - 65) < 0.01 && big[1].At == R0.AddSeconds(300), "recent: biggest = each app's highest, and when it was");
            Ok(!s.Top(R0.AddSeconds(200), By.Cpu, 9).Any(x => x.App.Title == "Installer") && s.Top(R0.AddSeconds(301), By.Cpu, 9)[0].App.Title == "MyGame", "recent: biggest looks only at its own minutes");
            var line = s.Series("cpu", R0, R0.AddSeconds(600), 20);
            Ok(line.Count == 20 && line.Any(p => p.V == 90 && p.At == R0.AddSeconds(300)) && s.Series("nothing", R0, R0.AddSeconds(600), 20).Count == 0 && s.Series("cpu", R0.AddSeconds(9), R0, 20).Count == 0, "recent: a graph line keeps a one-second spike in 20 points; a wrong name or range gives nothing");
            s.Add(R0.AddSeconds(-3600), Sys(1), new List<AppGroup> { G("a", "A", 1) }, null);
            Ok(s.Count == 1 && s.NameCount == 1, "recent: the clock set back starts over");
            s.Add(R0, new SysStats { Cpu = double.NaN, DiskRead = double.PositiveInfinity, NetUp = -5 }, new List<AppGroup> { G("a", "A", double.NaN), G("b", null, 99999, 1, -4) }, null);
            var bad = s.At(R0, TimeSpan.Zero, TimeSpan.FromSeconds(1), By.Cpu);
            Ok(bad != null && bad.Total("cpu") == 0 && bad.Total("diskr") == 0 && bad.Total("netup") == 0 && bad.Apps.Single(a => a.Key == "b").Title == "?" && bad.Apps.All(a => a.Cpu <= 656 && a.Gpu == 0), "recent: broken numbers and a missing name do no harm");
            Ok(!typeof(RecentStore).GetMethods().Concat(typeof(GrowthWatch).GetMethods()).Any(x => x.Name.Contains("Save") || x.Name.Contains("Write") || x.Name.Contains("Load")), "recent: nothing that saves or loads");
        }

        static void V110Limits()
        {
            // the worst case: 40 minutes at a sample a second, 150 apps, every app new every 30 s, all busy
            var s = new RecentStore(); long before = GC.GetTotalMemory(true); var sw = new Stopwatch(); int samples = 2400;
            for (int i = 0; i < samples; i++)
            {
                var l = new List<AppGroup>(150); int era = i / 30;
                for (int k = 0; k < 150; k++) l.Add(new AppGroup { Key = "exe:app" + k + "-" + era + @"|c:\users\alex\appdata\local\programs\app" + k, Title = "Some App With A Longer Name " + k + " " + era, Category = "Apps", Cpu = (k * 7 + i) % 50, Gpu = (k * 11 + i) % 40, Ram = (100L + (k * 13 + i) % 900) << 20, GpuMem = (long)((k * 17 + i) % 500) << 20, DiskRead = (k * 19 + i) % 100 * 1e6 });
                sw.Start(); s.Add(R0.AddSeconds(i), Sys(50), l, null); sw.Stop();
            }
            long held = GC.GetTotalMemory(true) - before; double ms = sw.Elapsed.TotalMilliseconds / samples;
            Ok(s.Count <= RecentStore.Slots && s.Oldest >= R0.AddSeconds(samples - 1 - 1800) && s.Oldest <= R0.AddSeconds(samples - 1 - 1790), "recent: keeps 30 minutes, not more (" + s.Count + " samples)");
            Ok(s.NameCount <= RecentStore.MaxNames && held < 2000000 && s.Bytes() < 2000000 && Math.Abs(held - s.Bytes()) < 500000, "recent: at its fullest " + held / 1024 + " KB (it says " + s.Bytes() / 1024 + " KB), " + s.NameCount + " names");
            Ok(ms < 0.5, "recent: a sample costs " + ms.ToString("0.000") + " ms");
            sw.Restart(); for (int i = 0; i < 20; i++) foreach (var m in new[] { By.Cpu, By.Gpu, By.Ram, By.Disk }) s.Top(R0, m, 3); var t = sw.Elapsed.TotalMilliseconds / 20;
            Ok(t < 20, "recent: the biggest list takes " + t.ToString("0.0") + " ms");
            // names are given back: only one app from now on
            for (int i = samples; i < samples + 1900; i++) s.Add(R0.AddSeconds(i), Sys(5), new List<AppGroup> { G("one", "One", 5) }, null);
            Ok(s.NameCount == 1 && s.Top(R0, By.Cpu, 9).Single().App.Title == "One", "recent: names nobody needs any more are let go");
            // more different apps than names: no crash, the newest known ones still kept
            var many = new RecentStore(); for (int i = 0; i < 1500; i++) many.Add(R0.AddSeconds(i), Sys(5), new List<AppGroup> { G("k" + i, "K" + i, 5) }, null);
            Ok(many.NameCount == RecentStore.MaxNames && many.Count == 1500, "recent: never more than " + RecentStore.MaxNames + " names");
            // a sample every 5 s (the tray), then every second (the window): still by time
            var mix = new RecentStore(); for (int i = 0; i < 600; i++) mix.Add(R0.AddSeconds(5 * i), Sys(i), new List<AppGroup> { G("a", "A", 5) }, null);
            Ok(mix.Count == 361, "recent: 30 minutes in the tray are 361 samples (" + mix.Count + ")");
        }

        static void V110Graph()
        {
            var g = new Graph { Id = "cpu", Times = new Ring(60) }; TimeSpan half;
            Ok(g.TimeAt(50, 122, out half) == null, "graph: no samples, no moment");
            for (int i = 0; i < 40; i++) g.Times.Add(R0.AddSeconds(i).Ticks);
            Ok(g.TimeAt(121, 122, out half) == R0.AddSeconds(39) && g.TimeAt(500, 122, out half) == R0.AddSeconds(39) && g.TimeAt(3, 122, out half) == null, "graph: the right end is the newest sample; left of the first one there's nothing");
            bool back = true; for (int i = 0; i < 40; i++) back &= g.TimeAt(g.XOf(R0.AddSeconds(i), 122), 122, out half) == R0.AddSeconds(i);
            Ok(back && g.XOf(R0.AddSeconds(-60), 122) == -1, "graph: a moment's place leads back to that moment");
            g.From = R0; g.To = R0.AddMinutes(15); var t = g.TimeAt(301, 602, out half);
            Ok(t != null && Math.Abs((t.Value - R0.AddMinutes(7.5)).TotalSeconds) < 0.01 && half.TotalSeconds > 1.8 && half.TotalSeconds < 1.9 && Math.Abs(g.XOf(R0.AddMinutes(7.5), 602) - 301) < 0.01 && g.XOf(R0.AddMinutes(16), 602) == -1, "graph: 15 minutes are read by time");
        }

        // one app with a memory number per minute (12 samples a minute), started 2 hours before
        static GrowthWatch Watch(Func<double, double> mb, int minutes, string path = @"C:\Apps\Editor\editor.exe", string name = "editor.exe", double bornMin = -120, double gpu = 0, Func<int, int> peers = null, ProcInfo game = null, string[] extra = null, int session = 1)
        {
            var w = new GrowthWatch();
            for (int i = 0; i <= minutes * 12; i++) w.Push(GrowGroup(mb(i / 12.0), i / 12.0, path, name, bornMin, gpu, peers == null ? 1 : peers(i / 12), session, extra), game, extra, @"C:\Windows", 1, R0.AddSeconds(i * 5));
            return w;
        }
        static List<AppGroup> GrowGroup(double mb, double at, string path, string name, double bornMin, double gpu, int peers, int session, string[] extra, int pid = 500)
        {
            var l = new List<ProcInfo> { P(pid, 1, name, path, 1, 0, gpu, true, session, R0.AddMinutes(bornMin).ToFileTime()) }; l[0].Ram = (long)(mb * 1048576); l[0].Description = "Editor";
            for (int k = 1; k < peers; k++) l.Add(P(pid + k, pid, name, path, 0, 40, 0, false, session, R0.AddMinutes(bornMin).ToFileTime() + k));
            return Grouping.Build(l, @"C:\Windows", extra);
        }

        static void V110Growth()
        {
            var w = Watch(m => 400 + 70 * m, 25); var x = w.All().SingleOrDefault();
            Ok(x != null && w.Count == 1 && x.Title == "Editor" && x.Pid == 500, "growth: 400 MB + 70 MB a minute for 25 minutes is noticed");
            Ok(x != null && x.Text(true).StartsWith("Its memory grew from ") && x.Text(false).StartsWith("Memory grew from ") && x.Text(false).EndsWith(" and hasn't gone down") && x.Text(false).Contains(" to 2.1 GB in ") && !x.Dips, "growth: in plain words (" + (x == null ? "-" : x.Text(false)) + ")");
            var g = GrowGroup(2150, 25, @"C:\Apps\Editor\editor.exe", "editor.exe", -120, 0, 1, 1, null); Ok(w.Of(g[0]) == x && w.Of(g[0].Members[0]) == x && w.Of((ProcInfo)null) == null && w.Of((AppGroup)null) == null, "growth: found from its row and its process");
            Ok(Watch(m => 400 + 70 * m, 15).Count == 0, "growth: 15 minutes aren't enough");
            Ok(Watch(m => 300 + 6 * m, 62).Count == 1 && Watch(m => 300 + 2 * m, 120).Count == 0, "growth: a slow climb (6 MB a minute) after an hour; 2 MB a minute isn't said");
            // false alarms
            Ok(Watch(m => 800, 60).Count == 0 && Watch(m => 800 + 30 * Math.Sin(m), 60).Count == 0, "growth: steady memory is never said");
            Ok(Watch(m => m < 10 ? 400 : 3000, 60).Count == 0, "growth: one big jump that stays (a file opened) isn't a leak");
            Ok(Watch(m => 200 + Math.Min(m, 12) * 200, 60).Count == 0, "growth: loading for 12 minutes, then steady");
            Ok(Watch(m => 200 + 100 * m, 22, bornMin: -1).Count == 0 && Watch(m => 200 + 100 * m, 27, bornMin: -1).Count == 1, "growth: an app that has just started is still loading");
            foreach (var period in new[] { 2, 5, 8, 12, 15 }) { int p = period; Ok(Watch(m => 500 + 900 * (m % p) / p, 90).Count == 0, "growth: garbage collected memory, a wave of " + p + " minutes"); }
            int said = 0; var wave = new GrowthWatch(); for (int i = 0; i < 240 * 12; i++) { double m = i / 12.0; wave.Push(GrowGroup(500 + 1200 * (m % 40) / 40, m, @"C:\Apps\Editor\editor.exe", "editor.exe", -120, 0, 1, 1, null), null, null, @"C:\Windows", 1, R0.AddSeconds(i * 5)); if (m > 41 && wave.Count > 0) said++; }
            Ok(said == 0, "growth: a slow wave (40 minutes) isn't taken for a leak again after its first fall");
            var leaky = Watch(m => 500 + 25 * m + 300 * (m % 4) / 4, 62);
            Ok(leaky.Count == 1 && leaky.All()[0].Dips && leaky.All()[0].Text(false).EndsWith("never back to where it was"), "growth: a wave whose low point keeps rising is a leak (" + (leaky.Count == 1 ? leaky.All()[0].Text(false) : "-") + ")");
            Ok(Watch(m => 400 + 70 * m, 40, peers: m => 4 + m / 3).Count == 0, "growth: a browser opening more tabs (more processes) isn't one");
            // never games, anti-cheat, Windows, or Tasks itself
            Ok(Watch(m => 400 + 70 * m, 40, name: "DeltaForceClient-Win64-Shipping.exe", path: @"D:\DF\DeltaForceClient-Win64-Shipping.exe").Count == 0 && Watch(m => 400 + 70 * m, 40, extra: new[] { "editor" }).Count == 0, "growth: never a known game or one you added");
            Ok(Watch(m => 400 + 70 * m, 40, game: new ProcInfo { Pid = 500, CreateTime = R0.AddMinutes(-120).ToFileTime(), Name = "editor.exe" }).Count == 0, "growth: never the game that runs now");
            Ok(Watch(m => 400 + 70 * m, 40, path: @"D:\SteamLibrary\steamapps\common\Some Game\editor.exe").Count == 0 && Watch(m => 400 + 70 * m, 40, gpu: 70).Count == 0, "growth: never something in a game library, or a window that keeps the GPU busy (a game it doesn't know)");
            Ok(!GrowthWatch.InGameFolder(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\EpicGamesLauncher.exe") && GrowthWatch.InGameFolder(@"C:\Program Files\Epic Games\Fortnite\x.exe") && !GrowthWatch.InGameFolder(null), "growth: the Epic launcher isn't a game");
            Ok(Watch(m => 400 + 70 * m, 40, name: "SGuard64.exe", path: @"C:\AC\SGuard64.exe").Count == 0 && Watch(m => 400 + 70 * m, 40, name: "svchost.exe", path: @"C:\Windows\System32\svchost.exe", session: 0).Count == 0, "growth: never anti-cheat or Windows");
            var self = new GrowthWatch(); for (int i = 0; i <= 480; i++) self.Push(GrowGroup(400 + 6 * i, i, @"C:\Apps\T\t.exe", "t.exe", -120, 0, 1, 1, null), null, null, @"C:\Windows", 500, R0.AddSeconds(i * 5)); Ok(self.Count == 0, "growth: never Hallow Tasks itself");
            // a process id given to another program: from nothing
            var pid = new GrowthWatch(); for (int i = 0; i <= 25 * 12; i++) { double m = i / 12.0; pid.Push(GrowGroup(400 + 70 * m, m, @"C:\Apps\Editor\editor.exe", "editor.exe", m < 15 ? -120 : -60, 0, 1, 1, null), null, null, @"C:\Windows", 1, R0.AddSeconds(i * 5)); }
            Ok(pid.Count == 0, "growth: a process id used again by another program starts from nothing");
            var reuse = Watch(m => 400 + 70 * m, 25); reuse.Push(GrowGroup(2200, 25, @"C:\Apps\Editor\editor.exe", "editor.exe", 24, 0, 1, 1, null), null, null, @"C:\Windows", 1, R0.AddSeconds(25 * 60 + 5)); Ok(reuse.Count == 0, "growth: and doesn't inherit the note either");
            // it stops being said
            Action<GrowthWatch, double, int> push = (gw, mb, sec) => gw.Push(GrowGroup(mb, 0, @"C:\Apps\Editor\editor.exe", "editor.exe", -120, 0, 1, 1, null), null, null, @"C:\Windows", 1, R0.AddSeconds(sec));
            w = Watch(m => 400 + 70 * m, 25); push(w, 1900, 1505); Ok(w.Count == 1, "growth: a small dip changes nothing"); push(w, 600, 1510); Ok(w.Count == 0 && w.All().Count == 0, "growth: memory given back - no longer said, at once");
            w = Watch(m => 400 + 70 * Math.Min(m, 25), 30); Ok(w.Count == 1, "growth: still said 5 minutes after it stopped growing"); w = Watch(m => 400 + 70 * Math.Min(m, 25), 50); Ok(w.Count == 0, "growth: settled for 20 minutes - no longer said");
            w = Watch(m => 400 + 70 * m, 25); w.Push(new List<AppGroup>(), null, null, @"C:\Windows", 1, R0.AddSeconds(1505)); Ok(w.Count == 0, "growth: closed - no longer counted");
            w = Watch(m => 400 + 70 * m, 25); push(w, 2150, 1500 + 600); Ok(w.Count == 0, "growth: after 10 minutes without samples (sleep) it starts over");
            w = Watch(m => 400 + 70 * m, 25); push(w, 2150, 100); Ok(w.Count == 0, "growth: the clock set back starts over");
            // the optional note: once each, held while you play
            w = Watch(m => 400 + 70 * m, 25); Ok(w.NewOnes(new ProcInfo()).Count == 0 && w.NewOnes(null).Count == 1 && w.NewOnes(null).Count == 0, "growth: the optional note comes once, and never while a game runs");
            // the size: 1500 processes at most
            var lots = new GrowthWatch(); long b0 = GC.GetTotalMemory(true); var procs = Enumerable.Range(10, 2000).Select(i => P(i, 1, "a" + i + ".exe", null)).ToList(); var gl = new List<AppGroup> { new AppGroup { Key = "x", Title = "X", Members = procs } }; long b1 = GC.GetTotalMemory(true); var sw = Stopwatch.StartNew();
            for (int i = 0; i < 1440; i++) lots.Push(gl, null, null, @"C:\Windows", 1, R0.AddSeconds(5 * i)); var ms = sw.Elapsed.TotalMilliseconds / 1440; long held = GC.GetTotalMemory(true) - b1; GC.KeepAlive(gl); GC.KeepAlive(lots);
            Ok(lots.Tracked == GrowthWatch.MaxTracks && held < GrowthWatch.MaxBytes && ms < 2, "growth: at most " + GrowthWatch.MaxTracks + " processes, " + held / 1024 + " KB, " + ms.ToString("0.00") + " ms a sample with 2000 running");
        }

        static void V110Shapes()
        {
            bool d; Func<Func<int, double>, int, float[]> v = (f, n) => Enumerable.Range(0, n).Select(i => (float)f(i)).ToArray();
            Ok(GrowthWatch.Steady(v(i => 100 + 20 * i, 20), 0, 20, 0, out d) && !d, "steady: a straight climb");
            Ok(!GrowthWatch.Steady(v(i => 100 + 20 * i, 20), 0, 20, 5000, out d), "steady: below an old peak it may only be the same wave again");
            Ok(!GrowthWatch.Steady(v(i => 5000 + 20 * i, 20), 0, 20, 0, out d) && GrowthWatch.Steady(v(i => 5000 + 60 * i, 20), 0, 20, 0, out d), "steady: 380 MB more on 5 GB isn't much, 1.1 GB is");
            Ok(!GrowthWatch.Steady(v(i => i < 5 ? 100 : 900, 20), 0, 20, 0, out d) && !GrowthWatch.Steady(v(i => 100 + 20 * i, 5), 0, 5, 0, out d) && !GrowthWatch.Steady(v(i => 2000 - 60 * i, 20), 0, 20, 0, out d), "steady: a jump, too few numbers, going down - no");
        }

        static void V110Words()
        {
            var t0 = new DateTime(2026, 10, 25, 2, 59, 59);
            Ok(Controller.Newer(t0.AddSeconds(1), t0) && Controller.Newer(t0, t0) && !Controller.Newer(t0.AddSeconds(-2), t0) && Controller.Newer(t0.AddHours(-1), t0), "an overtaken sample is dropped, but the clock going back an hour does not freeze the numbers");
            Ok(GrowthWatch.Span(TimeSpan.FromMinutes(25)) == "25 minutes" && GrowthWatch.Span(TimeSpan.FromMinutes(1)) == "1 minute" && GrowthWatch.Span(TimeSpan.FromMinutes(80)) == "1 h 20 min" && GrowthWatch.Span(TimeSpan.FromMinutes(120)) == "2 h" && GrowthWatch.Span(TimeSpan.Zero) == "1 minute", "words: how long");
            var ex = new Growing { From = 400L << 20, Now = (long)(2.1 * 1024) << 20, Since = R0, At = R0.AddMinutes(25) };
            Ok(ex.Text(false) == "Memory grew from 400 MB to 2.1 GB in 25 minutes and hasn't gone down", "words: " + ex.Text(false));
            Ok(Growing.Advice(true).Contains("End task") && !Growing.Advice(false).Contains("End task") && Growing.Advice(false).Contains("may be"), "words: a maybe, and End task only where Hallow Tasks offers it");
            Ok(RecentText.Of("cpu") == By.Cpu && RecentText.Of("vram") == By.GpuMem && RecentText.Of("net") == By.None && RecentText.Of(null) == By.None && RecentText.Ago(TimeSpan.FromSeconds(2)) == "just now" && RecentText.Ago(TimeSpan.FromMinutes(12)) == "12 min ago", "words: each graph's own numbers");
            Ok(!new TaskSettings().GrowthNotes, "settings: the memory note is off until you turn it on");
            using (var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"Sort\":\"ram\",\"HistoryInTray\":true}")))
            { var old = (TaskSettings)new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(TaskSettings)).ReadObject(ms); Ok(old.Sort == "ram" && !old.GrowthNotes && old.HungNotes, "settings: a 1.9 file still loads, the new one off"); }
            var zip = new[] { new GhAsset { Name = "Hallow.Tasks.zip" } }; Func<string, bool> newer = tag => Updater.IsNewer(new GhRelease { Tag = tag, Assets = zip });
            Ok(!newer("v1.9") && !newer("v1.9.9") && !newer("v1.11") && !newer("v1.11.0") && newer("v1.11.1") && newer("v1.12") && newer("v2.0") && new GhRelease { Tag = "v1.10" }.Version > new GhRelease { Tag = "v1.9" }.Version && Updater.Ver(new GhRelease { Tag = "v1.10" }.Version) == "1.10", "updates: 1.10 is newer than 1.9 (numbers, not text)");
        }

        static void Walk(object o, List<object> into)
        {
            if (o == null) return; into.Add(o); var t = o as TextBlock; if (t != null) return;
            var d = o as DependencyObject; if (d != null) foreach (var c in LogicalTreeHelper.GetChildren(d)) Walk(c, into);
        }
        static string Words(Window w) { var l = new List<object>(); Walk(w.Content, l); return string.Join("|", l.OfType<TextBlock>().Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text)); }
        // the real page with made-up processes, on a window that is never shown: point, click, clear, click in the biggest list
        static void V110Window()
        {
            string err = null; var res = new List<string>(); Action<bool, string> ok = (b, n) => res.Add((b ? "1" : "0") + n);
            var th = new Thread(() =>
            {
                bool on = Snap.On, fz = TaskSettings.Frozen;
                try
                {
                    Snap.On = true; TaskSettings.Frozen = true;
                    var app = Application.Current; if (app == null) app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    // the app's own theme (the test build is another assembly, as in 1.8's test)
                    string xaml; using (var s = typeof(Program).Assembly.GetManifestResourceStream("HallowTasks.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
                    app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(Accent.ApplyTo(xaml.Replace("assembly=HallowTasks", "assembly=" + typeof(Program).Assembly.GetName().Name), Accent.Default)));
                    var c = new Controller(true, true); c.SampleNow(); c.SnapRecent(true); c.SampleNow();
                    var w = new MainWindow(c); w.SnapPerf(15, null, 0); w.Show("performance"); Snap.Save(w, Path.Combine(Dir, "v110.png"), 1300, 800);
                    Func<string, Graph> graph = id => { var l = new List<object>(); Walk(w.Content, l); return l.OfType<Graph>().First(q => q.Id == id); };
                    ok(Words(w).Contains("Point at a graph") && Words(w).Contains("Biggest in the last 15 minutes") && Words(w).Contains("closed since"), "window: the hint and the biggest list");
                    var g = graph("cpu"); double gw = g.ActualWidth; ok(gw > 100, "window: the graph has a size");
                    TimeSpan half; double x = 0; var want = DateTime.Now.AddMinutes(-10.5); for (double i = 0; i < gw; i++) if (Math.Abs((g.TimeAt(i, out half).Value - want).TotalSeconds) < 2) x = i;
                    w.PointAt(g, x, false); var t = Words(w); ok(t.Contains("CPU at ") && t.IndexOf("Video Export  closed since") >= 0 && !t.Contains("Point at a graph") && g.Hover != null && g.Pin == null && !t.Contains("Clear"), "window: pointing says what was busy then, also when it has closed");
                    w.PointAt(g, x, true); ok(graph("disk").Pin != null && Words(w).Contains("|CPU at "), "window: a click keeps the moment on every graph");
                    var clear = new List<object>(); Walk(w.Content, clear); var cb = clear.OfType<Button>().FirstOrDefault(q => "Clear".Equals(q.Content)); ok(cb != null, "window: Clear is offered for a kept moment");
                    if (cb != null) cb.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); ok(graph("disk").Pin == null, "window: Clear lets it go");
                    var bl = new List<object>(); Walk(w.Content, bl); var bb = bl.OfType<Button>().First(q => (System.Windows.Automation.AutomationProperties.GetName(q) ?? "").StartsWith("Video Export, closed since")); bb.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    ok(graph("cpu").Pin != null, "window: a click in the biggest list goes to that moment");
                    ok(Words(w).Contains("updsvc") && Words(w).Contains("Memory grew from"), "window: growing memory is said beside the graphs");
                    w.Show("processes"); w.SnapSelect("exe:updsvc", false); w.Refresh(); ok(Words(w).Contains("Memory grew from") && Words(w).Contains("It may be leaking memory"), "window: and in the app's details");
                    // 1.11: the bar on the left - every page has an icon and a name, and they all fit in the smallest window (600 high, less its title bar)
                    w.Show("services"); Snap.Save(w, Path.Combine(Dir, "v111.png"), 1000, 560); var ro = new List<object>(); Walk(w.Content, ro); var rail = ro.OfType<Rail>().Single(); var rb = ro.OfType<RailButton>().OrderBy(b => b.TranslatePoint(new Point(0, 0), rail).Y).ToList();
                    ok(rb.Count == MainWindow.Pages.Length && rb.All(b => b.Icon != null && MainWindow.Pages.Any(p => p[1].Equals(b.Content) && p[1] == System.Windows.Automation.AutomationProperties.GetName(b))), "bar: every page has its icon and its name");
                    var tops = rb.Select(b => b.TranslatePoint(new Point(0, 0), rail).Y).ToList();
                    ok(tops[0] >= 50 && Enumerable.Range(1, rb.Count - 1).All(i => tops[i] >= tops[i - 1] + rb[i - 1].ActualHeight) && tops.Last() + rb.Last().ActualHeight <= 560 && rb.All(b => b.ActualHeight >= 34), "bar: all of them fit in the smallest window, none over another");
                    ok(rb.Where(b => b.IsChecked == true).Select(b => (string)b.Content).SequenceEqual(new[] { "Services" }), "bar: only the open page is marked");
                    rb.First(b => "Settings".Equals(b.Content)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); ok(rb.Where(b => b.IsChecked == true).Select(b => (string)b.Content).SequenceEqual(new[] { "Settings" }), "bar: a click opens that page");
                    w.Show("processes"); w.SnapSelect("exe:updsvc", false); w.Refresh();
                    c.SnapRecent(false); c.SampleNow(); w.Refresh(); ok(!Words(w).Contains("Memory grew from"), "window: and gone when it isn't so any more");
                }
                catch (Exception e) { err = e.ToString(); }
                finally { Snap.On = on; TaskSettings.Frozen = fz; }
            });
            th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start(); if (!th.Join(30000)) err = "took too long";
            foreach (var r in res) Ok(r[0] == '1', r.Substring(1)); Ok(err == null, "window: the page works without being shown" + (err == null ? "" : " - " + err));
        }

        static void V110Copy()
        {
            var exe = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location)), "HallowTasks.exe");
            if (!File.Exists(exe)) { Ok(false, "HallowTasks.exe is built"); return; }
            var dir = Path.Combine(Dir, "recent110"); Directory.CreateDirectory(dir);
            var app = StartCopy(exe, dir, true);
            try
            {
                Pipe(dir, "test-sample"); var st = Parse(Pipe(dir, "status"));
                Ok(st != null && Convert.ToInt32(st["recentSamples"]) >= 1 && Convert.ToInt32(st["memoryGrowing"]) == 0 && st.ContainsKey("history") && st.ContainsKey("preciseDisk") && st.ContainsKey("busyApps"), "copy: status has the two new counts beside the old fields");
                var d = Parse(Pipe(dir, "test-recent grow"));
                var cpu = d == null ? "" : string.Join(",", ((System.Collections.IEnumerable)d["cpu"]).Cast<object>()); var gr = d == null ? "" : string.Join(",", ((System.Collections.IEnumerable)d["growing"]).Cast<object>());
                Ok(cpu.Contains("Video Export|closed since") && gr.StartsWith("updsvc|Memory grew from ") && Convert.ToInt64(d["bytes"]) < 2000000, "copy: the made-up half hour (" + cpu + "; " + gr + ")");
                var js = Pipe(dir, "status"); Ok(js != null && js.Contains("\"memoryGrowing\":1") && !js.Contains("updsvc") && !js.Contains("Video Export"), "copy: status says how many, never which");
                Ok(Pipe(dir, "test-calls") == "ok []" && Pipe(dir, "test-notes") == "ok []", "copy: nothing was ended or changed, and no note by default");
                Ok(Pipe(dir, "test-ram updsvc.exe 30") == "ok 0", "copy: memory given back - the count is 0 again");
                var disk = string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => File.ReadAllText(f))); Ok(!disk.Contains("Video Export") && !disk.Contains("grew from"), "copy: none of it is written to disk");
                Ok(Pipe(dir, "quit") == "ok" && app.WaitForExit(8000), "1.10 copy quits");
                Ok(!Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains("Video Export")), "copy: nor when it quits");
                // History in the tray off: samples for Remote / Hub aren't kept here either
                File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"HistoryInTray\":false}"); app = StartCopy(exe, dir, true);
                Pipe(dir, "test-sample"); Pipe(dir, "quick"); st = Parse(Pipe(dir, "status")); Ok(st != null && Convert.ToInt32(st["recentSamples"]) == 0, "copy: with History in the tray off, nothing is kept while the window is closed");
                Pipe(dir, "quit"); app.WaitForExit(8000);
            }
            finally { try { if (!app.HasExited) app.Kill(); } catch { } }
        }
    }
}

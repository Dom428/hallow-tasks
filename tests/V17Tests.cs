// Hallow Tasks 1.7 tests: Tasks on the phone - the pipe's "top", "close-hung", "boost-start" and "boost-stop" that Hallow Remote 1.29
// passes on to the phone. A test copy with made-up processes and the fake process layer first (nothing real is ended or changed): what
// top lists (the game shown, names and numbers only), Close only where the window offers it (never a game, anti-cheat, a launcher,
// Windows, Hallow), Windows refusing, a recovered app, Game boost with a saved profile (never the game or anti-cheat) and Restore. Then
// a test copy with the REAL sampler (read-only) and a stand-in this test starts in its own temp folder that really stops responding:
// close-hung ends that stand-in and nothing else.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace HallowTasks.Tests
{
    public static partial class Run
    {
        static void V17() { V17Fake(); V17Real(); }

        static List<Dictionary<string, object>> Rows(Dictionary<string, object> d, string k)
        {
            object v; if (d == null || !d.TryGetValue(k, out v) || !(v is IEnumerable)) return new List<Dictionary<string, object>>();
            return ((IEnumerable)v).OfType<Dictionary<string, object>>().ToList();
        }
        static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }
        static bool Flag(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v is bool && (bool)v; }

        static void V17Fake()
        {
            var exe = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location)), "HallowTasks.exe");
            if (!File.Exists(exe)) { Ok(false, "HallowTasks.exe is built"); return; }
            var dir = Path.Combine(Dir, "phone17"); Directory.CreateDirectory(dir);
            var app = StartCopy(exe, dir, true);
            try
            {
                for (int i = 0; i < 3; i++) Pipe(dir, "test-sample");
                Ok(Pipe(dir, "test-game on") == "ok DeltaForceClient-Win64-Shipping.exe", "1.7 copy: the made-up game is running");
                var raw = Pipe(dir, "top"); var t = Parse(raw);
                Ok(t != null && Str(t, "app") == "Tasks" && Str(t, "version") == Program.Version && Str(t, "sampled") != null, "top: answers with the version and when it was sampled");
                var game = t == null ? null : t["game"] as Dictionary<string, object>;
                Ok(game != null && Str(game, "name") == "Delta Force" && Convert.ToDouble(game["cpu"]) > 10 && Convert.ToInt64(game["ram"]) > 1L << 30 && game.ContainsKey("gpu") && game.ContainsKey("disk"), "top: the game shown on its own (name, CPU, GPU, memory, disk)");
                var apps = Rows(t, "apps");
                Ok(apps.Count == Controller.PhoneTopMax && !apps.Any(a => Str(a, "name") == "Delta Force"), "top: the 8 apps with the most Impact, without the game (" + apps.Count + ")");
                var imp = apps.Select(a => Convert.ToDouble(a["impact"])).ToList();
                Ok(imp.Zip(imp.Skip(1), (a, b) => a >= b).All(x => x), "top: biggest Impact first: " + string.Join(", ", apps.Select(a => Str(a, "name"))));
                Ok(apps.All(a => a.ContainsKey("cpu") && a.ContainsKey("gpu") && a.ContainsKey("ram") && a.ContainsKey("disk")), "top: every app has CPU, GPU, memory and disk");
                Ok(!apps.Any(a => Str(a, "name") == "System Idle Process" || Str(a, "name") == "idle"), "top: never the idle process");
                Ok(raw != null && !raw.Contains(":\\\\") && !raw.Contains("Alex") && !raw.Contains(".exe\""), "top: names and numbers only - no paths, user names or exe names");
                Ok(Rows(t, "hung").Count == 0, "top: nothing Not responding yet");
                var b0 = t == null ? null : t["boost"] as Dictionary<string, object>;
                Ok(b0 != null && !Flag(b0, "active") && Rows(b0, "profile").Count == 0 && Flag(b0, "gameRunning"), "top: Game boost off, no profile, a game running");

                // ---- Not responding: Notepad (may close), the game, anti-cheat, Explorer, a launcher, Hallow (never)
                Ok(Pipe(dir, "test-hung on") == "ok 1", "made-up Notepad is Not responding");
                foreach (var x in new[] { "+DeltaForceClient-Win64-Shipping.exe", "+SGuard64.exe", "+explorer.exe", "+steam.exe", "+HallowMixer.exe", "+Spotify.exe" }) Pipe(dir, "test-hung " + x);
                t = Parse(Pipe(dir, "top")); var hung = Rows(t, "hung");
                Func<string, Dictionary<string, object>> H = n => hung.FirstOrDefault(h => Str(h, "name") == n);
                Ok(hung.Count == 7, "top lists 7 Not responding apps: " + string.Join(", ", hung.Select(h => Str(h, "name") + (Flag(h, "canClose") ? "" : " (no)"))));
                Ok(H("Notepad") != null && Flag(H("Notepad"), "canClose") && Str(H("Notepad"), "id").StartsWith("7400:") && Str(H("Notepad"), "why") == null, "Notepad: Close offered, id = pid:start time");
                Ok(H("Spotify") != null && Flag(H("Spotify"), "canClose"), "Spotify: Close offered");
                Ok(H("Delta Force") != null && !Flag(H("Delta Force"), "canClose") && Str(H("Delta Force"), "why").Contains("your game"), "the game: never - " + Str(H("Delta Force"), "why"));
                Ok(H("SGuard") != null && !Flag(H("SGuard"), "canClose") && Str(H("SGuard"), "why").Contains("anti-cheat"), "anti-cheat: never - " + Str(H("SGuard"), "why"));
                var others = hung.Where(h => Str(h, "name") != "Notepad" && Str(h, "name") != "Spotify" && Str(h, "name") != "Delta Force" && Str(h, "name") != "SGuard").ToList();
                Ok(others.Count == 3 && others.All(h => !Flag(h, "canClose") && Str(h, "why") != null), "Explorer, Steam, Hallow: never - " + string.Join(" | ", others.Select(h => Str(h, "why"))));
                // every refused one is refused again by close-hung itself (even when asked directly), and nothing is sent to the process layer
                foreach (var h in hung.Where(x => !Flag(x, "canClose")))
                {
                    var r = Pipe(dir, "close-hung " + Str(h, "id"));
                    Ok(r != null && r.StartsWith("error "), "close-hung refuses " + Str(h, "name") + ": " + r);
                }
                Ok(Pipe(dir, "test-closer") == "ok []", "...nothing was ended or asked to close");
                Ok(Pipe(dir, "close-hung 4300:1").StartsWith("error That app has closed") && Pipe(dir, "close-hung C:\\x").StartsWith("error That isn't one") && Pipe(dir, "close-hung").StartsWith("error"), "close-hung: an unknown or malformed id does nothing");
                // Spotify recovers before the click: nothing is closed
                var spotId = Str(H("Spotify"), "id");
                Pipe(dir, "test-hung off"); Pipe(dir, "test-hung on");
                var rr = Pipe(dir, "close-hung " + spotId);
                Ok(rr == "error It's responding again - nothing was closed.", "an app that recovered isn't closed: " + rr);
                // Notepad: ended right away, only Notepad
                var np = Parse(Pipe(dir, "top")); var nid = Str(Rows(np, "hung").First(h => Str(h, "name") == "Notepad"), "id");
                var ok = Pipe(dir, "close-hung " + nid); var okd = Parse(ok);
                Ok(okd != null && Str(okd, "result") == "ended" && Str(okd, "name") == "Notepad" && Str(okd, "msg") == "Notepad closed.", "close-hung Notepad: ended right away - " + ok);
                Ok(Pipe(dir, "test-closer") == "ok [\"kill 7400\"]", "...only Notepad was ended: " + Pipe(dir, "test-closer"));
                Ok(Parse(Pipe(dir, "close-hung " + nid)) != null && Pipe(dir, "test-closer") == "ok [\"kill 7400\"]", "a second Close finds it already closed and ends nothing more");
                // Windows refusing (it runs as admin): said in plain words
                Pipe(dir, "test-hung +Spotify.exe"); Pipe(dir, "test-closer-deny 4800");
                var sid = Str(Rows(Parse(Pipe(dir, "top")), "hung").First(h => Str(h, "name") == "Spotify"), "id");
                var den = Pipe(dir, "close-hung " + sid);
                Ok(den != null && den.StartsWith("error Windows protects Spotify"), "Windows refusing is said in plain words: " + den);
                var st = Parse(Pipe(dir, "status")); var log = st == null ? new List<string>() : ((IEnumerable)st["log"]).OfType<string>().ToList();
                Ok(log.Any(l => l.Contains("phone: close not responding - forced")) && log.Any(l => l.Contains("phone: close not responding refused")), "Tasks' log says what the phone did");
                Ok(log.Where(l => l.Contains("phone:")).All(l => !l.ToLowerInvariant().Contains("notepad") && !l.ToLowerInvariant().Contains("spotify")), "...without the app's name in the phone lines");
                Pipe(dir, "test-hung off");

                // ---- Game boost
                Ok(Pipe(dir, "boost-stop") == "error Game boost isn't on - nothing to put back.", "boost-stop when it's off: says so");
                Ok(Pipe(dir, "boost-start").StartsWith("error No Boost profile saved yet"), "boost-start without a profile: says so, does nothing");
                Ok(Pipe(dir, "test-boostprofile deltaforceclient-win64-shipping:close,sguard64:below,hallowmixer:eco,explorer:below") == "ok 4", "a profile of only things Game boost never touches");
                var none = Pipe(dir, "boost-start");
                Ok(none != null && none.StartsWith("error None of your Boost profile's apps are running"), "boost-start: the game, anti-cheat, Hallow and Windows are skipped - " + none);
                var calls = Pipe(dir, "test-calls");
                Ok(!calls.Contains(" 5020") && !calls.Contains(" 5044") && !calls.Contains(" 6110") && !calls.Contains(" 3620"), "...and never touched: " + calls);
                Ok(Pipe(dir, "test-boostprofile discord:below,obs64:eco,spotify:close:reopen") == "ok 3", "a profile: Discord Below normal, OBS Efficiency, Spotify Close (reopen after)");
                t = Parse(Pipe(dir, "top")); var bp = t["boost"] as Dictionary<string, object>; var prof = Rows(bp, "profile");
                Ok(prof.Count == 3 && prof.All(p => Flag(p, "running")) && Str(prof[0], "word") == "Below normal" && Str(prof[1], "word") == "Efficiency mode" && Str(prof[2], "word") == "Close" && Flag(prof[2], "reopen"), "top: what Start will do (the profile, each running)");
                var before = Pipe(dir, "test-closer");
                var go = Parse(Pipe(dir, "boost-start"));
                Ok(go != null && Convert.ToInt32(go["applied"]) == 3 && Str(go, "msg").StartsWith("3 apps boosted - everything goes back when the game closes"), "boost-start: 3 apps boosted - " + Str(go, "msg"));
                calls = Pipe(dir, "test-calls"); var cl = Pipe(dir, "test-closer"); cl = cl.Substring(before.Length - 1);   // what the boost asked (after the earlier denied Close)
                Ok(calls.Contains("prio 4100 BelowNormal") && calls.Contains("eco 4700 on") && cl.Contains("close 4800") && !cl.Contains("kill"), "Discord lowered, OBS in Efficiency, Spotify asked nicely to close (never Force close): " + cl);
                Ok(!calls.Contains(" 5020") && !calls.Contains(" 5044") && !cl.Contains(" 5020") && !cl.Contains(" 5044"), "the game and anti-cheat untouched");
                t = Parse(Pipe(dir, "top")); bp = t["boost"] as Dictionary<string, object>; var now = Rows(bp, "now");
                Ok(Flag(bp, "active") && now.Any(n => Str(n, "name") == "Discord" && Str(n, "what") == "Below normal") && now.Any(n => Str(n, "name") == "OBS Studio" && Str(n, "what") == "Efficiency mode") && now.Any(n => Str(n, "name") == "Spotify"),
                    "top: what was done - " + string.Join(", ", now.Select(n => Str(n, "name") + ": " + Str(n, "what"))));
                var stop = Parse(Pipe(dir, "boost-stop"));
                Ok(stop != null && Str(stop, "msg").Contains("back to normal") && Pipe(dir, "test-prio 4100") == "ok Normal", "boost-stop: everything put back - " + Str(stop, "msg"));
                t = Parse(Pipe(dir, "top")); Ok(!Flag(t["boost"] as Dictionary<string, object>, "active") && Rows(t["boost"] as Dictionary<string, object>, "now").Count == 0, "top: Game boost off again");
                Ok(Pipe(dir, "quit") == "ok" && app.WaitForExit(8000), "1.7 copy quits");
            }
            finally { try { if (!app.HasExited) app.Kill(); } catch { } }
        }

        // a test copy with the REAL sampler (read-only) and a stand-in that really stops responding: only the stand-in is ended
        static void V17Real()
        {
            var exe = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location)), "HallowTasks.exe");
            if (!File.Exists(StandInExe)) { Ok(false, "StandIn.exe is built"); return; }
            var dir = Path.Combine(Dir, "phone17real"); Directory.CreateDirectory(dir);
            var t = Path.Combine(Dir, "hung17"); Directory.CreateDirectory(t);
            var hungExe = Path.Combine(t, "PhoneStuckApp.exe"); File.Copy(StandInExe, hungExe, true);
            var app = StartCopy(exe, dir, false);
            Process h = null;
            try
            {
                h = Process.Start(new ProcessStartInfo(hungExe, "hang 120") { UseShellExecute = false });
                Dictionary<string, object> row = null; var until = DateTime.Now.AddSeconds(25);
                while (DateTime.Now < until && row == null)
                {
                    Thread.Sleep(1500);
                    var top = Parse(Pipe(dir, "top", 8000));
                    row = Rows(top, "hung").FirstOrDefault(x => (Str(x, "id") ?? "").StartsWith(h.Id + ":"));
                }
                Ok(row != null && Flag(row, "canClose") && Str(row, "name") == "PhoneStuckApp", "real copy: top lists the stand-in as Not responding with Close offered (" + (row == null ? "not seen" : Str(row, "name")) + ")");
                if (row == null || !Str(row, "id").StartsWith(h.Id + ":")) return;   // never closes anything but the stand-in
                var sw = Stopwatch.StartNew(); var r = Pipe(dir, "close-hung " + Str(row, "id"), 8000); var exited = h.WaitForExit(3000); sw.Stop();
                Ok(r != null && r.StartsWith("ok {\"result\":\"ended\"") && exited && sw.ElapsedMilliseconds < 5000, "real copy: close-hung ended the stand-in right away (" + sw.ElapsedMilliseconds + " ms): " + r);
                Ok(Pipe(dir, "quit") == "ok" && app.WaitForExit(8000), "real 1.7 copy quits");
            }
            finally { try { if (!app.HasExited) app.Kill(); } catch { } KillUnder(t); }
        }
    }
}

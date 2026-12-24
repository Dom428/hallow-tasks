// Hallow Tasks 1.10 - the memory growth watch: an app whose memory climbs steadily for a long time (a likely leak) gets a plain line on
// its row and details - "grew from 400 MB to 2.1 GB in 25 minutes and hasn't gone down". It only looks at the memory numbers of the
// samples the app already takes, keeps one number a minute per process (its lowest that minute) for an hour, in memory only, and never
// opens, measures or changes a process. Ending something stays your click on the window's own End task, with all its rules.
//   Said only when all of this is true for 20 minutes or longer:
//   - the process has run for 5 minutes before the climb is counted (still loading doesn't count);
//   - it grew by at least 300 MB and by 40% of what it had (at most 1 GB is asked for);
//   - every fifth of that time added to it, and none added nearly half (one big load, or a jump that then stays, isn't a leak);
//   - what counts is the level it never came back under: memory that goes up and down (garbage collected apps) has a flat one.
//     After one big drop the climb must pass the old peak by a quarter first - it may only be the next turn of the same wave;
//   - its app didn't open more processes meanwhile (a browser opening tabs);
//   - it isn't a game (known, yours, Hub's, in a game library folder, or a window that keeps the GPU busy), anti-cheat, Windows or Tasks.
//   It stops being said when the memory comes back down by half of the climb, when it hasn't grown for 20 minutes, or when it closes.
//   A process is its id and its start time, so an id that Windows gives to another program starts from nothing.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowTasks
{
    public class Growing
    {
        public int Pid; public long Created; public string Name, Title; public long From, Now; public DateTime Since, At; public bool Dips;
        public string Text(bool process)
        {
            return (process ? "Its memory grew" : "Memory grew") + " from " + Fmt.Bytes(From) + " to " + Fmt.Bytes(Now) + " in " + GrowthWatch.Span(At - Since) + (Dips ? " - it dips now and then, but never back to where it was" : " and hasn't gone down");
        }
        // canEnd: the window's own End task is offered for it (never for Windows, games, anti-cheat)
        public static string Advice(bool canEnd)
        {
            return "It may be leaking memory. Save your work in it, close it and open it again to get the memory back" + (canEnd ? " - or use End task if it won't close." : ".") + " Some apps do this on purpose (a big project, a long recording).";
        }
    }

    public class GrowthWatch
    {
        public const int StepSeconds = 60, Keep = 60, MinMinutes = 20, WarmMinutes = 5, GapSeconds = 180, MaxTracks = 1500, SettledMinutes = 20;
        public const double MinMb = 300, MinShare = 0.4, MaxAskMb = 1024;
        static readonly int[] Windows = { 60, 45, 30, 20 };   // the longest one that fits is the one that's told

        class Track
        {
            public long Created; public string Name; public float Low = float.MaxValue;   // the lowest of the minute that runs
            public float[] V; public ushort[] Peers; public int N, HotAgo = 1000;
            public float Peak, OldPeak; public DateTime OldPeakAt;
            public Growing Found; public float Best; public DateTime BestAt;
        }
        readonly Dictionary<int, Track> tracks = new Dictionary<int, Track>();
        readonly DateTime[] times = new DateTime[Keep]; int nTimes;   // when each kept minute ended (oldest first)
        DateTime minute, last = DateTime.MinValue;
        readonly HashSet<string> noted = new HashSet<string>();
        public int Count { get; private set; }        // how many processes it says this about now
        public int Tracked { get { return tracks.Count; } }

        public void Clear() { tracks.Clear(); nTimes = 0; last = DateTime.MinValue; Count = 0; noted.Clear(); }

        // one sample the app took anyway
        public void Push(IList<AppGroup> groups, ProcInfo game, IEnumerable<string> extraGames, string windowsDir, int selfPid, DateTime now)
        {
            // a long pause (sleep, nothing sampled) or the clock set back: what happened meanwhile isn't known, so it starts over
            if (last != DateTime.MinValue && (now < last || (now - last).TotalSeconds > GapSeconds)) Clear();
            if (last == DateTime.MinValue) minute = now;
            last = now;
            if ((now - minute).TotalSeconds >= StepSeconds) { Roll(groups, game, extraGames, windowsDir, selfPid, now); minute = now; }
            int found = 0;
            foreach (var g in groups) foreach (var p in g.Members)
                {
                    Track t;
                    if (!tracks.TryGetValue(p.Pid, out t) || t.Created != p.CreateTime)
                    {
                        if (p.Pid <= 4 || p.Pid == selfPid || p.Ram <= 0 || tracks.Count >= MaxTracks && t == null) continue;
                        tracks[p.Pid] = t = new Track { Created = p.CreateTime, Name = p.Name };
                    }
                    if (p.Ram <= 0) continue;
                    float mb = p.Ram / 1048576f; if (mb < t.Low) t.Low = mb;
                    if (t.Found == null) continue;
                    if (mb < Half(t)) { Forget(t); continue; }   // it gave the memory back
                    t.Found.Now = p.Ram; t.Found.At = now; found++;
                }
            Count = found;
        }
        static float Half(Track t) { float from = t.Found.From / 1048576f; return from + (Math.Max(t.Best, from) - from) / 2; }
        static void Forget(Track t) { t.Found = null; }

        // a minute is over: note each process's lowest, forget the closed ones, look at the climbs
        void Roll(IList<AppGroup> groups, ProcInfo game, IEnumerable<string> extraGames, string windowsDir, int selfPid, DateTime now)
        {
            if (nTimes == Keep) { Array.Copy(times, 1, times, 0, Keep - 1); nTimes--; } times[nTimes++] = now;
            var alive = new HashSet<int>();
            foreach (var g in groups)
            {
                ushort peers = (ushort)Math.Min(60000, g.Members.Count);
                foreach (var p in g.Members)
                {
                    Track t; if (!tracks.TryGetValue(p.Pid, out t) || t.Created != p.CreateTime || t.Low == float.MaxValue) continue;
                    alive.Add(p.Pid);
                    if (t.V == null) { t.V = new float[Keep]; t.Peers = new ushort[Keep]; }
                    if (t.N == Keep) { Array.Copy(t.V, 1, t.V, 0, Keep - 1); Array.Copy(t.Peers, 1, t.Peers, 0, Keep - 1); t.N--; }
                    float v = t.Low; t.V[t.N] = v; t.Peers[t.N++] = peers; t.Low = float.MaxValue;
                    t.HotAgo = p.HasWindow && p.Gpu >= 25 ? 0 : t.HotAgo + 1;
                    if (v < t.Peak - Math.Max(100, t.Peak / 4)) { t.OldPeak = Math.Max(t.OldPeak, t.Peak); t.OldPeakAt = now; t.Peak = v; } else t.Peak = Math.Max(t.Peak, v);
                    if (t.OldPeak > 0 && (now - t.OldPeakAt).TotalHours >= 3) t.OldPeak = 0;

                    if (t.Found != null)
                    {
                        if (v > t.Best * 1.02f) { t.Best = v; t.BestAt = now; }
                        if ((now - t.BestAt).TotalMinutes >= SettledMinutes || Skip(p, g, t, game, extraGames, windowsDir, selfPid)) Forget(t);
                        continue;
                    }
                    bool dips; int w = Climb(t, p.CreateTime, out dips); if (w == 0 || Skip(p, g, t, game, extraGames, windowsDir, selfPid)) continue;
                    t.Best = v; t.BestAt = now;
                    t.Found = new Growing { Pid = p.Pid, Created = p.CreateTime, Name = p.Name, Title = g.Title, From = (long)(t.V[t.N - w] * 1048576), Now = p.Ram, Since = times[nTimes - w], At = now, Dips = dips };
                }
            }
            if (tracks.Count > alive.Count) foreach (var k in tracks.Keys.Where(k => !alive.Contains(k)).ToList()) tracks.Remove(k);
        }
        // the longest stretch (minutes) that ends now and is a steady climb; 0 = none
        int Climb(Track t, long created, out bool dips)
        {
            dips = false;
            foreach (var w in Windows)
            {
                if (t.N < w || nTimes < w) continue;
                DateTime born; try { born = DateTime.FromFileTime(created); } catch { born = DateTime.MinValue; }
                if ((times[nTimes - w] - born).TotalMinutes < WarmMinutes) continue;
                if (t.Peers[t.N - 1] > t.Peers[t.N - w] + 1) continue;
                if (Steady(t.V, t.N - w, w, t.OldPeak, out dips)) return w;
            }
            return 0;
        }
        // v[from .. from + n): MB, one a minute. Pure, so every shape can be tested.
        public static bool Steady(float[] v, int from, int n, double oldPeak, out bool dips)
        {
            dips = false; if (n < 10) return false;
            // the level it never came back under
            var f = new double[n]; double low = double.MaxValue; for (int i = n - 1; i >= 0; i--) { low = Math.Min(low, v[from + i]); f[i] = low; }
            double a = f[0], grew = f[n - 1] - a;
            if (grew < Math.Max(MinMb, Math.Min(MaxAskMb, a * MinShare))) return false;
            for (int s = 0; s < 5; s++)
            {
                double part = f[(s + 1) * (n - 1) / 5] - f[s * (n - 1) / 5];
                if (part < grew * 0.06 || part > grew * 0.45) return false;
            }
            int drops = 0; double top = v[from];
            for (int i = 1; i < n; i++) { double x = v[from + i]; if (x < top - grew * 0.1) { drops++; top = x; } else top = Math.Max(top, x); }
            dips = drops > 0;
            return drops >= 2 || (drops == 0 && (oldPeak <= 0 || v[from + n - 1] >= oldPeak * 1.25));
        }
        static bool Skip(ProcInfo p, AppGroup g, Track t, ProcInfo game, IEnumerable<string> extraGames, string windowsDir, int selfPid)
        {
            if (p.Pid == selfPid || g.IsGame || g.IsAntiCheat || Known.IsAntiCheat(p.Name) || Known.IsGameName(p.Name, extraGames) || Known.IsProtected(p, windowsDir)) return true;
            if (game != null && g.Members.Any(m => m.Pid == game.Pid && m.CreateTime == game.CreateTime)) return true;
            return InGameFolder(p.Path) || t.HotAgo < MinMinutes;
        }
        static readonly string[] GameFolders = { @"\steamapps\common\", @"\epic games\", @"\xboxgames\", @"\riot games\", @"\gog games\", @"\gog galaxy\games\", @"\ea games\", @"\ubisoft game launcher\games\", @"\battle.net\games\" };
        public static bool InGameFolder(string path) { return path != null && GameFolders.Any(f => path.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 && path.IndexOf(@"\Epic Games\Launcher\", StringComparison.OrdinalIgnoreCase) < 0); }

        // ---- reading
        public Growing Of(ProcInfo p) { Track t; return p != null && tracks.TryGetValue(p.Pid, out t) && t.Created == p.CreateTime ? t.Found : null; }
        public Growing Of(AppGroup g)
        {
            if (Count == 0 || g == null) return null;
            Growing r = null; foreach (var m in g.Members) { var x = Of(m); if (x != null && (r == null || x.Now - x.From > r.Now - r.From)) r = x; } return r;
        }
        public List<Growing> All() { return tracks.Values.Where(t => t.Found != null).Select(t => t.Found).OrderByDescending(x => x.Now - x.From).ToList(); }
        // for the optional quiet note: each one once, never while a game runs
        public List<Growing> NewOnes(ProcInfo game)
        {
            if (Count == 0 || game != null) return new List<Growing>();
            return All().Where(x => noted.Add(x.Pid + ":" + x.Created)).ToList();
        }
        public static string Span(TimeSpan t)
        {
            int m = Math.Max(1, (int)Math.Round(t.TotalMinutes));
            return m < 60 ? m + " minute" + (m == 1 ? "" : "s") : m / 60 + " h" + (m % 60 == 0 ? "" : " " + m % 60 + " min");
        }
        // at most this many bytes, whatever runs
        public static long MaxBytes { get { return MaxTracks * (Keep * 6L + 200); } }
    }
}

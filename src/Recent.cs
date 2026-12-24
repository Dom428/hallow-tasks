// Hallow Tasks 1.10 - "What was that?": the last 30 minutes, in memory only (never written to disk, gone when Hallow Tasks closes).
// It is fed by the samples the app already takes (once a second while the window is open, every 5 s in the tray) and takes none of
// its own. Per sample: the PC's totals (the Performance graphs over 5 / 15 / 30 minutes) and the apps that were at the top by CPU, GPU,
// GPU memory, memory and disk - at most 20. Everything sits in arrays of a fixed size (Slots x AppsPerSlot small numbers) plus one
// shared name per app, so it can never grow past about 1.3 MB however long it runs. An app that has closed since keeps its name here
// for as long as one of its samples is kept.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowTasks
{
    public enum By { Cpu, Gpu, GpuMem, Ram, Disk, None }   // None: nothing per app to rank by (network) - the busiest apps instead

    public class RecentApp
    {
        public string Key, Title; public byte Kind;   // Kind as in History: 0 app, 1 game, 2 anti-cheat, 3 Windows
        public double Cpu, Gpu, Disk; public long Ram, GpuMem;
        public double Value(By m) { return m == By.Cpu ? Cpu : m == By.Gpu ? Gpu : m == By.GpuMem ? GpuMem : m == By.Ram ? Ram : m == By.Disk ? Disk : Cpu; }
        public static string Text(By m, double v) { return m == By.Cpu || m == By.Gpu || m == By.None ? Fmt.Pct(v) : m == By.Disk ? Fmt.Rate(v) : Fmt.Bytes((long)v); }
    }
    public class Moment { public DateTime At; public double[] Totals; public List<RecentApp> Apps; public double Total(string line) { return Totals[RecentStore.LineIndex(line)]; } }
    public class Biggest { public RecentApp App; public double Value; public DateTime At; }   // the app's highest number in the window, and when
    public struct RecentPoint { public DateTime At; public double V; }

    public class RecentStore
    {
        public const int Minutes = 30, Slots = Minutes * 60 + 60, AppsPerSlot = 20, TopPer = 5, MaxNames = 1024, MaxTitle = 80;
        // the whole-PC lines, by the Performance page's own names (percent, bytes/s for disk and network)
        public static readonly string[] Lines = { "cpu", "gpu3d", "gpuenc", "gpudec", "gpucopy", "ram", "vram", "diskr", "diskw", "netup", "netdown" };
        public static int LineIndex(string line) { return Array.IndexOf(Lines, line); }

        struct Entry { public ushort Name, Cpu, Gpu, GpuMb; public int RamMb; public float Disk; }   // 16 bytes; CPU / GPU in hundredths of a percent
        class Name { public string Key, Title; public byte Kind; public int Refs; }

        readonly object gate = new object();
        long[] at; float[] totals; byte[] used; Entry[] entries;   // made at the first sample
        int start, count;
        readonly List<Name> names = new List<Name>(); readonly Stack<ushort> free = new Stack<ushort>(); readonly Dictionary<string, ushort> byKey = new Dictionary<string, ushort>();
        readonly int[,] best = new int[5, TopPer];

        public int Count { get { return count; } }
        public int NameCount { get { lock (gate) return byKey.Count; } }
        public DateTime? Oldest { get { lock (gate) return count == 0 ? (DateTime?)null : new DateTime(at[start]); } }

        public void Clear() { lock (gate) ClearIn(); }
        void ClearIn() { start = 0; count = 0; names.Clear(); free.Clear(); byKey.Clear(); }

        public static double[] TotalsOf(SysStats s)
        {
            return new[] { s.Cpu, s.Gpu3D, s.GpuEncode, s.GpuDecode, s.GpuCopy, s.RamTotal > 0 ? 100.0 * s.RamUsed / s.RamTotal : 0, s.VramTotal > 0 ? 100.0 * s.VramUsed / s.VramTotal : 0,
                s.DiskRead, s.DiskWrite, s.NetUp, s.NetDown };
        }
        static double Val(AppGroup g, int m) { return m == 0 ? g.Cpu : m == 1 ? g.Gpu : m == 2 ? g.GpuMem : m == 3 ? g.Ram : g.DiskRead + g.DiskWrite; }
        static readonly double[] AtLeast = { 0.1, 0.1, 1048576, 20 * 1048576.0, 10240 };   // less than this isn't worth a place
        static float F(double v) { return double.IsNaN(v) || double.IsInfinity(v) || v < 0 ? 0 : (float)v; }
        static ushort U(double v) { return double.IsNaN(v) || v <= 0 ? (ushort)0 : v >= 65535 ? (ushort)65535 : (ushort)Math.Round(v); }

        // one sample the app took anyway
        public void Add(DateTime when, SysStats sys, IList<AppGroup> groups, ProcInfo game)
        {
            lock (gate)
            {
                if (at == null) { at = new long[Slots]; totals = new float[Slots * Lines.Length]; used = new byte[Slots]; entries = new Entry[Slots * AppsPerSlot]; }
                if (count > 0 && when.Ticks < at[(start + count - 1) % Slots]) ClearIn();   // the clock was set back: old times would mean nothing
                var cut = when.AddMinutes(-Minutes).Ticks;
                while (count > 0 && (count == Slots || at[start] < cut)) DropOldest();
                int slot = (start + count) % Slots; at[slot] = when.Ticks;
                var t = TotalsOf(sys); for (int i = 0; i < t.Length; i++) totals[slot * Lines.Length + i] = F(t[i]);

                // the top 5 of each kind, then rank by rank (every kind's first, every kind's second...) until 20 places are used
                for (int m = 0; m < 5; m++) for (int r = 0; r < TopPer; r++) best[m, r] = -1;
                for (int g = 0; g < groups.Count; g++)
                {
                    if (IsIdle(groups[g])) continue;
                    for (int m = 0; m < 5; m++)
                    {
                        var v = Val(groups[g], m); if (!(v >= AtLeast[m])) continue;
                        int r = TopPer; while (r > 0 && (best[m, r - 1] < 0 || Val(groups[best[m, r - 1]], m) < v)) r--;
                        if (r == TopPer) continue;
                        for (int k = TopPer - 1; k > r; k--) best[m, k] = best[m, k - 1];
                        best[m, r] = g;
                    }
                }
                int n = 0; var taken = new int[AppsPerSlot];
                for (int r = 0; r < TopPer && n < AppsPerSlot; r++)
                    for (int m = 0; m < 5 && n < AppsPerSlot; m++)
                    {
                        int g = best[m, r]; if (g < 0 || Array.IndexOf(taken, g, 0, n) >= 0) continue;
                        var x = groups[g]; ushort id; if (!NameOf(x, game, out id)) continue;
                        taken[n] = g;
                        entries[slot * AppsPerSlot + n] = new Entry { Name = id, Cpu = U(x.Cpu * 100), Gpu = U(x.Gpu * 100), GpuMb = U(x.GpuMem / 1048576.0), RamMb = (int)Math.Min(int.MaxValue, Math.Max(0, x.Ram) / 1048576), Disk = F(x.DiskRead + x.DiskWrite) };
                        n++;
                    }
                used[slot] = (byte)n; count++;
            }
        }
        public static bool IsIdle(AppGroup g) { return g.Key == "idle" || (g.Members.Count == 1 && g.Members[0].Pid == 0); }
        static byte KindOf(AppGroup g, ProcInfo game)
        {
            if (g.IsGame) return 1; if (game != null) foreach (var m in g.Members) if (m.Pid == game.Pid && m.CreateTime == game.CreateTime) return 1;
            return g.IsAntiCheat ? (byte)2 : g.IsProtected || g.Category == "Windows" ? (byte)3 : (byte)0;
        }
        bool NameOf(AppGroup g, ProcInfo game, out ushort id)
        {
            var key = g.Key ?? ""; if (key.Length > 400) key = key.Substring(0, 400);
            if (!byKey.TryGetValue(key, out id))
            {
                if (free.Count > 0) id = free.Pop();
                else if (names.Count < MaxNames) { id = (ushort)names.Count; names.Add(null); }
                else return false;   // more different apps in half an hour than anyone runs: the cap wins
                names[id] = new Name { Key = key }; byKey[key] = id;
            }
            var n = names[id]; n.Refs++; n.Kind = KindOf(g, game);
            var title = string.IsNullOrEmpty(g.Title) ? "?" : g.Title.Length > MaxTitle ? g.Title.Substring(0, MaxTitle) : g.Title;
            if (n.Title != title) n.Title = title;
            return true;
        }
        void DropOldest()
        {
            for (int i = 0; i < used[start]; i++)
            {
                var id = entries[start * AppsPerSlot + i].Name; var n = names[id];
                if (--n.Refs == 0) { byKey.Remove(n.Key); names[id] = null; free.Push(id); }
            }
            start = (start + 1) % Slots; count--;
        }

        // ---- reading
        int Slot(int i) { return (start + i) % Slots; }
        int FirstFrom(long ticks) { int lo = 0, hi = count; while (lo < hi) { int mid = (lo + hi) / 2; if (at[Slot(mid)] < ticks) lo = mid + 1; else hi = mid; } return lo; }
        double LineAt(int slot, int line) { return totals[slot * Lines.Length + line]; }
        static double Total(By m, Func<int, double> line) { return m == By.Gpu ? line(1) : m == By.GpuMem ? line(6) : m == By.Ram ? line(5) : m == By.Disk ? line(7) + line(8) : m == By.None ? line(9) + line(10) : line(0); }

        RecentApp App(Entry e) { var n = names[e.Name]; return new RecentApp { Key = n.Key, Title = n.Title, Kind = n.Kind, Cpu = e.Cpu / 100.0, Gpu = e.Gpu / 100.0, GpuMem = e.GpuMb * 1048576L, Ram = e.RamMb * 1048576L, Disk = e.Disk }; }
        Moment MomentAt(int i)
        {
            int s = Slot(i); var m = new Moment { At = new DateTime(at[s]), Totals = new double[Lines.Length], Apps = new List<RecentApp>() };
            for (int k = 0; k < Lines.Length; k++) m.Totals[k] = LineAt(s, k);
            for (int k = 0; k < used[s]; k++) m.Apps.Add(App(entries[s * AppsPerSlot + k]));
            return m;
        }
        // the moment under the mouse: inside [t - half, t + half] the one where the graph was highest (what you see there is its peak),
        // otherwise the nearest one at most `near` away; null = nothing was recorded then
        public Moment At(DateTime t, TimeSpan half, TimeSpan near, By m)
        {
            lock (gate)
            {
                if (count == 0) return null;
                int a = FirstFrom((t - half).Ticks), hit = -1; double top = -1;
                for (int i = a; i < count && at[Slot(i)] <= (t + half).Ticks; i++) { int s = Slot(i); var v = Total(m, k => LineAt(s, k)); if (v > top) { top = v; hit = i; } }
                if (hit < 0)
                {
                    int b = FirstFrom(t.Ticks); long d = long.MaxValue;
                    foreach (var i in new[] { b - 1, b }) if (i >= 0 && i < count) { var x = Math.Abs(at[Slot(i)] - t.Ticks); if (x < d) { d = x; hit = i; } }
                    if (d > near.Ticks) return null;
                }
                return MomentAt(hit);
            }
        }
        // the apps of a moment, highest first
        public static List<RecentApp> Top(Moment mo, By m, int max)
        {
            return mo == null ? new List<RecentApp>() : mo.Apps.Where(a => a.Value(m) > 0 && (m == By.None || a.Value(m) >= AtLeast[(int)m])).OrderByDescending(a => a.Value(m)).ThenBy(a => a.Title).Take(max).ToList();
        }
        // "biggest in the last N minutes": each app's highest number since `from` and when it was, highest first
        public List<Biggest> Top(DateTime from, By m, int max)
        {
            lock (gate)
            {
                var val = new double[names.Count]; var where = new int[names.Count];
                for (int i = FirstFrom(from.Ticks); i < count; i++)
                {
                    int s = Slot(i);
                    for (int k = 0; k < used[s]; k++)
                    {
                        var e = entries[s * AppsPerSlot + k];
                        double v = m == By.Cpu || m == By.None ? e.Cpu / 100.0 : m == By.Gpu ? e.Gpu / 100.0 : m == By.GpuMem ? e.GpuMb * 1048576.0 : m == By.Ram ? e.RamMb * 1048576.0 : e.Disk;
                        if (v > val[e.Name]) { val[e.Name] = v; where[e.Name] = i * AppsPerSlot + k; }
                    }
                }
                double least = m == By.None ? 0.1 : AtLeast[(int)m];
                return Enumerable.Range(0, val.Length).Where(id => val[id] >= least).OrderByDescending(id => val[id]).ThenBy(id => names[id].Title).Take(max)
                    .Select(id => { int s = Slot(where[id] / AppsPerSlot); return new Biggest { App = App(entries[s * AppsPerSlot + where[id] % AppsPerSlot]), Value = val[id], At = new DateTime(at[s]) }; }).ToList();
            }
        }
        // one line of a graph between two times: at most `buckets` points, each the highest of its stretch (a short spike never disappears)
        public List<RecentPoint> Series(string line, DateTime from, DateTime to, int buckets)
        {
            var r = new List<RecentPoint>(); int l = LineIndex(line); if (l < 0 || buckets < 1 || to <= from) return r;
            lock (gate)
            {
                double w = (to - from).Ticks / (double)buckets; int cur = -1;
                for (int i = FirstFrom(from.Ticks); i < count && at[Slot(i)] <= to.Ticks; i++)
                {
                    int s = Slot(i); int b = Math.Min(buckets - 1, (int)((at[s] - from.Ticks) / w)); var v = LineAt(s, l);
                    if (b != cur) { r.Add(new RecentPoint { At = new DateTime(at[s]), V = v }); cur = b; }
                    else if (v > r[r.Count - 1].V) r[r.Count - 1] = new RecentPoint { At = new DateTime(at[s]), V = v };
                }
            }
            return r;
        }
        // what it holds now, in bytes (the arrays never change size; the names are counted)
        public long Bytes()
        {
            lock (gate)
            {
                long b = at == null ? 0 : at.LongLength * 8 + totals.LongLength * 4 + used.LongLength + entries.LongLength * 16;
                foreach (var n in names) if (n != null) b += 150 + 2 * (n.Key.Length + n.Title.Length);
                return b;
            }
        }
    }

    // the words of the "What was that?" panel
    public static class RecentText
    {
        public static By Of(string graph) { return graph == "cpu" ? By.Cpu : graph == "gpu" ? By.Gpu : graph == "ram" ? By.Ram : graph == "vram" ? By.GpuMem : graph == "disk" ? By.Disk : By.None; }
        public static string Total(Moment m, string graph)
        {
            switch (graph)
            {
                case "cpu": return "The PC: " + Fmt.Pct(m.Total("cpu")) + " CPU";
                case "gpu": return "The PC: " + Fmt.Pct(m.Total("gpu3d")) + " GPU";
                case "ram": return "The PC: " + Fmt.Pct(m.Total("ram")) + " of its memory";
                case "vram": return "The PC: " + Fmt.Pct(m.Total("vram")) + " of its GPU memory";
                case "disk": return "The PC: " + Fmt.Rate(m.Total("diskr") + m.Total("diskw")) + " of disk";
                default: return "The PC: " + Fmt.Bits(m.Total("netup") + m.Total("netdown")) + " of network. Windows doesn't say which app without admin, so these were the busiest apps then.";
            }
        }
        public static string Kind(byte k) { return k == 1 ? "game" : k == 2 ? "anti-cheat" : k == 3 ? "Windows" : null; }
        public static string Ago(TimeSpan t) { return t.TotalSeconds < 5 ? "just now" : t.TotalSeconds < 90 ? (int)t.TotalSeconds + " s ago" : (int)Math.Round(t.TotalMinutes) + " min ago"; }
        // game / Windows / anti-cheat, and "closed since" when the app isn't running any more
        public static string Note(RecentApp a, ICollection<string> running)
        {
            var k = Kind(a.Kind); var gone = running != null && !running.Contains(a.Key);
            return k == null ? (gone ? "closed since" : null) : gone ? k + ", closed since" : k;
        }
    }
}

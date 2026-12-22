// Hallow Tasks 1.9 - real disk bytes per process, for "Precise network and disk (needs admin)". The elevated helper (NetEtw.cs, the
// same one and the same UAC prompt as precise network) also enables Microsoft-Windows-Kernel-Disk in its session. Each DiskRead (10) /
// DiskWrite (11) event says how many bytes went to the disk and which thread asked for them; that thread's process gets the bytes.
// Only the size and the thread id are read - never file names, offsets or contents. Everything here except the two small native
// pieces (FromRecord, ThreadProcess) is pure and tested with made-up event records - the tests never start a trace.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace HallowTasks
{
    // the helper's once-a-second lines: "<kind> <ms> <pid>:<a>:<b> ..." (net: sent / received; disk: read / written)
    public static class PreciseLine
    {
        public static string Make(string kind, int ms, IDictionary<int, long[]> counts)
        {
            var sb = new StringBuilder(kind + " " + ms);
            foreach (var kv in counts) if (kv.Value[0] > 0 || kv.Value[1] > 0) sb.Append(' ').Append(kv.Key).Append(':').Append(kv.Value[0]).Append(':').Append(kv.Value[1]);
            return sb.ToString();
        }
        // pid -> { a/s, b/s }; null when it isn't a line of that kind
        public static Dictionary<int, double[]> Parse(string kind, string line)
        {
            if (line == null || !line.StartsWith(kind + " ")) return null;
            var parts = line.Split(' '); int ms; if (parts.Length < 2 || !int.TryParse(parts[1], out ms) || ms <= 0) return null;
            var d = new Dictionary<int, double[]>();
            for (int i = 2; i < parts.Length; i++)
            {
                var f = parts[i].Split(':'); int pid; long s, r;
                if (f.Length == 3 && int.TryParse(f[0], out pid) && long.TryParse(f[1], out s) && long.TryParse(f[2], out r) && s >= 0 && r >= 0) d[pid] = new[] { s * 1000.0 / ms, r * 1000.0 / ms };
            }
            return d;
        }
    }

    // one disk event, already copied out of the trace
    public class DiskEvent
    {
        public int Id;            // 10 = read, 11 = write
        public int HeaderPid;     // the event header's process id (often not the one that asked: disk I/O completes anywhere)
        public byte[] Data;       // the event's UserData
        public int PointerSize = 8;
    }

    public static class DiskEvents
    {
        public static readonly Guid KernelDisk = new Guid("C7BDE69A-E1E0-4177-B6EF-283AD1525271");
        public const int Read = 10, Write = 11;
        public static readonly ushort[] Ids = { Read, Write };
        // every keyword: only events 10 and 11 are asked for (the session's event id filter), and anything else is ignored here
        public const ulong Keywords = 0xFFFFFFFFFFFFFFFFUL;

        // Kernel-Disk DiskRead / DiskWrite UserData: DiskNumber u32, IrpFlags u32, TransferSize u32, Reserved u32, ByteOffset u64,
        // FileObject ptr, Irp ptr, HighResResponseTime u64, IssuingThreadId u32
        public static int ThreadOffset(int pointerSize) { return 24 + 2 * pointerSize + 8; }
        // what an event says: false when it isn't a read / write or is too short. tid 0 = no thread given.
        public static bool TryParse(DiskEvent e, out bool write, out long size, out int tid)
        {
            write = false; size = 0; tid = 0;
            if (e == null || e.Data == null || (e.Id != Read && e.Id != Write)) return false;
            if (e.Data.Length < 12) return false;
            write = e.Id == Write; size = BitConverter.ToUInt32(e.Data, 8);
            int to = ThreadOffset(e.PointerSize == 4 ? 4 : 8);
            if (e.Data.Length >= to + 4) tid = BitConverter.ToInt32(e.Data, to);
            return true;
        }

        // ---- the native side (only in the elevated helper): EVENT_RECORD - header flags at 4, process id at 12, provider at 24,
        // event id at 40, UserDataLength at 86, UserData at 96
        public static bool IsDiskRecord(IntPtr rec)
        {
            var g = new byte[16]; Marshal.Copy(rec + 24, g, 0, 16);
            return new Guid(g) == KernelDisk;
        }
        public static DiskEvent FromRecord(IntPtr rec)
        {
            int id = (ushort)Marshal.ReadInt16(rec, 40); if (id != Read && id != Write) return null;
            int len = (ushort)Marshal.ReadInt16(rec, 86); var data = Marshal.ReadIntPtr(rec, 96);
            if (len <= 0 || data == IntPtr.Zero) return null;
            int flags = (ushort)Marshal.ReadInt16(rec, 4);
            var b = new byte[Math.Min(len, 128)]; Marshal.Copy(data, b, 0, b.Length);
            return new DiskEvent { Id = id, HeaderPid = Marshal.ReadInt32(rec, 12), Data = b, PointerSize = (flags & 0x20) != 0 ? 4 : 8 };
        }
    }

    // adds disk events up per process for one second. The thread that asked decides the process (looked up once and remembered for a
    // little while, threads' ids are reused); when Windows can't say, the event header's process id if it is a real one.
    public class DiskCounter
    {
        readonly Func<int, int> threadPid;
        readonly Dictionary<int, int> tids = new Dictionary<int, int>();
        DateTime tidsAt = DateTime.MinValue;
        public static readonly TimeSpan Remember = TimeSpan.FromSeconds(10);
        Dictionary<int, long[]> counts = new Dictionary<int, long[]>();
        public long Unknown;   // bytes no process could be named for (not shown)
        public DiskCounter(Func<int, int> threadToPid) { threadPid = threadToPid; }

        public int PidOf(DiskEvent e, int tid, DateTime now)
        {
            if (now - tidsAt > Remember) { tids.Clear(); tidsAt = now; }
            if (tid > 0)
            {
                int pid;
                if (!tids.TryGetValue(tid, out pid)) { try { pid = threadPid == null ? -1 : threadPid(tid); } catch { pid = -1; } tids[tid] = pid; }
                if (pid >= 0) return pid;
            }
            return e.HeaderPid > 0 ? e.HeaderPid : -1;
        }
        public void Add(DiskEvent e, DateTime now)
        {
            bool write; long size; int tid;
            if (!DiskEvents.TryParse(e, out write, out size, out tid) || size <= 0) return;
            int pid = PidOf(e, tid, now);
            if (pid < 0) { Unknown += size; return; }
            long[] c; if (!counts.TryGetValue(pid, out c)) counts[pid] = c = new long[2];
            if (write) c[1] += size; else c[0] += size;
        }
        // pid -> { read bytes, written bytes } since the last Take
        public Dictionary<int, long[]> Take() { var r = counts; counts = new Dictionary<int, long[]>(); Unknown = 0; return r; }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenThread(uint access, bool inherit, int tid);
        [DllImport("kernel32.dll")] static extern int GetProcessIdOfThread(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        // the real lookup (the helper only): THREAD_QUERY_LIMITED_INFORMATION; -1 when the thread is gone or Windows won't say
        public static int ThreadProcess(int tid)
        {
            var h = OpenThread(0x0800, false, tid); if (h == IntPtr.Zero) return -1;
            try { int p = GetProcessIdOfThread(h); return p == 0 && tid != 0 ? -1 : p; } finally { CloseHandle(h); }
        }
    }
}

namespace HallowTasks
{
    // the words for "Precise network and disk" (Settings, its confirm, the Disk column) - in one place so the tests can read them
    public static class PreciseText
    {
        public const string Switch = "Precise network and disk (needs admin) - bytes per second per app in the Network and Disk columns";
        public const string ConfirmTitle = "Turn on precise network and disk?";
        public const string Confirm = "Windows will ask you for admin (UAC) once. Then a small helper (Hallow Tasks itself) runs one Windows trace that reads only which app sent or received how many bytes over the network, and how many bytes each app read from or wrote to the disk - never addresses, file names or contents - and passes the numbers to this window. It stops when you switch it off or close Hallow Tasks, and never starts by itself.";
        public static string Status(bool on, bool diskOn)
        {
            if (on && !diskOn) return "On for the network only: Windows didn't enable the disk events, so the Disk column keeps Windows' I/O counters. It's off again the next time Hallow Tasks starts.";
            return "Without it, the Network column counts each app's open connections and the Disk column shows Windows' I/O counters (file and device I/O - no admin needed). With it, the Disk column is what really reached the disk (marked \"Disk · precise\"). It's off again the next time Hallow Tasks starts.";
        }
        public static string OnSay(bool diskOn) { return diskOn ? "Precise network and disk are on until Hallow Tasks closes." : "Precise network is on until Hallow Tasks closes (Windows didn't enable the disk events)."; }
        // the Disk column's header and tips
        public static string Header(bool precise) { return precise ? "Disk · precise" : "Disk"; }
        public static string HeadTip(bool precise)
        {
            return precise ? "Precise: what really reached the disk - reads + writes per second from Windows' own disk events (the trace you turned on in Settings, like Task Manager's Disk column). Disk work Windows does for everyone (its cache writing files out later) counts for System."
                : "File and device reads + writes per second (Windows' I/O counters - it can include some network and device I/O, like Process Explorer's I/O column). Settings > \"Precise network and disk (needs admin)\" shows what really reached the disk.";
        }
        public static string CellTip(double read, double write, bool precise) { return "Read " + Fmt.Rate(read) + ", write " + Fmt.Rate(write) + (precise ? " (disk events, precise)" : " (I/O counters)"); }
    }
}

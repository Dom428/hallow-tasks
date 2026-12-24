// Hallow Tasks 1.9 tests: real disk bytes per process through "Precise network and disk (needs admin)". Everything here runs on
// made-up disk events (byte arrays, and a made-up EVENT_RECORD in memory this test allocates) and made-up helper lines. No ETW
// session is started, nothing is elevated, no registry, network, clipboard, game or device is touched. The test copy runs with
// made-up processes (HALLOW_TASKS_FAKE) and never asks Windows for admin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace HallowTasks.Tests
{
    public static partial class Run
    {
        static void V19()
        {
            V19Lines(); V19Events(); V19Counter(); V19Record(); V19Started(); V19Apply(); V19Words(); V19Copy();
            Ok(Program.Version == "1.10", "1.10: the version is 1.10");
            var fv = typeof(Program).Assembly.GetCustomAttributes(typeof(AssemblyFileVersionAttribute), false).Cast<AssemblyFileVersionAttribute>().FirstOrDefault();
            Ok(fv != null && fv.Version == "1.10.0.0" && typeof(Program).Assembly.GetName().Version.ToString() == "1.10.0.0", "1.10: AssemblyVersion and AssemblyFileVersion 1.10.0.0");
        }

        // a made-up Kernel-Disk DiskRead / DiskWrite UserData (64-bit: 56 bytes; 32-bit: 48)
        static byte[] DiskData(uint size, int tid, int ptr = 8)
        {
            var b = new byte[24 + 2 * ptr + 8 + 4];
            BitConverter.GetBytes(1u).CopyTo(b, 0);                 // disk 1
            BitConverter.GetBytes(0x43u).CopyTo(b, 4);              // IRP flags
            BitConverter.GetBytes(size).CopyTo(b, 8);               // transfer size
            BitConverter.GetBytes(123456789L).CopyTo(b, 16);        // byte offset (never used)
            BitConverter.GetBytes(tid).CopyTo(b, 24 + 2 * ptr + 8); // issuing thread
            return b;
        }

        static void V19Lines()
        {
            var counts = new Dictionary<int, long[]> { { 5020, new long[] { 4096, 8192 } }, { 99, new long[] { 0, 0 } }, { 4, new long[] { 0, 512 } } };
            var line = PreciseLine.Make("disk", 500, counts);
            Ok(line == "disk 500 5020:4096:8192 4:0:512", "disk line: " + line);
            var d = PreciseLine.Parse("disk", line);
            Ok(d != null && d.Count == 2 && d[5020][0] == 8192 && d[5020][1] == 16384 && d[4][1] == 1024, "disk line parsed to read / write bytes per second");
            Ok(PreciseLine.Parse("disk", "net 1000 1:2:3") == null && NetHelper.Parse("disk 1000 1:2:3") == null, "net and disk lines are never mixed up");
            Ok(PreciseLine.Parse("disk", "disk 0 1:2:3") == null && PreciseLine.Parse("disk", "disk 1000 1:-2:3").Count == 0 && PreciseLine.Parse("disk", "disk 1000 x:2:3 1:2").Count == 0 && PreciseLine.Parse("disk", null) == null, "bad disk lines are ignored");
            Ok(NetHelper.Line(500, new Dictionary<int, long[]> { { 7, new long[] { 1, 2 } } }) == "net 500 7:1:2", "the 1.1 net line is unchanged");
        }

        static void V19Events()
        {
            bool w; long size; int tid;
            Ok(DiskEvents.TryParse(new DiskEvent { Id = 10, Data = DiskData(65536, 777) }, out w, out size, out tid) && !w && size == 65536 && tid == 777, "a read: 64 KB by thread 777");
            Ok(DiskEvents.TryParse(new DiskEvent { Id = 11, Data = DiskData(4096, 778) }, out w, out size, out tid) && w && size == 4096 && tid == 778, "a write: 4 KB by thread 778");
            Ok(DiskEvents.TryParse(new DiskEvent { Id = 10, Data = DiskData(512, 31, 4), PointerSize = 4 }, out w, out size, out tid) && size == 512 && tid == 31, "a 32-bit event layout (pointers of 4 bytes)");
            Ok(DiskEvents.ThreadOffset(8) == 48 && DiskEvents.ThreadOffset(4) == 40, "the thread id's place in the event (48 / 40)");
            Ok(!DiskEvents.TryParse(new DiskEvent { Id = 12, Data = DiskData(512, 1) }, out w, out size, out tid), "a flush (12) isn't a read or write");
            Ok(!DiskEvents.TryParse(new DiskEvent { Id = 10, Data = new byte[8] }, out w, out size, out tid) && !DiskEvents.TryParse(new DiskEvent { Id = 10 }, out w, out size, out tid) && !DiskEvents.TryParse(null, out w, out size, out tid), "too short / no data: ignored");
            var shortOne = DiskData(1024, 5).Take(20).ToArray();
            Ok(DiskEvents.TryParse(new DiskEvent { Id = 11, Data = shortOne }, out w, out size, out tid) && size == 1024 && tid == 0, "an event without the thread id: the size, no thread");
            Ok(DiskEvents.KernelDisk == new Guid("C7BDE69A-E1E0-4177-B6EF-283AD1525271") && DiskEvents.Ids.SequenceEqual(new ushort[] { 10, 11 }), "Microsoft-Windows-Kernel-Disk, events 10 and 11");
        }

        static void V19Counter()
        {
            var map = new Dictionary<int, int> { { 100, 5020 }, { 101, 5020 }, { 200, 4300 }, { 300, 4 } }; int lookups = 0;
            var dc = new DiskCounter(t => { lookups++; int p; return map.TryGetValue(t, out p) ? p : -1; });
            var now = new DateTime(2026, 12, 22, 12, 0, 0);
            dc.Add(new DiskEvent { Id = 10, HeaderPid = 0, Data = DiskData(1000, 100) }, now);
            dc.Add(new DiskEvent { Id = 10, HeaderPid = 4, Data = DiskData(2000, 101) }, now);
            dc.Add(new DiskEvent { Id = 11, HeaderPid = 4, Data = DiskData(3000, 100) }, now);
            dc.Add(new DiskEvent { Id = 11, HeaderPid = 0, Data = DiskData(500, 200) }, now);
            dc.Add(new DiskEvent { Id = 11, HeaderPid = 0, Data = DiskData(700, 300) }, now);   // the cache writing out later: System
            dc.Add(new DiskEvent { Id = 10, HeaderPid = 4300, Data = DiskData(400, 999) }, now); // thread gone: the header's process
            dc.Add(new DiskEvent { Id = 10, HeaderPid = 0, Data = DiskData(800, 998) }, now);    // nobody to name: not shown
            dc.Add(new DiskEvent { Id = 10, HeaderPid = -1, Data = DiskData(900, 0) }, now);
            dc.Add(new DiskEvent { Id = 12, HeaderPid = 5020, Data = DiskData(5000, 100) }, now); // a flush: ignored
            dc.Add(new DiskEvent { Id = 10, HeaderPid = 5020, Data = DiskData(0, 100) }, now);    // 0 bytes: ignored
            Ok(dc.Unknown == 1700, "bytes nobody can be named for are kept apart (" + dc.Unknown + ")");
            var t1 = dc.Take();
            Ok(t1[5020][0] == 3000 && t1[5020][1] == 3000, "the thread that asked decides the process (game: 3000 read, 3000 written - not the header's System)");
            Ok(t1[4300][0] == 400 && t1[4300][1] == 500 && t1[4][1] == 700 && t1.Count == 3, "Chrome's writes, a gone thread's read by the header's process, System's own writes");
            Ok(lookups == 6, "each thread is looked up once (" + lookups + " lookups)");
            Ok(dc.Take().Count == 0 && dc.Unknown == 0, "Take starts the next second from zero");
            map[100] = 4700;   // thread ids get reused: remembered only for a little while
            dc.Add(new DiskEvent { Id = 10, Data = DiskData(10, 100) }, now.AddSeconds(5));
            dc.Add(new DiskEvent { Id = 10, Data = DiskData(20, 100) }, now.AddSeconds(5) + DiskCounter.Remember + TimeSpan.FromSeconds(1));
            var t2 = dc.Take();
            Ok(t2[5020][0] == 10 && t2[4700][0] == 20, "a thread id is looked up again after " + DiskCounter.Remember.TotalSeconds + " s");
            var bad = new DiskCounter(t => { throw new InvalidOperationException(); });
            bad.Add(new DiskEvent { Id = 11, HeaderPid = 4100, Data = DiskData(64, 5) }, now);
            Ok(bad.Take()[4100][1] == 64, "a lookup that fails: the header's process");
        }

        // a made-up EVENT_RECORD in memory (no trace): header flags at 4, pid at 12, provider at 24, id at 40, length at 86, data at 96
        static void V19Record()
        {
            var rec = Marshal.AllocHGlobal(128); var bytes = DiskData(8192, 4242); var data = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                for (int i = 0; i < 128; i++) Marshal.WriteByte(rec, i, 0);
                Marshal.Copy(bytes, 0, data, bytes.Length);
                Marshal.Copy(DiskEvents.KernelDisk.ToByteArray(), 0, rec + 24, 16);
                Marshal.WriteInt16(rec, 4, 0x40); Marshal.WriteInt32(rec, 12, 4); Marshal.WriteInt16(rec, 40, 11); Marshal.WriteInt16(rec, 86, (short)bytes.Length); Marshal.WriteIntPtr(rec, 96, data);
                Ok(DiskEvents.IsDiskRecord(rec), "a Kernel-Disk record is told apart by its provider");
                var e = DiskEvents.FromRecord(rec);
                bool w; long size; int tid;
                Ok(e != null && e.Id == 11 && e.HeaderPid == 4 && e.PointerSize == 8 && DiskEvents.TryParse(e, out w, out size, out tid) && w && size == 8192 && tid == 4242, "a record read into a disk event: write, 8 KB, thread 4242");
                Marshal.WriteInt16(rec, 40, 12); Ok(DiskEvents.FromRecord(rec) == null, "other Kernel-Disk events are skipped");
                Marshal.WriteInt16(rec, 40, 11); Marshal.WriteInt16(rec, 4, 0x20); Ok(DiskEvents.FromRecord(rec).PointerSize == 4, "a 32-bit header flag means 4-byte pointers");
                Marshal.Copy(NetHelper.KernelNetwork.ToByteArray(), 0, rec + 24, 16);
                Ok(!DiskEvents.IsDiskRecord(rec), "a Kernel-Network record still goes to the network counter");
            }
            finally { Marshal.FreeHGlobal(rec); Marshal.FreeHGlobal(data); }
        }

        static void V19Started()
        {
            Func<bool[], string> s = a => a == null ? "null" : (a[0] ? "net" : "-") + "+" + (a[1] ? "disk" : "-");
            Ok(NetHelper.StartedLine(true, true) == "ok started net disk" && NetHelper.StartedLine(true, false) == "ok started net" && NetHelper.StartedLine(false, true) == "ok started disk", "the helper's first line says what Windows enabled");
            Ok(s(NetHelper.Started("ok started net disk")) == "net+disk" && s(NetHelper.Started("ok started net")) == "net+-" && s(NetHelper.Started("ok started disk")) == "-+disk", "read back");
            Ok(s(NetHelper.Started("ok started")) == "net+-", "a 1.1 - 1.8 helper line (\"ok started\"): network only");
            Ok(NetHelper.Started("error denied") == null && NetHelper.Started(null) == null && NetHelper.Started("ok startedx") == null, "anything else: it didn't start");
        }

        static List<ProcInfo> V19Procs()
        {
            return new List<ProcInfo> {
                new ProcInfo { Pid = 5020, ParentPid = 1, Name = "game.exe", DiskRead = 111, DiskWrite = 222 },
                new ProcInfo { Pid = 4300, ParentPid = 1, Name = "chrome.exe", DiskRead = 333, DiskWrite = 444 },
                new ProcInfo { Pid = 4310, ParentPid = 4300, Name = "chrome.exe", DiskRead = 5, DiskWrite = 6 } };
        }
        static void V19Apply()
        {
            var np = new NetPrecise(); var procs = V19Procs();
            np.Apply(procs);
            Ok(procs[0].DiskRead == 111 && procs[0].DiskWrite == 222 && procs[1].DiskRead == 333 && procs[2].DiskWrite == 6 && !np.DiskApplied && !np.DiskOn, "off: the Disk column keeps Windows' I/O counters exactly");
            np.FakeOn(); np.Feed("net 1000 4300:100:900"); procs = V19Procs(); np.Apply(procs);
            Ok(procs[1].NetSend == 100 && procs[1].DiskRead == 333 && procs[1].DiskWrite == 444 && !np.DiskApplied, "on, but no disk numbers yet: the I/O counters stay");
            np.Feed("disk 1000 5020:1048576:2097152 4310:0:4096"); procs = V19Procs(); np.Apply(procs);
            Ok(procs[0].DiskRead == 1048576 && procs[0].DiskWrite == 2097152 && procs[2].DiskWrite == 4096 && procs[2].DiskRead == 0, "on: the disk's own bytes per process");
            Ok(procs[1].DiskRead == 0 && procs[1].DiskWrite == 0 && np.DiskApplied, "on: 0 for a process the disk didn't hear from (not its I/O counters), and the column says precise");
            Ok(procs[1].NetSend == 100 && procs[1].NetRecv == 900, "the network numbers still arrive");
            var grp = Grouping.Build(procs, @"C:\Windows", null);
            var chrome = grp.First(g => g.Members.Any(m => m.Pid == 4300));
            Ok(chrome.DiskRead + chrome.DiskWrite == 4096 && Math.Abs(chrome.Impact - ImpactCalc.Score(chrome.Cpu, chrome.Gpu, 4096, chrome.Ram)) < 1e-9, "group sums and Impact use the precise disk numbers");
            np.Stop(); procs = V19Procs(); np.Apply(procs);
            Ok(procs[0].DiskRead == 111 && procs[1].DiskWrite == 444 && !np.DiskApplied && !np.DiskOn && !np.On, "switched off: back to the I/O counters exactly");
            np.FakeOn(); procs = V19Procs(); np.Apply(procs);
            Ok(procs[0].DiskRead == 111 && !np.DiskApplied, "switched on again: old disk numbers are not reused");
            np.Stop();
        }

        static void V19Words()
        {
            Ok(PreciseText.Switch.StartsWith("Precise network and disk (needs admin)") && PreciseText.ConfirmTitle.Contains("network and disk"), "the option's new name: Precise network and disk (needs admin)");
            Ok(PreciseText.Confirm.Contains("admin (UAC) once") && PreciseText.Confirm.Contains("never addresses, file names or contents") && PreciseText.Confirm.Contains("never starts by itself"), "the confirm: one UAC prompt, what is read and what never");
            Ok(PreciseText.Header(true) == "Disk · precise" && PreciseText.Header(false) == "Disk", "the Disk column says which source it shows");
            Ok(PreciseText.HeadTip(false).Contains("I/O counters") && PreciseText.HeadTip(true).StartsWith("Precise") && PreciseText.CellTip(1048576, 0, true).EndsWith("(disk events, precise)") && PreciseText.CellTip(0, 0, false).EndsWith("(I/O counters)"), "tips name the source");
            Ok(PreciseText.Status(true, false).Contains("network only") && PreciseText.Status(false, false).Contains("I/O counters") && PreciseText.OnSay(true).Contains("network and disk"), "network only when Windows didn't enable the disk events - said plainly");
            Ok(!typeof(TaskSettings).GetFields().Any(f => f.Name.IndexOf("Precise", StringComparison.OrdinalIgnoreCase) >= 0), "the option still isn't saved (off again at every start, as in 1.1 - 1.8): nothing to carry over");
        }

        // the test copy (made-up processes, never admin): made-up disk lines reach Chrome's group, and off again means I/O counters
        static void V19Copy()
        {
            var exe = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location)), "HallowTasks.exe");
            if (!File.Exists(exe)) { Ok(false, "HallowTasks.exe is built"); return; }
            var dir = Path.Combine(Dir, "disk19copy"); Directory.CreateDirectory(dir);
            var app = StartCopy(exe, dir, true);
            try
            {
                var st = Pipe(dir, "status"); Ok(st != null && st.Contains("\"preciseNetwork\":false") && st.Contains("\"preciseDisk\":false"), "copy: status says precise network and disk are off");
                var r = Pipe(dir, "test-disk disk 1000 4300:1000:3000 4310:500:500");
                Ok(r == "ok 5000 precise", "copy: made-up disk bytes reach Chrome's group (" + r + ")");
                st = Pipe(dir, "status"); Ok(st != null && st.Contains("\"preciseDisk\":true"), "copy: status says precise disk is on");
                r = Pipe(dir, "test-netoff");
                Ok(r != null && r.StartsWith("ok ") && r.EndsWith(" io") && r != "ok 5000 io", "copy: switched off, the I/O counters again (" + r + ")");
                Ok(Pipe(dir, "quit") == "ok" && app.WaitForExit(8000), "1.9 copy quits");
            }
            finally { try { if (!app.HasExited) app.Kill(); } catch { } }
        }
    }
}

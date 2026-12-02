// Hallow Tasks - the Services tab: every Windows service with its status, startup type, PID and description (EnumServicesStatusEx
// with the process ids in one call; startup type, program and description from the service's registry key - all readable without
// admin). Start / Stop / Restart where Windows lets you (OpenService with those rights answers that without doing anything);
// otherwise "needs admin": a button that starts "HallowTasks.exe --svc <start|stop|restart> <name>" elevated, so Windows asks you
// (UAC) first - Hallow Tasks never asks for admin by itself. Microsoft's services are marked "leave alone" (no buttons) unless you
// switch that off in Settings. Tests use a fake service list and controller: no real service is ever started or stopped in tests.
// 1.8: plain words for every service (ServiceCatalog.cs), the publisher from its signature, a recommendation, and the startup type
// (Automatic / Automatic (delayed) / Manual / Disabled) changed on your click - each change asks first, needs admin through one UAC
// prompt, and can be undone (ServiceDesk.cs). Windows' core and security services, anti-cheat, and a running service that other
// running services need are refused with the reason (ServiceGuard below) - here, in the window, and again in the elevated helper.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace HallowTasks
{
    public class ServiceInfo
    {
        public string Name, Display, Status = "Stopped", StartType = "Manual", Description, Program; public int Pid;
        public bool Microsoft, CanControl, CanStop = true;
        public bool Running { get { return Status == "Running"; } }
        // 1.8
        public int StartCode = 3; public bool Delayed, Trigger;     // Start: 2 = Automatic (Delayed = delayed), 3 = Manual, 4 = Disabled
        public string ServiceDll;                                   // svchost services: the DLL that is the service (its publisher)
        public bool LaunchProtected;                                // Windows protects it (antimalware services)
        public List<string> DependsOn = new List<string>();         // the services it needs
        public string Friendly, What, Kind, App;                    // ServiceCatalog: plain name, what it does, its kind, the app it belongs to
        public string Publisher; public bool? Signed;               // from the signature of its program (read in the background)
        public List<string> Dependents = new List<string>();        // services that need it (names)
        public List<string> RunningDependents = new List<string>(); // ...of those, the ones running now (friendly names)
        public string TypeWord { get { return ServiceRules.TypeOf(StartCode, Delayed); } }
    }
    public interface IServiceSource
    {
        List<ServiceInfo> List();
        string Start(string name); string Stop(string name); string Restart(string name);   // null = done
        string SetStartType(string name, string type);                                       // 1.8: auto / delayed / manual / disabled
    }

    public static class ServiceRules
    {
        // a service name that's safe to pass on a command line (Windows allows almost anything, but never quotes or slashes in practice)
        public static bool ValidName(string n) { return !string.IsNullOrEmpty(n) && n.Length <= 256 && Regex.IsMatch(n, @"^[A-Za-z0-9_.\-\$@ {}#+]+$"); }
        public static bool ValidOp(string op) { return op == "start" || op == "stop" || op == "restart"; }
        public static readonly string[] Types = { "auto", "delayed", "manual", "disabled" };
        public static bool ValidType(string t) { return Types.Contains(t); }
        public static string TypeOf(int start, bool delayed) { return start == 2 ? (delayed ? "delayed" : "auto") : start == 3 ? "manual" : start == 4 ? "disabled" : start == 0 ? "boot" : start == 1 ? "system" : "unknown"; }
        public static bool TypeCode(string type, out int start, out bool delayed)
        {
            delayed = type == "delayed"; start = type == "auto" || type == "delayed" ? 2 : type == "manual" ? 3 : type == "disabled" ? 4 : -1;
            return start > 0;
        }
        public static string TypeLabel(string type) { return type == "auto" ? "Automatic" : type == "delayed" ? "Automatic (delayed)" : type == "manual" ? "Manual" : type == "disabled" ? "Disabled" : type; }
        public static bool IsMicrosoft(string program, string company)
        {
            if (!string.IsNullOrEmpty(company) && company.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.IsNullOrEmpty(program)) return true;   // no program Windows shows = a Windows one
            var p = program.ToLowerInvariant();
            if (p.Contains(@"\driverstore\")) return false;   // 1.8: drivers' own services (NVIDIA, Realtek...) live in the Windows folder too - their signature decides
            var win = (Environment.GetFolderPath(Environment.SpecialFolder.Windows) ?? @"C:\Windows").ToLowerInvariant().TrimEnd('\\') + "\\";
            return p.Contains(win) || p.Contains(@"%systemroot%") || p.Contains(@"%windir%") || p.StartsWith(@"system32\") || p.StartsWith(@"\systemroot\") || p.Contains(@"\microsoft\") || p.Contains(@"\microsoft shared\") || p.Contains(@"\windows defender\");
        }
        public static string StartWord(int start, bool delayed, bool trigger)
        {
            var s = start == 2 ? (delayed ? "Automatic (delayed)" : "Automatic") : start == 3 ? "Manual" : start == 4 ? "Disabled" : start == 0 ? "Boot" : start == 1 ? "System" : "Unknown";
            return trigger && (start == 2 || start == 3) ? s + " (trigger)" : s;
        }
        public static string StateWord(int st) { switch (st) { case 1: return "Stopped"; case 2: return "Starting"; case 3: return "Stopping"; case 4: return "Running"; case 5: return "Resuming"; case 6: return "Pausing"; case 7: return "Paused"; default: return "Unknown"; } }
        // the elevated helper's command line ("--svc stop Spooler")
        public static string HelperArgs(string op, string name)
        {
            if (!ValidOp(op) || !ValidName(name)) throw new ArgumentException("bad service request");
            return "--svc " + op + " \"" + name + "\"";
        }
        // 1.8: any helper request ("--svc set \"SysMain\" \"manual\"", "--svc restore \"A\" \"auto\" \"running\" ..."), checked word by word
        public static string HelperLine(params string[] parts)
        {
            if (parts == null || parts.Length < 2 || ServiceHelper.Check(parts) != null) throw new ArgumentException("bad service request");
            return "--svc " + parts[0] + string.Concat(parts.Skip(1).Select(p => " \"" + p + "\""));
        }
        // the program file of a service's command line ("C:\Windows\system32\svchost.exe -k netsvcs" -> C:\Windows\system32\svchost.exe)
        public static string ExePath(string program)
        {
            if (string.IsNullOrWhiteSpace(program)) return null;
            var p = Environment.ExpandEnvironmentVariables(program.Trim());
            if (p.StartsWith("\"")) { var e = p.IndexOf('"', 1); p = e > 0 ? p.Substring(1, e - 1) : p.Trim('"'); }
            else { var i = p.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (i > 0) p = p.Substring(0, i + 4); }
            if (p.StartsWith(@"\??\")) p = p.Substring(4);
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) ?? @"C:\Windows";
            if (p.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(win, p.Substring(12));
            else if (p.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase) || p.StartsWith(@"SysWOW64\", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(win, p);
            return p;
        }
        public static string ExeName(ServiceInfo s) { try { var p = ExePath(s.Program); return p == null ? "" : Path.GetFileName(p); } catch { return ""; } }
    }

    // 1.8: what Hallow Tasks refuses for a service, and why (the window, the test copy's pipe and the elevated helper all ask here)
    public static class ServiceGuard
    {
        public const string MicrosoftWhy = "It's one of Windows' own services - Hallow Tasks leaves those alone (Settings can change that).";
        public static bool IsAntiCheat(ServiceInfo s)
        {
            if (s.Kind == "a") return true;
            var e = ServiceCatalog.Find(s.Name); if (e != null && e.Kind == "a") return true;
            return Known.IsAntiCheat(s.Name) || Known.IsAntiCheat(ServiceRules.ExeName(s)) || Known.IsAntiCheat(Path.GetFileName(s.ServiceDll ?? ""));
        }
        public static bool IsCore(ServiceInfo s)
        {
            if (s.LaunchProtected) return true;
            var e = ServiceCatalog.Find(s.Name); return e != null && e.Kind == "c";
        }
        // never, whatever you click or set: anti-cheat, Windows' core and security, and a running service that running services need
        public static string Hard(ServiceInfo s)
        {
            if (IsAntiCheat(s)) return "That's anti-cheat" + (s.App != null ? " (" + s.App + ")" : "") + " - leave it: games won't start, or may flag you, when it's stopped or changed.";
            if (IsCore(s)) return "Windows needs this - changing it can break signing in, sound, networking, updates or security, so Hallow Tasks never touches it.";
            if (s.Running && s.RunningDependents != null && s.RunningDependents.Count > 0)
                return "Other services need it and are running: " + Names(s.RunningDependents) + ". Stopping or changing it would break them, so Hallow Tasks leaves it.";
            return null;
        }
        // Microsoft's own: only the ones the table calls safe to set to Manual, unless Settings lets you change all of them
        public static string WhyNot(ServiceInfo s, bool allowMicrosoft)
        {
            var h = Hard(s); if (h != null) return h;
            if (s.Microsoft && !allowMicrosoft && s.Kind != "m") return MicrosoftWhy;
            return null;
        }
        // one action on a service Hallow Tasks may change
        public static string Op(ServiceInfo s, string op, string type)
        {
            switch (op)
            {
                case "start":
                    if (s.Running) return "It's already running.";
                    if (s.StartCode == 4) return "It's disabled - set its startup type to Manual or Automatic first.";
                    return null;
                case "stop": case "restart":
                    if (!s.Running) return "It isn't running.";
                    if (!s.CanStop) return "Windows says it can't be stopped right now.";
                    return null;
                case "type":
                    if (!ServiceRules.ValidType(type)) return "That isn't a startup type.";
                    if (s.StartCode < 2) return "It's a driver Windows loads at boot - not something to change here.";
                    if (s.TypeWord == type) return "It's already " + ServiceRules.TypeLabel(type) + ".";
                    return null;
            }
            return "That isn't something Hallow Tasks does to a service.";
        }
        public static string Names(List<string> l) { return l.Count <= 4 ? string.Join(", ", l) : string.Join(", ", l.Take(3)) + " and " + (l.Count - 3) + " more"; }
    }

    // 1.8: the elevated helper's work, on any service source: "--svc start|stop|restart <name>", "--svc set <name> <type>",
    // "--svc restore <name> <type|-> <running|stopped|-> [...]" (Undo / Put everything back: one UAC prompt for all of it).
    // Exit 0 = done, 1 = Windows refused something, 2 = a bad request (nothing touched), 3 = a protected service (nothing touched).
    public static class ServiceHelper
    {
        // null = a well-formed request
        public static string Check(string[] a)
        {
            if (a == null || a.Length < 2) return "too short";
            if (a.Any(x => x == null || x.Contains("\""))) return "quotes";
            var op = a[0]; var r = a.Skip(1).ToArray();
            if (ServiceRules.ValidOp(op)) return r.Length == 1 && ServiceRules.ValidName(r[0]) ? null : "name";
            if (op == "set") return r.Length == 2 && ServiceRules.ValidName(r[0]) && ServiceRules.ValidType(r[1]) ? null : "set";
            if (op == "restore")
            {
                if (r.Length == 0 || r.Length % 3 != 0) return "restore";
                for (int i = 0; i < r.Length; i += 3)
                    if (!ServiceRules.ValidName(r[i]) || !(r[i + 1] == "-" || ServiceRules.ValidType(r[i + 1])) || !(r[i + 2] == "-" || r[i + 2] == "running" || r[i + 2] == "stopped")) return "restore";
                return null;
            }
            return "op";
        }
        public static int Run(IServiceSource src, string[] args, int at)
        {
            if (at < 0 || at >= args.Length) return 2;
            var a = args.Skip(at).ToArray(); if (Check(a) != null) return 2;
            var op = a[0];
            var list = src.List(); ServiceCatalog.Enrich(list);
            var names = op == "restore" ? Enumerable.Range(0, (a.Length - 1) / 3).Select(i => a[1 + i * 3]).ToList() : new List<string> { a[1] };
            // refused before anything is done: a protected service anywhere in the request
            foreach (var n in names) { var s = Find(list, n); if (s != null && ServiceGuard.Hard(s) != null) return 3; }
            bool ok = true;
            if (op == "restore") { for (int i = 1; i < a.Length; i += 3) if (Restore(src, list, a[i], a[i + 1], a[i + 2]) != null) ok = false; }
            else
            {
                var s = Find(list, a[1]); if (s == null) return 1;
                var e = op == "start" ? src.Start(s.Name) : op == "stop" ? src.Stop(s.Name) : op == "restart" ? src.Restart(s.Name) : src.SetStartType(s.Name, a[2]);
                ok = e == null;
            }
            return ok ? 0 : 1;
        }
        public static ServiceInfo Find(List<ServiceInfo> list, string name) { return list.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); }
        // puts one service back to a startup type and / or a state ("-" = leave it). Running it twice does nothing more.
        public static string Restore(IServiceSource src, List<ServiceInfo> list, string name, string type, string state)
        {
            var s = Find(list, name); if (s == null) return "It isn't there any more.";
            if (type != "-" && s.TypeWord != type) { var e = src.SetStartType(s.Name, type); if (e != null) return e; }
            if (state == "running" && !s.Running) { var e = src.Start(s.Name); if (e != null && !e.StartsWith("It's already running")) return e; }
            if (state == "stopped" && s.Running) { var e = src.Stop(s.Name); if (e != null && !e.StartsWith("It isn't running")) return e; }
            return null;
        }
    }

    public class WindowsServices : IServiceSource
    {
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string machine, string db, int access);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenServiceW(IntPtr scm, string name, int access);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool CloseServiceHandle(IntPtr h);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool EnumServicesStatusExW(IntPtr scm, int level, int type, int state, IntPtr buf, int size, out int needed, out int count, ref int resume, string group);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool StartServiceW(IntPtr h, int n, IntPtr args);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool ControlService(IntPtr h, int code, byte[] status);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatus(IntPtr h, byte[] status);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ChangeServiceConfigW(IntPtr h, int type, int start, int error, string path, string group, IntPtr tag, string deps, string user, string pwd, string display);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ChangeServiceConfig2W(IntPtr h, int level, ref int info);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string src, StringBuilder buf, int size, IntPtr reserved);
        const int SC_CONNECT = 0x1, SC_ENUM = 0x4, SVC_QUERY = 0x4, SVC_START = 0x10, SVC_STOP = 0x20, SVC_CHANGE_CONFIG = 0x2, NO_CHANGE = unchecked((int)0xFFFFFFFF);

        public List<ServiceInfo> List()
        {
            var r = new List<ServiceInfo>();
            var scm = OpenSCManagerW(null, null, SC_CONNECT | SC_ENUM); if (scm == IntPtr.Zero) return r;
            try
            {
                int needed, count, resume = 0; EnumServicesStatusExW(scm, 0, 0x30, 3, IntPtr.Zero, 0, out needed, out count, ref resume, null);
                var buf = Marshal.AllocHGlobal(needed + 4096);
                try
                {
                    resume = 0;
                    if (!EnumServicesStatusExW(scm, 0, 0x30, 3, buf, needed + 4096, out needed, out count, ref resume, null)) return r;
                    int sz = IntPtr.Size == 8 ? 56 : 44, so = IntPtr.Size * 2;   // ENUM_SERVICE_STATUS_PROCESSW
                    for (int i = 0; i < count; i++)
                    {
                        var e = buf + i * sz;
                        var s = new ServiceInfo { Name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, 0)), Display = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, IntPtr.Size)) };
                        int state = Marshal.ReadInt32(e, so + 4), accepted = Marshal.ReadInt32(e, so + 8);
                        s.Status = ServiceRules.StateWord(state); s.Pid = Marshal.ReadInt32(e, so + 28); s.CanStop = (accepted & 1) != 0 || state != 4;
                        r.Add(s);
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
                foreach (var s in r)
                {
                    try
                    {
                        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + s.Name))
                            if (k != null)
                            {
                                var start = k.GetValue("Start"); var del = k.GetValue("DelayedAutostart"); bool trig; using (var t = k.OpenSubKey("TriggerInfo")) trig = t != null && t.SubKeyCount > 0;
                                s.StartCode = start is int ? (int)start : -1; s.Delayed = del is int && (int)del == 1 && s.StartCode == 2; s.Trigger = trig;
                                s.StartType = ServiceRules.StartWord(s.StartCode, s.Delayed, trig);
                                s.Program = k.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                                s.Description = Indirect(k.GetValue("Description") as string);
                                if (s.Display != null && s.Display.StartsWith("@")) s.Display = Indirect(s.Display);
                                var dep = k.GetValue("DependOnService") as string[]; if (dep != null) s.DependsOn = dep.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                                var lp = k.GetValue("LaunchProtected"); s.LaunchProtected = lp is int && (int)lp != 0;
                                using (var p = k.OpenSubKey("Parameters")) if (p != null) { var dll = p.GetValue("ServiceDll") as string; if (!string.IsNullOrEmpty(dll)) s.ServiceDll = Environment.ExpandEnvironmentVariables(dll); }
                            }
                    }
                    catch { }
                    s.Microsoft = ServiceRules.IsMicrosoft(s.Program, null);
                    var h = OpenServiceW(scm, s.Name, SVC_QUERY | SVC_START | SVC_STOP);
                    s.CanControl = h != IntPtr.Zero; if (h != IntPtr.Zero) CloseServiceHandle(h);
                }
            }
            finally { CloseServiceHandle(scm); }
            return r.OrderBy(x => x.Display ?? x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        static string Indirect(string s)
        {
            if (string.IsNullOrEmpty(s) || !s.StartsWith("@")) return s;
            try { var sb = new StringBuilder(1024); return SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : null; } catch { return null; }
        }
        static string Err(int e) { return e == 5 ? "needs admin" : e == 1056 ? "It's already running." : e == 1062 ? "It isn't running." : e == 1058 ? "It's disabled - set its startup type to Manual or Automatic first." : e == 1051 ? "Other running services depend on it - stop those first." : e == 1053 ? "It didn't answer in time." : new Win32Exception(e).Message; }
        string Do(string name, Func<IntPtr, string> act, int access)
        {
            if (!ServiceRules.ValidName(name)) return "That isn't a service name.";
            var scm = OpenSCManagerW(null, null, SC_CONNECT); if (scm == IntPtr.Zero) return Err(Marshal.GetLastWin32Error());
            try { var h = OpenServiceW(scm, name, access | SVC_QUERY); if (h == IntPtr.Zero) return Err(Marshal.GetLastWin32Error()); try { return act(h); } finally { CloseServiceHandle(h); } }
            finally { CloseServiceHandle(scm); }
        }
        static int State(IntPtr h) { var b = new byte[36]; return QueryServiceStatus(h, b) ? BitConverter.ToInt32(b, 4) : 0; }
        static bool WaitFor(IntPtr h, int state, int ms) { var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { if (State(h) == state) return true; Thread.Sleep(250); } return State(h) == state; }
        public string Start(string name) { return Do(name, h => StartServiceW(h, 0, IntPtr.Zero) ? (WaitFor(h, 4, 20000) ? null : "It's starting but hasn't said it's running yet.") : Err(Marshal.GetLastWin32Error()), SVC_START); }
        public string Stop(string name) { return Do(name, h => ControlService(h, 1, new byte[36]) ? (WaitFor(h, 1, 20000) ? null : "It's stopping but hasn't stopped yet.") : Err(Marshal.GetLastWin32Error()), SVC_STOP); }
        public string Restart(string name)
        {
            return Do(name, h =>
            {
                if (State(h) == 4) { if (!ControlService(h, 1, new byte[36])) return Err(Marshal.GetLastWin32Error()); if (!WaitFor(h, 1, 20000)) return "It didn't stop in time, so it wasn't started again."; }
                return StartServiceW(h, 0, IntPtr.Zero) ? (WaitFor(h, 4, 20000) ? null : "It's starting but hasn't said it's running yet.") : Err(Marshal.GetLastWin32Error());
            }, SVC_START | SVC_STOP);
        }
        // 1.8: the startup type, the way the Services console sets it (ChangeServiceConfig + the delayed flag) - nothing else of the service changes
        public string SetStartType(string name, string type)
        {
            int code; bool delayed; if (!ServiceRules.TypeCode(type, out code, out delayed)) return "That isn't a startup type.";
            return Do(name, h =>
            {
                if (!ChangeServiceConfigW(h, NO_CHANGE, code, NO_CHANGE, null, null, IntPtr.Zero, null, null, null, null)) return Err(Marshal.GetLastWin32Error());
                if (code == 2) { int d = delayed ? 1 : 0; if (!ChangeServiceConfig2W(h, 3, ref d)) return Err(Marshal.GetLastWin32Error()); }   // SERVICE_CONFIG_DELAYED_AUTO_START_INFO
                return null;
            }, SVC_CHANGE_CONFIG);
        }

        // the elevated helper: "HallowTasks.exe --svc ..." - run by Windows after you said yes to UAC (ServiceHelper above). Exit 0 = done.
        public static int RunHelper(string[] args, int at)
        {
            if (at < 0 || at >= args.Length || ServiceHelper.Check(args.Skip(at).ToArray()) != null) return 2;   // a bad request never reads or touches a service
            return ServiceHelper.Run(new WindowsServices(), args, at);
        }
        // asks Windows to run the helper elevated (UAC shows; you decide). Returns null when it ran and worked.
        public static string Elevated(string op, string name) { return ElevatedLine(ServiceRules.HelperArgs(op, name), op + " it"); }
        public static string Elevated(string[] parts) { return ElevatedLine(ServiceRules.HelperLine(parts), parts[0] == "set" ? "change it" : parts[0] == "restore" ? "put it back" : parts[0] + " it"); }
        static string ElevatedLine(string line, string what)
        {
            try
            {
                var psi = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, line) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using (var p = Process.Start(psi))
                {
                    if (p == null) return "Windows didn't start it.";
                    if (!p.WaitForExit(90000)) return "It's taking long - check again in a moment.";
                    return p.ExitCode == 0 ? null : p.ExitCode == 3 ? "Hallow Tasks' helper refused: it's a protected service." : "Windows couldn't " + what + " (code " + p.ExitCode + ").";
                }
            }
            catch (Win32Exception e) { return e.NativeErrorCode == 1223 ? "You said no in the Windows prompt, so nothing changed." : e.Message; }
            catch (Exception e) { return e.Message; }
        }
    }

    // 1.8: the publisher of each service's program, from its signature (read once per file, in the background - the list shows first)
    public static class ServicePublishers
    {
        static readonly Dictionary<string, FileInfoCache.Info> cache = new Dictionary<string, FileInfoCache.Info>(StringComparer.OrdinalIgnoreCase);
        public static bool Missing(List<ServiceInfo> list) { return list.Any(s => s.Publisher == null && s.Signed == null && File(s) != null); }
        static string File(ServiceInfo s) { var p = s.ServiceDll ?? ServiceRules.ExePath(s.Program); return string.IsNullOrEmpty(p) ? null : p; }
        public static void Fill(List<ServiceInfo> list)
        {
            foreach (var s in list)
            {
                if (s.Publisher != null || s.Signed != null) continue;
                var f = File(s); if (f == null) continue;
                FileInfoCache.Info i;
                lock (cache) cache.TryGetValue(f, out i);
                if (i == null) { try { i = System.IO.File.Exists(f) ? FileInfoCache.Read(f) : new FileInfoCache.Info(); } catch { i = new FileInfoCache.Info(); } lock (cache) cache[f] = i; }
                s.Publisher = i.Signer ?? i.Company; s.Signed = i.Signed;
                if (s.Publisher != null && s.Publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) s.Microsoft = true;
            }
        }
    }

    // made-up services for --snap and tests; the controller only remembers what it was asked (Admin: what the stand-in helper may do)
    public class FakeServices : IServiceSource
    {
        public readonly List<string> Calls = new List<string>();
        public bool Admin;   // tests: the stand-in for the elevated helper switches this on for one request - never a real UAC prompt
        static ServiceInfo F(string name, string display, bool running, int start, bool delayed, int pid, string desc, string program, bool ms, bool ctl, string publisher, params string[] deps)
        {
            return new ServiceInfo { Name = name, Display = display, Status = running ? "Running" : "Stopped", StartCode = start, Delayed = delayed, Pid = running ? pid : 0, Description = desc, Program = program,
                Microsoft = ms, CanControl = ctl, Publisher = publisher, Signed = publisher != null, DependsOn = deps.ToList() };
        }
        const string Svchost = @"C:\Windows\System32\svchost.exe -k ", MsWin = "Microsoft Windows";
        readonly List<ServiceInfo> list = new List<ServiceInfo> {
            F("AudioSrv", "Windows Audio", true, 2, false, 2412, "Manages audio for Windows-based programs.", Svchost + "LocalServiceNetworkRestricted -p", true, false, MsWin, "AudioEndpointBuilder", "RpcSs"),
            F("AudioEndpointBuilder", "Windows Audio Endpoint Builder", true, 2, false, 2400, "Manages audio devices for the Windows Audio service.", Svchost + "LocalSystemNetworkRestricted -p", true, false, MsWin),
            F("RpcSs", "Remote Procedure Call (RPC)", true, 2, false, 1100, "The RPCSS service is the Service Control Manager for COM and DCOM servers.", Svchost + "rpcss -p", true, false, MsWin, "RpcEptMapper", "DcomLaunch"),
            F("BITS", "Background Intelligent Transfer Service", false, 3, false, 0, "Transfers files in the background using idle network bandwidth.", Svchost + "netsvcs -p", true, false, MsWin, "RpcSs"),
            F("Spooler", "Print Spooler", true, 2, false, 3180, "Spools print jobs and handles interaction with the printer.", @"C:\Windows\System32\spoolsv.exe", true, false, MsWin, "RpcSs"),
            F("wuauserv", "Windows Update", true, 3, false, 5512, "Enables the detection, download and installation of updates for Windows and other programs.", Svchost + "netsvcs -p", true, false, MsWin, "rpcss"),
            F("WSearch", "Windows Search", true, 2, true, 7100, "Provides content indexing, property caching and search results for files, e-mail and other content.", @"C:\Windows\system32\SearchIndexer.exe /Embedding", true, false, MsWin, "RpcSs"),
            F("DiagTrack", "Connected User Experiences and Telemetry", true, 2, false, 4420, "The Connected User Experiences and Telemetry service enables features that support in-application and connected user experiences.", Svchost + "utcsvc -p", true, false, MsWin, "RpcSs"),
            F("MapsBroker", "Downloaded Maps Manager", false, 2, true, 0, "Windows service for application access to downloaded maps.", Svchost + "NetworkService -p", true, false, MsWin, "rpcss"),
            F("XblAuthManager", "Xbox Live Auth Manager", false, 3, false, 0, "Provides authentication and authorization services for interacting with Xbox Live.", Svchost + "netsvcs -p", true, false, MsWin),
            F("edgeupdate", "Microsoft Edge Update Service (edgeupdate)", false, 2, true, 0, "Keeps your Microsoft software up to date.", "\"C:\\Program Files (x86)\\Microsoft\\EdgeUpdate\\MicrosoftEdgeUpdate.exe\" /svc", true, false, "Microsoft Corporation", "RpcSs"),
            F("Steam Client Service", "Steam Client Service", false, 3, false, 0, "Steam Client Service monitors and updates Steam content.", "\"C:\\Program Files (x86)\\Common Files\\Steam\\steamservice.exe\" /RunAsService", false, true, "Valve Corp."),
            F("EABackgroundService", "EABackgroundService", true, 2, false, 6610, "EA app background service.", "\"C:\\Program Files\\Electronic Arts\\EA Desktop\\EA Desktop\\EABackgroundService.exe\"", false, false, "Electronic Arts, Inc."),
            F("NVDisplay.ContainerLocalSystem", "NVIDIA Display Container LS", true, 2, false, 2950, "Container service for NVIDIA root features.", @"C:\Windows\System32\DriverStore\FileRepository\nv_dispi\Display.NvContainer\NVDisplay.Container.exe", false, false, "NVIDIA Corporation"),
            F("EasyAntiCheat_EOS", "Easy Anti-Cheat (Epic Online Services)", false, 3, false, 0, "Provides integrated security and services for online multiplayer games.", "\"C:\\Program Files (x86)\\EasyAntiCheat_EOS\\EasyAntiCheat_EOS.exe\"", false, true, "Epic Games, Inc."),
            F("AntiCheatExpert Service", "AntiCheatExpert Service", true, 3, false, 5048, "AntiCheatExpert protection service.", "\"C:\\Program Files\\AntiCheatExpert\\SGuard\\x64\\SGuardSvc64.exe\"", false, true, "Anti-Cheat Expert"),
            F("BEService", "BattlEye Service", false, 3, false, 0, null, "\"C:\\Program Files (x86)\\Common Files\\BattlEye\\BEService.exe\"", false, true, "BattlEye Innovations e.K."),
            F("vgc", "vgc", true, 3, false, 6900, "Vanguard user-mode service.", "\"C:\\Program Files\\Riot Vanguard\\vgc.exe\"", false, false, "Riot Games, Inc."),
            F("OBS Virtual Camera", "OBS Virtual Camera Helper", false, 4, false, 0, null, "\"C:\\Program Files\\obs-studio\\bin\\64bit\\obs-virtualcam-service.exe\"", false, true, null),
            F("RtkAudioUniversalService", "Realtek Audio Universal Service", true, 2, false, 7300, "Realtek Audio Universal Service", @"C:\Windows\System32\DriverStore\FileRepository\realtek\RtkAudUService64.exe", false, false, "Realtek Semiconductor Corp."),
            F("BthAvctpSvc", "AVCTP service", true, 3, false, 1720, "This is Audio Video Control Transport Protocol service", Svchost + "LocalService -p", true, false, MsWin),
            F("Razer Synapse Service", "Razer Synapse Service", true, 2, false, 8120, "Razer Synapse Service", "\"C:\\Program Files (x86)\\Razer\\Synapse3\\Service\\Razer Synapse Service.exe\"", false, true, "Razer USA Ltd."),
            F("Razer Chroma SDK Service", "Razer Chroma SDK Service", true, 2, false, 8140, "Razer Chroma SDK Service", "\"C:\\Program Files (x86)\\Razer Chroma SDK\\bin\\RzSDKService.exe\"", false, true, "Razer USA Ltd.", "Razer Synapse Service"),
            F("LGHUBUpdaterService", "LGHUB Updater Service", true, 2, false, 8300, "Logitech G HUB Updater Service", "\"C:\\Program Files\\LGHUB\\lghub_updater.exe\" --run-as-service", false, true, "Logitech Inc"),
            F("MozillaMaintenance", "Mozilla Maintenance Service", false, 3, false, 0, "The Mozilla Maintenance Service ensures that you have the latest and most secure version of Mozilla Firefox on your computer.", "\"C:\\Program Files (x86)\\Mozilla Maintenance Service\\maintenanceservice.exe\"", false, true, "Mozilla Corporation"),
            F("WinDefend", "Microsoft Defender Antivirus Service", true, 2, false, 2210, "Helps protect users from malware and other potentially unwanted software.", "\"C:\\ProgramData\\Microsoft\\Windows Defender\\Platform\\4.18.25090.3009-0\\MsMpEng.exe\"", true, false, "Microsoft Windows Publisher"),
        };
        public FakeServices()
        {
            foreach (var s in list) { s.StartType = ServiceRules.StartWord(s.StartCode, s.Delayed, false); }
            Find("WinDefend").LaunchProtected = true;
            foreach (var n in new[] { "wuauserv", "BthAvctpSvc" }) { var s = Find(n); s.Trigger = true; s.StartType = ServiceRules.StartWord(s.StartCode, s.Delayed, true); }
        }
        public List<ServiceInfo> List() { return list.Select(s => (ServiceInfo)s.MemberwiseCloneHelper()).OrderBy(s => s.Display).ToList(); }
        ServiceInfo Find(string n) { return list.FirstOrDefault(s => string.Equals(s.Name, n, StringComparison.OrdinalIgnoreCase)); }
        bool May(ServiceInfo s) { return s.CanControl || Admin; }
        public string Start(string name) { Calls.Add("start " + name); var s = Find(name); if (s == null) return "No such service."; if (!May(s)) return "needs admin"; if (s.StartCode == 4) return "It's disabled - set its startup type to Manual or Automatic first."; s.Status = "Running"; s.Pid = 9000 + Calls.Count; return null; }
        public string Stop(string name)
        {
            Calls.Add("stop " + name); var s = Find(name); if (s == null) return "No such service."; if (!May(s)) return "needs admin";
            if (list.Any(x => x.Running && x.DependsOn.Any(d => string.Equals(d, name, StringComparison.OrdinalIgnoreCase)))) return "Other running services depend on it - stop those first.";
            s.Status = "Stopped"; s.Pid = 0; return null;
        }
        public string Restart(string name) { Calls.Add("restart " + name); var s = Find(name); if (s == null) return "No such service."; if (!May(s)) return "needs admin"; s.Status = "Running"; s.Pid = 9000 + Calls.Count; return null; }
        public string SetStartType(string name, string type)
        {
            Calls.Add("type " + name + " " + type); var s = Find(name); if (s == null) return "No such service."; if (!May(s)) return "needs admin";
            int code; bool delayed; if (!ServiceRules.TypeCode(type, out code, out delayed)) return "That isn't a startup type.";
            s.StartCode = code; s.Delayed = delayed; s.StartType = ServiceRules.StartWord(code, delayed, s.Trigger); return null;
        }
    }
    static class CloneExt
    {
        public static object MemberwiseCloneHelper(this ServiceInfo s)
        {
            return new ServiceInfo { Name = s.Name, Display = s.Display, Status = s.Status, StartType = s.StartType, Description = s.Description, Program = s.Program, Pid = s.Pid, Microsoft = s.Microsoft, CanControl = s.CanControl, CanStop = s.CanStop,
                StartCode = s.StartCode, Delayed = s.Delayed, Trigger = s.Trigger, ServiceDll = s.ServiceDll, LaunchProtected = s.LaunchProtected, DependsOn = s.DependsOn.ToList(), Publisher = s.Publisher, Signed = s.Signed };
        }
    }
}

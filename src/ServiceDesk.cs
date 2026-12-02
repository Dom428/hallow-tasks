// Hallow Tasks 1.8 - changing services, with Undo: every Start / Stop / Restart / startup type change made from Hallow Tasks is written
// down (service-changes.json in Tasks' folder: the service, what was done, its startup type and state before) so it can be undone
// one by one (the newest change of a service first) or all at once with "Put everything back" (each service back to how it was before
// Hallow Tasks first changed it). The rules are checked again right before anything is done (ServiceGuard), with a fresh read of the
// services. When Windows needs admin, ONE elevated helper does the whole step (one UAC prompt per change - Put everything back is
// one step). Nothing here ever runs by itself; tests use FakeServices and a stand-in for the elevated helper - never a UAC prompt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HallowTasks
{
    [DataContract]
    public class ServiceChange
    {
        [DataMember] public int Id;
        [DataMember] public string At;          // local time, ISO
        [DataMember] public string Name, Display;
        [DataMember] public string Op;          // start / stop / restart / type
        [DataMember] public string To;          // type: the new startup type (auto / delayed / manual / disabled)
        [DataMember] public string Before;      // the startup type before
        [DataMember] public bool WasRunning;    // running before
        [DataMember] public bool Undone;
        public bool Undoable { get { return Op != "restart"; } }
        // what Undo puts back ("-" = leave it): a type change only the type, a start / stop only the state
        public string BackType { get { return Op == "type" ? Before : "-"; } }
        public string BackState { get { return Op == "start" || Op == "stop" ? (WasRunning ? "running" : "stopped") : "-"; } }
        public string Text()
        {
            switch (Op)
            {
                case "type": return "Set to " + ServiceRules.TypeLabel(To) + " (was " + ServiceRules.TypeLabel(Before) + ")";
                case "start": return "Started (it was stopped)";
                case "stop": return "Stopped (it was running)";
                default: return "Restarted";
            }
        }
        public DateTime When { get { DateTime d; return DateTime.TryParse(At, null, System.Globalization.DateTimeStyles.RoundtripKind, out d) ? d : DateTime.MinValue; } }
    }

    public class ServiceDesk
    {
        readonly IServiceSource src; readonly string file; readonly Func<string[], string> elevate; readonly Action<string> log;
        public Func<bool> AllowMicrosoft = () => false;
        public readonly List<ServiceChange> Changes;
        public const int Keep = 200;
        // file = null: kept in memory only (--snap). elevate: runs "--svc <parts>" elevated (UAC) and returns null when it worked.
        public ServiceDesk(IServiceSource source, string changesFile, Func<string[], string> elevated, Action<string> logLine)
        {
            src = source; file = changesFile; elevate = elevated; log = logLine ?? (s => { });
            Changes = Load(file);
        }
        public List<ServiceInfo> Read() { var l = src.List(); ServiceCatalog.Enrich(l); return l; }
        public string WhyNot(ServiceInfo s) { return ServiceGuard.WhyNot(s, AllowMicrosoft()); }
        public string WhyNotOp(ServiceInfo s, string op, string type) { return WhyNot(s) ?? ServiceGuard.Op(s, op, type); }
        public List<ServiceChange> Active { get { lock (Changes) return Changes.Where(c => !c.Undone && c.Undoable).ToList(); } }
        // only the newest change of a service can be undone (the older ones after it)
        public bool CanUndo(ServiceChange c)
        {
            if (c == null || c.Undone || !c.Undoable) return false;
            lock (Changes) return Changes.Where(x => !x.Undone && x.Undoable && string.Equals(x.Name, c.Name, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Id).First() == c;
        }

        // op = start / stop / restart / type (with type). Checked again on a fresh read, done, written down. null = done.
        public string Do(string name, string op, string type)
        {
            if (!ServiceRules.ValidName(name)) return "That isn't a service name.";
            var s = ServiceHelper.Find(Read(), name); if (s == null) return "That service isn't there any more.";
            var why = WhyNotOp(s, op, type); if (why != null) return why;
            string e;
            try { e = op == "start" ? src.Start(s.Name) : op == "stop" ? src.Stop(s.Name) : op == "restart" ? src.Restart(s.Name) : src.SetStartType(s.Name, type); }
            catch (Exception x) { e = x.Message; }
            if (e == "needs admin") e = elevate(op == "type" ? new[] { "set", s.Name, type } : new[] { op, s.Name });
            log("service " + op + (op == "type" ? " " + type : "") + " " + s.Name + ": " + (e ?? "ok"));
            if (e == null) Record(new ServiceChange { Name = s.Name, Display = s.Friendly ?? s.Display ?? s.Name, Op = op, To = op == "type" ? type : null, Before = s.TypeWord, WasRunning = s.Running });
            return e;
        }

        public string Undo(int id)
        {
            ServiceChange c; lock (Changes) c = Changes.FirstOrDefault(x => x.Id == id);
            if (c == null) return "That change isn't in the list any more.";
            if (c.Undone) return "It's already put back.";
            if (!c.Undoable) return "A restart has nothing to put back.";
            if (!CanUndo(c)) return "Undo the newer change of " + c.Display + " first.";
            var list = Read(); var s = ServiceHelper.Find(list, c.Name); if (s == null) return "That service isn't there any more.";
            var why = Blocked(s, c.BackType, c.BackState); if (why != null) return why;
            var e = Restore(list, new[] { Tuple.Create(s.Name, c.BackType, c.BackState) });
            var after = ServiceHelper.Find(Read(), c.Name);
            bool back = after != null && Matches(after, c.BackType, c.BackState);
            log("service undo " + c.Op + " " + c.Name + ": " + (back ? "ok" : e ?? "not back"));
            if (back) { c.Undone = true; Save(); return null; }
            return e ?? "It didn't go back - Windows may have changed it again.";
        }

        // every service changed from Hallow Tasks back to how it was before Hallow Tasks first changed it (one UAC prompt for all)
        public string PutAllBack(out int done, out int total)
        {
            done = 0; total = 0;
            var act = Active; if (act.Count == 0) return null;
            var list = Read();
            var targets = new List<Tuple<string, string, string>>(); var skipped = new List<string>();
            foreach (var g in act.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            {
                total++;
                var firstType = g.Where(c => c.Op == "type").OrderBy(c => c.Id).FirstOrDefault();
                var firstState = g.Where(c => c.Op == "start" || c.Op == "stop").OrderBy(c => c.Id).FirstOrDefault();
                var t = Tuple.Create(g.First().Name, firstType == null ? "-" : firstType.Before, firstState == null ? "-" : firstState.BackState);
                var s = ServiceHelper.Find(list, t.Item1);
                if (s == null) { skipped.Add(g.First().Display + " isn't there any more"); continue; }
                var why = Blocked(s, t.Item2, t.Item3); if (why != null) { skipped.Add(g.First().Display + ": " + why); continue; }
                targets.Add(t);
            }
            string e = targets.Count > 0 ? Restore(list, targets) : null;
            var now = Read();
            foreach (var t in targets)
            {
                var s = ServiceHelper.Find(now, t.Item1);
                if (s != null && Matches(s, t.Item2, t.Item3)) { done++; lock (Changes) foreach (var c in Changes.Where(c => !c.Undone && c.Undoable && string.Equals(c.Name, t.Item1, StringComparison.OrdinalIgnoreCase))) c.Undone = true; }
            }
            Save();
            log("service put everything back: " + done + " of " + total);
            if (done == total) return null;
            return (e != null ? e + " " : "") + (skipped.Count > 0 ? string.Join(" ", skipped.Select(x => x.TrimEnd('.') + ".")) : "Some services didn't go back.");
        }

        // the rules for putting back: anti-cheat / Windows' core never (they're never changed in the first place); stopping a service
        // that running services need - no
        string Blocked(ServiceInfo s, string type, string state)
        {
            if (ServiceGuard.IsAntiCheat(s) || ServiceGuard.IsCore(s)) return ServiceGuard.Hard(s);
            if (s.Running && s.RunningDependents.Count > 0 && (state == "stopped" || type == "manual" || type == "disabled"))
                return "Other services need it and are running: " + ServiceGuard.Names(s.RunningDependents) + ".";
            return null;
        }
        static bool Matches(ServiceInfo s, string type, string state)
        {
            return (type == "-" || s.TypeWord == type) && (state == "-" || (state == "running") == s.Running);
        }
        // tries each one directly; whatever needs admin goes to ONE elevated helper
        string Restore(List<ServiceInfo> list, IList<Tuple<string, string, string>> targets)
        {
            var admin = new List<string>(); string err = null;
            foreach (var t in targets)
            {
                string e; try { e = ServiceHelper.Restore(src, list, t.Item1, t.Item2, t.Item3); } catch (Exception x) { e = x.Message; }
                if (e == "needs admin") admin.AddRange(new[] { t.Item1, t.Item2, t.Item3 }); else if (e != null && err == null) err = e;
            }
            if (admin.Count > 0) { var e = elevate(new[] { "restore" }.Concat(admin).ToArray()); if (e != null && err == null) err = e; }
            return err;
        }

        void Record(ServiceChange c)
        {
            lock (Changes)
            {
                c.Id = Changes.Count == 0 ? 1 : Changes.Max(x => x.Id) + 1; c.At = DateTime.Now.ToString("o");
                Changes.Add(c);
                while (Changes.Count > Keep) { var old = Changes.FirstOrDefault(x => x.Undone || !x.Undoable) ?? Changes[0]; Changes.Remove(old); }
            }
            Save();
        }
        void Save()
        {
            if (file == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var tmp = file + ".tmp";
                lock (Changes) using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(List<ServiceChange>)).WriteObject(f, Changes);
                if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            }
            catch { }
        }
        static List<ServiceChange> Load(string file)
        {
            try
            {
                if (file != null && File.Exists(file))
                    using (var f = File.OpenRead(file))
                    {
                        var l = new DataContractJsonSerializer(typeof(List<ServiceChange>)).ReadObject(f) as List<ServiceChange>;
                        if (l != null) return l.Where(c => c != null && ServiceRules.ValidName(c.Name) && c.Op != null).ToList();
                    }
            }
            catch { }
            return new List<ServiceChange>();
        }
    }
}

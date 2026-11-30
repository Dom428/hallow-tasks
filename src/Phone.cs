// Hallow Tasks 1.7 - Tasks on the phone, through Hallow Remote 1.29 (Hallow Remote for Android 1.6). Four more lines on the family pipe
// (only this Windows user can open it, never over the network); Hallow Remote passes a checked list of fields on and adds its own
// switches, link code, CSRF token and rate limits. Every rule of the window applies here too - checked again by Tasks at each step:
//   top              - what's slowing the PC: the top apps by Impact (name, CPU, GPU, memory, disk), the game (shown, never actionable),
//                      the apps that are Not responding (with whether Close may be offered, and why not), and Game boost (on / off, the
//                      saved Boost profile = what Start does, and what is boosted now). Names and numbers only - never paths or command
//                      lines. Answered from a sample at most 5 s old (a quick one first when it's older), like "quick".
//   close-hung <id>  - Close for a Not responding app (id = "pid:start time" from top): the window's own Close (not responding) - the
//                      process must still be Not responding, and never a game, anti-cheat, a launcher, Windows, Hallow or Tasks itself.
//                      Ended right away (like the window's Close since 1.5); Windows refusing is said in plain words.
//   boost-start      - Game boost with your saved Boost profile (exactly what "Apply it when a game starts" does: lower / Efficiency /
//                      ask nicely to close - never Force close). Without a profile it says so and does nothing.
//   boost-stop       - Restore now (priorities and Efficiency back, the apps you ticked "reopen after" started again).
// The names in the replies are for the phone only: Tasks' log keeps "from the phone" and what happened, as for the window's own clicks.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowTasks
{
    public partial class Controller
    {
        public const int PhoneTopMax = 8;
        static readonly Regex PhoneId = new Regex(@"^\d{1,10}:\d{1,20}$");

        // a sample at most 5 s old (or a quick one now), applied on the UI thread like the window's own; and the lease that keeps the
        // tray sampling every 5 s while the phone looks (the same 2 minutes as "quick")
        void PhoneFresh()
        {
            leaseUntil = Environment.TickCount + LeaseSeconds * 1000;
            var l = Last;
            if (l != null && l != firstTake && (DateTime.Now - l.At).TotalSeconds <= QuickMaxAge) return;
            Sample s; FreshGroups(out s);   // on the pipe's thread, never the UI's
            OnUiValue(() => { if (Last == null || s.At > Last.At) Apply(s); return ""; });
        }

        // ---- top
        static Dictionary<string, object> PhoneRow(AppGroup g, string title)
        {
            return new Dictionary<string, object> { { "name", title ?? g.Title }, { "cpu", Math.Round(g.Cpu, 1) }, { "gpu", Math.Round(g.Gpu, 1) }, { "ram", g.Ram },
                { "disk", Math.Round(g.DiskRead + g.DiskWrite) }, { "impact", Math.Round(g.Impact, 1) }, { "hung", g.Hung } };
        }
        public Dictionary<string, object> PhoneTopData(int max)
        {
            var d = new Dictionary<string, object> { { "app", "Tasks" }, { "version", Program.Version }, { "sampled", Last == null ? null : Family.Time(Last.At) } };
            var groups = Groups ?? new List<AppGroup>();
            var others = groups.Where(g => g.Key != "idle" && !(g.Members.Count == 1 && g.Members[0].Pid == 0)).ToList();
            var gameGroup = Game == null ? null : others.FirstOrDefault(g => g.Members.Any(m => m.Key == Game.Key));
            d["game"] = gameGroup == null ? null : PhoneRow(gameGroup, GameTitle ?? gameGroup.Title);
            d["apps"] = others.Where(g => g != gameGroup).OrderByDescending(g => g.Impact).ThenBy(g => g.Title).Take(max).Select(g => (object)PhoneRow(g, null)).ToList();
            // Not responding: one row per app; Close only where the window would offer it
            var hung = new List<object>();
            foreach (var g in others.Where(x => x.Hung).OrderBy(x => x.Title))
            {
                var target = CloseAppTarget(g, null);
                var hp = target ?? g.Members.Where(m => m.Hung).OrderByDescending(m => m.HasWindow).ThenBy(m => m.CreateTime).First();
                string why = null;
                if (target == null)
                    why = g == gameGroup || g.IsGame ? "That's your game - Hallow Tasks closes a game only from its own window (Close game…)."
                        : HungClose.WhyNot(hp, Game, ExtraGames, WindowsDir, SelfPid) ?? (g.IsAntiCheat ? "That's anti-cheat - Hallow Tasks never touches it." : "Hallow Tasks leaves that one alone.");
                hung.Add(new Dictionary<string, object> { { "id", hp.Key }, { "name", g.Title }, { "canClose", target != null }, { "why", why } });
            }
            d["hung"] = hung;
            d["boost"] = PhoneBoostData(groups);
            return d;
        }
        Dictionary<string, object> PhoneBoostData(List<AppGroup> groups)
        {
            Func<int, long, string, string> titleOf = (pid, created, name) =>
            {
                var g = groups.FirstOrDefault(x => x.Members.Any(m => m.Pid == pid && m.CreateTime == created));
                return g != null ? g.Title : Known.Bare(name);
            };
            var now = new List<object>(); var seen = new HashSet<string>();
            Action<string, string> add = (n, w) => { if (seen.Add(n + "|" + w)) now.Add(new Dictionary<string, object> { { "name", n }, { "what", w } }); };
            foreach (var e in Boost.Keeper.Lowered.ToList()) add(titleOf(e.Pid, e.Created, e.Name), PriorityKeeper.Word(e.Now));
            foreach (var e in Boost.EcoSet.ToList()) add(titleOf(e.Pid, e.Created, e.Name), "Efficiency mode");
            foreach (var c in Boost.Closed.ToList())
                add(c.Title, c.State == "asking" ? "asked to close" : c.State == "still" ? "still running - Force close is on your PC" : c.State == "closed" ? "closed"
                    : c.State == "forced" ? "ended" : c.State == "denied" ? "Windows refused to close it" : c.State == "reopened" ? "reopened" : "closing");
            var profile = S.BoostProfile.Select(b => (object)new Dictionary<string, object> { { "name", b.Title ?? b.Exe }, { "action", b.Action }, { "word", BoostItem.Word(b.Action) }, { "reopen", b.Action == "close" && b.Reopen },
                { "running", groups.Any(g => HallowTasks.Boost.Exe(g) == b.Exe && BoostWhy(g) == null) } }).ToList();
            return new Dictionary<string, object> { { "active", Boost.Active }, { "auto", S.BoostAuto }, { "gameRunning", Game != null }, { "profile", profile }, { "now", now } };
        }
        string PhoneTop()
        {
            PhoneFresh();
            var d = OnUiValue(() => PhoneTopData(PhoneTopMax));
            return d == null ? "error no answer in time" : "ok " + Family.Json(d);
        }

        // ---- close-hung <id>
        string PhoneCloseHung(string id)
        {
            id = (id ?? "").Trim();
            if (!PhoneId.IsMatch(id)) return "error That isn't one of the apps Hallow Tasks listed.";
            PhoneFresh();
            return OnUi(() =>
            {
                var p = Last == null ? null : Last.Procs.FirstOrDefault(x => x.Key == id);
                if (p == null || !Same(p)) return "error That app has closed.";
                if (!p.Hung) return "error It's responding again - nothing was closed.";
                var why = HungClose.WhyNot(p, Game, ExtraGames, WindowsDir, SelfPid); if (why != null) { Log("phone: close not responding refused"); return "error " + why; }
                var run = NewAppClose(p); var st = run.EndNow();
                Log("phone: close not responding - " + st.ToString().ToLowerInvariant());
                if (main != null) main.Refresh();
                switch (st)
                {
                    case GameCloseRun.State.Closed: case GameCloseRun.State.Forced:
                        return "ok " + Family.Json(new Dictionary<string, object> { { "result", st == GameCloseRun.State.Closed ? "closed" : "ended" }, { "name", run.Title }, { "msg", run.DoneText } });
                    case GameCloseRun.State.Denied: return "error " + run.DeniedText();
                    default: return "error Hallow Tasks didn't close it - it may have changed (a game, anti-cheat, a launcher, Windows or Hallow are never closed).";
                }
            });
        }

        // ---- boost-start / boost-stop
        string PhoneBoost(bool start)
        {
            if (start) PhoneFresh();
            return OnUi(() =>
            {
                string r;
                if (start)
                {
                    if (S.BoostProfile.Count == 0) return "error No Boost profile saved yet - in Hallow Tasks on your PC: Game boost, boost a few apps, then Save as Boost profile.";
                    int n = Boost.Apply(S.BoostProfile, Groups, Game, ExtraGames, S.BoostSkip, WindowsDir, SelfPid, DateTime.Now);
                    if (Game != null && Boost.Active) Boost.SawGame = true;
                    Log("phone: game boost started (" + n + ")");
                    if (n == 0) return "error None of your Boost profile's apps are running right now - nothing was changed.";
                    r = "ok " + Family.Json(new Dictionary<string, object> { { "applied", n }, { "msg", n + " app" + (n == 1 ? "" : "s") + " boosted - everything goes back " + (Game != null ? "when the game closes" : "after your next game") + ", or when you stop it." } });
                }
                else
                {
                    if (!Boost.Active) return "error Game boost isn't on - nothing to put back.";
                    var m = Boost.Restore(true); Log("phone: game boost stopped");
                    r = "ok " + Family.Json(new Dictionary<string, object> { { "msg", m } });
                }
                if (main != null) main.Refresh();
                return r;
            });
        }
    }
}

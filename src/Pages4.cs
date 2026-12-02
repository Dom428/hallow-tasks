// Hallow Tasks 1.8 page: Services in plain words. Every Windows service with a friendly name and one line on what it does
// (ServiceCatalog.cs), its publisher (signature), status, startup type and a recommendation: "Windows needs this - leave it",
// "Safe to set to Manual", "Belongs to <app>", "Anti-cheat - leave it", "Game launcher". Search and filters (Running, Automatic,
// Third-party, Can be set to Manual). Click a service for its details strip: Start / Stop / Restart and the startup type
// (Automatic / Automatic (delayed) / Manual / Disabled). Each asks first in Tasks' own dialog, needs admin through one UAC prompt,
// and is written down under "Changes from Tasks" with Undo and "Put everything back". Refused services keep their buttons off and
// say why (Windows' core and security, anti-cheat, a running service that running services need). Nothing changes by itself.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace HallowTasks
{
    public partial class MainWindow
    {
        string svcSearch = "", svcFilter = "All", svcSel; bool svcChanges;
        public static readonly string[] SvcFilters = { "All", "Running", "Automatic", "Third-party", "Can be set to Manual" };
        public void SnapServices(string name, string filter = "All", bool changes = false) { svcSel = name; svcFilter = filter; svcChanges = changes; }
        StackPanel svcRows; Border svcStrip;

        // which services a filter and the search show
        public static bool SvcShows(ServiceInfo s, string filter, string q, Func<ServiceInfo, string> why)
        {
            if (filter == "Running" && !s.Running) return false;
            if (filter == "Automatic" && s.StartCode != 2) return false;
            if (filter == "Third-party" && s.Microsoft) return false;
            if (filter == "Can be set to Manual" && (ServiceCatalog.Badge(s).Id != "manual" || why(s) != null)) return false;
            q = (q ?? "").Trim(); if (q.Length == 0) return true;
            Func<string, bool> has = x => x != null && x.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
            return has(s.Friendly) || has(s.Display) || has(s.Name) || has(s.What) || has(s.Description) || has(s.Publisher) || has(s.App) || s.Pid.ToString() == q;
        }

        FrameworkElement ServicesPage()
        {
            var outer = new DockPanel { Margin = new Thickness(24, 16, 24, 12) };
            // ---- title and "Changes from Tasks"
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            int act = c.Desk.Active.Count;
            var chg = Ui.Ghost((svcChanges ? "Hide changes" : "Changes from Tasks") + (act > 0 ? " (" + act + ")" : ""), () => { svcChanges = !svcChanges; BuildPage(); }, "What you changed here, with Undo and Put everything back");
            chg.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(chg, Dock.Right); head.Children.Add(chg);
            var title = Ui.T("Services", 22, true); title.TextWrapping = TextWrapping.NoWrap; head.Children.Add(title);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            var sub = Ui.Muted("Every Windows service in plain words. Hallow Tasks only changes what you click, asks first, and can undo it.", 12.5, 12); sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
            DockPanel.SetDock(sub, Dock.Top); outer.Children.Add(sub);
            // ---- filters, Refresh, search
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var sbox = new Grid { Width = 220, HorizontalAlignment = HorizontalAlignment.Right };
            var field = Ui.Field(svcSearch, 220); field.ToolTip = "Search by name, what it does, publisher, app or PID"; field.Padding = new Thickness(32, 0, 10, 0);
            var si = Icons.Make("magnifying-glass", 12, Ui.R("Muted")); si.HorizontalAlignment = HorizontalAlignment.Left; si.Margin = new Thickness(12, 0, 0, 0); si.IsHitTestVisible = false;
            var hint = Ui.Muted("Search services", 12.5); hint.Margin = new Thickness(33, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center; hint.IsHitTestVisible = false; hint.Visibility = svcSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            sbox.Children.Add(field); sbox.Children.Add(si); sbox.Children.Add(hint);
            DockPanel.SetDock(sbox, Dock.Right); bar.Children.Add(sbox);
            var chipsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var f in SvcFilters)
            {
                var ff = f; var t = new ToggleButton { Content = f, Style = Ui.S("Chip"), Margin = new Thickness(0, 0, 4, 0), IsChecked = svcFilter == f };
                if (f == "Can be set to Manual") t.ToolTip = "Services Hallow Tasks says are safe to set to Manual - a suggestion only";
                t.Click += (s, e) => { svcFilter = ff; BuildPage(); }; chipsRow.Children.Add(t);
            }
            var rf = Ui.Ghost(c.ServicesReading ? "Loading..." : "Refresh", () => c.RefreshServices()); rf.Margin = new Thickness(6, 0, 0, 0); chipsRow.Children.Add(rf);
            bar.Children.Add(chipsRow);
            DockPanel.SetDock(bar, Dock.Top); outer.Children.Add(bar);
            // ---- the changes made from Tasks (Undo, Put everything back)
            if (svcChanges) { var cc = SvcChangesCard(); DockPanel.SetDock(cc, Dock.Top); outer.Children.Add(cc); }
            // ---- the list, and the details strip of the selected service under it
            var hdr = SvcGrid();
            Action<int, string, HorizontalAlignment> h = (col, t, al) => { var tb = Ui.Muted(t, 11); tb.HorizontalAlignment = al; tb.Margin = new Thickness(6, 0, 6, 6); Grid.SetColumn(tb, col); hdr.Children.Add(tb); };
            h(0, "Service", HorizontalAlignment.Left); h(1, "Publisher", HorizontalAlignment.Left); h(2, "Status", HorizontalAlignment.Left); h(3, "Startup", HorizontalAlignment.Left); h(4, "Recommendation", HorizontalAlignment.Right);
            var hwrap = new Border { Child = hdr, Margin = new Thickness(10, 12, 20, 2) };
            svcRows = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
            svcStrip = new Border { Background = Ui.R("PanelHi"), CornerRadius = new CornerRadius(8), Margin = new Thickness(10, 0, 10, 10), Padding = new Thickness(16, 12, 16, 12) };
            var card = new Border { Background = Ui.R("Panel"), CornerRadius = new CornerRadius(10) };
            var cd = new DockPanel(); DockPanel.SetDock(hwrap, Dock.Top); cd.Children.Add(hwrap);
            DockPanel.SetDock(svcStrip, Dock.Bottom); cd.Children.Add(svcStrip);
            cd.Children.Add(Scroll(svcRows)); card.Child = cd; outer.Children.Add(card);
            field.TextChanged += (s, e) => { svcSearch = field.Text; hint.Visibility = svcSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillServices(); };
            FillServices();
            return outer;
        }
        static Grid SvcGrid()
        {
            var g = new Grid();
            foreach (var w in new[] { -1, 160, 82, 150, 214 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(-w, GridUnitType.Star) : new GridLength(w) });
            return g;
        }
        static TextBlock OneLine(TextBlock t) { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; return t; }
        static string Pub(ServiceInfo s) { return s.Publisher != null ? ServiceCatalog.ShortCompany(s.Publisher) : s.Signed == false ? "Not signed" : "…"; }

        void FillServices()
        {
            var panel = svcRows; if (panel == null) return;
            panel.Children.Clear();
            if (c.ServiceList == null) { panel.Children.Add(Ui.Muted("Reading the services...", 12.5)); FillSvcStrip(); return; }
            var list = c.ServiceList.Where(s => SvcShows(s, svcFilter, svcSearch, c.WhyNotService)).OrderBy(s => s.Friendly ?? s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var s in list)
            {
                var sv = s;
                var row = SvcGrid(); row.MinHeight = 44;
                var bg = Ui.ListRow(row, svcSel == s.Name);
                bg.MouseLeftButtonDown += (o, e) => { svcSel = sv.Name; FillServices(); };
                var nm = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 3, 6, 3) };
                nm.Children.Add(OneLine(Ui.T(s.Friendly ?? s.Name, 12.5, true)));
                nm.Children.Add(OneLine(Ui.Muted(s.What ?? "Windows doesn't say what it does.", 11)));
                nm.ToolTip = (s.Display ?? s.Name) + (s.Display != s.Name ? "  (" + s.Name + ")" : "") + (s.Description != null ? "\n" + s.Description : "");
                row.Children.Add(nm);
                var pb = OneLine(Ui.T(Pub(s), 11.5, false, Ui.R(s.Signed == false ? "Amber" : "TextSoft"))); pb.VerticalAlignment = VerticalAlignment.Center; pb.Margin = new Thickness(6, 0, 6, 0); pb.ToolTip = s.Publisher != null ? s.Publisher + (s.Signed == true ? " (signed)" : "") : null; Grid.SetColumn(pb, 1); row.Children.Add(pb);
                var st = Ui.T(s.Status, 12, s.Running, Ui.R(s.Running ? "Green" : s.Status == "Stopped" ? "Muted" : "Amber")); st.VerticalAlignment = VerticalAlignment.Center; st.Margin = new Thickness(6, 0, 6, 0); Grid.SetColumn(st, 2); row.Children.Add(st);
                var su = OneLine(Ui.T(s.StartType, 11.5, false, Ui.R(s.StartCode == 4 ? "Muted" : "TextSoft"))); su.VerticalAlignment = VerticalAlignment.Center; su.Margin = new Thickness(6, 0, 6, 0); su.ToolTip = s.StartType; Grid.SetColumn(su, 3); row.Children.Add(su);
                var b = ServiceCatalog.Badge(s);
                if (b.Text != null) { var pl = Ui.Pill(b.Text, b.Fg, b.Bg); pl.HorizontalAlignment = HorizontalAlignment.Right; pl.Margin = new Thickness(0, 0, 6, 0); pl.ToolTip = b.Tip; Grid.SetColumn(pl, 4); row.Children.Add(pl); }
                panel.Children.Add(bg);
            }
            if (list.Count == 0) panel.Children.Add(Ui.Muted(svcFilter == "Can be set to Manual" && svcSearch.Trim().Length == 0 ? "Nothing to suggest: no service Hallow Tasks knows as safe to set to Manual starts with Windows right now." : "No service matches.", 12.5));
            FillSvcStrip();
        }

        // the selected service: what it is, who needs it, and what you may do (or why not)
        void FillSvcStrip()
        {
            var strip = svcStrip; if (strip == null) return;
            var s = c.ServiceList == null || svcSel == null ? null : c.ServiceList.FirstOrDefault(x => x.Name == svcSel);
            if (s == null) { strip.Visibility = Visibility.Collapsed; strip.Child = null; return; }
            strip.Visibility = Visibility.Visible;
            var why = c.WhyNotService(s); var badge = ServiceCatalog.Badge(s);
            var dock = new DockPanel();
            // ---- the actions (right)
            var right = new StackPanel { Width = 400, Margin = new Thickness(16, 0, 0, 0) };
            var acts = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            bool busy = c.ServiceBusy != null;
            Action<Button, string, string> gate = (btn, op, type) =>
            {
                var r = why ?? ServiceGuard.Op(s, op, type);
                btn.IsEnabled = r == null && !busy; if (r != null) { btn.ToolTip = r; ToolTipService.SetShowOnDisabled(btn, true); }
                btn.Margin = new Thickness(4, 0, 0, 6); acts.Children.Add(btn);
            };
            if (badge.Id == "manual" && why == null) gate(Ui.Btn("Set to Manual", () => SvcAct(s, "type", "manual"), true), "type", "manual");
            if (s.Running) { gate(Ui.Ghost("Stop", () => SvcAct(s, "stop", null)), "stop", null); gate(Ui.Ghost("Restart", () => SvcAct(s, "restart", null)), "restart", null); }
            else gate(Ui.Ghost("Start", () => SvcAct(s, "start", null)), "start", null);
            right.Children.Add(acts);
            var tl = Ui.Caps("Startup type", 11); tl.HorizontalAlignment = HorizontalAlignment.Right; tl.Margin = new Thickness(0, 4, 0, 6); right.Children.Add(tl);
            var types = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var t in ServiceRules.Types)
            {
                var tt = t; var chip = new ToggleButton { Content = ServiceRules.TypeLabel(t), Style = Ui.S("Chip"), Margin = new Thickness(4, 0, 0, 4), IsChecked = s.TypeWord == t, Padding = new Thickness(10, 5, 10, 5) };
                chip.Click += (o, e) => { chip.IsChecked = s.TypeWord == tt; if (s.TypeWord != tt) SvcAct(s, "type", tt); };
                var r = why ?? (s.TypeWord == t ? null : ServiceGuard.Op(s, "type", t));
                chip.IsEnabled = r == null && !busy; if (r != null) { chip.ToolTip = r; ToolTipService.SetShowOnDisabled(chip, true); }
                types.Children.Add(chip);
            }
            right.Children.Add(types);
            if (why == null)
            {
                var note = Ui.Muted(Controller.IsAdmin ? "Each change asks first and can be undone." : "Each change asks first, needs admin once and can be undone.", 11);
                note.TextAlignment = TextAlignment.Right; note.Margin = new Thickness(0, 4, 0, 0); right.Children.Add(note);
            }
            DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right);
            // ---- what it is (left)
            var left = new StackPanel();
            var tr = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
            var nm = Ui.T(s.Friendly ?? s.Name, 16, true); nm.Margin = new Thickness(0, 0, 10, 2); nm.TextWrapping = TextWrapping.NoWrap; tr.Children.Add(nm);
            if (badge.Text != null) { var pl = Ui.Pill(badge.Text, badge.Fg, badge.Bg == "PanelHi" ? "Panel" : badge.Bg); pl.ToolTip = badge.Tip; pl.Margin = new Thickness(0, 2, 0, 2); tr.Children.Add(pl); }   // the strip is PanelHi: a neutral pill on Panel
            left.Children.Add(tr);
            left.Children.Add(Ui.Muted(s.What ?? "Windows doesn't say what it does.", 12, 6));
            Func<string, string, UIElement> kv = (k, v) => { var t = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 1) }; t.Inlines.Add(new Run(k + "  ") { Foreground = Ui.R("Muted") }); t.Inlines.Add(new Run(v) { Foreground = Ui.R("Text") }); t.ToolTip = v; return t; };
            left.Children.Add(kv("Service", (s.Display ?? s.Name) + (s.Display != s.Name ? "  ·  " + s.Name : "")));
            left.Children.Add(kv("Publisher", (s.Publisher ?? (s.Signed == false ? "unknown" : "reading…")) + (s.Signed == true ? " (signed)" : s.Signed == false ? " (not signed)" : "")));
            left.Children.Add(kv("Now", s.Status + (s.Pid > 0 ? "  ·  PID " + s.Pid : "") + "  ·  startup " + s.StartType));
            if (s.Dependents.Count > 0)
            {
                var names = s.Dependents.Select(n => { var d = c.ServiceList.FirstOrDefault(x => x.Name == n); return (d == null ? n : d.Friendly ?? n) + (d != null && d.Running ? " (running)" : ""); }).ToList();
                left.Children.Add(kv("Needed by", ServiceGuard.Names(names)));
            }
            if (s.DependsOn.Count > 0)
                left.Children.Add(kv("Needs", ServiceGuard.Names(s.DependsOn.Where(n => !n.StartsWith("+")).Select(n => { var d = c.ServiceList.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)); return d == null ? n : d.Friendly ?? n; }).ToList())));
            var prog = s.ServiceDll ?? s.Program; if (prog != null) left.Children.Add(kv("Program", prog));
            if (why != null) { var w = Ui.T(why, 12, false, Ui.R(badge.Id == "anticheat" ? "Amber" : "TextSoft")); w.Margin = new Thickness(0, 6, 0, 0); w.FontWeight = FontWeights.SemiBold; left.Children.Add(w); }
            dock.Children.Add(left);
            strip.Child = dock;
        }

        // the wording of each confirm: title, text, button, danger ("1")
        public static string[] SvcConfirm(ServiceInfo s, string op, string type, bool admin)
        {
            var nm = s.Friendly ?? s.Display ?? s.Name; string title, text, ok; bool danger = false;
            switch (op)
            {
                case "start": title = "Start " + nm + "?"; text = "It starts now. Its startup type stays " + s.StartType + "."; ok = "Start"; break;
                case "stop": title = "Stop " + nm + "?"; text = "Apps that use it may stop working until it runs again. Its startup type stays " + s.StartType + "."; ok = "Stop"; danger = true; break;
                case "restart": title = "Restart " + nm + "?"; text = "It stops and starts again right away. Apps that use it may pause for a moment."; ok = "Restart"; break;
                default:
                    var to = ServiceRules.TypeLabel(type);
                    title = "Set " + nm + " to " + to + "?";
                    text = "Now " + ServiceRules.TypeLabel(s.TypeWord) + ". " + (type == "auto" ? "Automatic: it starts with Windows." : type == "delayed" ? "Automatic (delayed): it starts a little after Windows, so signing in is quicker." :
                        type == "manual" ? "Manual: it starts only when Windows or an app asks for it." : "Disabled: it can't start at all - apps or Windows features that need it stop working.") + " Nothing starts or stops right now.";
                    ok = "Set to " + to; danger = type == "disabled"; break;
            }
            text += " You can undo it under Changes." + (admin ? " Windows asks you for admin (UAC) once." : "");
            return new[] { title, text, ok, danger ? "1" : "0" };
        }
        void SvcAct(ServiceInfo s, string op, string type)
        {
            bool admin = !Controller.IsAdmin && (op == "type" || !s.CanControl);
            var w = SvcConfirm(s, op, type, admin);
            if (!Dialogs.Confirm(this, w[0], w[1], w[2], w[3] == "1")) return;
            var nm = s.Friendly ?? s.Name;
            Say((op == "start" ? "Starting " : op == "stop" ? "Stopping " : op == "restart" ? "Restarting " : "Changing ") + nm + "...");
            c.ChangeService(s.Name, op, type, e =>
            {
                if (e != null) Dialogs.Info(this, "Nothing changed", e);
                else Say(nm + (op == "start" ? " is running." : op == "stop" ? " stopped." : op == "restart" ? " restarted." : " is set to " + ServiceRules.TypeLabel(type) + ".") + " Undo it under Changes.");
                if (page == "services") BuildPage();
            });
            if (page == "services") BuildPage();
        }

        // ---- the changes made from Tasks
        FrameworkElement SvcChangesCard()
        {
            var sp = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var act = c.Desk.Active;
            var all = Ui.Btn("Put everything back", () => SvcPutBack(), false, "Every service changed from Hallow Tasks back to how it was before - one Windows prompt for all of it");
            all.Margin = new Thickness(0); all.IsEnabled = act.Count > 0 && c.ServiceBusy == null; DockPanel.SetDock(all, Dock.Right); top.Children.Add(all);
            var cap = Ui.Caps("Changes made from Hallow Tasks", 11); cap.VerticalAlignment = VerticalAlignment.Center; cap.Margin = new Thickness(0); top.Children.Add(cap);
            sp.Children.Add(top);
            List<ServiceChange> list; lock (c.Desk.Changes) list = c.Desk.Changes.OrderByDescending(x => x.Id).Take(50).ToList();
            var rows = new StackPanel();
            if (list.Count == 0) rows.Children.Add(Ui.Muted("Nothing yet. Every service you start, stop or change here shows up with an Undo.", 12));
            foreach (var x in list)
            {
                var ch = x; var g = new DockPanel { Margin = new Thickness(0, 0, 0, 2), MinHeight = 30 };
                var when = x.When; var t = Ui.Muted(when.Date == DateTime.Today ? when.ToString("HH:mm") : when.ToString("d MMM HH:mm"), 11.5); t.Width = 86; t.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(t, Dock.Left); g.Children.Add(t);
                if (c.Desk.CanUndo(x)) { var u = Ui.Ghost("Undo", () => SvcUndo(ch)); u.Margin = new Thickness(8, 0, 0, 0); u.IsEnabled = c.ServiceBusy == null; DockPanel.SetDock(u, Dock.Right); g.Children.Add(u); }
                else { var m = Ui.Muted(x.Undone ? "put back" : !x.Undoable ? "" : "undo the newer one first", 11.5); m.VerticalAlignment = VerticalAlignment.Center; m.Margin = new Thickness(8, 0, 8, 0); DockPanel.SetDock(m, Dock.Right); g.Children.Add(m); }
                var line = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                line.Inlines.Add(new Run(x.Display) { FontWeight = FontWeights.SemiBold, Foreground = Ui.R(x.Undone ? "Muted" : "Text") }); line.Inlines.Add(new Run("   " + x.Text()) { Foreground = Ui.R(x.Undone ? "Muted" : "TextSoft") });
                g.Children.Add(line);
                rows.Children.Add(g);
            }
            var sv = new ScrollViewer { Content = rows, MaxHeight = 128, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            sp.Children.Add(sv);
            var card = Ui.Card(sp, 14); card.Padding = new Thickness(16, 12, 16, 10); card.Margin = new Thickness(0, 0, 0, 12);
            return card;
        }
        void SvcUndo(ServiceChange x)
        {
            var back = (x.BackType != "-" ? ServiceRules.TypeLabel(x.BackType) : "") + (x.BackType != "-" && x.BackState != "-" ? ", " : "") + (x.BackState != "-" ? x.BackState : "");
            if (!Dialogs.Confirm(this, "Put " + x.Display + " back?", x.Text() + ". Undo puts it back to " + back + ", the way it was before." + (Controller.IsAdmin ? "" : " Windows may ask you for admin (UAC) once."), "Put back", false)) return;
            c.ChangeService(x.Name, "undo", x.Id.ToString(), e => { if (e != null) Dialogs.Info(this, "Not put back", e); else Say(x.Display + " is back to how it was."); if (page == "services") BuildPage(); });
        }
        public static string PutBackText(List<ServiceChange> active)
        {
            var names = active.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First().Display).ToList();
            return "Every service changed from Hallow Tasks goes back to how it was before: " + ServiceGuard.Names(names) + ". Windows asks you for admin (UAC) once for all of it.";
        }
        void SvcPutBack()
        {
            var act = c.Desk.Active; if (act.Count == 0) return;
            if (!Dialogs.Confirm(this, "Put everything back?", PutBackText(act), "Put everything back", false)) return;
            Say("Putting everything back...");
            c.ChangeService(null, "putback", null, e => { if (e != null) Dialogs.Info(this, "Not everything went back", e); else Say("Everything is back to how it was before Hallow Tasks changed it."); if (page == "services") BuildPage(); });
        }
    }
}

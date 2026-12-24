// Hallow Tasks 1.10 - "What was that?" beside the Performance graphs: point at a moment on any graph (the last 60 seconds, or 5 / 15 / 30
// minutes) and the panel says which apps were using it then, also ones that have closed since; a click keeps that moment. Under it,
// the biggest in the last 5 / 15 / 30 minutes. It only reads what Recent.cs kept from the samples the app took anyway.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace HallowTasks
{
    public partial class MainWindow
    {
        int perfRange;                       // minutes the graphs show; 0 = the last 60 seconds
        Moment pinned, hovered; string pinnedOn, hoveredOn, missedAt;
        StackPanel whenBox, bigBox; DateTime bigAt;
        int BigMinutes { get { return perfRange == 0 ? 5 : perfRange; } }

        FrameworkElement RangeChips()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var m in new[] { 0, 5, 15, 30 })
            {
                var mins = m; var t = new SwitchToggle { Content = m == 0 ? "60 seconds" : m + " minutes", Style = Ui.S("Chip"), Margin = new Thickness(0, 0, 4, 0), IsChecked = perfRange == m };
                t.Click += (s, e) => { perfRange = mins; hovered = null; missedAt = null; BuildPage(); };
                row.Children.Add(t);
            }
            return row;
        }

        // a graph that can be pointed at
        Graph Watched(Graph g, string id)
        {
            g.Id = id; g.Times = Ring("at"); g.Cursor = System.Windows.Input.Cursors.Cross;
            g.MouseMove += (s, e) => PointAt(g, e.GetPosition(g).X, false);
            g.MouseLeave += (s, e) => { if (g.Hover != null) { g.Hover = null; g.InvalidateVisual(); } hovered = null; missedAt = null; FillWhen(); };
            g.MouseLeftButtonUp += (s, e) => PointAt(g, e.GetPosition(g).X, true);
            return g;
        }
        public void PointAt(Graph g, double x, bool keep)
        {
            TimeSpan half; var t = g.TimeAt(x, out half);
            var near = TimeSpan.FromSeconds(Math.Max(perfRange == 0 ? 3 : 8, half.TotalSeconds));
            var m = t == null ? null : c.Recent.At(t.Value, half, near, RecentText.Of(g.Id));
            var miss = m == null ? (t == null ? "" : t.Value.ToString("HH:mm:ss")) : null;
            if (keep && m != null) { pinned = m; pinnedOn = g.Id; foreach (var o in graphs) { o.Pin = m.At; o.InvalidateVisual(); } }
            else if (hovered != null && m != null && hovered.At == m.At && hoveredOn == g.Id) return;   // the mouse is still on the same moment
            hovered = m; hoveredOn = g.Id; missedAt = miss;
            g.Hover = m == null ? (DateTime?)null : m.At; g.InvalidateVisual(); FillWhen();
        }
        void Keep(Biggest b, string graph)
        {
            pinned = c.Recent.At(b.At, TimeSpan.Zero, TimeSpan.FromSeconds(1), RecentText.Of(graph)); pinnedOn = graph;
            foreach (var g in graphs) { g.Pin = pinned == null ? (DateTime?)null : pinned.At; g.InvalidateVisual(); } FillWhen();
        }

        FrameworkElement RecentPanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.T("What was that?", 15, true, null, 4));
            whenBox = new StackPanel { MinHeight = 178 }; sp.Children.Add(whenBox);
            bigBox = new StackPanel { Margin = new Thickness(0, 10, 0, 0) }; sp.Children.Add(bigBox);
            hovered = null; missedAt = null; FillWhen(); FillBiggest();
            var card = new Border { Background = Ui.R("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 14, 8, 12), Width = 300, Margin = new Thickness(0, 18, 24, 24), VerticalAlignment = VerticalAlignment.Top };
            sp.Margin = new Thickness(0, 0, 8, 0); card.Child = Scroll(sp);
            return card;
        }
        HashSet<string> RunningKeys() { return new HashSet<string>(c.Groups.Select(g => g.Key)); }
        static string GraphWord(string id) { return id == "cpu" ? "CPU" : id == "gpu" ? "GPU" : id == "ram" ? "Memory" : id == "vram" ? "GPU memory" : id == "disk" ? "Disk" : "Network"; }
        // name (and "game", "closed since"...) on the left, the number on the right
        static FrameworkElement AppLine(RecentApp a, string value, string note)
        {
            var row = new DockPanel();
            var v = Ui.Num(value, 12, Ui.R("Text")); v.Margin = new Thickness(8, 0, 0, 0); v.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(v, Dock.Right); row.Children.Add(v);
            var t = new TextBlock { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.R("Text") };
            t.Inlines.Add(new Run(a.Title)); if (note != null) t.Inlines.Add(new Run("  " + note) { Foreground = Ui.R("Muted"), FontSize = 11 });
            t.ToolTip = a.Title + (note == null ? "" : " (" + note + ")"); row.Children.Add(t);
            return row;
        }
        void FillWhen()
        {
            if (whenBox == null) return; whenBox.Children.Clear();
            var m = hovered ?? (missedAt == null ? pinned : null); var on = hovered != null ? hoveredOn : pinnedOn;
            if (m == null)
            {
                if (!string.IsNullOrEmpty(missedAt)) { whenBox.Children.Add(Ui.T("Nothing was recorded at " + missedAt + ".", 12.5, false, Ui.R("TextSoft"), 4)); whenBox.Children.Add(Ui.Muted("Hallow Tasks wasn't running, the PC slept, or it was too long ago.", 11.5)); return; }
                whenBox.Children.Add(Ui.T("Point at a graph to see which apps were using it at that moment. Click to keep the moment here.", 12.5, false, Ui.R("TextSoft"), 6));
                whenBox.Children.Add(Ui.Muted("It remembers the last 30 minutes, also apps that have closed since" + (c.S.HistoryInTray ? "" : " - but only while this window is open, because History in the tray is off in Settings") + ". Nothing is written to disk.", 11.5));
                return;
            }
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            if (m == pinned) { var x = Ui.Ghost("Clear", () => { pinned = null; foreach (var g in graphs) { g.Pin = null; g.InvalidateVisual(); } FillWhen(); }, "Let go of this moment"); x.Padding = new Thickness(8, 1, 8, 1); x.Margin = new Thickness(0); x.FontSize = 11.5; DockPanel.SetDock(x, Dock.Right); head.Children.Add(x); }
            var h = Ui.T(GraphWord(on) + " at " + m.At.ToString("HH:mm:ss"), 13, true); h.VerticalAlignment = VerticalAlignment.Center; h.ToolTip = RecentText.Ago(DateTime.Now - m.At); head.Children.Add(h);
            whenBox.Children.Add(head);
            whenBox.Children.Add(Ui.Muted(RecentText.Total(m, on), 11.5, 6));
            var by = RecentText.Of(on); var top = RecentStore.Top(m, by, RecentStore.TopPer); var run = RunningKeys();
            foreach (var a in top) { var l = AppLine(a, by == By.None ? Fmt.Pct(a.Cpu) + " CPU" : RecentApp.Text(by, a.Value(by)), RecentText.Note(a, run)); l.Height = 23; whenBox.Children.Add(l); }
            if (top.Count == 0) whenBox.Children.Add(Ui.T("No app was using much of it.", 12.5, false, Ui.R("TextSoft")));
        }
        void FillBiggest()
        {
            if (bigBox == null) return; bigAt = DateTime.Now; bigBox.Children.Clear();
            // memory that keeps growing (Growth.cs): said here too, with the way to its row
            foreach (var x in c.Growth.All().Take(2))
            {
                var gr = x; var b = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                b.Children.Add(Ui.T(gr.Title, 12.5, true, Ui.R("Amber"))); b.Children.Add(Ui.Muted(gr.Text(false) + ".", 11.5, 4));
                var go = Ui.Ghost("Show it in Processes", () => { var g = c.Groups.FirstOrDefault(q => q.Members.Any(p => p.Pid == gr.Pid && p.CreateTime == gr.Created)); if (g != null) { selKey = g.Key; selChild = null; searchText = ""; filter = "All"; } Show("processes"); });
                go.Padding = new Thickness(8, 2, 8, 2); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(-8, 0, 0, 0); b.Children.Add(go); bigBox.Children.Add(b);
            }
            bigBox.Children.Add(Ui.T("Biggest in the last " + BigMinutes + " minutes", 13, true, null, 2));
            var from = DateTime.Now.AddMinutes(-BigMinutes); var run = RunningKeys(); bool any = false;
            foreach (var id in new[] { "cpu", "gpu", "ram", "disk" })
            {
                var graph = id; var by = RecentText.Of(id); var l = c.Recent.Top(from, by, 3); if (l.Count == 0) continue; any = true;
                var cap = Ui.Caps(GraphWord(id)); cap.Margin = new Thickness(0, 8, 0, 1); bigBox.Children.Add(cap);
                foreach (var x in l)
                {
                    var big = x; var note = RecentText.Note(x.App, run); var line = AppLine(x.App, RecentApp.Text(by, x.Value), note);
                    var b = new Button { Style = Ui.S("Head"), Content = line, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(-6, -3, -6, -3), ToolTip = "Its highest, at " + x.At.ToString("HH:mm:ss") + " (" + RecentText.Ago(DateTime.Now - x.At) + "). Click to see everything at that moment." };
                    AutomationProperties.SetName(b, x.App.Title + (note == null ? "" : ", " + note) + ", " + RecentApp.Text(by, x.Value) + " " + GraphWord(id) + " at " + x.At.ToString("HH:mm:ss"));
                    b.Click += (s, e) => Keep(big, graph); bigBox.Children.Add(b);
                }
            }
            if (!any) bigBox.Children.Add(Ui.Muted("Nothing recorded yet.", 12));
            var old = c.Recent.Oldest;
            if (any && old != null && (DateTime.Now - old.Value).TotalMinutes < BigMinutes - 1) bigBox.Children.Add(Ui.Muted("Recording since " + old.Value.ToString("HH:mm") + ".", 11));
        }
        // with each new sample: the long graphs move on; the list every 5 s, and never while the mouse is on it
        void RefreshRecent()
        {
            var to = DateTime.Now; var from = to.AddMinutes(-perfRange);
            foreach (var g in graphs)
            {
                if (perfRange == 0) { g.From = g.To = DateTime.MinValue; }
                else { g.From = from; g.To = to; foreach (var l in g.Lines) l.Range = c.Recent.Series(l.Key, from, to, Graph.Buckets); }
                g.Pin = pinned == null ? (DateTime?)null : pinned.At;
            }
            if (bigBox != null && ((to - bigAt).TotalSeconds >= 5 && !bigBox.IsMouseOver || Snap.On)) FillBiggest();
        }
        // --snap: the graphs' range, and a moment pointed at (seconds ago) and kept
        public void SnapPerf(int minutes, string graph, double secondsAgo)
        {
            perfRange = minutes; pinned = null; pinnedOn = graph;
            if (graph != null) pinned = c.Recent.At(DateTime.Now.AddSeconds(-secondsAgo), TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(8), RecentText.Of(graph));
        }
    }
}

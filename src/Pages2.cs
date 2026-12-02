// Hallow Tasks 1.1 pages: History ("what spiked my PC"), Services (Pages4.cs since 1.8), and the new Settings cards (Look, History and alerts, Precise
// network, Microsoft services).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowTasks
{
    public partial class MainWindow
    {
        // ================= History
        string histRange = "hour"; Timeline timeline; TextBlock histInfo; DateTime histBuilt;
        FrameworkElement HistoryPage()
        {
            var sp = PageBody("History - what spiked my PC", "Which apps took a lot of CPU, GPU or disk, and when. While a game ran: the stutter moments, and what else was busy right then. Kept in memory for an hour" + (c.S.HistoryLog ? "; the 24-hour log is on." : "; Settings can keep a 24-hour log on disk."));
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var chipsRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var r in new[] { new[] { "10m", "Last 10 minutes" }, new[] { "hour", "Last hour" }, new[] { "day", "Last 24 hours" } })
            {
                var id = r[0]; var t = new ToggleButton { Content = r[1], Style = Ui.S("Chip"), Margin = new Thickness(0, 0, 6, 0), IsChecked = histRange == id };
                if (id == "day" && c.HistLog == null) { t.IsEnabled = false; t.ToolTip = "Turn on \"Keep a 24-hour log\" in Settings"; ToolTipService.SetShowOnDisabled(t, true); }
                t.Click += (s, e) => { histRange = id; BuildPage(); };
                chipsRow.Children.Add(t);
            }
            var rb = Ui.Ghost("Refresh", () => BuildPage()); rb.Margin = new Thickness(8, 0, 0, 0); chipsRow.Children.Add(rb);
            DockPanel.SetDock(chipsRow, Dock.Left); bar.Children.Add(chipsRow);
            histInfo = Ui.Muted("", 11.5); histInfo.HorizontalAlignment = HorizontalAlignment.Right; histInfo.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(histInfo);
            sp.Children.Add(bar);

            DateTime to = Snap.On ? DateTime.Now : DateTime.Now, from = histRange == "10m" ? to.AddMinutes(-10) : histRange == "day" ? to.AddHours(-24) : to.AddHours(-1);
            List<HistPoint> pts; List<Stutter> sts; List<Spike> spikes;
            Gather(from, out pts, out sts, out spikes);
            histBuilt = DateTime.Now;

            // the timeline
            var tbox = new StackPanel();
            var th = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var legend = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var l in new[] { new[] { "PC CPU", "GraphCpu" }, new[] { "PC GPU", "Graph3D" }, new[] { "Game running", "GameBand" }, new[] { "Spike", "SpikeMark" }, new[] { "Stutter", "StutterMark" } })
            { var sw = new Border { Width = 10, Height = l[1] == "GameBand" ? 10 : 3, CornerRadius = new CornerRadius(l[1] == "GameBand" ? 3 : 1.5), Background = Ui.R(l[1]), BorderBrush = l[1] == "GameBand" ? Ui.R("Green") : null, BorderThickness = new Thickness(l[1] == "GameBand" ? 1 : 0), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center }; var t = Ui.Muted(l[0], 11); t.Margin = new Thickness(0, 0, 14, 0); legend.Children.Add(Ui.Row(sw, t)); }
            DockPanel.SetDock(legend, Dock.Right); th.Children.Add(legend); var tt = Ui.T("Timeline", 15, true); tt.VerticalAlignment = VerticalAlignment.Center; th.Children.Add(tt);
            tbox.Children.Add(th);
            timeline = new Timeline { Height = 170, From = from, To = to, Points = pts, Stutters = sts, Spikes = spikes };
            tbox.Children.Add(timeline);
            var tc = Ui.Card(tbox, 18); tc.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(tc);
            if (pts.Count == 0)
                tbox.Children.Add(Ui.Muted(c.S.HistoryInTray ? "Nothing recorded yet - History keeps a point every 5 s in the tray and every second while this window is open." : "Nothing recorded yet. History only records while this window is open - Settings can keep it running in the tray (a sample every 5 s).", 12));

            // what spiked, and the stutters
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var left = new StackPanel();
            left.Children.Add(Ui.T("What spiked", 15, true, null, 2));
            left.Children.Add(Ui.Muted("Apps that took 15%+ CPU, 20%+ GPU or 20+ MB/s of disk - biggest first. Your game isn't listed (it's meant to be busy).", 11.5, 8));
            if (spikes.Count == 0) left.Children.Add(Ui.T("Nothing spiked in this time.", 12.5, false, Ui.R("TextSoft")));
            foreach (var s in spikes.Take(14))
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var when = Ui.Num(s.From.ToString(histRange == "day" ? "ddd HH:mm" : "HH:mm:ss") + (s.To > s.From ? "\u2013" + s.To.ToString(histRange == "day" ? "HH:mm" : "HH:mm:ss") : ""), 11.5, Ui.R("Muted"));
                when.Width = histRange == "day" ? 140 : 132; when.VerticalAlignment = VerticalAlignment.Top; when.Margin = new Thickness(0, 2, 8, 0); DockPanel.SetDock(when, Dock.Left); row.Children.Add(when);
                var tags = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                if (s.InGame) tags.Children.Add(Ui.Pill("While you played", "Green", "GreenBg"));
                if (s.Kind == 2) { var pl = Ui.Pill("Anti-cheat", "Amber", "AmberBg"); pl.Margin = new Thickness(6, 0, 0, 0); tags.Children.Add(pl); }
                else if (s.Kind == 3) { var pl = Ui.Pill("Windows", "Lilac", "LilacBg"); pl.Margin = new Thickness(6, 0, 0, 0); tags.Children.Add(pl); }
                DockPanel.SetDock(tags, Dock.Right); row.Children.Add(tags);
                var txt = new StackPanel(); var nm = Ui.T(s.Title, 12.5, true); nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.TextWrapping = TextWrapping.NoWrap; txt.Children.Add(nm);
                var nums = Ui.Num("peak " + s.What + (s.Ram > 0 ? " \u00B7 " + Fmt.Bytes(s.Ram) + " RAM" : "") + " \u00B7 " + Dur(s.To - s.From), 11.5, Ui.R("Muted")); nums.TextWrapping = TextWrapping.Wrap; txt.Children.Add(nums);
                row.Children.Add(txt);
                left.Children.Add(row);
            }
            var lc = Ui.Card(left, 18); grid.Children.Add(lc);
            var right = new StackPanel();
            right.Children.Add(Ui.T("Stutter moments", 15, true, null, 2));
            right.Children.Add(Ui.Muted(sts.Any(x => x.Source == "overlay") ? "From Hallow Overlay's live numbers (a sudden drop of the 1% low), with what else was busy right then." : "While a game runs: from Hallow Overlay's live numbers when Overlay runs, otherwise the moments the CPU was nearly full or another app suddenly jumped.", 11.5, 8));
            if (sts.Count == 0) right.Children.Add(Ui.T(pts.Any(p => p.Game != null) ? "No stutter moments while you played in this time." : "No game ran in this time.", 12.5, false, Ui.R("TextSoft")));
            foreach (var s in sts.OrderByDescending(x => x.At).Take(12))
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var when = Ui.Num(s.At.ToString(histRange == "day" ? "ddd HH:mm" : "HH:mm:ss"), 11.5, Ui.R("Red")); when.Width = 84; when.VerticalAlignment = VerticalAlignment.Top; when.Margin = new Thickness(0, 2, 8, 0); DockPanel.SetDock(when, Dock.Left); row.Children.Add(when);
                var src = Ui.Pill(s.Source == "overlay" ? "Overlay" : s.Source == "log" ? "Log" : "CPU/GPU peak", "Lilac", "LilacBg"); src.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(src, Dock.Right); row.Children.Add(src);
                var txt = new StackPanel(); txt.Children.Add(Ui.T(s.What, 12.5, true));
                if (!string.IsNullOrEmpty(s.Cause)) { var cz = Ui.Muted("Busy then: " + s.Cause, 11.5); txt.Children.Add(cz); }
                row.Children.Add(txt);
                right.Children.Add(row);
            }
            List<string[]> notes; lock (c.Notes) notes = c.Notes.ToList();
            if (notes.Count > 0)
            {
                var nh = Ui.Caps("Alerts this session", 11); nh.Margin = new Thickness(0, 10, 0, 4); right.Children.Add(nh);
                foreach (var n in notes.AsEnumerable().Reverse().Take(6)) right.Children.Add(Ui.Muted(n[0] + "  " + n[1] + " - " + n[2], 11.5, 3));
            }
            var rc = Ui.Card(right, 18); Grid.SetColumn(rc, 2); grid.Children.Add(rc);
            sp.Children.Add(grid);
            UpdateHistInfo(pts);
            return Scroll(sp);
        }
        static string Dur(TimeSpan t) { return t.TotalSeconds < 5 ? "a moment" : t.TotalMinutes < 1 ? (int)t.TotalSeconds + " s" : t.TotalHours < 1 ? (int)t.TotalMinutes + " min" : t.TotalHours.ToString("0.0") + " h"; }
        void Gather(DateTime from, out List<HistPoint> pts, out List<Stutter> sts, out List<Spike> spikes)
        {
            if (histRange == "day" && c.HistLog != null)
            {
                pts = c.HistLog.Read(from);
                var mem = c.Hist.Points(from); var lastLogged = pts.Count == 0 ? DateTime.MinValue : pts.Max(p => p.At).AddMinutes(1);
                sts = pts.Where(p => p.Stutters > 0).Select(p => new Stutter { At = p.At, Source = "log", What = p.Stutters + " stutter moment" + (p.Stutters == 1 ? "" : "s") + (p.Game != null ? " in " + p.Game : "") }).ToList();
                sts.AddRange(c.Hist.Stutters(lastLogged));
                spikes = HistoryStore.FindSpikes(pts, 60, 130).Concat(HistoryStore.FindSpikes(mem.Where(p => p.At >= lastLogged).ToList())).OrderByDescending(s => s.Score).ToList();
                pts.AddRange(mem.Where(p => p.At >= lastLogged));
                return;
            }
            pts = c.Hist.Points(from); sts = c.Hist.Stutters(from); spikes = HistoryStore.FindSpikes(pts);
        }
        void UpdateHistInfo(List<HistPoint> pts)
        {
            if (histInfo == null) return;
            histInfo.Text = pts.Count + " points · " + (c.Active || Snap.On ? "1/s now" : "") + (c.S.HistoryInTray ? (c.Active || Snap.On ? ", " : "") + "5 s in the tray" : "") + (c.HistLog != null ? " · log " + Fmt.Bytes(c.HistLog.Size) : "");
        }
        // a new sample: the timeline moves on (the lists only on Refresh, so they don't jump while you read them)
        void RefreshHistory()
        {
            if (timeline == null || histRange == "day") return;
            var to = DateTime.Now; var from = histRange == "10m" ? to.AddMinutes(-10) : to.AddHours(-1);
            timeline.From = from; timeline.To = to; timeline.Points = c.Hist.Points(from); timeline.Stutters = c.Hist.Stutters(from); timeline.InvalidateVisual();
            UpdateHistInfo(timeline.Points);
        }

        // ================= Services: Pages4.cs (1.8)

        // ================= Settings cards (1.1)
        FrameworkElement LookCard()
        {
            var b = new StackPanel();
            b.Children.Add(Ui.Caps("Look", 11));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
            var chips = new List<ToggleButton>();
            foreach (var o in new[] { new[] { "hallow", "Follow Hallow" }, new[] { "light", "Light" }, new[] { "dark", "Dark" } })
            {
                var id = o[0]; var t = new ToggleButton { Content = o[1], Style = Ui.S("Chip"), Margin = new Thickness(0, 0, 6, 0), IsChecked = (c.S.Look ?? "hallow") == id };
                t.Click += (s, e) => { c.SetLook(id); BuildPage(); };
                row.Children.Add(t);
            }
            b.Children.Add(row);
            var mode = Look.ReadMode();
            b.Children.Add(Ui.Muted("Follow Hallow uses Hallow Toolkit's Light / Dark / Same as Windows (now: " + (mode == "system" ? "same as Windows" : mode) + "). Light or Dark here is for Hallow Tasks only. It changes at once - no restart.", 11.5, 0));
            var card = Ui.Card(b); card.Margin = new Thickness(0, 12, 0, 0); return card;
        }
        FrameworkElement HistoryCard()
        {
            var b = new StackPanel();
            b.Children.Add(Ui.Caps("History and alerts", 11));
            b.Children.Add(Ui.Switch("Keep History while Hallow Tasks is in the tray (a sample every 5 s - well under 1% CPU)", c.S.HistoryInTray, on => { c.S.HistoryInTray = on; c.S.Save(); }));
            b.Children.Add(Ui.Switch("Keep a 24-hour log on disk (one line a minute in the data folder, at most about 1 MB)", c.S.HistoryLog, on => c.SetHistoryLog(on)));
            b.Children.Add(Ui.Switch("Quiet alerts while you play: a note through Hallow Hub when a background app is busy (never a pop-up over the game)", c.S.Alerts, on => { c.S.Alerts = on; c.S.Save(); }));
            var row = new WrapPanel { Margin = new Thickness(52, 2, 0, 4) };
            // 1.4: "25%" - the % right after the number, no space
            Func<string, int, string, TextBox> num = (label, v, unit) =>
            {
                var l = Ui.Muted(label, 12); l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new Thickness(0, 0, 6, 0); row.Children.Add(l);
                var f = Ui.Field(v.ToString(), 56); f.Margin = new Thickness(0); f.Padding = new Thickness(8, 0, 8, 0); f.TextAlignment = TextAlignment.Center; row.Children.Add(f);
                var u = Ui.Muted(unit, 12); u.VerticalAlignment = VerticalAlignment.Center; u.Margin = new Thickness(unit == "%" ? 1 : 6, 0, 14, 0); row.Children.Add(u); return f;
            };
            var cpu = num("CPU over", c.S.AlertCpu, "%"); var gpu = num("or GPU over", c.S.AlertGpu, "%"); var secs = num("for more than", c.S.AlertSeconds, "seconds");
            row.Children.Add(Ui.Btn("Save", () =>
            {
                int a, g, s; if (!int.TryParse(cpu.Text, out a) || !int.TryParse(gpu.Text, out g) || !int.TryParse(secs.Text, out s)) { Say("Numbers only, please."); return; }
                c.S.AlertCpu = Math.Max(5, Math.Min(100, a)); c.S.AlertGpu = Math.Max(5, Math.Min(100, g)); c.S.AlertSeconds = Math.Max(5, Math.Min(600, s)); c.S.Save();
                Say("Alerts: over " + c.S.AlertCpu + "% CPU or " + c.S.AlertGpu + "% GPU for more than " + c.S.AlertSeconds + " s while you play."); BuildPage();
            }));
            b.Children.Add(row);
            b.Children.Add(Ui.Muted("Alerts need Hallow Hub running (they show from its icon); without it they only appear in History. At most one per app every 10 minutes.", 11.5, 0));
            var card = Ui.Card(b); card.Margin = new Thickness(0, 12, 0, 0); return card;
        }
        FrameworkElement NetworkCard()
        {
            var b = new StackPanel();
            b.Children.Add(Ui.Caps("Network and services", 11));
            var sw = Ui.Switch("Precise network (needs admin) - bytes per second per app in the Network column" + (c.Net.Starting ? " (starting...)" : ""), c.Net.On, null);
            sw.Click += (s, e) =>
            {
                bool on = sw.IsChecked == true;
                if (on && !Dialogs.Confirm(this, "Turn on precise network?", "Windows will ask you for admin (UAC). Then a small helper (Hallow Tasks itself) runs a Windows network trace that reads only which app sent or received how many bytes - never addresses or contents - and passes the numbers to this window. It stops when you switch it off or close Hallow Tasks, and never starts by itself.", "Ask Windows", false)) { sw.IsChecked = false; return; }
                Say(on ? "Waiting for the Windows prompt..." : "Precise network is off.");
                c.SetPreciseNetwork(on, err => { if (err != null) { Dialogs.Info(this, "Hallow Tasks", err); } else if (on) Say("Precise network is on until Hallow Tasks closes."); if (page == "settings") BuildPage(); });
            };
            b.Children.Add(sw);
            b.Children.Add(Ui.Muted("Without it, the Network column counts each app's open connections (no admin needed). It's off again the next time Hallow Tasks starts.", 11.5, 4));
            b.Children.Add(Ui.Switch("Let me change all of Microsoft's own services (off: only the ones marked \"Safe to set to Manual\"; Windows' core and security services and anti-cheat are never changed)", c.S.ControlMicrosoftServices, on => { c.S.ControlMicrosoftServices = on; c.S.Save(); }));
            var card = Ui.Card(b); card.Margin = new Thickness(0, 12, 0, 0); return card;
        }
    }
}

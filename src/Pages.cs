// Hallow Tasks - the other pages: What's slowing my game, Performance (live graphs), Startup apps and Settings. (Game boost: Pages3.cs)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowTasks
{
    public partial class MainWindow
    {
        static ScrollViewer Scroll(UIElement child) { return new ScrollViewer { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; }
        static StackPanel PageBody(string title, string sub)
        {
            var sp = new StackPanel { Margin = new Thickness(24, 18, 24, 24) };
            sp.Children.Add(Ui.T(title, 22, true, null, 4));
            if (sub != null) { var st = Ui.Muted(sub, 12.5, 16); st.MaxWidth = 980; st.HorizontalAlignment = HorizontalAlignment.Left; sp.Children.Add(st); } else sp.Children.Add(new Border { Height = 10 });
            return sp;
        }

        // ================= What's slowing my game
        FrameworkElement GamePage()
        {
            var sp = PageBody("What's slowing my game", "While a game runs, the other apps ranked by the CPU, GPU and disk they took over the last 10 seconds. Lower one for as long as the game runs, or end it.");
            if (c.Game == null)
            {
                var box = new StackPanel();
                box.Children.Add(Ui.Caps("No game running"));
                box.Children.Add(Ui.T("Start a game and come back - this page ranks what else is using your PC while you play.", 13, false, Ui.R("Text"), 8));
                var games = Known.Games.Concat(c.S.ExtraGames).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                box.Children.Add(Ui.Muted("Games it knows: " + string.Join(", ", games.Select(g => g.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? g : g + ".exe")) + ", and whatever Hallow Hub says you're playing. Add more in Settings.", 12, 8));
                box.Children.Add(Ui.Muted("It never touches the game itself or anti-cheat (SGuard, EasyAntiCheat, BattlEye, Vanguard and others) - those are marked \"Anti-cheat — leave alone\".", 12));
                sp.Children.Add(Ui.Card(box, 18));
                AddLowered(sp);
                return Scroll(sp);
            }
            // the game
            var head = new DockPanel();
            var gi = new StackPanel { Orientation = Orientation.Horizontal };
            gi.Children.Add(Ui.Tile(c.GameTitle, Ui.ProgramIcon(c.Game.Path), 28));
            var gt = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            gt.Children.Add(Ui.T(c.GameTitle, 16, true));
            var mins = c.GameSince == null ? 0 : (int)(DateTime.Now - c.GameSince.Value).TotalMinutes;
            gt.Children.Add(Ui.Muted(c.Game.Name + "  ·  " + (mins < 1 ? "just started" : "running for " + mins + " min") + "  ·  never touched", 11.5));
            gi.Children.Add(gt); head.Children.Add(gi);
            var gg = c.Groups.FirstOrDefault(g => g.Members.Any(m => m.Key == c.Game.Key));
            var nums = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Action<string, string> stat = (k, v) => { var s = new StackPanel { Margin = new Thickness(18, 0, 0, 0) }; s.Children.Add(Ui.Num(v, 16, Ui.R("Green"))); s.Children.Add(Ui.Muted(k, 10.5)); nums.Children.Add(s); };
            stat("GAME CPU", Fmt.Pct(gg != null ? gg.Cpu : c.Game.Cpu)); stat("GAME GPU", Fmt.Pct(gg != null ? gg.Gpu : c.Game.Gpu)); stat("GAME RAM", Fmt.Bytes(gg != null ? gg.Ram : c.Game.Ram));
            if (c.Last != null) { stat("PC CPU", Fmt.Pct(c.Last.Sys.Cpu)); stat("PC GPU", c.Last.Sys.GpuKnown ? Fmt.Pct(c.Last.Sys.Gpu3D) : "-"); }
            DockPanel.SetDock(nums, Dock.Right); head.Children.Insert(0, nums);
            var hc = Ui.Card(head, 16); hc.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(hc);

            var rows = c.Watch.Rank(c.Groups, c.Game, 12);
            var table = new StackPanel();
            var hdr = GameGrid();
            Action<int, string, HorizontalAlignment> h = (col, t, al) => { var tb = Ui.Muted(t, 11); tb.HorizontalAlignment = al; tb.Margin = new Thickness(6, 0, 6, 0); Grid.SetColumn(tb, col); hdr.Children.Add(tb); };
            h(0, "#", HorizontalAlignment.Left); h(1, "App", HorizontalAlignment.Left); h(2, "CPU", HorizontalAlignment.Right); h(3, "GPU", HorizontalAlignment.Right); h(4, "Disk", HorizontalAlignment.Right); h(5, "How much", HorizontalAlignment.Left); h(6, "", HorizontalAlignment.Left);
            hdr.Margin = new Thickness(0, 0, 0, 6); table.Children.Add(hdr);
            double top = rows.Count == 0 ? 1 : Math.Max(1, rows.Max(r => r.Score));
            int i = 0;
            foreach (var r in rows)
            {
                i++; var row = GameGrid(); row.Margin = new Thickness(0, 0, 0, 0); row.MinHeight = 36;
                var bg = Ui.ListRow(row);
                var n = Ui.Num(i.ToString(), 12, Ui.R("Muted")); n.VerticalAlignment = VerticalAlignment.Center; n.Margin = new Thickness(6, 0, 0, 0); row.Children.Add(n);
                var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(Ui.Tile(r.Group.Title, Ui.ProgramIcon(r.Group.Path), 16));
                var nt = Ui.T(r.Group.Title, 12.5, true); nt.Margin = new Thickness(8, 0, 0, 0); nt.TextWrapping = TextWrapping.NoWrap; nt.TextTrimming = TextTrimming.CharacterEllipsis; nt.MaxWidth = 210; name.Children.Add(nt);
                if (r.Group.Members.Count > 1) { var cnt = Ui.Muted("(" + r.Group.Members.Count + ")", 11); cnt.Margin = new Thickness(5, 0, 0, 0); cnt.FontFamily = Ui.Mono; name.Children.Add(cnt); }
                Grid.SetColumn(name, 1); row.Children.Add(name);
                Action<int, string, double> num = (col, t, pct) => { var tb = Ui.Num(t, 12, Ui.R(pct >= 15 ? "Amber" : "Text")); tb.HorizontalAlignment = HorizontalAlignment.Right; tb.VerticalAlignment = VerticalAlignment.Center; tb.Margin = new Thickness(0, 0, 8, 0); Grid.SetColumn(tb, col); row.Children.Add(tb); };
                num(2, Fmt.Pct(r.Cpu), r.Cpu); num(3, Fmt.Pct(r.Gpu), r.Gpu); num(4, Fmt.Rate(r.Disk), r.Disk / 1048576 * 5);
                var barBack = new Border { Height = 4, Background = Ui.R("LineDim"), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
                var barFill = new Border { Height = 4, Background = Ui.R(r.Tag == Known.AntiCheatTag ? "Amber" : "AccentBrush"), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(2, 100 * r.Score / top) };
                var barGrid = new Grid(); barGrid.Children.Add(barBack); barFill.Margin = new Thickness(6, 0, 0, 0); barGrid.Children.Add(barFill); Grid.SetColumn(barGrid, 5); row.Children.Add(barGrid);
                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
                var lowered = c.Keeper.Lowered.Where(e => r.Group.Members.Any(m => m.Pid == e.Pid && m.CreateTime == e.Created)).ToList();
                if (r.Tag != null) acts.Children.Add(Ui.Pill(r.Tag, r.Tag == Known.AntiCheatTag ? "Amber" : "Lilac", r.Tag == Known.AntiCheatTag ? "AmberBg" : "LilacBg"));
                else
                {
                    var g = r.Group;
                    bool eco = c.EcoOn(g);
                    if (eco)
                    {
                        var pl = Ui.Pill("Efficiency", "Green", "GreenBg"); pl.ToolTip = EcoKeeper.What; pl.Margin = new Thickness(0, 0, 6, 0); acts.Children.Add(pl);
                        var off = Ui.Ghost("Efficiency off", () => { var e = c.SetEfficiency(g, false); if (e != null) Dialogs.Info(this, "Hallow Tasks", e); else Say("Efficiency mode is off for " + g.Title + "."); gameAt = null; Refresh(); }, "Back to normal (its priority too).");
                        off.Padding = new Thickness(8, 3, 8, 3); off.Margin = new Thickness(0, 0, 6, 0); acts.Children.Add(off);
                    }
                    else if (lowered.Count == 0)
                    {
                        var eb = Ui.Ghost("Efficiency", () => { var e = c.SetEfficiency(g, true); if (e != null) Dialogs.Info(this, "Hallow Tasks", e); else Say(g.Title + " is in Efficiency mode - what Windows 11's own Efficiency mode does (EcoQoS + Idle priority)."); gameAt = null; Refresh(); }, EcoKeeper.What);
                        eb.Padding = new Thickness(8, 3, 8, 3); eb.Margin = new Thickness(0, 0, 6, 0); acts.Children.Add(eb);
                    }
                    if (lowered.Count > 0) { var pl = Ui.Pill("Lowered", "Lilac", "LilacBg"); pl.ToolTip = PriorityKeeper.Word(lowered[0].Now) + " until the game closes"; pl.Margin = new Thickness(0, 0, 6, 0); acts.Children.Add(pl); }
                    foreach (var pr in new[] { Prio.BelowNormal, Prio.Idle })
                    {
                        var to = pr; if (lowered.Count > 0 || eco) continue;
                        var b = Ui.Ghost(PriorityKeeper.Word(pr), () => { var e = c.LowerGroup(g, to); if (e != null) Dialogs.Info(this, "Hallow Tasks", e); else Say(g.Title + " is at " + PriorityKeeper.Word(to) + " priority until the game closes."); gameAt = null; Refresh(); },
                            to == Prio.Idle ? "Only runs when nothing else wants the CPU - put back when the game closes." : "Gets the CPU after your game - put back when the game closes.");
                        b.Padding = new Thickness(8, 3, 8, 3); b.Margin = new Thickness(0, 0, 6, 0); acts.Children.Add(b);
                    }
                    if (lowered.Count > 0) { var rb = Ui.Ghost("Restore", () => { c.RestoreGroup(lowered[0].Name); foreach (var e in lowered) c.Keeper.Restore(e.Pid); Say(g.Title + " is back to its normal priority."); gameAt = null; Refresh(); }); rb.Padding = new Thickness(8, 3, 8, 3); rb.Margin = new Thickness(0, 0, 6, 0); acts.Children.Add(rb); }
                    var end = Ui.Danger("End task", () =>
                    {
                        if (!Dialogs.Confirm(this, "End " + g.Title + "?", (g.Members.Count > 1 ? g.Title + " has " + g.Members.Count + " processes - all of them end. " : "") + "Anything unsaved in it is lost. Your game isn't touched.", "End task", true)) return;
                        var e = c.EndGroup(g); if (e != null) Dialogs.Info(this, "Hallow Tasks", e); else Say("Ended " + g.Title + ".");
                        gameAt = null; Refresh();
                    });
                    end.Padding = new Thickness(8, 3, 8, 3); end.Margin = new Thickness(0); acts.Children.Add(end);
                }
                Grid.SetColumn(acts, 6); row.Children.Add(acts);
                table.Children.Add(bg);
            }
            if (rows.Count == 0) table.Children.Add(Ui.Muted("Nothing else is using much right now - collecting a few seconds of numbers...", 12.5));
            sp.Children.Add(Ui.Card(table, 12));
            AddLowered(sp);
            return Scroll(sp);
        }
        static Grid GameGrid()
        {
            var g = new Grid();
            foreach (var w in new[] { 26.0, -1, 58, 58, 80, 116, 350 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            return g;
        }
        void AddLowered(StackPanel sp)
        {
            var l = c.Keeper.Lowered;
            var box = new StackPanel();
            box.Children.Add(Ui.Caps("Lowered while you play", 11));
            if (l.Count == 0) box.Children.Add(Ui.Muted("Nothing is lowered. Apps you lower here go back to their own priority when the game closes, when you click Restore, or when you quit Hallow Tasks.", 12));
            else
            {
                foreach (var e in l.ToList())
                {
                    var ee = e; var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    var rb = Ui.Btn("Restore", () => { c.Keeper.Restore(ee.Pid); gameAt = null; Refresh(); }); rb.Padding = new Thickness(8, 3, 8, 3); rb.Margin = new Thickness(0); DockPanel.SetDock(rb, Dock.Right); row.Children.Add(rb);
                    var t = Ui.Num(ee.Name + "  PID " + ee.Pid + "   " + PriorityKeeper.Word(ee.Was) + " → " + PriorityKeeper.Word(ee.Now), 12, Ui.R("Text")); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t);
                    box.Children.Add(row);
                }
                box.Children.Add(Ui.Muted("They go back by themselves when the game closes or when you quit Hallow Tasks.", 11.5));
            }
            if (c.Eco.On.Count > 0)
            {
                var eh = Ui.Caps("In Efficiency mode", 11); eh.Margin = new Thickness(0, 12, 0, 0); box.Children.Add(eh);
                foreach (var e in c.Eco.On.ToList())
                {
                    var ee = e; var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    var ob = Ui.Btn("Efficiency off", () => { var pi = c.Last == null ? null : c.Last.Procs.FirstOrDefault(q => q.Pid == ee.Pid && q.CreateTime == ee.Created); var err = pi == null ? null : c.SetEfficiency(pi, false); if (pi == null) c.Eco.On.Remove(ee); if (err != null) Dialogs.Info(this, "Hallow Tasks", err); gameAt = null; Refresh(); });
                    ob.Padding = new Thickness(8, 3, 8, 3); ob.Margin = new Thickness(0); DockPanel.SetDock(ob, Dock.Right); row.Children.Add(ob);
                    var t = Ui.Num(ee.Name + "  PID " + ee.Pid + "   EcoQoS + Idle (was " + PriorityKeeper.Word(ee.Was) + ")", 12, Ui.R("Text")); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t);
                    box.Children.Add(row);
                }
                box.Children.Add(Ui.Muted("Like Windows' own Efficiency mode, it stays until you turn it off or the app closes.", 11.5));
            }
            var card = Ui.Card(box, 14); card.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(card);
        }

        // ================= Performance
        object perfView; readonly List<Graph> graphs = new List<Graph>(); readonly Dictionary<string, TextBlock> perfText = new Dictionary<string, TextBlock>();
        FrameworkElement PerformancePage()
        {
            graphs.Clear(); perfText.Clear();
            var sp = PageBody("Performance", null); perfView = sp;
            sp.Margin = new Thickness(24, 18, 14, 24);
            // 1.10: the last 60 seconds as before, or the last 5 / 15 / 30 minutes from the samples kept in memory
            var sub = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var pc = Ui.Switch("One graph per core", c.S.PerCore, on => { c.S.PerCore = on; c.S.Save(); BuildPage(); }); pc.Margin = new Thickness(0); pc.IsEnabled = perfRange == 0; pc.ToolTip = perfRange == 0 ? null : "Per core is for the last 60 seconds."; ToolTipService.SetShowOnDisabled(pc, true); DockPanel.SetDock(pc, Dock.Right); sub.Children.Add(pc);
            var rc = RangeChips(); rc.HorizontalAlignment = HorizontalAlignment.Left; sub.Children.Add(rc);
            sp.Children.Add(sub);
            sp.Children.Add(Ui.Muted((perfRange == 0 ? "The last 60 seconds, once a second while this window is open." : "The last " + perfRange + " minutes: a sample a second while this window is open" + (c.S.HistoryInTray ? ", every 5 s in the tray." : ".")) + " CPU temperature isn't shown: Windows only gives it to programs with a kernel driver, and Hallow Tasks (like Hallow Overlay) doesn't install one.", 12, 12));
            var grid = new UniformGrid2(2);
            grid.Add(PerfCard("CPU", "cpu", g => Line(g, "cpu", "GraphCpu", "GraphCpuFill"), true));
            grid.Add(PerfCard("GPU", "gpu", g => { Line(g, "gpu3d", "Graph3D", "Graph3DFill"); Line(g, "gpuenc", "GraphEncode"); Line(g, "gpudec", "GraphDecode"); Line(g, "gpucopy", "GraphCopy"); }, false,
                new[] { new[] { "3D", "Graph3D" }, new[] { "Video encode", "GraphEncode" }, new[] { "Video decode", "GraphDecode" }, new[] { "Copy", "GraphCopy" } }));
            grid.Add(PerfCard("Memory", "ram", g => Line(g, "ram", "GraphRam", "GraphRamFill"), false));
            grid.Add(PerfCard("GPU memory", "vram", g => Line(g, "vram", "GraphVram", "GraphVramFill"), false));
            grid.Add(PerfCard("Disk", "disk", g => { g.Max = 0; g.MinScale = 1048576; Line(g, "diskr", "GraphRead", "GraphReadFill"); Line(g, "diskw", "GraphWrite"); }, false, new[] { new[] { "Read", "GraphRead" }, new[] { "Write", "GraphWrite" } }));
            grid.Add(PerfCard("Network", "net", g => { g.Max = 0; g.MinScale = 125000; Line(g, "netdown", "GraphDown", "GraphDownFill"); Line(g, "netup", "GraphUp"); }, false, new[] { new[] { "Receive", "GraphDown" }, new[] { "Send", "GraphUp" } }));
            grid.Panel.Margin = new Thickness(0, 0, -12, 0);   // the cards' right gap ends at the page margin
            sp.Children.Add(grid.Panel);
            var dock = new DockPanel(); var rp = RecentPanel(); DockPanel.SetDock(rp, Dock.Right); dock.Children.Add(rp); dock.Children.Add(Scroll(sp));
            return dock;
        }
        Ring Ring(string k) { Ring r; if (!c.History.TryGetValue(k, out r)) c.History[k] = r = new Ring(60); return r; }
        void Line(Graph g, string key, string stroke, string fill = null) { g.Add(Ring(key), stroke, fill, key); }
        FrameworkElement PerfCard(string title, string id, Action<Graph> setup, bool cpu, string[][] legend = null)
        {
            var box = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            var big = Ui.Num("", 22, Ui.R("Text")); big.FontWeight = FontWeights.SemiBold; big.VerticalAlignment = VerticalAlignment.Bottom; DockPanel.SetDock(big, Dock.Right); head.Children.Add(big); perfText[id + "-big"] = big;
            var ttl = Ui.T(title, 15, true); ttl.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ttl);
            box.Children.Add(head);
            var line = Ui.Num("", 11.5, Ui.R("Muted")); line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 0, 0, 12); box.Children.Add(line); perfText[id + "-line"] = line;
            if (cpu && c.S.PerCore && perfRange == 0)
            {
                int n = c.Last == null ? Environment.ProcessorCount : Math.Max(1, c.Last.Sys.Cores.Length);
                int cols = n <= 4 ? 2 : n <= 9 ? 3 : n <= 16 ? 4 : n <= 25 ? 5 : 8;
                var ug = new System.Windows.Controls.Primitives.UniformGrid { Columns = cols };
                for (int i = 0; i < n; i++)
                {
                    var g = new Graph { Height = n > 16 ? 34 : 44, Margin = new Thickness(0, 0, 4, 4) }; g.Add(Ring("core" + i), "GraphCpu", "GraphCpuFill"); Watched(g, "cpu"); graphs.Add(g); ug.Children.Add(g);
                }
                box.Children.Add(ug);
            }
            else { var g = new Graph { Height = 150 }; setup(g); Watched(g, id); graphs.Add(g); box.Children.Add(g); }
            if (legend != null)
            {
                var lg = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var l in legend) { var sw = new Border { Width = 10, Height = 3, CornerRadius = new CornerRadius(1.5), Background = Ui.R(l[1]), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center }; var t = Ui.Muted(l[0], 11); t.Margin = new Thickness(0, 0, 14, 0); lg.Children.Add(Ui.Row(sw, t)); }
                box.Children.Add(lg);
            }
            var card = Ui.Card(box, 18); card.Margin = new Thickness(0, 0, 12, 12);
            return card;
        }
        void RefreshPerformance()
        {
            if (perfView == null) return;
            RefreshRecent();
            foreach (var g in graphs) g.InvalidateVisual();
            var s = c.Last; if (s == null) return; var y = s.Sys;
            Action<string, string, string> set = (id, big, line) => { TextBlock t; if (perfText.TryGetValue(id + "-big", out t)) t.Text = big; if (perfText.TryGetValue(id + "-line", out t)) t.Text = line; };
            set("cpu", Fmt.Pct(y.Cpu), y.Cores.Length + " logical processors · " + y.Processes + " processes · " + y.Threads.ToString("N0") + " threads" + (y.Cores.Length > 0 ? " · busiest core " + Fmt.Pct(y.Cores.Max()) : ""));
            set("gpu", y.GpuKnown ? Fmt.Pct(y.Gpu3D) : "-", (y.GpuName ?? "Graphics card") + (y.GpuKnown ? " · encode " + Fmt.Pct(y.GpuEncode) + " · decode " + Fmt.Pct(y.GpuDecode) + " · copy " + Fmt.Pct(y.GpuCopy) : " · Windows' GPU counters aren't available"));
            set("ram", Fmt.Bytes(y.RamUsed), "of " + Fmt.Bytes(y.RamTotal) + " (" + (y.RamTotal > 0 ? Fmt.Pct(100.0 * y.RamUsed / y.RamTotal) : "-") + ") · committed " + Fmt.Bytes(y.Committed) + " of " + Fmt.Bytes(y.CommitLimit));
            set("vram", y.VramUsed > 0 ? Fmt.Bytes(y.VramUsed) : "-", y.VramTotal > 0 ? "of " + Fmt.Bytes(y.VramTotal) + " dedicated (" + Fmt.Pct(100.0 * y.VramUsed / y.VramTotal) + ")" : "dedicated graphics memory in use");
            set("disk", Fmt.Rate(y.DiskRead + y.DiskWrite), "read " + Fmt.Rate(y.DiskRead) + " · write " + Fmt.Rate(y.DiskWrite) + (y.DiskActive >= 0 ? " · active " + Fmt.Pct(y.DiskActive) : ""));
            set("net", Fmt.Bits(y.NetDown + y.NetUp), "receive " + Fmt.Bits(y.NetDown) + " · send " + Fmt.Bits(y.NetUp) + " · all adapters");
        }

        // ================= Startup apps (1.4: Task Manager's switch, scheduled sign-in tasks, Windows' boot times)
        FrameworkElement StartupPage()
        {
            var sp = PageBody("Startup apps", "What starts with Windows, and how much it costs. Impact is an estimate: the RAM and CPU time it uses now, plus the time Windows measured at boot when Windows shows it to you. Disable and Enable work exactly like Task Manager's - Windows' own Startup apps switch, nothing is deleted.");
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            bar.Children.Add(Ui.Ghost(c.StartupReading ? "Loading..." : "Refresh", () => c.RefreshStartup()));
            bar.Children.Add(Ui.Ghost("Open Startup apps", () => c.OpenWindowsStartup(), "Windows' own Startup apps page (Settings) - for entries that are for all users (they need admin)."));
            sp.Children.Add(bar);
            if (c.StartupItems == null) { sp.Children.Add(Ui.Muted("Reading the startup entries...", 12.5)); return Scroll(sp); }
            var table = new StackPanel();
            var hdr = StartGrid();
            Action<int, string, HorizontalAlignment> h = (col, t, al) => { var tb = OneLine(Ui.Muted(t, 11)); tb.HorizontalAlignment = al; tb.Margin = new Thickness(6, 0, 6, 6); Grid.SetColumn(tb, col); hdr.Children.Add(tb); };
            h(0, "Name", HorizontalAlignment.Left); h(1, "Impact", HorizontalAlignment.Left); h(2, "Status", HorizontalAlignment.Left); h(3, "Where", HorizontalAlignment.Left); h(4, "At boot", HorizontalAlignment.Right); h(5, "RAM now", HorizontalAlignment.Right); h(6, "Command", HorizontalAlignment.Left);
            table.Children.Add(hdr);
            int i = 0;
            foreach (var it in c.StartupItems)
            {
                var item = it; i++;
                var row = StartGrid(); row.MinHeight = 40;
                var bg = Ui.ListRow(row);
                var nm = Ui.T(it.Name, 12.5, true); nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.TextWrapping = TextWrapping.NoWrap; nm.VerticalAlignment = VerticalAlignment.Center; nm.Margin = new Thickness(6, 0, 6, 0); nm.ToolTip = it.Name; row.Children.Add(nm);
                var imp = Ui.Pill(it.Impact, it.Impact == "High" ? "Red" : it.Impact == "Medium" ? "Amber" : it.Impact == "Low" ? "Green" : "Lilac", it.Impact == "High" ? "RedBg" : it.Impact == "Medium" ? "AmberBg" : it.Impact == "Low" ? "GreenBg" : "LilacBg");
                imp.HorizontalAlignment = HorizontalAlignment.Left; imp.VerticalAlignment = VerticalAlignment.Center; imp.Margin = new Thickness(6, 0, 0, 0); if (it.Why.Length > 0) imp.ToolTip = it.Why; Grid.SetColumn(imp, 1); row.Children.Add(imp);
                var stText = it.Enabled ? "On" : it.OffSince != null ? "Off since " + it.OffSince.Value.ToString("d MMM") : "Off";
                var st = Ui.T(stText, 12, false, Ui.R(it.Enabled ? "Text" : "Muted")); st.VerticalAlignment = VerticalAlignment.Center; st.Margin = new Thickness(6, 0, 6, 0); Grid.SetColumn(st, 2); row.Children.Add(st);
                var wh = Ui.Muted(it.Where, 11.5); wh.VerticalAlignment = VerticalAlignment.Center; wh.Margin = new Thickness(6, 0, 6, 0); wh.TextTrimming = TextTrimming.CharacterEllipsis; Grid.SetColumn(wh, 3); row.Children.Add(wh);
                var bt = Ui.Num(it.BootMs > 0 ? StartupImpact.Secs(it.BootMs) : "-", 11.5, Ui.R(it.BootMs >= 3000 ? "Amber" : "Text")); bt.VerticalAlignment = VerticalAlignment.Center; bt.HorizontalAlignment = HorizontalAlignment.Right; bt.Margin = new Thickness(0, 0, 10, 0);
                bt.ToolTip = it.BootMs > 0 ? "Windows measured this at boot (its Diagnostics-Performance log)." : "Windows didn't measure it, or only shows its boot log to administrators."; Grid.SetColumn(bt, 4); row.Children.Add(bt);
                var ram = Ui.Num(it.Running ? Fmt.Bytes(it.Ram) : "-", 11.5, Ui.R("Text")); ram.VerticalAlignment = VerticalAlignment.Center; ram.HorizontalAlignment = HorizontalAlignment.Right; ram.Margin = new Thickness(0, 0, 10, 0); Grid.SetColumn(ram, 5); row.Children.Add(ram);
                var cmd = Ui.Muted(it.Command, 11); cmd.TextWrapping = TextWrapping.NoWrap; cmd.TextTrimming = TextTrimming.CharacterEllipsis; cmd.VerticalAlignment = VerticalAlignment.Center; cmd.ToolTip = it.Command; cmd.Margin = new Thickness(6, 0, 6, 0); Grid.SetColumn(cmd, 6); row.Children.Add(cmd);
                Button act;
                if (it.Mine)
                    act = Ui.Btn(it.Enabled ? "Disable" : "Enable", () =>
                    {
                        var on = !item.Enabled; var e = c.SetStartupOn(item, on);
                        if (e != null) Dialogs.Info(this, "Hallow Tasks", e); else Say(on ? item.Name + " starts with Windows again." : item.Name + " won't start with Windows (it keeps running now). Enable switches it back.");
                    }, false, "Your own entry: Windows' Startup apps switch (StartupApproved), exactly like Task Manager - nothing is deleted.");
                else if (it.Kind == "task") act = Ui.Btn("Task Scheduler", () => c.OpenTaskScheduler(), false, "A scheduled task that runs when you sign in - switch it in Windows' Task Scheduler.");
                else act = Ui.Btn("Windows' page", () => c.OpenWindowsStartup(), false, "For all users: Windows needs admin to change it, so it's switched on Windows' own Startup apps page.");
                act.Padding = new Thickness(8, 3, 8, 3); act.Margin = new Thickness(0); act.HorizontalAlignment = HorizontalAlignment.Right; act.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(act, 7); row.Children.Add(act);
                table.Children.Add(bg);
            }
            if (c.StartupItems.Count == 0) table.Children.Add(Ui.Muted("Nothing starts with Windows from the Run keys, the Startup folders or your sign-in tasks.", 12.5));
            sp.Children.Add(Ui.Card(table, 12));
            var foot = Ui.Muted("Yours (Registry / Startup folder \"you\"): Disable and Enable here. All users: shown here, switched on Windows' Startup apps page (admin). Scheduled tasks: Windows' Task Scheduler. Impact and boot times are read-only.", 11.5, 0); foot.Margin = new Thickness(4, 10, 0, 0); sp.Children.Add(foot);
            // 1.1-1.3 moved entries to a backup key: they can still be put back
            if (c.Disabled.Count > 0)
            {
                var dbox = new StackPanel();
                dbox.Children.Add(Ui.Caps("Disabled by Hallow Tasks 1.3 and earlier", 11));
                dbox.Children.Add(Ui.Muted("These were moved to Hallow Tasks' backup (HKCU\\Software\\HallowTasks). Restore puts them back in your Run key.", 11.5, 2));
                foreach (var d in c.Disabled)
                {
                    var dd = d; var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    var rb = Ui.Ghost("Restore", () => { var e = c.RestoreStartup(dd); if (e != null) Dialogs.Info(this, "Hallow Tasks", e); else Say(dd.Name + " starts with Windows again."); }); rb.Padding = new Thickness(8, 3, 8, 3); rb.Margin = new Thickness(0);
                    DockPanel.SetDock(rb, Dock.Right); row.Children.Add(rb);
                    DateTime when; var w = DateTime.TryParse(d.When, out when) ? "  ·  disabled " + when.ToString("d MMM HH:mm") : "";
                    var t = new StackPanel(); t.Children.Add(Ui.T(d.Name, 12.5, true)); var dc = Ui.Muted(d.Data + w, 11); dc.TextTrimming = TextTrimming.CharacterEllipsis; dc.TextWrapping = TextWrapping.NoWrap; t.Children.Add(dc); row.Children.Add(t);
                    dbox.Children.Add(row);
                }
                var dcard = Ui.Card(dbox, 14); dcard.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(dcard);
            }
            return Scroll(sp);
        }
        static Grid StartGrid()
        {
            var g = new Grid();
            foreach (var w in new[] { 170.0, 92, 102, 140, 62, 72, -1, 112 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            return g;
        }

        // ================= Settings
        FrameworkElement SettingsPage()
        {
            var sp = PageBody("Settings", null); sp.MaxWidth = 1000; sp.HorizontalAlignment = HorizontalAlignment.Left;
            var a = new StackPanel();
            a.Children.Add(Ui.Caps("Hallow Tasks", 11));
            a.Children.Add(Ui.Switch("Start with Windows (in the tray - quiet: only History's sample every 5 s, if that's on)", c.StartsWithWindows(), on => c.SetStartWithWindows(on)));
            var hk = Ui.Switch("Ctrl+Alt+T opens Hallow Tasks", c.S.Hotkey, null);
            hk.Click += (s, e) => { var err = c.SetHotkey(hk.IsChecked == true); if (err != null) { hk.IsChecked = false; Dialogs.Info(this, "Hallow Tasks", err); } };
            a.Children.Add(hk);
            a.Children.Add(Ui.Muted("Ctrl+Shift+Esc always opens Windows' Task Manager - Windows doesn't let another app take it over safely, so Hallow Tasks offers Ctrl+Alt+T instead (off until you turn it on).", 11.5, 6));
            sp.Children.Add(Ui.Card(a));
            sp.Children.Add(LookCard());
            sp.Children.Add(HistoryCard());
            sp.Children.Add(NetworkCard());
            sp.Children.Add(BoostSettingsCard());
            var f = new StackPanel();
            f.Children.Add(Ui.Caps("Hallow family", 11));
            f.Children.Add(Ui.Switch("Use the Hallow icon (Hallow Hub's tray menu lists Hallow Tasks)", c.S.UseHallowIcon, on => { c.S.UseHallowIcon = on; c.S.Save(); c.CheckHost(); }));
            f.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", c.S.UseHallowAccent, on => { c.S.UseHallowAccent = on; c.S.Save(); c.ApplyAccent(); }));
            var fc = Ui.Card(f); fc.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(fc);
            var g = new StackPanel();
            g.Children.Add(Ui.Caps("Games", 11));
            g.Children.Add(Ui.Muted("\"What's slowing my game\" knows " + string.Join(", ", Known.Games.Select(x => x + ".exe")) + " and what Hallow Hub says you're playing. Add more exe names (comma between them):", 12, 6));
            var row = new DockPanel();
            var box = Ui.Field(string.Join(", ", c.S.ExtraGames));
            var save = Ui.Btn("Save", () => { c.SetExtraGames(box.Text); Say("Saved " + c.S.ExtraGames.Count + " more game" + (c.S.ExtraGames.Count == 1 ? "" : "s") + "."); });
            save.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(save, Dock.Right); row.Children.Add(save); row.Children.Add(box);
            g.Children.Add(row);
            // 1.5: closing is instant by default
            var ch = Ui.T("When closing a game", 13, true, null, 0); ch.Margin = new Thickness(0, 16, 0, 0); g.Children.Add(ch);
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
            foreach (var o in new[] { new object[] { false, "End it right away (default)" }, new object[] { true, "Ask it to close first" } })
            {
                var askFirst = (bool)o[0];
                var t = new SwitchToggle { Content = (string)o[1], Style = Ui.S("Chip"), Margin = new Thickness(0, 0, 6, 0), IsChecked = c.S.CloseAskFirst == askFirst };
                t.Click += (s, e) => { c.S.CloseAskFirst = askFirst; c.S.Save(); BuildPage(); };
                chips.Children.Add(t);
            }
            g.Children.Add(chips);
            g.Children.Add(Ui.Muted(c.S.CloseAskFirst ? "Close game… and Game boost's Close ask it to close its windows, wait up to " + GameClose.WaitSeconds + " s, then offer Force close." : "Close game… and Game boost's Close end it (and its own helpers) the moment you confirm - no waiting. Unsaved progress is lost.", 11.5, 6));
            g.Children.Add(Ui.Switch("Confirm before closing (a game, a Not responding app, or an app in Game boost)", !c.S.CloseNoConfirm, on => { c.S.CloseNoConfirm = !on; c.S.Save(); }));
            g.Children.Add(Ui.Muted("Not responding apps are always ended right away after the confirm - they can't answer a close request anyway.", 11.5, 8));
            g.Children.Add(Ui.Muted("Never touched by itself: the game (it only closes when you use Close game…" + (c.S.CloseNoConfirm ? "" : " and confirm") + "). Never touched at all: anti-cheat - " + string.Join(", ", new[] { "SGuard", "ACE", "EasyAntiCheat", "BattlEye (BEService)", "Vanguard (vgc)", "FACEIT", "nProtect", "XIGNCODE", "PunkBuster" }) + " and similar.", 11.5, 0));
            var gc = Ui.Card(g); gc.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(gc);
            var b = Ui.Row(Ui.Ghost("Check for updates", () => c.CheckForUpdate(true)), Ui.Ghost("Open data folder", () => { if (Snap.On) return; try { Directory.CreateDirectory(TaskSettings.Dir); System.Diagnostics.Process.Start("explorer.exe", "\"" + TaskSettings.Dir + "\""); } catch { } }));
            b.Margin = new Thickness(0, 12, 0, 12); sp.Children.Add(b);
            // 1.6.1: About - the one place that names what Hallow Tasks is built on (everyday screens use Hallow's own words)
            var ab = new StackPanel();
            ab.Children.Add(Ui.Caps("About Hallow Tasks " + Program.Version, 11));
            ab.Children.Add(Ui.Muted("No admin needed for normal use. It samples once a second while this window is open, and every 5 s in the tray for History (Settings above). Per-process network bytes and real disk bytes need admin (Windows only gives them to ETW): \"Precise network and disk\" asks Windows (UAC) once each time you switch it on; otherwise the Network column counts each app's connections and the Disk column shows Windows' I/O counters. CPU temperature needs a kernel driver, so it isn't shown. Nothing is sent anywhere - Search online opens your browser only when you click it.", 11.5, 10));
            ab.Children.Add(Ui.T("What powers Hallow Tasks", 12.5, true, null, 4));
            foreach (var part in new[] {
                "Windows' own performance counters, process and service lists, and ETW (Precise network and disk only) - what the pages show",
                "Microsoft Defender Antivirus (part of Windows) - Scan for threats, through Hallow Guard when it runs, otherwise Defender's MpCmdRun.exe",
                "GitHub releases - Check for updates (asks before it installs, and checks the download)",
                "Font Awesome Free - icons (CC BY 4.0)" })
                ab.Children.Add(Ui.Muted("•  " + part, 11.5, 3));
            sp.Children.Add(Ui.Card(ab));
            return Scroll(sp);
        }
    }

    // two-column grid of cards (a Grid with as many rows as needed)
    public class UniformGrid2
    {
        public readonly Grid Panel = new Grid(); readonly int cols; int n;
        public UniformGrid2(int columns) { cols = columns; for (int i = 0; i < cols; i++) Panel.ColumnDefinitions.Add(new ColumnDefinition()); }
        public void Add(UIElement e)
        {
            if (n % cols == 0) Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(e, n / cols); Grid.SetColumn(e, n % cols); Panel.Children.Add(e); n++;
        }
    }
}

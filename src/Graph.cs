// Hallow Tasks - a live graph: a soft rounded well, faint lines, one or more lines (the first one filled), the last
// 60 seconds. 1.10: or a stretch of the last 30 minutes, drawn by time (Range), and it knows which moment is under the mouse. Colours are theme brush keys. It only redraws when the window asks (once a second while sampling).
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace HallowTasks
{
    public class Graph : FrameworkElement
    {
        public class Line { public Ring Data; public string Stroke, Fill, Key; public List<RecentPoint> Range; }
        public readonly List<Line> Lines = new List<Line>();
        public double Max = 100;          // fixed scale (percent); 0 = scale to the biggest value shown
        public double MinScale = 1;       // with Max = 0: never scale below this
        public double ShownMax { get; private set; }

        public void Add(Ring data, string stroke, string fill = null, string key = null) { Lines.Add(new Line { Data = data, Stroke = stroke, Fill = fill, Key = key }); }

        // 1.10: the moments. Times = when each of the 60 samples was taken; From < To = the lines are Range, drawn by time.
        public const int Buckets = 240;
        public string Id; public Ring Times; public DateTime From, To; public DateTime? Pin, Hover;
        bool Ranged { get { return To > From; } }
        // the time under x, and half the width of what one point there stands for; null = left of the first sample
        public DateTime? TimeAt(double x, out TimeSpan half) { return TimeAt(x, ActualWidth, out half); }
        public DateTime? TimeAt(double x, double w, out TimeSpan half)
        {
            half = TimeSpan.Zero; if (w < 4) return null; double at = Math.Max(0, Math.Min(1, (x - 1) / (w - 2)));
            if (Ranged) { half = TimeSpan.FromTicks((To - From).Ticks / Buckets / 2); return From.AddTicks((long)((To - From).Ticks * at)); }
            if (Times == null || Times.Count == 0) return null;
            int i = (int)Math.Round(at * (Times.Size - 1)) - (Times.Size - Times.Count);
            return i < 0 ? (DateTime?)null : new DateTime((long)Times[i]);
        }
        // where a moment is; -1 = not on this graph (any more)
        public double XOf(DateTime t, double w)
        {
            if (Ranged) return t < From || t > To ? -1 : 1 + (w - 2) * (t - From).Ticks / (To - From).Ticks;
            if (Times == null) return -1; int hit = -1; double d = TimeSpan.TicksPerSecond * 3.0;
            for (int i = 0; i < Times.Count; i++) { var y = Math.Abs(Times[i] - t.Ticks); if (y < d) { d = y; hit = i; } }
            return hit < 0 ? -1 : 1 + (Times.Size - Times.Count + hit) * (w - 2) / (Times.Size - 1);
        }
        void Mark(DrawingContext dc, DateTime? t, string brush, double w, double h)
        {
            if (t == null) return; var x = XOf(t.Value, w); if (x < 0) return;
            var pen = new Pen(Ui.R(brush), 1); pen.Freeze(); x = Math.Min(w - 1.5, Math.Round(x) + 0.5); dc.DrawLine(pen, new Point(x, 2), new Point(x, h - 2));
        }
        // the lines of a Range: broken where nothing was recorded
        void DrawRange(DrawingContext dc, Line l, double w, double h, double max)
        {
            var d = l.Range; if (d == null || d.Count < 2) return;
            double gap = Math.Max(20, (To - From).TotalSeconds / Buckets * 3); int a = 0;
            for (int i = 1; i <= d.Count; i++)
            {
                if (i < d.Count && (d[i].At - d[i - 1].At).TotalSeconds <= gap) continue;
                var pts = new List<Point>(); for (int k = a; k < i; k++) pts.Add(new Point(1 + (w - 2) * (d[k].At - From).Ticks / (To - From).Ticks, h - 1 - (h - 3) * Math.Max(0, Math.Min(max, d[k].V)) / max));
                Draw(dc, l, pts, h); a = i;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 4 || h < 4) return;
            var bg = Ui.R("GraphBg"); var grid = new Pen(Ui.R("GraphGrid"), 1); grid.Freeze();
            // 1.6: a calm rounded well, no frame; faint horizontal lines only
            dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, w, h), 6, 6);
            for (int i = 1; i < 4; i++) { double y = Math.Round(h * i / 4) + 0.5; dc.DrawLine(grid, new Point(6, y), new Point(w - 6, y)); }
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 6, 6));
            double max = Max;
            if (max <= 0) { max = MinScale; foreach (var l in Lines) { if (Ranged) { if (l.Range != null) foreach (var p in l.Range) max = Math.Max(max, p.V); } else if (l.Data != null) max = Math.Max(max, l.Data.Max()); } max *= 1.1; }
            ShownMax = max;
            foreach (var l in Lines)
            {
                if (Ranged) { DrawRange(dc, l, w, h, max); continue; }
                var d = l.Data; if (d == null || d.Count < 2) continue;
                int size = d.Size; double step = (w - 2) / (size - 1);
                var pts = new List<Point>();
                for (int i = 0; i < d.Count; i++)
                {
                    double x = 1 + (size - d.Count + i) * step, v = Math.Max(0, Math.Min(max, d[i]));
                    pts.Add(new Point(x, h - 1 - (h - 3) * v / max));
                }
                Draw(dc, l, pts, h);
            }
            Mark(dc, Pin, "AccentBrush", w, h); if (Hover != Pin) Mark(dc, Hover, "Text", w, h);
            dc.Pop();
        }
        static void Draw(DrawingContext dc, Line l, List<Point> pts, double h)
        {
            if (pts.Count < 2) return;
            var geo = new StreamGeometry();
            using (var g = geo.Open()) { g.BeginFigure(pts[0], false, false); g.PolyLineTo(pts.GetRange(1, pts.Count - 1), true, true); }
            geo.Freeze();
            if (l.Fill != null)
            {
                var area = new StreamGeometry();
                using (var g = area.Open())
                {
                    g.BeginFigure(new Point(pts[0].X, h - 1), true, true); g.PolyLineTo(pts, true, true); g.LineTo(new Point(pts[pts.Count - 1].X, h - 1), true, true);
                }
                area.Freeze(); dc.DrawGeometry(Ui.R(l.Fill), null, area);
            }
            var pen = new Pen(Ui.R(l.Stroke), 1.5) { LineJoin = PenLineJoin.Round }; pen.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }
    }
}

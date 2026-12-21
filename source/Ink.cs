using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace ScreenInk
{
    internal sealed class Stroke : IDisposable
    {
        private readonly GraphicsPath path = new GraphicsPath();
        private readonly Color color;
        private readonly int width;
        private readonly Point first;
        private bool segment;
        internal Point Last { get; private set; }
        internal Rectangle Bounds { get; private set; }
        internal Stroke(Point p, Settings s)
            : this(p,Color.FromArgb((s.Opacity*255+50)/100,s.InkColor),s.Width) { }
        internal Stroke(Point p,Color color,int width)
        {
            this.color=color; this.width=width; first=Last=p; Bounds=Damaged(p,p);
        }
        private Rectangle Damaged(Point a, Point b)
        {
            var r = Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X)+1,Math.Max(a.Y,b.Y)+1);
            r.Inflate(width / 2 + 3, width / 2 + 3); return r;
        }
        internal Rectangle Extend(Point p)
        {
            if (p == Last) return Rectangle.Empty;
            var dirty = Damaged(Last,p);
            path.AddLine(Last,p); Last = p; segment = true; Bounds = Rectangle.Union(Bounds,dirty);
            return dirty;
        }
        internal void Paint(Graphics g)
        {
            if (!segment)
            {
                using (var brush = new SolidBrush(color)) g.FillEllipse(brush,first.X-width/2f,first.Y-width/2f,width,width);
                return;
            }
            using (var pen = new Pen(color,width) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round })
                g.DrawPath(pen,path);
        }
        public void Dispose() { path.Dispose(); }
    }

    internal sealed class Ink : IDisposable
    {
        private readonly List<Stroke> strokes = new List<Stroke>();
        internal bool IsEmpty { get { return strokes.Count==0; } }
        internal Stroke Start(Point p, Settings settings)
        {
            var s = new Stroke(p, settings); strokes.Add(s); return s;
        }
        internal void Paint(Graphics g, Rectangle area)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var s in strokes) if (s.Bounds.IntersectsWith(area)) s.Paint(g);
        }
        internal void Undo()
        {
            if (strokes.Count == 0) return;
            strokes.Last().Dispose(); strokes.RemoveAt(strokes.Count-1);
        }
        internal void Clear() { foreach (var s in strokes) s.Dispose(); strokes.Clear(); }
        public void Dispose() { Clear(); }
    }
}

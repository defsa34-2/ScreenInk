using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace ScreenInk
{
    internal sealed class WindowInk : IDisposable
    {
        private sealed class Entry
        {
            internal readonly Ink Ink=new Ink();
            internal readonly uint Thread;
            internal readonly int Process;

            internal Entry(IntPtr handle)
            {
                Thread=Native.GetWindowThreadProcessId(handle,out Process);
            }

            internal bool Matches(IntPtr handle)
            {
                return Native.GetWindowThreadProcessId(handle,out int process)==Thread &&
                    Thread!=0 && process==Process;
            }
        }

        private readonly Dictionary<IntPtr,Entry> entries=new Dictionary<IntPtr,Entry>();
        internal IntPtr Window { get; private set; }
        internal Rectangle Bounds { get; private set; }

        internal Rectangle Update()
        {
            var previous=Bounds;
            var oldWindow=Window;
            foreach (var pair in entries.Where(pair=>!pair.Value.Matches(pair.Key)).ToArray())
            {
                pair.Value.Ink.Dispose();
                entries.Remove(pair.Key);
            }

            Window=Native.GetForegroundWindow();
            Bounds=Native.AnnotationBounds(Window);
            if (Bounds.IsEmpty) Window=IntPtr.Zero;
            if (oldWindow==Window && previous==Bounds) return Rectangle.Empty;
            if (previous.IsEmpty) return Bounds;
            return Bounds.IsEmpty ? previous : Rectangle.Union(previous,Bounds);
        }

        internal Stroke Start(Point p,Settings settings,PenShape shape)
        {
            if (!Bounds.Contains(p)) return null;
            if (!entries.TryGetValue(Window,out Entry entry))
            {
                entry=new Entry(Window);
                if (entry.Thread==0) return null;
                entries.Add(Window,entry);
            }
            return entry.Ink.Start(ToLocal(p),settings,shape);
        }

        internal Point ToLocal(Point p) { return new Point(p.X-Bounds.Left,p.Y-Bounds.Top); }

        internal Rectangle ToScreen(Rectangle local)
        {
            if (local.IsEmpty) return Rectangle.Empty;
            local.Offset(Bounds.Location);
            return Rectangle.Intersect(local,Bounds);
        }

        internal void Paint(Graphics graphics,Rectangle area)
        {
            Rectangle visible=Rectangle.Intersect(Bounds,area);
            if (visible.IsEmpty || !entries.TryGetValue(Window,out Entry entry)) return;
            GraphicsState state=graphics.Save();
            try
            {
                graphics.SetClip(visible,CombineMode.Intersect);
                graphics.TranslateTransform(Bounds.Left,Bounds.Top);
                entry.Ink.Paint(graphics,new Rectangle(ToLocal(visible.Location),visible.Size));
            }
            finally { graphics.Restore(state); }
        }

        internal void Undo()
        {
            if (entries.TryGetValue(Window,out Entry entry)) entry.Ink.Undo();
        }

        internal void Clear()
        {
            if (!entries.TryGetValue(Window,out Entry entry)) return;
            entry.Ink.Dispose();
            entries.Remove(Window);
        }

        public void Dispose()
        {
            foreach (var entry in entries.Values) entry.Ink.Dispose();
            entries.Clear();
        }
    }
}

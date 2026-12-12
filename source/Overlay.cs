using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class Overlay : NativeWindow, IDisposable
    {
        private const int Layered=0x80000, Transparent=0x20, NoActivate=0x08000000, ToolWindow=0x80, Topmost=8;
        internal readonly Ink Ink = new Ink();
        internal Settings Settings;
        internal event Action<Rectangle,IntPtr> Selected;
        internal event Action<Point> ScrollTargetSelected;
        internal event Action Cancelled;
        internal ToolMode Mode { get; private set; }
        private LayerBuffer buffer;
        private Rectangle desktop, selection, dirty;
        private Stroke active;
        private Point anchor;
        private bool dragging, hidden = true;
        private IntPtr penCursor;
        private readonly Timer timer = new Timer { Interval=16 };

        internal Overlay(Settings settings)
        {
            Settings=settings;
            CreateHandle(new CreateParams { Caption="ScreenInk Overlay", Style=unchecked((int)0x80000000),
                ExStyle=Layered|Transparent|NoActivate|ToolWindow|Topmost });
            timer.Tick += delegate { timer.Stop(); Flush(); };
            desktop=SystemInformation.VirtualScreen;
        }
        internal void ChangeDesktop()
        {
            EndGesture();
            desktop = SystemInformation.VirtualScreen;
            if (buffer != null) { buffer.Dispose(); buffer=null; }
            selection=Rectangle.Empty;
            if (!hidden) RefreshInk();
        }
        internal void UpdatePen()
        {
            IntPtr old=penCursor;
            penCursor=Native.PenCursor(Settings.InkColor, Settings.Width);
            if (Mode==ToolMode.Draw) Native.SetCursor(penCursor);
            if (old!=IntPtr.Zero) Native.DestroyCursor(old);
        }
        internal void HideLayer()
        {
            EndGesture(); hidden=true; timer.Stop(); dirty=Rectangle.Empty;
            Native.ShowWindow(Handle,0);
        }
        internal void SetMode(ToolMode mode, Rectangle target = default(Rectangle))
        {
            EndGesture(); Mode=mode;
            if (mode==ToolMode.Normal && Ink.IsEmpty) { HideLayer(); Native.SetCursor(Cursors.Default.Handle); return; }
            selection=mode==ToolMode.Window ? Native.WindowAt(Cursor.Position,out _) : target;
            int style=Native.GetWindowLong(Handle,-20);
            Native.SetWindowLong(Handle,-20,mode==ToolMode.Normal ? style|Transparent : style & ~Transparent);
            if (mode==ToolMode.Draw && penCursor==IntPtr.Zero) UpdatePen();
            hidden=false;
            RefreshInk();
            Native.SetWindowPos(Handle,new IntPtr(-1),desktop.X,desktop.Y,desktop.Width,desktop.Height,0x10|0x40);
            Native.SetCursor(CursorHandle());
        }
        private IntPtr CursorHandle()
        {
            if (Mode==ToolMode.Draw) return penCursor;
            if (Mode==ToolMode.Region) return Cursors.Cross.Handle;
            if (Mode==ToolMode.Window || Mode==ToolMode.ScrollTarget) return Cursors.Hand.Handle;
            return Cursors.Default.Handle;
        }
        internal void EndGesture()
        {
            dragging=false; active=null;
            if (Handle!=IntPtr.Zero && Native.GetCapture()==Handle) Native.ReleaseCapture();
        }
        internal void RefreshInk() { dirty=desktop; Flush(); }
        private void Damage(Rectangle r)
        {
            if (hidden || r.IsEmpty) return;
            dirty=dirty.IsEmpty ? r : Rectangle.Union(dirty,r); timer.Start();
        }
        private void SetSelection(Rectangle next)
        {
            if (next==selection) return;
            var old=selection; selection=next;
            if (!old.IsEmpty) { old.Inflate(4,4); Damage(old); }
            if (!next.IsEmpty) { next.Inflate(4,4); Damage(next); }
        }
        private void Flush()
        {
            var area=Rectangle.Intersect(dirty,desktop); dirty=Rectangle.Empty;
            if (hidden || area.Width<=0 || area.Height<=0) return;
            if (buffer==null) buffer=new LayerBuffer(desktop.Size);
            using (var g=Graphics.FromImage(buffer.Bitmap))
            {
                g.TranslateTransform(-desktop.X,-desktop.Y);
                g.SetClip(area);
                g.CompositingMode=CompositingMode.SourceCopy;
                int alpha=Mode==ToolMode.Normal ? 0 : 1;
                using (var bg=new SolidBrush(Color.FromArgb(alpha,0,0,0))) g.FillRectangle(bg,area);
                g.CompositingMode=CompositingMode.SourceOver;
                if (Mode!=ToolMode.ScrollTarget) Ink.Paint(g,area);
                if (!selection.IsEmpty && (Mode==ToolMode.Region || Mode==ToolMode.Window || Mode==ToolMode.ScrollTarget))
                {
                    var box=new Rectangle(selection.X,selection.Y,Math.Max(0,selection.Width-1),Math.Max(0,selection.Height-1));
                    using (var fill=new SolidBrush(Color.FromArgb(30,44,216,178)))
                    using (var edge=new Pen(Color.FromArgb(235,10,61,65),3))
                    using (var line=new Pen(Color.FromArgb(255,104,245,205),1))
                    { g.FillRectangle(fill,box); g.DrawRectangle(edge,box); g.DrawRectangle(line,box); }
                }
            }
            buffer.Present(Handle,desktop);
        }
        private Point MousePoint(IntPtr param)
        {
            long v=param.ToInt64();
            return new Point(desktop.Left+(short)(v & 65535), desktop.Top+(short)((v>>16)&65535));
        }
        private static Rectangle Between(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x21) { m.Result=new IntPtr(3); return; } // MA_NOACTIVATE
            if (m.Msg==0x20 && Mode!=ToolMode.Normal) { Native.SetCursor(CursorHandle()); m.Result=new IntPtr(1); return; }
            if (m.Msg==0x215) { active=null; dragging=false; }
            if (Mode!=ToolMode.Normal && !hidden)
            {
                var p=MousePoint(m.LParam);
                switch (m.Msg)
                {
                    case 0x201: // WM_LBUTTONDOWN
                        if (Mode==ToolMode.ScrollTarget) return;
                        if (Mode==ToolMode.Window)
                        {
                            var r=Native.WindowAt(p,out var window);
                            if (r.Width>0 && r.Height>0) Selected?.Invoke(r,window);
                            return;
                        }
                        anchor=p; dragging=true; Native.SetCapture(Handle);
                        if (Mode==ToolMode.Draw) { active=Ink.Start(p,Settings); Damage(active.Bounds); }
                        else SetSelection(Rectangle.Empty);
                        return;
                    case 0x200: // WM_MOUSEMOVE
                        if (dragging && active!=null) Damage(active.Extend(p));
                        else if (Mode==ToolMode.Region && dragging) SetSelection(Between(anchor,p));
                        else if (Mode==ToolMode.Window) SetSelection(Native.WindowAt(p,out _));
                        return;
                    case 0x202: // WM_LBUTTONUP
                        if (Mode==ToolMode.ScrollTarget)
                        {
                            if (selection.Contains(p)) ScrollTargetSelected?.Invoke(p);
                            return;
                        }
                        if (dragging)
                        {
                            if (active!=null) Damage(active.Extend(p));
                            EndGesture();
                            if (Mode==ToolMode.Region)
                            {
                                var r=Between(anchor,p);
                                if (r.Width>0 && r.Height>0) Selected?.Invoke(r,IntPtr.Zero);
                                else SetSelection(Rectangle.Empty);
                            }
                        }
                        return;
                    case 0x205: EndGesture(); Cancelled?.Invoke(); return;
                }
            }
            base.WndProc(ref m);
        }
        public void Dispose()
        {
            HideLayer(); timer.Dispose(); DestroyHandle(); Ink.Dispose(); buffer?.Dispose();
            if (penCursor!=IntPtr.Zero) { Native.SetCursor(Cursors.Default.Handle); Native.DestroyCursor(penCursor); }
        }
    }
}

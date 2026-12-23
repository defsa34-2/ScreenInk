using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class Overlay : NativeWindow, IDisposable
    {
        private const int Layered=0x80000, Transparent=0x20, NoActivate=0x08000000, ToolWindow=0x80, Topmost=8;
        private readonly Ink ink=new Ink();
        private readonly WindowInk windowInk=new WindowInk();
        internal bool FollowWindow { get; set; }
        internal bool InkVisible { get; set; }=true;
        internal Settings Settings;
        internal PenShape Shape { get; set; }
        internal event Action<Rectangle,IntPtr> Selected;
        internal event Action<Point> ScrollTargetSelected;
        internal event Action Cancelled;
        internal ToolMode Mode { get; private set; }
        private LayerBuffer buffer;
        private Rectangle desktop, selection, dirty;
        private Stroke active;
        private Point anchor;
        private bool dragging, menuInputPaused, hidden = true;
        private IntPtr penCursor, laserCursor;
        private Stroke laserStroke;
        private readonly List<(Stroke Stroke,long ExpiresAt)> laserTrails=new List<(Stroke,long)>();
        private readonly Timer laserExpiry=new Timer { Interval=25 };
        private readonly Timer windowPoll=new Timer { Interval=100 };
        private readonly Timer timer = new Timer { Interval=16 };

        internal Overlay(Settings settings)
        {
            Settings=settings;
            CreateHandle(new CreateParams { Caption="ScreenInk Overlay", Style=unchecked((int)0x80000000),
                ExStyle=Layered|Transparent|NoActivate|ToolWindow|Topmost });
            timer.Tick += delegate { timer.Stop(); Flush(); };
            windowPoll.Tick+=delegate { UpdateWindowInk(); };
            laserExpiry.Tick+=delegate { ExpireLaserTrails(); };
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
            EndGesture(); hidden=true; timer.Stop(); windowPoll.Stop(); ClearLaser(); dirty=Rectangle.Empty;
            Native.ShowWindow(Handle,0);
        }
        internal void SetMode(ToolMode mode, Rectangle target = default(Rectangle))
        {
            EndGesture();
            if (mode!=ToolMode.Laser) ClearLaser();
            Mode=mode;
            windowPoll.Enabled=FollowWindow && InkVisible;
            if (windowPoll.Enabled) windowInk.Update();
            if (mode==ToolMode.Normal && (!InkVisible || (!FollowWindow && ink.IsEmpty)))
            {
                HideLayer(); Native.SetCursor(Cursors.Default.Handle); return;
            }
            selection=mode==ToolMode.Window ? Native.WindowAt(Cursor.Position,out _) : target;
            UpdateInputStyle();
            if (mode==ToolMode.Draw && penCursor==IntPtr.Zero) UpdatePen();
            if (mode==ToolMode.Laser && laserCursor==IntPtr.Zero)
                laserCursor=Native.PenCursor(Color.Red,9);
            hidden=false;
            RefreshInk();
            Native.SetWindowPos(Handle,new IntPtr(-1),desktop.X,desktop.Y,desktop.Width,desktop.Height,0x10|0x40|(menuInputPaused ? 0x04u : 0));
            Native.SetCursor(CursorHandle());
        }
        internal void SetMenuInputPaused(bool paused)
        {
            if (menuInputPaused==paused) return;
            if (paused) EndGesture();
            menuInputPaused=paused;
            UpdateInputStyle();
        }
        private void UpdateInputStyle()
        {
            int style=Native.GetWindowLong(Handle,-20);
            bool passThrough=menuInputPaused || Mode==ToolMode.Normal;
            int next=passThrough ? style|Transparent : style & ~Transparent;
            if (style!=next) Native.SetWindowLong(Handle,-20,next);
        }
        private IntPtr CursorHandle()
        {
            if (Mode==ToolMode.Draw) return penCursor;
            if (Mode==ToolMode.Laser) return laserCursor;
            if (Mode==ToolMode.Region) return Cursors.Cross.Handle;
            if (Mode==ToolMode.Window || Mode==ToolMode.ScrollTarget) return Cursors.Hand.Handle;
            return Cursors.Default.Handle;
        }
        internal void EndGesture()
        {
            if (active!=null && active==laserStroke) FinishLaserStroke();
            dragging=false; active=null;
            if (Handle!=IntPtr.Zero && Native.GetCapture()==Handle) Native.ReleaseCapture();
        }
        internal void UpdateWindowInk()
        {
            if (!FollowWindow) return;
            Rectangle changed=windowInk.Update();
            if (changed.IsEmpty) return;
            if (Mode==ToolMode.Draw && dragging) EndGesture();
            Damage(changed);
        }
        internal void EditInk(bool clear)
        {
            EndGesture();
            if (FollowWindow)
            {
                windowInk.Update();
                if (clear) windowInk.Clear(); else windowInk.Undo();
            }
            else if (clear) ink.Clear(); else ink.Undo();
        }
        internal void PaintCapture(Graphics graphics,Rectangle area,IntPtr capturedWindow)
        {
            if (!InkVisible) return;
            if (!FollowWindow) { ink.Paint(graphics,area); return; }
            windowInk.Update();
            if (capturedWindow==IntPtr.Zero || capturedWindow==windowInk.Window)
                windowInk.Paint(graphics,area);
        }
        private void PaintInk(Graphics graphics,Rectangle area)
        {
            if (!InkVisible) return;
            if (FollowWindow) windowInk.Paint(graphics,area);
            else ink.Paint(graphics,area);
        }
        private void FinishLaserStroke()
        {
            long duration=Stopwatch.Frequency*Settings.LaserTrailMilliseconds/1000;
            laserTrails.Add((laserStroke,Stopwatch.GetTimestamp()+duration));
            laserStroke=null;
            laserExpiry.Start();
        }
        private void ExpireLaserTrails()
        {
            long now=Stopwatch.GetTimestamp();
            for (int i=laserTrails.Count-1;i>=0;i--)
            {
                var trail=laserTrails[i];
                if (trail.ExpiresAt>now) continue;
                Damage(trail.Stroke.Bounds);
                trail.Stroke.Dispose();
                laserTrails.RemoveAt(i);
            }
            if (laserTrails.Count==0) laserExpiry.Stop();
        }
        private void ClearLaser()
        {
            laserExpiry.Stop();
            foreach (var trail in laserTrails)
            {
                Damage(trail.Stroke.Bounds);
                trail.Stroke.Dispose();
            }
            laserTrails.Clear();
            if (laserStroke==null) return;
            Damage(laserStroke.Bounds);
            laserStroke.Dispose();
            laserStroke=null;
        }
        private Rectangle ExtendStroke(Point point)
        {
            if (Mode==ToolMode.Draw && FollowWindow)
                return windowInk.ToScreen(active.Extend(windowInk.ToLocal(point)));
            return active.Extend(point);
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
                bool scopedDrawing=Mode==ToolMode.Draw && FollowWindow;
                int alpha=Mode==ToolMode.Normal || scopedDrawing ? 0 : 1;
                using (var bg=new SolidBrush(Color.FromArgb(alpha,0,0,0))) g.FillRectangle(bg,area);
                if (scopedDrawing)
                {
                    var hitArea=Rectangle.Intersect(windowInk.Bounds,area);
                    if (!hitArea.IsEmpty)
                        using (var hit=new SolidBrush(Color.FromArgb(1,0,0,0))) g.FillRectangle(hit,hitArea);
                }
                g.CompositingMode=CompositingMode.SourceOver;
                if (Mode!=ToolMode.ScrollTarget) PaintInk(g,area);
                if (Mode==ToolMode.Laser)
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    foreach (var trail in laserTrails)
                        if (trail.Stroke.Bounds.IntersectsWith(area)) trail.Stroke.Paint(g);
                    if (laserStroke!=null && laserStroke.Bounds.IntersectsWith(area)) laserStroke.Paint(g);
                }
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
            if (m.Msg==0x20 && Mode!=ToolMode.Normal && !menuInputPaused) { Native.SetCursor(CursorHandle()); m.Result=new IntPtr(1); return; }
            if (m.Msg==0x215)
            {
                if (active!=null && active==laserStroke) FinishLaserStroke();
                active=null; dragging=false;
            }
            if (Mode!=ToolMode.Normal && !hidden && !menuInputPaused)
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
                        if (Mode==ToolMode.Draw)
                        {
                            UpdateWindowInk();
                            active=FollowWindow ? windowInk.Start(p,Settings,Shape) : ink.Start(p,Settings,Shape);
                            if (active==null) return;
                            Damage(FollowWindow ? windowInk.ToScreen(active.Bounds) : active.Bounds);
                        }
                        else if (Mode==ToolMode.Laser)
                        {
                            EndGesture();
                            active=laserStroke=new Stroke(p,Color.FromArgb(220,255,45,64),6);
                            Damage(laserStroke.Bounds);
                        }
                        else SetSelection(Rectangle.Empty);
                        anchor=p; dragging=true; Native.SetCapture(Handle);
                        return;
                    case 0x200: // WM_MOUSEMOVE
                        if (dragging && active!=null) Damage(ExtendStroke(p));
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
                            if (active!=null) Damage(ExtendStroke(p));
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
            HideLayer(); timer.Dispose(); windowPoll.Dispose(); laserExpiry.Dispose();
            DestroyHandle(); ink.Dispose(); windowInk.Dispose(); buffer?.Dispose();
            if (laserCursor!=IntPtr.Zero) { Native.SetCursor(Cursors.Default.Handle); Native.DestroyCursor(laserCursor); }
            if (penCursor!=IntPtr.Zero) { Native.SetCursor(Cursors.Default.Handle); Native.DestroyCursor(penCursor); }
        }
    }
}

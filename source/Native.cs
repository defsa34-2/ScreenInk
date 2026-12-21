using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenInk
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct XY { internal int X, Y; internal XY(int x, int y) { X=x; Y=y; } }
        [StructLayout(LayoutKind.Sequential)] internal struct Rect { internal int Left, Top, Right, Bottom; internal Rectangle Bounds { get { return Rectangle.FromLTRB(Left,Top,Right,Bottom); } } }
        [StructLayout(LayoutKind.Sequential, Pack=1)] internal struct Blend { internal byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] internal struct DibHeader
        {
            internal int Size, Width, Height;
            internal short Planes, Bits;
            internal int Compression, ImageSize, Xppm, Yppm, Used, Important;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct IconInfo { internal int Icon, X, Y; internal IntPtr Mask, Color; }
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint flags, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] internal static extern IntPtr SetCapture(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern IntPtr GetCapture();
        [DllImport("user32.dll")] internal static extern IntPtr SetCursor(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetCursor();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window,uint flags);
        [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll",SetLastError=true)] private static extern IntPtr SendMessageTimeout(
            IntPtr window,uint message,IntPtr wParam,IntPtr lParam,uint flags,uint timeout,out IntPtr result);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",SetLastError=true)] private static extern uint SendInput(uint count,ref MouseInput input,int size);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll",SetLastError=true)] internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll",SetLastError=true)] internal static extern IntPtr CreateDIBSection(IntPtr dc, ref DibHeader info, uint usage, out IntPtr pixels, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool UpdateLayeredWindow(IntPtr h, IntPtr destDC, ref XY dest, ref XY size, IntPtr srcDC, ref XY src, uint key, ref Blend blend, uint flags);
        [DllImport("gdi32.dll",SetLastError=true)] internal static extern bool BitBlt(IntPtr dst, int x, int y, int w, int ht, IntPtr src, int sx, int sy, uint rop);
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int WindowRect(IntPtr h, int attr, out Rect value, int size);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int WindowNumber(IntPtr h, int attr, out int value, int size);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr h, int index, int value);
        delegate bool EnumProc(IntPtr h, IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr state);
        [DllImport("user32.dll")] internal static extern bool GetIconInfo(IntPtr icon, out IconInfo info);
        [DllImport("user32.dll",SetLastError=true)] internal static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool DestroyCursor(IntPtr h);

        private static readonly int OurPid = Process.GetCurrentProcess().Id;
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            internal uint Type;
            internal MouseData Mouse;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseData
        {
            internal int X, Y, Delta;
            internal uint Flags, Time;
            internal UIntPtr Extra;
        }
        internal static IntPtr RootAt(Point point)
        {
            return GetAncestor(WindowFromPoint(point),2);
        }
        internal static Rectangle BoundsOf(IntPtr window)
        {
            Rect bounds;
            return GetWindowRect(window,out bounds) ? bounds.Bounds : Rectangle.Empty;
        }
        internal static Rectangle AnnotationBounds(IntPtr window)
        {
            if (window==IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window)) return Rectangle.Empty;
            GetWindowThreadProcessId(window,out int pid);
            if (pid==OurPid) return Rectangle.Empty;
            if (WindowNumber(window,14,out int cloaked,4)==0 && cloaked!=0) return Rectangle.Empty;
            return WindowRect(window,9,out Rect bounds,16)==0 ? bounds.Bounds : BoundsOf(window);
        }
        private static IntPtr PackScreenPoint(Point point)
        {
            return new IntPtr(unchecked((int)(((uint)(ushort)point.Y<<16)|(ushort)point.X)));
        }
        internal static bool IsCaptionAt(IntPtr window,Point point)
        {
            IntPtr result;
            return RootAt(point)==window &&
                SendMessageTimeout(window,0x84,IntPtr.Zero,PackScreenPoint(point),3,70,out result)!=IntPtr.Zero &&
                result.ToInt64()==2;
        }
        internal static bool TryWheelAt(IntPtr root,Point point,int delta)
        {
            IntPtr target=WindowFromPoint(point);
            if (target==IntPtr.Zero || GetAncestor(target,2)!=root) return false;
            IntPtr result;
            return SendMessageTimeout(target,0x20A,new IntPtr((-delta)<<16),PackScreenPoint(point),3,250,out result)!=IntPtr.Zero;
        }
        internal static bool CoversVisibleArea(IntPtr window,Rectangle area,Point target)
        {
            if (window==IntPtr.Zero || RootAt(target)!=window) return false;
            return RootAt(area.Location)==window &&
                RootAt(new Point(area.Right-1,area.Top))==window &&
                RootAt(new Point(area.Left,area.Bottom-1))==window &&
                RootAt(new Point(area.Right-1,area.Bottom-1))==window;
        }
        internal static bool ScrollModifiersDown()
        {
            return GetAsyncKeyState((int)Keys.ShiftKey)<0 || GetAsyncKeyState((int)Keys.ControlKey)<0 ||
                GetAsyncKeyState((int)Keys.Menu)<0;
        }
        internal static void WheelDown(int delta)
        {
            var input=new MouseInput { Mouse=new MouseData { Delta=-delta, Flags=0x0800 } };
            if (SendInput(1,ref input,Marshal.SizeOf(typeof(MouseInput)))!=1)
                throw new InvalidOperationException("対象へスクロール入力を送れませんでした。");
        }
        internal static Rectangle WindowAt(Point point, out IntPtr target)
        {
            Rectangle found = Rectangle.Empty;
            IntPtr selected=IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr unused)
            {
                int pid, cloaked;
                GetWindowThreadProcessId(h, out pid);
                if (pid == OurPid || !IsWindowVisible(h) || IsIconic(h)) return true;
                if (WindowNumber(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                if ((GetWindowLong(h, -20) & 0x20) != 0) return true;
                Rect r;
                if (WindowRect(h, 9, out r, 16) != 0 && !GetWindowRect(h, out r)) return true;
                if (!r.Bounds.Contains(point)) return true;
                found = Rectangle.Intersect(r.Bounds, SystemInformation.VirtualScreen);
                selected=h;
                return false;
            }, IntPtr.Zero);
            target=selected;
            return found;
        }
        internal static Bitmap RenderWindow(IntPtr window, Rectangle area)
        {
            Rect native;
            if (!GetWindowRect(window,out native)) return null;
            Rectangle full=native.Bounds;
            if (!full.Contains(area) || (long)full.Width*full.Height>40000000) return null;
            using (var whole=new Bitmap(full.Width,full.Height,PixelFormat.Format24bppRgb))
            {
                using (var g=Graphics.FromImage(whole))
                {
                    IntPtr dc=g.GetHdc();
                    try { if (!PrintWindow(window,dc,2)) return null; } // PW_RENDERFULLCONTENT
                    finally { g.ReleaseHdc(dc); }
                }
                var crop=new Rectangle(area.X-full.X,area.Y-full.Y,area.Width,area.Height);
                return whole.Clone(crop,PixelFormat.Format24bppRgb);
            }
        }
        internal static Bitmap Grab(Rectangle area)
        {
            var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr dst = g.GetHdc(), src = GetDC(IntPtr.Zero);
                    try
                    {
                        if (src == IntPtr.Zero || !BitBlt(dst,0,0,area.Width,area.Height,src,area.X,area.Y,0x40CC0020))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                    finally { if (src != IntPtr.Zero) ReleaseDC(IntPtr.Zero, src); g.ReleaseHdc(dst); }
                }
                return bmp;
            }
            catch { bmp.Dispose(); throw; }
        }
        internal static IntPtr PenCursor(Color color, int width)
        {
            using (var bmp = new Bitmap(40,40))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int d = Math.Max(8, Math.Min(32, width));
                var circle = new Rectangle(19-d/2,19-d/2,d,d);
                using (var edge = new Pen(Color.FromArgb(235,30,43,52),4))
                using (var rim = new Pen(Color.White,2.5f))
                using (var p = new Pen(color,1.5f))
                using (var dot = new SolidBrush(color))
                {
                    g.DrawEllipse(edge,circle); g.DrawEllipse(rim,circle); g.DrawEllipse(p,circle);
                    g.FillEllipse(dot,17.5f,17.5f,3,3);
                }
                IntPtr icon=bmp.GetHicon();
                IconInfo info;
                try
                {
                    if (!GetIconInfo(icon,out info)) throw new Win32Exception();
                    try
                    {
                        info.Icon=0; info.X=19; info.Y=19;
                        IntPtr cursor=CreateIconIndirect(ref info);
                        if (cursor==IntPtr.Zero) throw new Win32Exception();
                        return cursor;
                    }
                    finally { DeleteObject(info.Mask); DeleteObject(info.Color); }
                }
                finally { DestroyIcon(icon); }
            }
        }
    }

    internal sealed class LayerBuffer : IDisposable
    {
        private IntPtr dc, dib, previous;
        internal readonly Bitmap Bitmap;
        internal LayerBuffer(Size s)
        {
            try
            {
                dc=Native.CreateCompatibleDC(IntPtr.Zero);
                var info=new Native.DibHeader { Size=40, Width=s.Width, Height=-s.Height, Planes=1, Bits=32 };
                IntPtr bits;
                dib=Native.CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
                if (dc==IntPtr.Zero || dib==IntPtr.Zero) throw new Win32Exception();
                previous=Native.SelectObject(dc,dib);
                Bitmap=new Bitmap(s.Width,s.Height,checked(s.Width*4),PixelFormat.Format32bppPArgb,bits);
            }
            catch { Dispose(); throw; }
        }
        internal void Present(IntPtr h, Rectangle r)
        {
            var dest=new Native.XY(r.X,r.Y); var size=new Native.XY(r.Width,r.Height); var src=new Native.XY(0,0);
            var blend=new Native.Blend { Alpha=255, Format=1 };
            if (!Native.UpdateLayeredWindow(h,IntPtr.Zero,ref dest,ref size,dc,ref src,0,ref blend,2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        public void Dispose()
        {
            if (Bitmap!=null) Bitmap.Dispose();
            if (previous!=IntPtr.Zero) Native.SelectObject(dc,previous);
            if (dib!=IntPtr.Zero) Native.DeleteObject(dib);
            if (dc!=IntPtr.Zero) Native.DeleteDC(dc);
        }
    }
}

using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class ScrollPointer
    {
        private readonly Rectangle area;
        private readonly Point target;
        private readonly IntPtr window;
        private Point position;
        internal bool Parked { get; private set; }

        internal ScrollPointer(Rectangle area,Point target,IntPtr window)
        {
            this.area=area;
            this.target=target;
            this.window=window;
            position=target;
        }

        internal void Park()
        {
            var bounds=Native.BoundsOf(window);
            if (bounds.IsEmpty) return;
            var screen=Screen.FromPoint(target).Bounds;

            // Prefer a title-bar patch that won't trigger a webpage hover.
            for (int fraction=8;fraction>=2;fraction--)
            {
                for (int offset=8;offset<=24;offset+=8)
                {
                    var point=new Point(bounds.Left+bounds.Width*fraction/10,bounds.Top+offset);
                    if (screen.Contains(point) && !area.Contains(point) && Native.IsCaptionAt(window,point) && MoveToParking(point))
                        return;
                }
            }

            foreach (var monitor in Screen.AllScreens.OrderByDescending(s=>s.Bounds.Contains(target)))
            {
                var display=monitor.Bounds;
                int x=Math.Max(display.Left,Math.Min(display.Right-1,target.X));
                int y=Math.Max(display.Top,Math.Min(display.Bottom-1,target.Y));
                var points=new[] { new Point(x,bounds.Top-6),new Point(x,bounds.Bottom+5),
                    new Point(bounds.Left-6,y),new Point(bounds.Right+5,y),
                    new Point(display.Right-2,display.Bottom-2) };
                foreach (var point in points)
                {
                    if (display.Contains(point) && !bounds.Contains(point) && !area.Contains(point) && MoveToParking(point))
                        return;
                }
            }
        }

        private bool MoveToParking(Point point)
        {
            if (!Native.SetCursorPos(point.X,point.Y)) return false;
            Point actual=Cursor.Position;
            if (area.Contains(actual))
            {
                Native.SetCursorPos(target.X,target.Y);
                return false;
            }
            position=actual;
            Parked=true;
            return true;
        }

        internal static bool MovedFrom(Point expected,Point actual)
        {
            return Math.Abs(expected.X-actual.X)>6 || Math.Abs(expected.Y-actual.Y)>6;
        }

        internal bool HasMoved()
        {
            Point actual=Cursor.Position;
            return MovedFrom(position,actual) || (!Parked && !area.Contains(actual));
        }

        internal bool ReturnToTarget()
        {
            if (!Parked || HasMoved()) return false;
            if (!Native.SetCursorPos(target.X,target.Y)) return false;
            position=target;
            Parked=false;
            return true;
        }

        internal void WheelDown()
        {
            if (!Parked)
            {
                Native.WheelDown(120);
                return;
            }
            if (!Native.TryWheelAt(window,target,120) && !HasMoved() && ReturnToTarget())
                Native.WheelDown(120);
        }
    }
}

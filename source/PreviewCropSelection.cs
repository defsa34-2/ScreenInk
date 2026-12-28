using System;
using System.Drawing;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class PreviewCropSelection
    {
        private Rectangle selection, initial;
        private Point origin;
        private int horizontal, vertical;
        private bool moving;
        internal bool Dragging { get; private set; }
        internal Rectangle Selection { get { return selection; } }
        private const int HandleSize=8;

        internal void Reset()
        {
            selection=Rectangle.Empty;
            Dragging=false;
        }

        private static Point ImagePoint(Point point,Rectangle bounds,Size size)
        {
            return new Point(Math.Max(0,Math.Min(size.Width,(int)Math.Round((point.X-bounds.Left)*(double)size.Width/bounds.Width))),
                Math.Max(0,Math.Min(size.Height,(int)Math.Round((point.Y-bounds.Top)*(double)size.Height/bounds.Height))));
        }

        private Rectangle ScreenBounds(Rectangle bounds,Size size)
        {
            return Rectangle.FromLTRB(bounds.Left+(int)Math.Round(selection.Left*(double)bounds.Width/size.Width),
                bounds.Top+(int)Math.Round(selection.Top*(double)bounds.Height/size.Height),
                bounds.Left+(int)Math.Round(selection.Right*(double)bounds.Width/size.Width),
                bounds.Top+(int)Math.Round(selection.Bottom*(double)bounds.Height/size.Height));
        }

        private void Hit(Point point,Rectangle bounds,Size size,out int x,out int y,out bool inside)
        {
            x=y=0; inside=false;
            if (selection.Width==0 || selection.Height==0) return;
            var screen=ScreenBounds(bounds,size);
            if (!Rectangle.Inflate(screen,HandleSize/2,HandleSize/2).Contains(point)) return;
            if (Math.Abs(point.X-screen.Left)<=HandleSize/2) x=-1;
            else if (Math.Abs(point.X-screen.Right)<=HandleSize/2) x=1;
            if (Math.Abs(point.Y-screen.Top)<=HandleSize/2) y=-1;
            else if (Math.Abs(point.Y-screen.Bottom)<=HandleSize/2) y=1;
            inside=x==0 && y==0 && screen.Contains(point);
        }

        internal bool Begin(Point point,Rectangle bounds,Size size)
        {
            Hit(point,bounds,size,out horizontal,out vertical,out moving);
            if (!moving && horizontal==0 && vertical==0 && !bounds.Contains(point)) return false;
            origin=ImagePoint(point,bounds,size);
            initial=selection;
            if (!moving && horizontal==0 && vertical==0)
            {
                initial=new Rectangle(origin,Size.Empty);
                selection=initial;
                horizontal=vertical=1;
            }
            Dragging=true;
            return true;
        }

        internal void Move(Point point,Rectangle bounds,Size size)
        {
            if (!Dragging) return;
            Point current=ImagePoint(point,bounds,size);
            int dx=current.X-origin.X,dy=current.Y-origin.Y;
            if (moving)
            {
                selection=new Rectangle(Math.Max(0,Math.Min(size.Width-initial.Width,initial.X+dx)),
                    Math.Max(0,Math.Min(size.Height-initial.Height,initial.Y+dy)),initial.Width,initial.Height);
                return;
            }
            int left=horizontal<0 ? current.X : initial.Left;
            int right=horizontal>0 ? current.X : initial.Right;
            int top=vertical<0 ? current.Y : initial.Top;
            int bottom=vertical>0 ? current.Y : initial.Bottom;
            selection=Rectangle.FromLTRB(Math.Min(left,right),Math.Min(top,bottom),
                Math.Max(left,right),Math.Max(top,bottom));
        }

        internal void End() { Dragging=false; }

        internal Cursor CursorAt(Point point,Rectangle bounds,Size size)
        {
            Hit(point,bounds,size,out int x,out int y,out bool inside);
            if (inside) return Cursors.SizeAll;
            if (x!=0 && y!=0) return x==y ? Cursors.SizeNWSE : Cursors.SizeNESW;
            if (x!=0) return Cursors.SizeWE;
            if (y!=0) return Cursors.SizeNS;
            return bounds.Contains(point) ? Cursors.Cross : Cursors.Default;
        }

        internal void Paint(Graphics graphics,Rectangle bounds,Size size)
        {
            if (selection.Width==0 || selection.Height==0) return;
            var screen=ScreenBounds(bounds,size);
            using (var shade=new Region(bounds))
            using (var brush=new SolidBrush(Color.FromArgb(135,0,0,0)))
            {
                shade.Exclude(screen);
                graphics.FillRegion(brush,shade);
            }
            graphics.DrawRectangle(Pens.Black,Rectangle.Inflate(screen,1,1));
            graphics.DrawRectangle(Pens.White,screen);
            int[] xs={screen.Left,screen.Left+screen.Width/2,screen.Right};
            int[] ys={screen.Top,screen.Top+screen.Height/2,screen.Bottom};
            for (int y=0;y<3;y++)
                for (int x=0;x<3;x++)
                {
                    if (x==1 && y==1) continue;
                    var handle=new Rectangle(xs[x]-HandleSize/2,ys[y]-HandleSize/2,HandleSize,HandleSize);
                    graphics.FillRectangle(Brushes.White,handle);
                    graphics.DrawRectangle(Pens.DimGray,handle);
                }
        }
    }
}

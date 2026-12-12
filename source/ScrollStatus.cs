using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class ScrollStatus : NativeWindow, IDisposable
    {
        private const string Caption="↓ スクロール撮影中   Esc / マウス移動で終了";

        private ScrollStatus(Rectangle bounds)
        {
            CreateHandle(new CreateParams { Caption="ScreenInk Scroll Status", Style=unchecked((int)0x80000000),
                ExStyle=0x80000|0x20|0x08000000|0x80|8 });
            try
            {
                using (var buffer=new LayerBuffer(bounds.Size))
                {
                    using (var g=Graphics.FromImage(buffer.Bitmap))
                    {
                        g.Clear(Ui.Navy);
                        using (var accent=new SolidBrush(Ui.Mint))
                            g.FillRectangle(accent,0,0,4,bounds.Height);
                        using (var text=new SolidBrush(Color.White))
                        using (var format=new StringFormat { LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap })
                            g.DrawString(Caption,Ui.Body,text,new RectangleF(12,0,bounds.Width-20,bounds.Height),format);
                    }
                    buffer.Present(Handle,bounds);
                }
                Native.SetWindowPos(Handle,new IntPtr(-1),bounds.X,bounds.Y,bounds.Width,bounds.Height,0x10|0x40);
            }
            catch { DestroyHandle(); throw; }
        }

        internal static ScrollStatus ShowOutside(Rectangle area,Point target)
        {
            Size text=TextRenderer.MeasureText(Caption,Ui.Body);
            var size=new Size(text.Width+25,Math.Max(text.Height+14,34));
            var screens=Screen.AllScreens.OrderByDescending(screen=>screen.Bounds.Contains(target));
            foreach (var screen in screens)
            {
                var placement=FindPlacement(area,screen.Bounds,target,size);
                if (!placement.IsEmpty) return new ScrollStatus(placement);
            }
            // The status window must never overlap any pixels being captured.
            return null;
        }

        internal static Rectangle FindPlacement(Rectangle area,Rectangle screen,Point target,Size size)
        {
            if (size.Width>screen.Width || size.Height>screen.Height) return Rectangle.Empty;
            int x=Math.Max(screen.Left,Math.Min(screen.Right-size.Width,target.X-size.Width/2));
            int y=Math.Max(screen.Top,Math.Min(screen.Bottom-size.Height,target.Y-size.Height/2));
            const int gap=3;
            var candidates=new[] {
                new Rectangle(x,Math.Min(screen.Bottom-size.Height,area.Top-size.Height-gap),size.Width,size.Height),
                new Rectangle(x,Math.Max(screen.Top,area.Bottom+gap),size.Width,size.Height),
                new Rectangle(Math.Max(screen.Left,area.Right+gap),y,size.Width,size.Height),
                new Rectangle(Math.Min(screen.Right-size.Width,area.Left-size.Width-gap),y,size.Width,size.Height),
                new Rectangle(x,y,size.Width,size.Height)
            };
            foreach (var candidate in candidates)
                if (screen.Contains(candidate) && !area.IntersectsWith(candidate)) return candidate;
            return Rectangle.Empty;
        }

        internal void Hide()
        {
            if (Handle!=IntPtr.Zero) Native.ShowWindow(Handle,0);
        }

        public void Dispose()
        {
            if (Handle!=IntPtr.Zero) DestroyHandle();
        }
    }
}

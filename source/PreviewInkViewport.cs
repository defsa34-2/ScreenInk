using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class PreviewInkViewport : PreviewViewport
    {
        private readonly Ink ink=new Ink();
        private Stroke active;
        private bool penEnabled;
        private Cursor penCursor;
        private IntPtr penCursorHandle;
        private Color cursorColor;
        private int cursorWidth;
        internal Settings PenSettings { get; set; }
        internal PenShape Shape { get; set; }
        internal bool PenEnabled
        {
            get { return penEnabled; }
            set
            {
                if (penEnabled==value) return;
                CancelStroke();
                penEnabled=value;
                RefreshPenCursor();
            }
        }
        internal bool HasEdits { get { return !ink.IsEmpty; } }
        internal event Action EditsChanged;

        internal PreviewInkViewport(Bitmap image) : base(image) { }

        internal void Undo()
        {
            if (active!=null) { CancelStroke(); return; }
            if (ink.IsEmpty) return;
            ink.Undo();
            NotifyEditsChanged();
        }

        internal void ClearEdits()
        {
            CancelStroke();
            if (ink.IsEmpty) return;
            ink.Clear();
            NotifyEditsChanged();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Rectangle bounds=ImageBounds();
            if (!penEnabled || e.Button!=MouseButtons.Left || active!=null || !bounds.Contains(e.Location)) return;
            active=ink.Start(ToImagePoint(e.Location,bounds),PenSettings,Shape);
            Capture=true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Rectangle bounds=ImageBounds();
            if (active!=null)
            {
                active.Extend(ToImagePoint(e.Location,bounds));
                if (!bounds.Contains(e.Location) || !ClientRectangle.Contains(e.Location)) FinishStroke();
                else Invalidate();
            }
            UpdateCursor(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Cursor=Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button!=MouseButtons.Left || active==null) return;
            active.Extend(ToImagePoint(e.Location,ImageBounds()));
            FinishStroke();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) CancelStroke();
        }

        private void FinishStroke()
        {
            if (!active.IsDrawable) ink.Undo();
            active=null;
            Capture=false;
            NotifyEditsChanged();
        }

        private void CancelStroke()
        {
            if (active==null) return;
            active=null;
            ink.Undo();
            Capture=false;
            NotifyEditsChanged();
        }

        private void NotifyEditsChanged()
        {
            Invalidate();
            EditsChanged?.Invoke();
        }

        internal void RefreshPenCursor()
        {
            if (IsHandleCreated) UpdateCursor(PointToClient(MousePosition));
        }

        private void UpdateCursor(Point point)
        {
            if (!penEnabled || !ClientRectangle.Contains(point) || !ImageBounds().Contains(point))
            {
                Cursor=Cursors.Default;
                return;
            }

            Color color=PenSettings.InkColor;
            int width=PenSettings.Width;
            if (penCursor==null || cursorColor!=color || cursorWidth!=width)
            {
                ReleasePenCursor();
                penCursorHandle=Native.PenCursor(color,width);
                penCursor=new Cursor(penCursorHandle);
                cursorColor=color;
                cursorWidth=width;
            }
            Cursor=penCursor;
        }

        private void ReleasePenCursor()
        {
            if (penCursorHandle==IntPtr.Zero) return;
            Cursor=Cursors.Default;
            penCursor?.Dispose();
            penCursor=null;
            Native.DestroyCursor(penCursorHandle);
            penCursorHandle=IntPtr.Zero;
        }

        private Point ToImagePoint(Point location,Rectangle bounds)
        {
            double x=(location.X-bounds.Left)*(double)Image.Width/bounds.Width;
            double y=(location.Y-bounds.Top)*(double)Image.Height/bounds.Height;
            return new Point(Math.Max(0,Math.Min(Image.Width-1,(int)x)),
                Math.Max(0,Math.Min(Image.Height-1,(int)y)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!HasEdits || Image==null) return;
            Rectangle bounds=ImageBounds();
            var state=e.Graphics.Save();
            try
            {
                e.Graphics.SetClip(bounds,CombineMode.Intersect);
                e.Graphics.TranslateTransform(bounds.Left,bounds.Top);
                e.Graphics.ScaleTransform((float)bounds.Width/Image.Width,(float)bounds.Height/Image.Height);
                e.Graphics.PixelOffsetMode=PixelOffsetMode.Default;
                ink.Paint(e.Graphics,new Rectangle(Point.Empty,Image.Size));
            }
            finally { e.Graphics.Restore(state); }
        }

        internal Bitmap RenderEditedImage()
        {
            var image=new Bitmap(Image.Width,Image.Height,PixelFormat.Format32bppArgb);
            try
            {
                using (var graphics=Graphics.FromImage(image))
                {
                    graphics.DrawImageUnscaled(Image,0,0);
                    ink.Paint(graphics,new Rectangle(Point.Empty,Image.Size));
                }
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                active=null;
                ReleasePenCursor();
                ink.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

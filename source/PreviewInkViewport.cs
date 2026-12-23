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
                UpdateCursor();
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
            UpdateCursor();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            UpdateCursor();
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
            if (!active.HasArea) ink.Undo();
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

        private void UpdateCursor()
        {
            Point point=PointToClient(MousePosition);
            Cursor=penEnabled && ClientRectangle.Contains(point) && ImageBounds().Contains(point)
                ? Cursors.Cross : Cursors.Default;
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
                ink.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

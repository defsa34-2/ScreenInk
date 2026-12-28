using System;
using System.Drawing;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class PreviewInkViewport : PreviewViewport
    {
        private Ink ink=new Ink();
        private readonly Stack<Tuple<Bitmap,Ink>> cropHistory=new Stack<Tuple<Bitmap,Ink>>();
        private readonly PreviewCropSelection crop=new PreviewCropSelection();
        private bool cropEnabled;
        internal Size ImageSize { get { return Image==null ? Size.Empty : Image.Size; } }
        internal bool CropEnabled
        {
            get { return cropEnabled; }
            set
            {
                if (cropEnabled==value) return;
                CancelStroke();
                cropEnabled=value;
                crop.Reset();
                Capture=false;
                RefreshPenCursor();
                Invalidate();
            }
        }
        internal bool CanCrop { get { return crop.Selection.Width>0 && crop.Selection.Height>0 &&
            crop.Selection.Size!=ImageSize && !crop.Dragging; } }

        internal void ApplyCrop()
        {
            if (!CropEnabled || !CanCrop) return;
            Bitmap next;
            using (var rendered=RenderEditedImage())
                next=rendered.Clone(crop.Selection,PixelFormat.Format32bppArgb);
            cropHistory.Push(Tuple.Create(Image,ink));
            ink=new Ink();
            CropEnabled=false;
            SetImage(next);
            NotifyEditsChanged();
        }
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
        protected override bool FastPreview { get { return active!=null || crop.Dragging; } }
        internal bool HasEdits { get { return !ink.IsEmpty || cropHistory.Count>0; } }
        internal event Action EditsChanged;

        internal PreviewInkViewport(Bitmap image) : base(image) { }

        internal void Undo()
        {
            if (active!=null) { CancelStroke(); return; }
            if (CropEnabled) CropEnabled=false;
            if (!ink.IsEmpty) ink.Undo();
            else if (cropHistory.Count>0) RestoreCrop();
            else return;
            NotifyEditsChanged();
        }

        internal void ClearEdits()
        {
            CancelStroke();
            CropEnabled=false;
            if (!HasEdits) return;
            while (cropHistory.Count>0) RestoreCrop();
            ink.Clear();
            NotifyEditsChanged();
        }

        private void RestoreCrop()
        {
            var previous=cropHistory.Pop();
            var discarded=Image;
            ink.Dispose();
            ink=previous.Item2;
            SetImage(previous.Item1);
            discarded.Dispose();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Rectangle bounds=ImageBounds();
            if (cropEnabled)
            {
                if (Image!=null && e.Button==MouseButtons.Left && crop.Begin(e.Location,bounds,Image.Size))
                {
                    Capture=true;
                    NotifyEditsChanged();
                }
                return;
            }
            if (!penEnabled || e.Button!=MouseButtons.Left || active!=null || !bounds.Contains(e.Location)) return;
            active=ink.Start(ToImagePoint(e.Location,bounds),PenSettings,Shape);
            Capture=true;
            InvalidateInk(active.Bounds,bounds);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Rectangle bounds=ImageBounds();
            if (cropEnabled && crop.Dragging)
            {
                crop.Move(e.Location,bounds,Image.Size);
                Invalidate();
            }
            else if (active!=null)
            {
                Rectangle dirty=active.Extend(ToImagePoint(e.Location,bounds));
                if (!bounds.Contains(e.Location) || !ClientRectangle.Contains(e.Location)) FinishStroke();
                else InvalidateInk(dirty,bounds);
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
            if (cropEnabled && e.Button==MouseButtons.Left && crop.Dragging)
            {
                crop.Move(e.Location,ImageBounds(),Image.Size);
                crop.End();
                Capture=false;
                NotifyEditsChanged();
                return;
            }
            if (e.Button!=MouseButtons.Left || active==null) return;
            active.Extend(ToImagePoint(e.Location,ImageBounds()));
            FinishStroke();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                if (crop.Dragging) { crop.End(); NotifyEditsChanged(); }
                CancelStroke();
            }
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
            if (cropEnabled && Image!=null)
            {
                Cursor=crop.CursorAt(point,ImageBounds(),Image.Size);
                return;
            }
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

        private void InvalidateInk(Rectangle dirty,Rectangle bounds)
        {
            if (dirty.IsEmpty) return;
            double sx=bounds.Width/(double)Image.Width,sy=bounds.Height/(double)Image.Height;
            var area=Rectangle.FromLTRB(bounds.Left+(int)Math.Floor(dirty.Left*sx),
                bounds.Top+(int)Math.Floor(dirty.Top*sy),bounds.Left+(int)Math.Ceiling(dirty.Right*sx),
                bounds.Top+(int)Math.Ceiling(dirty.Bottom*sy));
            Invalidate(Rectangle.Inflate(area,2,2));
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
            if (Image==null) return;
            Rectangle bounds=ImageBounds();
            var state=e.Graphics.Save();
            try
            {
                e.Graphics.SetClip(bounds,CombineMode.Intersect);
                e.Graphics.TranslateTransform(bounds.Left,bounds.Top);
                e.Graphics.ScaleTransform((float)bounds.Width/Image.Width,(float)bounds.Height/Image.Height);
                e.Graphics.PixelOffsetMode=PixelOffsetMode.Default;
                Rectangle dirty=Rectangle.Intersect(e.ClipRectangle,bounds);
                double sx=Image.Width/(double)bounds.Width,sy=Image.Height/(double)bounds.Height;
                var source=Rectangle.FromLTRB((int)Math.Floor((dirty.Left-bounds.Left)*sx),
                    (int)Math.Floor((dirty.Top-bounds.Top)*sy),(int)Math.Ceiling((dirty.Right-bounds.Left)*sx),
                    (int)Math.Ceiling((dirty.Bottom-bounds.Top)*sy));
                if (!dirty.IsEmpty) ink.Paint(e.Graphics,source);
            }
            finally { e.Graphics.Restore(state); }
            if (cropEnabled) crop.Paint(e.Graphics,bounds,Image.Size);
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
                if (cropHistory.Count>0) Image.Dispose();
                while (cropHistory.Count>0)
                {
                    var previous=cropHistory.Pop();
                    previous.Item2.Dispose();
                    if (cropHistory.Count>0) previous.Item1.Dispose();
                }
                ink.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

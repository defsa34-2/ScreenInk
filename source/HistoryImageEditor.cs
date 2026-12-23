using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class HistoryImageEditor : Form
    {
        private readonly OutlineViewport viewport;
        private readonly Func<Bitmap,CaptureHistoryEntry> save;
        internal CaptureHistoryEntry SavedEntry { get; private set; }

        internal HistoryImageEditor(Bitmap image,Func<Bitmap,CaptureHistoryEntry> save)
        {
            this.save=save;
            Text="ScreenInk  |  履歴画像の編集";
            Icon=Ui.AppIcon(); Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterParent; ClientSize=new Size(800,540); MinimumSize=new Size(500,360);
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=3, BackColor=Ui.Paper };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            viewport=new OutlineViewport(image) { Dock=DockStyle.Fill,Margin=Padding.Empty };
            var rectangle=new RadioButton { Text="四角形",AutoSize=true,Checked=true,Anchor=AnchorStyles.Left };
            var ellipse=new RadioButton { Text="楕円",AutoSize=true,Anchor=AnchorStyles.Left };
            ellipse.CheckedChanged+=delegate { viewport.UseEllipse=ellipse.Checked; };
            var undo=Ui.Button("元に戻す",delegate { viewport.Undo(); });
            var saveButton=Ui.Button("編集画像を履歴に保存",Save,true);
            undo.Enabled=saveButton.Enabled=false;
            viewport.OutlinesChanged+=delegate { undo.Enabled=saveButton.Enabled=viewport.HasOutlines; };
            var header=Ui.Row(rectangle,ellipse,undo,Ui.Button("全体表示",delegate { viewport.Fit(); }),
                Ui.Button("100%表示",delegate { viewport.SetScale(1); }));
            header.Padding=new Padding(12,5,8,0);
            var cancel=Ui.Button("キャンセル",delegate { Close(); });
            cancel.DialogResult=DialogResult.Cancel;
            CancelButton=cancel;
            var footer=Ui.Row(saveButton,cancel);
            footer.Padding=new Padding(12,4,8,0);
            layout.Controls.Add(header,0,0);
            layout.Controls.Add(viewport,0,1);
            layout.Controls.Add(footer,0,2);
            Controls.Add(layout);
            viewport.Fit();
        }

        private void Save(object sender,EventArgs e)
        {
            try
            {
                using (var result=viewport.RenderEditedImage())
                    SavedEntry=save(result);
                DialogResult=DialogResult.OK;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ExternalException || ex is ArgumentException || ex is OutOfMemoryException)
            {
                MessageBox.Show(this,"編集画像を保存できませんでした。\n"+ex.Message,"ScreenInk",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
    }

    internal sealed class OutlineViewport : PreviewViewport
    {
        private struct Outline
        {
            internal Rectangle Bounds;
            internal bool Ellipse;
        }

        private readonly Bitmap source;
        private readonly List<Outline> outlines=new List<Outline>();
        private Point? dragStart;
        private Outline pending;
        internal bool UseEllipse { get; set; }
        internal bool HasOutlines { get { return outlines.Count!=0; } }
        internal event Action OutlinesChanged;

        internal OutlineViewport(Bitmap source) : base(source)
        {
            this.source=source;
            Cursor=Cursors.Cross;
        }

        internal void Undo()
        {
            if (!HasOutlines) return;
            outlines.RemoveAt(outlines.Count-1);
            Invalidate();
            OutlinesChanged?.Invoke();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Rectangle bounds=ImageBounds();
            if (e.Button!=MouseButtons.Left || !bounds.Contains(e.Location)) return;
            dragStart=ToImagePoint(e.Location,bounds);
            pending=new Outline { Ellipse=UseEllipse };
            Capture=true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragStart.HasValue) return;
            UpdateOutline(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button!=MouseButtons.Left || !dragStart.HasValue) return;
            UpdateOutline(e.Location);
            dragStart=null;
            Capture=false;
            if (pending.Bounds.Width>0 && pending.Bounds.Height>0)
            {
                outlines.Add(pending);
                OutlinesChanged?.Invoke();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture || !dragStart.HasValue) return;
            dragStart=null;
            Invalidate();
        }

        private void UpdateOutline(Point location)
        {
            Point start=dragStart.Value;
            Point end=ToImagePoint(location,ImageBounds());
            pending.Bounds=Rectangle.FromLTRB(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),
                Math.Max(start.X,end.X),Math.Max(start.Y,end.Y));
            Invalidate();
        }

        private Point ToImagePoint(Point location,Rectangle bounds)
        {
            double x=(location.X-bounds.Left)*(double)source.Width/bounds.Width;
            double y=(location.Y-bounds.Top)*(double)source.Height/bounds.Height;
            return new Point(Math.Max(0,Math.Min(source.Width-1,(int)x)),
                Math.Max(0,Math.Min(source.Height-1,(int)y)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!HasOutlines && !dragStart.HasValue) return;
            Rectangle bounds=ImageBounds();
            var state=e.Graphics.Save();
            try
            {
                e.Graphics.SetClip(bounds,CombineMode.Intersect);
                e.Graphics.TranslateTransform(bounds.Left,bounds.Top);
                e.Graphics.ScaleTransform((float)bounds.Width/source.Width,(float)bounds.Height/source.Height);
                DrawOutlines(e.Graphics,dragStart.HasValue);
            }
            finally { e.Graphics.Restore(state); }
        }

        internal Bitmap RenderEditedImage()
        {
            var image=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb);
            try
            {
                using (var graphics=Graphics.FromImage(image))
                {
                    graphics.DrawImageUnscaled(source,0,0);
                    DrawOutlines(graphics,false);
                }
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        private void DrawOutlines(Graphics graphics,bool includePending)
        {
            graphics.SmoothingMode=SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode=PixelOffsetMode.Default;
            using (var pen=new Pen(Color.Red,Math.Max(2,Math.Min(8,source.Width/250f))))
            {
                foreach (var outline in outlines) DrawOutline(graphics,pen,outline);
                if (includePending && pending.Bounds.Width>0 && pending.Bounds.Height>0)
                    DrawOutline(graphics,pen,pending);
            }
        }

        private static void DrawOutline(Graphics graphics,Pen pen,Outline outline)
        {
            if (outline.Ellipse) graphics.DrawEllipse(pen,outline.Bounds);
            else graphics.DrawRectangle(pen,outline.Bounds);
        }
    }
}

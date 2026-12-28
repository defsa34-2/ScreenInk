using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class HistoryListView : HistoryTable
    {
        private const int ThumbnailCacheLimit=96;
        private readonly Dictionary<string,Bitmap> thumbnails=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> recent=new LinkedList<string>();
        private bool thumbnailMode;
        internal HistoryListView(HistoryUi theme) : base(theme,false) { }
        internal Func<int,string> ThumbnailPath { private get; set; }
        internal bool ThumbnailMode
        {
            get { return thumbnailMode; }
            set
            {
                if (thumbnailMode==value) return;
                thumbnailMode=value;
                SetThumbnailRowHeight(value);
                if (!value) ClearThumbnails();
            }
        }

        internal void ClearThumbnails()
        {
            foreach (var image in thumbnails.Values) image?.Dispose();
            thumbnails.Clear();
            recent.Clear();
        }

        private Bitmap Thumbnail(int row)
        {
            string path=ThumbnailPath?.Invoke(row);
            if (string.IsNullOrEmpty(path)) return null;
            recent.Remove(path);
            recent.AddLast(path);
            if (thumbnails.TryGetValue(path,out var cached)) return cached;
            Bitmap thumbnail=null;
            try
            {
                using (var stream=File.OpenRead(path))
                using (var source=new Bitmap(stream))
                {
                    int maximum=Math.Max(96,DeviceDpi*96/96);
                    double scale=Math.Min(1d,Math.Min(maximum/(double)source.Width,maximum/(double)source.Height));
                    thumbnail=new Bitmap(Math.Max(1,(int)Math.Round(source.Width*scale)),
                        Math.Max(1,(int)Math.Round(source.Height*scale)));
                    using (var graphics=Graphics.FromImage(thumbnail))
                    {
                        graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        graphics.DrawImage(source,0,0,thumbnail.Width,thumbnail.Height);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                ex is ExternalException || ex is OutOfMemoryException)
            {
                thumbnail?.Dispose();
                thumbnail=null;
            }
            thumbnails.Add(path,thumbnail);
            if (thumbnails.Count>ThumbnailCacheLimit)
            {
                string oldest=recent.First.Value;
                recent.RemoveFirst();
                thumbnails[oldest]?.Dispose();
                thumbnails.Remove(oldest);
            }
            return thumbnail;
        }

        protected override void PaintItemCell(Graphics graphics,Rectangle bounds,string value,int column,Color background,int row)
        {
            if (!thumbnailMode || column!=2)
            {
                base.PaintItemCell(graphics,bounds,value,column,background,row);
                return;
            }
            base.PaintItemCell(graphics,bounds,"",column,background,row);
            int textHeight=Font.Height+6;
            var preview=new Rectangle(bounds.Left+5,bounds.Top+4,Math.Max(1,bounds.Width-10),
                Math.Max(1,bounds.Height-textHeight-6));
            var image=Thumbnail(row);
            if (image!=null)
            {
                double scale=Math.Min(preview.Width/(double)image.Width,preview.Height/(double)image.Height);
                int width=Math.Max(1,(int)Math.Round(image.Width*scale)),height=Math.Max(1,(int)Math.Round(image.Height*scale));
                var target=new Rectangle(preview.Left+(preview.Width-width)/2,preview.Top+(preview.Height-height)/2,width,height);
                graphics.FillRectangle(Brushes.LightGray,target);
                graphics.DrawImage(image,target);
                graphics.DrawRectangle(Pens.DarkGray,target);
            }
            else TextRenderer.DrawText(graphics,"表示不可",Font,preview,ForeColor,
                HistoryUi.TextFlags|TextFormatFlags.HorizontalCenter);
            var label=new Rectangle(bounds.Left+4,bounds.Bottom-textHeight,bounds.Width-8,textHeight-1);
            TextRenderer.DrawText(graphics,value,Font,label,ForeColor,HistoryUi.TextFlags|TextFormatFlags.HorizontalCenter);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClearThumbnails();
            base.Dispose(disposing);
        }

        internal event Action<int> ExportCheckToggled;
        internal event Action ExportCheckAllRequested;

        protected override void WndProc(ref Message message)
        {
            const int leftDown=0x0201, leftUp=0x0202, leftDoubleClick=0x0203;
            if ((message.Msg==leftDown || message.Msg==leftUp || message.Msg==leftDoubleClick) && Columns.Count>0)
            {
                long position=message.LParam.ToInt64();
                int x=(short)(position&0xffff);
                int y=(short)((position>>16)&0xffff);
                if (x>=0 && x<Columns[0].Width && ClientRectangle.Contains(x,y))
                {
                    int index=RowAt(y);
                    if (index>=0)
                    {
                        if (message.Msg==leftDown) ExportCheckToggled?.Invoke(index);
                        return;
                    }
                }
            }
            base.WndProc(ref message);
        }

        private int RowAt(int y)
        {
            if (VirtualListSize==0 || TopItem==null) return -1;
            int first=TopItem.Index;
            var bounds=GetItemRect(first);
            if (y<bounds.Top || bounds.Height==0) return -1;
            int index=first+(y-bounds.Top)/bounds.Height;
            return index<VirtualListSize ? index : -1;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData==(Keys.Control|Keys.A))
            {
                ExportCheckAllRequested?.Invoke();
                e.SuppressKeyPress=true;
            }
            else if (e.KeyData==Keys.Space && SelectedIndices.Count==1)
            {
                ExportCheckToggled?.Invoke(SelectedIndices[0]);
                e.SuppressKeyPress=true;
            }
            base.OnKeyDown(e);
        }
    }
}

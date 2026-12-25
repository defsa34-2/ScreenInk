using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenInk
{
    internal static class HistoryUi
    {
        internal static readonly Color Surface=Color.FromArgb(252,254,254), Soft=Color.FromArgb(240,246,244),
            Selected=Color.FromArgb(228,242,239), Line=Color.FromArgb(232,238,237),
            Danger=Color.FromArgb(163,49,49);
        internal static readonly Font Heading=new Font("Yu Gothic UI",16f,FontStyle.Bold);
        internal static readonly Font Small=new Font("Yu Gothic UI",9f);
        internal const TextFormatFlags TextFlags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;

        internal static Button Button(string text,EventHandler click,bool primary=false,bool danger=false)
        {
            var button=new HistoryButton(primary,danger) { Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                FlatStyle=FlatStyle.Flat,MinimumSize=new Size(35,33),Padding=new Padding(7,2,7,2),
                Margin=new Padding(0,2,6,2),Anchor=AnchorStyles.Left,Cursor=Cursors.Hand };
            button.FlatAppearance.BorderSize=0;
            button.Click+=click;
            return button;
        }

        internal static void FillRound(Graphics graphics,Rectangle bounds,int radius,Color color,Color? border=null)
        {
            if (bounds.Width<=0 || bounds.Height<=0) return;
            int diameter=Math.Min(radius*2,Math.Min(bounds.Width,bounds.Height));
            using (var path=new GraphicsPath())
            using (var brush=new SolidBrush(color))
            {
                path.AddArc(bounds.Left,bounds.Top,diameter,diameter,180,90);
                path.AddArc(bounds.Right-diameter,bounds.Top,diameter,diameter,270,90);
                path.AddArc(bounds.Right-diameter,bounds.Bottom-diameter,diameter,diameter,0,90);
                path.AddArc(bounds.Left,bounds.Bottom-diameter,diameter,diameter,90,90);
                path.CloseFigure();
                var previous=graphics.SmoothingMode;
                graphics.SmoothingMode=SmoothingMode.AntiAlias;
                graphics.FillPath(brush,path);
                if (border.HasValue)
                    using (var pen=new Pen(border.Value)) graphics.DrawPath(pen,path);
                graphics.SmoothingMode=previous;
            }
        }

        internal static void Separator(Graphics graphics,Rectangle bounds,bool top)
        {
            int y=top ? bounds.Top : bounds.Bottom-1;
            using (var pen=new Pen(Ui.Border)) graphics.DrawLine(pen,bounds.Left,y,bounds.Right,y);
        }

        internal static FlowLayoutPanel Tools(params Control[] controls)
        {
            var area=Ui.Row(controls);
            area.BackColor=Surface;
            area.Margin=Padding.Empty;
            return area;
        }

        internal static FlowLayoutPanel Group(params Control[] controls)
        {
            var row=new FlowLayoutPanel { AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,
                Margin=new Padding(0,0,8,0),Anchor=AnchorStyles.Left,Padding=new Padding(1,0,1,0),BackColor=Selected };
            foreach (Control control in controls)
            {
                control.Margin=new Padding(1,2,1,2);
                row.Controls.Add(control);
            }
            return row;
        }

        private sealed class HistoryButton : Button
        {
            private readonly bool primary,danger;
            private bool hovered,pressed;
            internal bool Active { get; set; }

            internal HistoryButton(bool primary,bool danger)
            {
                this.primary=primary; this.danger=danger;
                SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered=pressed=false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed=e.Button==MouseButtons.Left; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed=false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var face=Rectangle.Inflate(ClientRectangle,-1,-1);
                if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
                e.Graphics.Clear(Parent?.BackColor ?? Ui.Paper);
                Color background=!Enabled ? Soft : primary ? Ui.Teal : Active || pressed ? Selected : hovered ? Soft : Color.White;
                if (Enabled && primary && (hovered || pressed)) background=Color.FromArgb(12,83,74);
                Color foreground=!Enabled ? Ui.Muted : primary ? Color.White : danger ? Danger : Active ? Ui.Teal : Ui.Navy;
                Color border=Enabled && (primary || Active) ? Ui.Teal : Enabled && danger ? Color.FromArgb(235,209,209) : Ui.Border;
                FillRound(e.Graphics,face,Math.Max(4,DeviceDpi*7/96),background,border);
                TextRenderer.DrawText(e.Graphics,Text,Font,Rectangle.Inflate(face,-4,0),foreground,TextFlags|TextFormatFlags.HorizontalCenter);
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(face,-4,-4),foreground,background);
            }
        }

        internal static void SelectMode(Button button,bool active)
        {
            ((HistoryButton)button).Active=active;
            button.Invalidate();
        }
    }

    internal sealed class HistoryToggle : CheckBox
    {
        private readonly bool isSwitch;
        internal HistoryToggle(bool isSwitch)
        {
            this.isSwitch=isSwitch;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if (!isSwitch || SystemInformation.HighContrast) return base.GetPreferredSize(proposedSize);
            Size label=TextRenderer.MeasureText(Text,Font,Size.Empty,HistoryUi.TextFlags);
            return new Size(Math.Max(MinimumSize.Width,label.Width+SwitchLabelOffset+4),
                Math.Max(MinimumSize.Height,Math.Max(label.Height,DeviceDpi*20/96)+4));
        }

        private int SwitchLabelOffset { get { return (36+8)*DeviceDpi/96; } }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
            e.Graphics.Clear(Parent?.BackColor ?? Ui.Paper);
            Color background=Checked ? HistoryUi.Selected : Color.White;
            Color foreground=!Enabled ? Ui.Muted : Checked ? Ui.Teal : Ui.Navy;
            var face=Rectangle.Inflate(ClientRectangle,-1,-1);
            if (isSwitch)
            {
                int h=DeviceDpi*20/96, w=DeviceDpi*36/96;
                var track=new Rectangle(face.Left,face.Top+(face.Height-h)/2,w,h);
                HistoryUi.FillRound(e.Graphics,track,h/2,Checked ? Ui.Teal : Color.FromArgb(156,178,173));
                int dot=h-6;
                HistoryUi.FillRound(e.Graphics,new Rectangle(Checked ? track.Right-dot-3 : track.Left+3,track.Top+3,dot,dot),dot/2,Color.White);
                face=Rectangle.FromLTRB(face.Left+SwitchLabelOffset,face.Top,face.Right,face.Bottom);
            }
            else HistoryUi.FillRound(e.Graphics,face,Math.Max(4,DeviceDpi*7/96),background,Checked ? Ui.Teal : Ui.Border);
            TextRenderer.DrawText(e.Graphics,Text,Font,face,foreground,HistoryUi.TextFlags|
                (isSwitch ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(face,-3,-3));
        }
    }

    internal sealed class HistoryCard : TableLayoutPanel
    {
        internal HistoryCard()
        {
            BackColor=Ui.Paper;
            SetStyle(ControlStyles.OptimizedDoubleBuffer,true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            HistoryUi.FillRound(e.Graphics,Rectangle.Inflate(ClientRectangle,-1,-1),10,Color.White,Ui.Border);
        }
    }

    internal class HistoryTable : ListView
    {
        private readonly ImageList rowSpacing=new ImageList();
        private readonly bool folderTable;
        private int[] minimumColumnWidths=Array.Empty<int>();
        private int fillColumn=-1;

        protected HistoryTable() : this(false) { }

        internal HistoryTable(bool folderTable)
        {
            this.folderTable=folderTable;
            BorderStyle=BorderStyle.None;
            BackColor=Color.White;
            ForeColor=Ui.Navy;
            Font=Ui.Body;
            DoubleBuffered=true;
            OwnerDraw=!SystemInformation.HighContrast;
            rowSpacing.ImageSize=new Size(1,Math.Max(20,DeviceDpi*(folderTable ? 32 : 30)/96));
            SmallImageList=rowSpacing;
        }

        internal int MinimumTableWidth
        {
            get
            {
                int width=SystemInformation.VerticalScrollBarWidth;
                foreach (int column in minimumColumnWidths) width+=column;
                return width;
            }
        }

        internal void SizeColumns(int expandableColumn,params string[] samples)
        {
            fillColumn=expandableColumn;
            minimumColumnWidths=new int[Columns.Count];
            for (int i=0;i<Columns.Count;i++)
            {
                int textWidth=Math.Max(TextRenderer.MeasureText(Columns[i].Text,Font).Width,
                    TextRenderer.MeasureText(samples[i],Font).Width);
                minimumColumnWidths[i]=Math.Max(Columns[i].Width,textWidth+Math.Max(22,DeviceDpi*22/96));
                Columns[i].Width=minimumColumnWidths[i];
            }
            ResizeFillColumn();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ResizeFillColumn();
        }

        protected override void OnColumnWidthChanging(ColumnWidthChangingEventArgs e)
        {
            if (e.ColumnIndex<minimumColumnWidths.Length && e.NewWidth<minimumColumnWidths[e.ColumnIndex])
            {
                e.Cancel=true;
                e.NewWidth=minimumColumnWidths[e.ColumnIndex];
            }
            base.OnColumnWidthChanging(e);
        }

        private void ResizeFillColumn()
        {
            if (fillColumn<0) return;
            int available=Width-SystemInformation.VerticalScrollBarWidth;
            for (int i=0;i<Columns.Count;i++)
                if (i!=fillColumn) available-=Columns[i].Width;
            int width=Math.Max(minimumColumnWidths[fillColumn],available);
            if (Columns[fillColumn].Width!=width) Columns[fillColumn].Width=width;
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            PaintCell(e.Graphics,e.Bounds,e.Header.Text,HistoryUi.Soft,Ui.Muted,8);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            // With HideSelection off, native custom-draw flags can mark unselected rows as selected.
            // Paint the whole row here because hover redraws may omit the subitem notifications.
            bool selected=SelectedIndices.Contains(e.ItemIndex);
            Color background=selected ? HistoryUi.Selected : Color.White;
            int left=e.Bounds.Left;
            for (int index=0;index<Columns.Count;index++)
            {
                int width=Columns[index].Width;
                var cell=new Rectangle(left,e.Bounds.Top,width,e.Bounds.Height);
                if (cell.IntersectsWith(ClientRectangle))
                    PaintItemCell(e.Graphics,cell,index<e.Item.SubItems.Count ? e.Item.SubItems[index].Text : "",index,background);
                left+=width;
            }
            if (selected)
                using (var accent=new SolidBrush(Ui.Teal))
                    e.Graphics.FillRectangle(accent,e.Bounds.Left,e.Bounds.Top,3,e.Bounds.Height-1);

            if (Focused && ShowFocusCues && FocusedItem?.Index==e.ItemIndex)
            {
                var focus=Rectangle.FromLTRB(e.Bounds.Left,e.Bounds.Top,left,e.Bounds.Bottom);
                ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(focus,-2,-2));
            }
        }

        private void PaintItemCell(Graphics graphics,Rectangle bounds,string value,int column,Color background)
        {
            bool badge=folderTable ? column>=3 : column==3;
            if (!badge)
            {
                PaintCell(graphics,bounds,value,background,Ui.Navy,8);
                return;
            }

            PaintCell(graphics,bounds,"",background,Ui.Navy,8);
            int height=Math.Min(bounds.Height-4,Font.Height+4);
            int width=Math.Min(bounds.Width-10,TextRenderer.MeasureText(value,Font).Width+9);
            if (width<=0 || height<=0) return;
            bool highlight=value=="対象外" || value=="今回分" || value=="追加済み" || (!folderTable && value!="元");
            var chip=new Rectangle(bounds.Left+5,bounds.Top+(bounds.Height-height)/2,width,height);
            HistoryUi.FillRound(graphics,chip,5,highlight ? Color.FromArgb(218,237,231) : HistoryUi.Soft);
            TextRenderer.DrawText(graphics,value,Font,chip,highlight ? Ui.Teal : Ui.Muted,
                HistoryUi.TextFlags|TextFormatFlags.HorizontalCenter);
        }

        private void PaintCell(Graphics graphics,Rectangle bounds,string text,Color background,Color foreground,int padding)
        {
            using (var brush=new SolidBrush(background)) graphics.FillRectangle(brush,bounds);
            using (var pen=new Pen(HistoryUi.Line)) graphics.DrawLine(pen,bounds.Left,bounds.Bottom-1,bounds.Right,bounds.Bottom-1);
            TextRenderer.DrawText(graphics,text,Font,Rectangle.Inflate(bounds,-padding,0),foreground,HistoryUi.TextFlags);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) rowSpacing.Dispose();
        }
    }
}

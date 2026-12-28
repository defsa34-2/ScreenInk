using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class HistoryUi
    {
        internal static readonly HistoryUi Green=new HistoryUi(true,0xE2F2EC,0xD8EEE5,0xC3E5D8,0xDBECE5,0x0F6458,0xABCFC0,0xB4DFCE);
        internal static readonly HistoryUi Gray=new HistoryUi(true,0xD6DCE4,0xD8DEE6,0xB9C5D4,0xD5DCE5,0x344155,0x9DAABB,0xB3C1D2);
        internal static readonly HistoryUi Blue=new HistoryUi(true,0xDFEDFC,0xD4E7FB,0xBCD9F8,0xDAE8F7,0x1E548D,0xA8C8EA,0xAFD1F3);
        private static readonly HistoryUi Standard=new HistoryUi(false,0,0,0,0,0,0,0);
        internal static readonly Color Danger=Color.FromArgb(163,49,49);

        internal readonly bool Modern;
        internal readonly Color Surface,Soft,Selected,Line,Accent,Border,Badge;
        internal Color Card { get { return Modern ? Color.White : SystemColors.Control; } }

        private HistoryUi(bool modern,int surface,int soft,int selected,int line,int accent,int border,int badge)
        {
            Modern=modern;
            Surface=modern ? Rgb(surface) : SystemColors.Control;
            Soft=modern ? Rgb(soft) : SystemColors.Control;
            Selected=modern ? Rgb(selected) : SystemColors.ControlLight;
            Line=modern ? Rgb(line) : SystemColors.ControlDark;
            Accent=modern ? Rgb(accent) : SystemColors.Highlight;
            Border=modern ? Rgb(border) : SystemColors.ControlDark;
            Badge=modern ? Rgb(badge) : SystemColors.Control;
        }

        private static Color Rgb(int rgb) { return Color.FromArgb(unchecked((int)0xFF000000)|rgb); }

        internal static HistoryUi For(Settings settings)
        {
            if (SystemInformation.HighContrast || settings.HistoryAppearance==HistoryAppearance.Standard) return Standard;
            switch (settings.HistoryColor)
            {
                case HistoryColor.Gray: return Gray;
                case HistoryColor.Blue: return Blue;
                default: return Green;
            }
        }

        internal static readonly Font Heading=new Font("Yu Gothic UI",16f,FontStyle.Bold);
        internal static readonly Font Small=new Font("Yu Gothic UI",9f);
        internal const TextFormatFlags TextFlags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;

        internal Button Button(string text,EventHandler click,bool primary=false,bool danger=false)
        {
            var button=new HistoryButton(this,primary,danger) { Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                FlatStyle=Modern ? FlatStyle.Flat : FlatStyle.Standard,UseVisualStyleBackColor=!Modern,
                MinimumSize=new Size(35,33),Padding=new Padding(7,2,7,2),
                Margin=new Padding(0,2,6,2),Anchor=AnchorStyles.Left,Cursor=Cursors.Hand };
            if (Modern) button.FlatAppearance.BorderSize=0;
            if (!Modern && danger && !SystemInformation.HighContrast) button.ForeColor=Danger;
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

        internal void Separator(Graphics graphics,Rectangle bounds,bool top)
        {
            int y=top ? bounds.Top : bounds.Bottom-1;
            using (var pen=new Pen(Border)) graphics.DrawLine(pen,bounds.Left,y,bounds.Right,y);
        }

        internal FlowLayoutPanel Tools(params Control[] controls)
        {
            var area=Ui.Row(controls);
            area.BackColor=Surface;
            area.Margin=Padding.Empty;
            return area;
        }

        internal FlowLayoutPanel Group(params Control[] controls)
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

        internal enum EditorIcon { None, Pen, Crop, Undo }

        internal static void SetEditorIcon(Button button,EditorIcon icon)
        {
            ((HistoryButton)button).SetIcon(icon);
        }

        private sealed class HistoryButton : Button
        {
            private readonly HistoryUi theme;
            private readonly bool primary,danger;
            private bool hovered,pressed,active;
            private EditorIcon editorIcon;
            private Bitmap editorImage;
            internal bool AlwaysShowFocus { get; set; }

            internal HistoryButton(HistoryUi theme,bool primary,bool danger)
            {
                this.theme=theme;
                this.primary=primary; this.danger=danger;
                if (theme.Modern) SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }

            internal void SetActive(bool value)
            {
                bool changed=active!=value;
                active=value;
                if (!theme.Modern || SystemInformation.HighContrast) StyleStandardMode(this,value);
                if (changed) RefreshIcon();
                Invalidate();
            }
            internal void SetIcon(EditorIcon icon)
            {
                editorIcon=icon;
                TextImageRelation=TextImageRelation.ImageBeforeText;
                ImageAlign=ContentAlignment.MiddleCenter;
                RefreshIcon();
            }
            private void RefreshIcon()
            {
                if (editorIcon==EditorIcon.None || theme==null) return;
                bool modern=theme.Modern && !SystemInformation.HighContrast;
                Color color=!Enabled ? (modern ? Ui.Muted : SystemColors.GrayText) :
                    active ? (modern ? theme.Accent : SystemColors.HighlightText) : (modern ? Ui.Navy : SystemColors.WindowText);
                int size=Math.Max(16,DeviceDpi*16/96);
                var next=new Bitmap(size,size);
                using (var g=Graphics.FromImage(next))
                using (var p=new Pen(color,1.6f) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round })
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.ScaleTransform(size/16f,size/16f);
                    if (editorIcon==EditorIcon.Pen)
                    {
                        g.DrawPolygon(p,new[] { new PointF(2,14),new PointF(3,10),new PointF(11,2),new PointF(14,5),new PointF(6,13) });
                        g.DrawLine(p,9,4,12,7);
                    }
                    else if (editorIcon==EditorIcon.Crop)
                    {
                        g.DrawLines(p,new[] { new PointF(4,1),new PointF(4,12),new PointF(15,12) });
                        g.DrawLines(p,new[] { new PointF(1,4),new PointF(12,4),new PointF(12,15) });
                    }
                    else
                    {
                        g.DrawLines(p,new[] { new PointF(6,2),new PointF(2,6),new PointF(6,10) });
                        g.DrawBezier(p,2,6,15,3,17,13,8,14);
                    }
                }
                var old=editorImage;
                editorImage=next;
                Image=next;
                old?.Dispose();
                EnsureEditorCaptionWidth();
            }

            private const TextFormatFlags EditorCaptionFlags=TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter;

            private int EditorCaptionWidth()
            {
                return string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(Text,Font,
                    new Size(int.MaxValue,int.MaxValue),EditorCaptionFlags).Width;
            }

            private int EditorGap { get { return string.IsNullOrEmpty(Text) ? 0 : Math.Max(4,4*DeviceDpi/96); } }

            private void EnsureEditorCaptionWidth()
            {
                if (editorImage==null) return;
                int required=editorImage.Width+EditorGap+EditorCaptionWidth()+Math.Max(10,10*DeviceDpi/96);
                if (MinimumSize.Width<required) MinimumSize=new Size(required,MinimumSize.Height);
                if (Width<required) Width=required;
            }

            private Rectangle EditorCaptionBounds(Rectangle face)
            {
                int captionWidth=EditorCaptionWidth();
                int contentWidth=editorImage.Width+EditorGap+captionWidth;
                int x=face.Left+Math.Max(4,(face.Width-contentWidth)/2);
                int left=x+editorImage.Width+EditorGap;
                return Rectangle.FromLTRB(left,face.Top,Math.Max(left,face.Right-4),face.Bottom);
            }

            protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); EnsureEditorCaptionWidth(); }
            protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); RefreshIcon(); }
            protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); RefreshIcon(); }
            protected override void Dispose(bool disposing)
            {
                if (disposing) { Image=null; editorImage?.Dispose(); editorImage=null; }
                base.Dispose(disposing);
            }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered=pressed=false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed=e.Button==MouseButtons.Left; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed=false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var face=Rectangle.Inflate(ClientRectangle,-1,-1);
                if (!theme.Modern || SystemInformation.HighContrast) { base.OnPaint(e); return; }
                e.Graphics.Clear(Parent?.BackColor ?? Ui.Paper);
                Color background=!Enabled ? theme.Soft : primary ? theme.Accent : active || pressed ? theme.Selected : hovered ? theme.Soft : Color.White;
                if (Enabled && primary && (hovered || pressed)) background=ControlPaint.Dark(theme.Accent,0.15f);
                Color foreground=!Enabled ? Ui.Muted : primary ? Color.White : danger ? Danger : active ? theme.Accent : Ui.Navy;
                Color border=Enabled && (primary || active) ? theme.Accent : Enabled && danger ? Color.FromArgb(235,209,209) : theme.Border;
                FillRound(e.Graphics,face,Math.Max(4,DeviceDpi*7/96),background,border);
                if (Focused && AlwaysShowFocus)
                {
                    var ring=Rectangle.Inflate(face,-2,-2);
                    FillRound(e.Graphics,ring,Math.Max(3,DeviceDpi*5/96),background,primary ? Color.White : theme.Accent);
                }
                if (editorImage==null)
                    TextRenderer.DrawText(e.Graphics,Text,Font,Rectangle.Inflate(face,-4,0),foreground,TextFlags|TextFormatFlags.HorizontalCenter);
                else
                {
                    Rectangle caption=EditorCaptionBounds(face);
                    int x=caption.Left-editorImage.Width-EditorGap;
                    e.Graphics.DrawImageUnscaled(editorImage,x,face.Top+(face.Height-editorImage.Height)/2);
                    if (!string.IsNullOrEmpty(Text))
                        TextRenderer.DrawText(e.Graphics,Text,Font,caption,foreground,EditorCaptionFlags);
                }
                if (Focused && !AlwaysShowFocus && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(face,-4,-4),foreground,background);
            }
        }

        internal static void ShowDialogFocus(Button button)
        {
            ((HistoryButton)button).AlwaysShowFocus=true;
        }

        internal static void SelectMode(Button button,bool active)
        {
            ((HistoryButton)button).SetActive(active);
        }

        internal static void StyleStandardMode(ButtonBase button,bool active)
        {
            Color background=active ? SystemColors.Highlight : SystemColors.Window;
            button.FlatStyle=FlatStyle.Flat;
            button.UseVisualStyleBackColor=false;
            button.BackColor=background;
            button.ForeColor=active ? SystemColors.HighlightText : SystemColors.WindowText;
            button.FlatAppearance.BorderColor=active ? SystemColors.Highlight : SystemColors.ControlDark;
            button.FlatAppearance.MouseOverBackColor=active ? background : SystemColors.ControlLight;
            button.FlatAppearance.MouseDownBackColor=active ? background : SystemColors.ControlLight;
            button.FlatAppearance.CheckedBackColor=background;
        }
    }

    internal sealed class HistoryToggle : CheckBox
    {
        private readonly HistoryUi theme;
        private readonly bool isSwitch;
        internal HistoryToggle(HistoryUi theme,bool isSwitch)
        {
            this.theme=theme;
            this.isSwitch=isSwitch;
            if (theme.Modern) SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if (!isSwitch || theme==null || !theme.Modern || SystemInformation.HighContrast) return base.GetPreferredSize(proposedSize);
            Size label=TextRenderer.MeasureText(Text,Font);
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
            if (!theme.Modern || SystemInformation.HighContrast) { base.OnPaint(e); return; }
            e.Graphics.Clear(Parent?.BackColor ?? Ui.Paper);
            Color background=Checked ? theme.Selected : Color.White;
            Color foreground=!Enabled ? Ui.Muted : Checked ? theme.Accent : Ui.Navy;
            var face=Rectangle.Inflate(ClientRectangle,-1,-1);
            if (isSwitch)
            {
                int h=DeviceDpi*20/96, w=DeviceDpi*36/96;
                var track=new Rectangle(face.Left,face.Top+(face.Height-h)/2,w,h);
                HistoryUi.FillRound(e.Graphics,track,h/2,Checked ? theme.Accent : Ui.Muted);
                int dot=h-6;
                HistoryUi.FillRound(e.Graphics,new Rectangle(Checked ? track.Right-dot-3 : track.Left+3,track.Top+3,dot,dot),dot/2,Color.White);
                face=Rectangle.FromLTRB(face.Left+SwitchLabelOffset,face.Top,face.Right,face.Bottom);
            }
            else HistoryUi.FillRound(e.Graphics,face,Math.Max(4,DeviceDpi*7/96),background,Checked ? theme.Accent : theme.Border);
            TextRenderer.DrawText(e.Graphics,Text,Font,face,foreground,HistoryUi.TextFlags|
                (isSwitch ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(face,-3,-3));
        }
    }

    internal sealed class HistoryCard : TableLayoutPanel
    {
        private readonly HistoryUi theme;
        internal HistoryCard(HistoryUi theme)
        {
            this.theme=theme;
            BackColor=theme.Surface;
            SetStyle(ControlStyles.OptimizedDoubleBuffer,true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (theme.Modern)
                HistoryUi.FillRound(e.Graphics,Rectangle.Inflate(ClientRectangle,-1,-1),10,theme.Card,theme.Border);
            else ControlPaint.DrawBorder(e.Graphics,ClientRectangle,theme.Border,ButtonBorderStyle.Solid);
        }
    }

    internal class HistoryTable : ListView
    {
        private readonly ImageList rowSpacing=new ImageList();
        private readonly ImageList thumbnailSpacing=new ImageList();
        private readonly HistoryUi theme;
        private readonly bool folderTable;
        private int[] minimumColumnWidths=Array.Empty<int>();
        private int fillColumn=-1;

        internal HistoryTable(HistoryUi theme,bool folderTable)
        {
            this.theme=theme;
            this.folderTable=folderTable;
            BorderStyle=theme.Modern ? BorderStyle.None : BorderStyle.FixedSingle;
            BackColor=SystemColors.Window;
            ForeColor=theme.Modern ? Ui.Navy : SystemColors.WindowText;
            Font=Ui.Body;
            DoubleBuffered=true;
            OwnerDraw=theme.Modern;
            if (theme.Modern)
            {
                rowSpacing.ImageSize=new Size(1,Math.Max(20,DeviceDpi*(folderTable ? 32 : 30)/96));
                SmallImageList=rowSpacing;
            }
        }

        protected void SetThumbnailRowHeight(bool enabled)
        {
            OwnerDraw=theme.Modern || enabled;
            if (enabled)
                thumbnailSpacing.ImageSize=new Size(1,Math.Min(256,Math.Max(20,DeviceDpi*100/96)));
            SmallImageList=enabled ? thumbnailSpacing : theme.Modern ? rowSpacing : null;
            // Native report views can retain the previous larger row height even after
            // the image list is removed. Recreate the view with the desired metrics.
            if (IsHandleCreated) RecreateHandle();
            Invalidate();
        }

        private int ReservedWidth
        {
            get { return SystemInformation.VerticalScrollBarWidth+(theme.Modern ? 0 : SystemInformation.BorderSize.Width*2); }
        }

        internal int MinimumTableWidth
        {
            get
            {
                int width=ReservedWidth;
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
            int available=Width-ReservedWidth;
            for (int i=0;i<Columns.Count;i++)
                if (i!=fillColumn) available-=Columns[i].Width;
            int width=Math.Max(minimumColumnWidths[fillColumn],available);
            if (Columns[fillColumn].Width!=width) Columns[fillColumn].Width=width;
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            PaintCell(e.Graphics,e.Bounds,e.Header.Text,theme.Soft,Ui.Muted,8);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            // With HideSelection off, native custom-draw flags can mark unselected rows as selected.
            // Paint the whole row here because hover redraws may omit the subitem notifications.
            bool selected=SelectedIndices.Contains(e.ItemIndex);
            Color background=selected ? theme.Selected : Color.White;
            int left=e.Bounds.Left;
            for (int index=0;index<Columns.Count;index++)
            {
                int width=Columns[index].Width;
                var cell=new Rectangle(left,e.Bounds.Top,width,e.Bounds.Height);
                if (cell.IntersectsWith(ClientRectangle))
                    PaintItemCell(e.Graphics,cell,index<e.Item.SubItems.Count ? e.Item.SubItems[index].Text : "",index,background,e.ItemIndex);
                left+=width;
            }
            if (selected)
                using (var accent=new SolidBrush(theme.Accent))
                    e.Graphics.FillRectangle(accent,e.Bounds.Left,e.Bounds.Top,3,e.Bounds.Height-1);

            if (Focused && ShowFocusCues && FocusedItem?.Index==e.ItemIndex)
            {
                var focus=Rectangle.FromLTRB(e.Bounds.Left,e.Bounds.Top,left,e.Bounds.Bottom);
                ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(focus,-2,-2));
            }
        }

        protected virtual void PaintItemCell(Graphics graphics,Rectangle bounds,string value,int column,Color background,int row)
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
            HistoryUi.FillRound(graphics,chip,5,highlight ? theme.Badge : theme.Soft);
            TextRenderer.DrawText(graphics,value,Font,chip,highlight ? theme.Accent : Ui.Muted,
                HistoryUi.TextFlags|TextFormatFlags.HorizontalCenter);
        }

        private void PaintCell(Graphics graphics,Rectangle bounds,string text,Color background,Color foreground,int padding)
        {
            using (var brush=new SolidBrush(background)) graphics.FillRectangle(brush,bounds);
            using (var pen=new Pen(theme.Line)) graphics.DrawLine(pen,bounds.Left,bounds.Bottom-1,bounds.Right,bounds.Bottom-1);
            TextRenderer.DrawText(graphics,text,Font,Rectangle.Inflate(bounds,-padding,0),foreground,HistoryUi.TextFlags);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                rowSpacing.Dispose();
                thumbnailSpacing.Dispose();
            }
        }
    }
}

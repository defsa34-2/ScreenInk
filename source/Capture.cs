using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ScreenInk
{
    internal static class CaptureOutput
    {
        // A non-responsive external window may keep PrintWindow blocked.
        // Allow at most one outstanding request, with a bounded wait on the UI thread.
        private static int printing;
        private static Bitmap TryWindow(IntPtr window,Rectangle area)
        {
            if (Interlocked.CompareExchange(ref printing,1,0)!=0) return null;
            var request=Task.Run(delegate
            {
                try { return Native.RenderWindow(window,area); }
                catch (Exception ex) when (ex is ArgumentException || ex is OutOfMemoryException || ex is System.Runtime.InteropServices.ExternalException)
                { return null; }
                finally { Interlocked.Exchange(ref printing,0); }
            });
            if (request.Wait(650)) return request.Result;
            request.ContinueWith(t=>t.Result?.Dispose(),TaskContinuationOptions.OnlyOnRanToCompletion);
            return null;
        }
        internal static Bitmap Take(Rectangle area,IntPtr window,Action<Graphics,Rectangle,IntPtr> paintInk,out bool usedScreen)
        {
            Native.DwmFlush();
            var bmp=window==IntPtr.Zero ? null : TryWindow(window,area);
            usedScreen=bmp==null;
            if (usedScreen) bmp=Native.Grab(area);
            try
            {
                using (var g=Graphics.FromImage(bmp))
                {
                    g.TranslateTransform(-area.X,-area.Y); paintInk(g,area,window);
                }
                return bmp;
            }
            catch { bmp.Dispose(); throw; }
        }
        internal static void Copy(Bitmap bmp)
        {
            using (var png=new MemoryStream())
                Clipboard.SetDataObject(ClipboardData(bmp,png),true,8,75);
        }
        internal static DataObject ClipboardData(Bitmap bmp,MemoryStream png)
        {
            bmp.Save(png,ImageFormat.Png); png.Position=0;
            var data=new DataObject();
            data.SetData(DataFormats.Bitmap,true,bmp); data.SetData("PNG",false,png);
            return data;
        }
        internal static void WritePng(Bitmap bmp,string path)
        {
            SavePng(bmp,path,true);
        }

        internal static bool TryWriteNewPng(Bitmap bmp,string path)
        {
            if (File.Exists(path)) return false;
            try { SavePng(bmp,path,false); return true; }
            catch (IOException) when (File.Exists(path)) { return false; }
        }

        private static void SavePng(Bitmap bmp,string path,bool replaceExisting)
        {
            string folder=Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using (var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                { bmp.Save(stream,ImageFormat.Png); stream.Flush(true); }
                if (replaceExisting && File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        internal static string NewName()
        {
            return "ScreenInk_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N").Substring(0,6)+".png";
        }
        internal static string Deliver(Bitmap bmp,Settings settings,List<string> errors)
        {
            var done=new List<string>();
            if (settings.Output!=OutputMode.Clipboard)
            {
                try { string path=Path.Combine(settings.Folder,NewName()); WritePng(bmp,path); done.Add(path); }
                catch (Exception ex) { errors.Add("ファイル保存に失敗しました。\n"+ex.Message); }
            }
            if (settings.Output!=OutputMode.File)
            {
                try { Copy(bmp); done.Add("クリップボードにコピー済み"); }
                catch (Exception ex) { errors.Add("クリップボードへのコピーに失敗しました。\n"+ex.Message); }
            }
            return string.Join("  /  ",done);
        }
    }

    internal class PreviewViewport : Panel
    {
        private Bitmap image;
        private Bitmap scaledPreview;
        private const long MaxCachedPreviewPixels=16L*1024*1024;
        protected Bitmap Image { get { return image; } }
        private bool fit;
        private bool fitWidth;
        internal double ScaleFactor { get; private set; } = 1;
        internal bool FitsWidth { get { return fit && fitWidth; } }
        internal bool FitsWindow { get { return fit && !fitWidth; } }
        internal event Action ScaleChanged;

        internal PreviewViewport(Bitmap image)
        {
            this.image=image;
            AutoScroll=true;
            DoubleBuffered=true;
            ResizeRedraw=true;
            BackColor=Ui.Navy;
        }

        internal void SetImage(Bitmap next)
        {
            Point scroll=AutoScrollPosition;
            ReleaseScaledPreview();
            image=next;
            if (fit) UpdateFit();
            else AutoScrollMinSize=ScaledSize();
            AutoScrollPosition=new Point(-scroll.X,-scroll.Y);
            RefreshScale();
        }

        internal void Fit()
        {
            fit=true;
            fitWidth=false;
            AutoScrollMinSize=Size.Empty;
            AutoScrollPosition=Point.Empty;
            UpdateFit();
        }

        internal void FitWidth()
        {
            fit=true;
            fitWidth=true;
            AutoScrollPosition=Point.Empty;
            UpdateFit();
        }

        internal void SetScale(double scale)
        {
            var previous=ImageBounds();
            double centerX=(ClientSize.Width/2.0-previous.Left)/ScaleFactor;
            double centerY=(ClientSize.Height/2.0-previous.Top)/ScaleFactor;
            fit=false;
            ScaleFactor=scale;
            AutoScrollMinSize=ScaledSize();
            AutoScrollPosition=new Point(
                Math.Max(0,(int)Math.Round(centerX*scale-ClientSize.Width/2.0)),
                Math.Max(0,(int)Math.Round(centerY*scale-ClientSize.Height/2.0)));
            RefreshScale();
        }

        private void UpdateFit()
        {
            if (image==null) return;
            if (fitWidth)
            {
                int width=Math.Max(1,Width);
                if ((double)image.Height*width/image.Width>ClientSize.Height)
                    width=Math.Max(1,width-SystemInformation.VerticalScrollBarWidth);
                ScaleFactor=width/(double)image.Width;
                Size size=ScaledSize();
                AutoScrollMinSize=new Size(0,size.Height);
                RefreshScale();
                return;
            }
            ScaleFactor=Math.Min(Math.Max(1,ClientSize.Width)/(double)image.Width,
                Math.Max(1,ClientSize.Height)/(double)image.Height);
            RefreshScale();
        }

        private void RefreshScale()
        {
            Invalidate();
            ScaleChanged?.Invoke();
        }

        private Size ScaledSize()
        {
            if (image==null) return Size.Empty;
            return new Size(Math.Max(1,(int)Math.Round(image.Width*ScaleFactor)),
                Math.Max(1,(int)Math.Round(image.Height*ScaleFactor)));
        }

        protected Rectangle ImageBounds()
        {
            Size size=ScaledSize();
            Point scroll=AutoScrollPosition;
            return new Rectangle(new Point(scroll.X+Math.Max(0,(ClientSize.Width-size.Width)/2),
                scroll.Y+Math.Max(0,(ClientSize.Height-size.Height)/2)),size);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (fit) UpdateFit();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            var state=e.Graphics.Save();
            try
            {
                if (image!=null) e.Graphics.ExcludeClip(ImageBounds());
                Ui.PaintCheckerboard(e.Graphics,e.ClipRectangle,preview:true);
            }
            finally { e.Graphics.Restore(state); }
        }

        private void ReleaseScaledPreview()
        {
            scaledPreview?.Dispose();
            scaledPreview=null;
        }

        private Bitmap ScaledPreview(Size size)
        {
            if (ScaleFactor>=1 || (long)size.Width*size.Height>MaxCachedPreviewPixels)
            {
                ReleaseScaledPreview();
                return null;
            }
            if (scaledPreview!=null && scaledPreview.Size==size) return scaledPreview;
            ReleaseScaledPreview();
            try
            {
                scaledPreview=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
                using (var graphics=Graphics.FromImage(scaledPreview))
                {
                    graphics.CompositingMode=CompositingMode.SourceCopy;
                    DrawScaledImage(graphics,new Rectangle(Point.Empty,size),InterpolationMode.HighQualityBicubic);
                }
                return scaledPreview;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is OutOfMemoryException ||
                ex is System.Runtime.InteropServices.ExternalException)
            {
                ReleaseScaledPreview();
                return null;
            }
        }

        private void DrawScaledImage(Graphics graphics,Rectangle destination,InterpolationMode interpolation)
        {
            graphics.InterpolationMode=interpolation;
            graphics.PixelOffsetMode=PixelOffsetMode.Half;
            using (var attributes=new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                graphics.DrawImage(image,destination,0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
            }
        }

        protected virtual bool FastPreview { get { return false; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (image==null) return;
            var destination=ImageBounds();
            if (ScaleFactor==1)
            {
                ReleaseScaledPreview();
                e.Graphics.DrawImageUnscaled(image,destination.Location);
                return;
            }
            var preview=ScaledPreview(destination.Size);
            if (preview!=null) e.Graphics.DrawImageUnscaled(preview,destination.Location);
            else DrawScaledImage(e.Graphics,destination,ScaleFactor>1 ? InterpolationMode.NearestNeighbor :
                FastPreview ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseScaledPreview();
            base.Dispose(disposing);
        }
    }

    internal sealed class PreviewForm : Form
    {
        private Bitmap bitmap;
        private readonly HistoryUi theme;
        private readonly PreviewInkViewport viewport;
        private readonly Label dimensions=Ui.Text("",10);
        private readonly SplitContainer panes;
        private readonly CaptureHistory history;
        private readonly List<CaptureHistoryEntry> historyEntries;
        private readonly Label historyCount=Ui.Text("",10,true);
        private HistoryListView historyList;
        private readonly HashSet<string> checkedForExcel=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private CaptureHistoryEntry currentEntry;
        private Button deleteButton,excelButton,batchButton;
        private readonly ContextMenuStrip batchMenu;
        private ContextMenuStrip historyFolderMenu;
        private readonly Label checkedCount=Ui.Text("",9,true);
        private readonly Label editState=Ui.Text("未保存の編集",9,true);
        private readonly Button copyButton,saveButton,saveEditsButton,undoButton;
        private readonly Button penMode,cropMode,applyCropButton,cancelCropButton;
        private readonly ToolTip editorTips=new ToolTip();
        private readonly FlowLayoutPanel penToolbar,penOptions,cropOptions;
        private readonly ComboBox shapeChoice,colorChoice,widthChoice;
        private Settings penSettings;
        private bool synchronizingHistory,historySelectionQueued,resolvingEdits;
        private static readonly double[] ZoomLevels={.01,.02,.05,.1,.125,.25,.33,.5,.67,.75,1,1.25,1.5,2,3,4,6,8,12,16,24,32};
        private readonly Label status;
        private readonly FlowLayoutPanel header;
        private readonly string folder;
        internal Action<int> PersistHistoryRetentionDays { private get; set; }
        internal PreviewForm(Bitmap bmp,string result,string folder,CaptureHistory history,bool scrolling,
            CaptureHistoryEntry selectedEntry,HistoryUi appearance)
        {
            theme=appearance ?? HistoryUi.Green;
            bitmap=bmp; this.folder=folder; this.history=history; currentEntry=selectedEntry;
            historyEntries=new List<CaptureHistoryEntry>(history.Snapshot());
            Text="ScreenInk  |  キャプチャ履歴"; Icon=Ui.AppIcon(); Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterScreen; ClientSize=new Size(970,610); MinimumSize=new Size(665,410);
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty,BackColor=theme.Surface };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
            var imagePanel=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Margin=Padding.Empty,
                BackColor=theme.Surface };
            imagePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            imagePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            imagePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            // Reserve a dedicated row so toolbar children and partial repaints cannot cover the preview separator.
            imagePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,1));
            imagePanel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            imagePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,47));
            viewport=new PreviewInkViewport(bitmap) { Dock=DockStyle.Fill, Margin=Padding.Empty };
            var smaller=theme.Button("−",delegate { StepZoom(false); });
            var larger=theme.Button("＋",delegate { StepZoom(true); });
            smaller.AccessibleName="縮小"; larger.AccessibleName="拡大";
            var zoomChoice=PenChoice("表示倍率",76);
            int[] presets={25,50,75,100,125,150,200,400};
            zoomChoice.Items.Add("100%");
            foreach (int percent in presets) zoomChoice.Items.Add(percent+"%");
            zoomChoice.Items.Add("幅に合わせる");
            zoomChoice.DropDownWidth=134;
            zoomChoice.SelectedIndex=0;
            zoomChoice.SelectionChangeCommitted+=delegate
            {
                int index=zoomChoice.SelectedIndex;
                if (index==presets.Length+1) viewport.FitWidth();
                else if (index>0) viewport.SetScale(presets[index-1]/100d);
            };
            var fitWindow=new HistoryToggle(theme,false) { Text="ウィンドウに合わせる  OFF",Name="fitPreviewWindow",
                AccessibleName="ウィンドウに合わせる",Appearance=Appearance.Button,AutoSize=true,
                FlatStyle=theme.Modern ? FlatStyle.Flat : FlatStyle.Standard,
                MinimumSize=new Size(174,33),Padding=new Padding(6,1,6,1),Anchor=AnchorStyles.Left,Cursor=Cursors.Hand };
            if (theme.Modern) fitWindow.FlatAppearance.BorderSize=0;
            fitWindow.Click+=delegate
            {
                if (fitWindow.Checked) viewport.Fit();
                else viewport.SetScale(viewport.ScaleFactor);
            };
            viewport.ScaleChanged+=delegate
            {
                double scale=viewport.ScaleFactor;
                fitWindow.Checked=viewport.FitsWindow;
                fitWindow.Text=viewport.FitsWindow ? "ウィンドウに合わせる  ON" : "ウィンドウに合わせる  OFF";
                zoomChoice.Items[0]=(scale*100).ToString("0.#")+"%";
                zoomChoice.SelectedIndex=0;
                smaller.Enabled=scale>ZoomLevels[0]+0.00001;
                larger.Enabled=scale<ZoomLevels[ZoomLevels.Length-1]-0.00001;
            };
            dimensions.Text=bmp==null ? "" : bmp.Width+" × "+bmp.Height+" px";
            dimensions.ForeColor=Ui.Muted;
            dimensions.AutoSize=false;
            dimensions.Size=new Size(TextRenderer.MeasureText("99999 × 99999 px",dimensions.Font).Width+4,33);
            fitWindow.AutoSize=false;
            fitWindow.Size=new Size(Math.Max(174,TextRenderer.MeasureText(fitWindow.Text,Font).Width+20),33);
            header=theme.Tools(theme.Group(smaller,zoomChoice,larger),
                fitWindow,dimensions);
            header.Padding=new Padding(10,5,8,2);
            header.AutoSize=false;
            header.Dock=DockStyle.Fill;
            imagePanel.Controls.Add(header,0,0);
            header.Enabled=bmp!=null;

            penMode=theme.Button("描画",SelectDrawMode);
            penMode.Name="previewPenMode";
            penMode.AutoSize=false;
            penMode.Size=new Size(78,33);
            HistoryUi.SetEditorIcon(penMode,HistoryUi.EditorIcon.Pen);
            editorTips.SetToolTip(penMode,"描画（フリーハンド・図形）");
            cropMode=theme.Button("トリミング",delegate
            {
                if (currentEntry==null) return;
                viewport.CropEnabled=true;
                UpdatePenToolbar();
            });
            cropMode.Name="previewCropMode";
            cropMode.AutoSize=false;
            cropMode.Size=new Size(114,33);
            HistoryUi.SetEditorIcon(cropMode,HistoryUi.EditorIcon.Crop);
            editorTips.SetToolTip(cropMode,"トリミング（画像の切り抜き）");
            applyCropButton=theme.Button("適用",delegate
            {
                try { viewport.ApplyCrop(); }
                catch (Exception ex) when (ex is ArgumentException || ex is OutOfMemoryException ||
                    ex is System.Runtime.InteropServices.ExternalException)
                { ShowError("トリミングできませんでした。\n"+ex.Message); }
                UpdatePenToolbar();
            },true);
            applyCropButton.Name="applyPreviewCrop";
            cancelCropButton=theme.Button("キャンセル",delegate
            {
                viewport.CropEnabled=false;
                UpdatePenToolbar();
            });
            cancelCropButton.Name="cancelPreviewCrop";
            shapeChoice=PenChoice("描画ツール",116);
            shapeChoice.Name="previewEditTool";
            shapeChoice.Items.AddRange(Ink.ShapeNames);
            shapeChoice.SelectedIndexChanged+=delegate
            {
                int index=shapeChoice.SelectedIndex;
                if (index<0) return;
                viewport.Shape=(PenShape)index;
                UpdatePenToolbar();
            };
            colorChoice=PenChoice("色",50);
            colorChoice.DropDownWidth=108;
            colorChoice.DrawMode=DrawMode.OwnerDrawFixed;
            colorChoice.DrawItem+=DrawPenColor;
            colorChoice.SelectedIndexChanged+=delegate
            {
                if (colorChoice.SelectedIndex<0) return;
                penSettings.ColorIndex=colorChoice.SelectedIndex;
                viewport.RefreshPenCursor();
            };
            widthChoice=PenChoice("太さ",61);
            widthChoice.SelectedIndexChanged+=delegate
            {
                if (widthChoice.SelectedIndex<0) return;
                penSettings.WidthIndex=widthChoice.SelectedIndex;
                viewport.RefreshPenCursor();
            };
            undoButton=theme.Button("",delegate { viewport.Undo(); });
            undoButton.Name="undoPreviewEdit";
            undoButton.AccessibleName="元に戻す";
            undoButton.AutoSize=false;
            undoButton.Size=new Size(39,33);
            HistoryUi.SetEditorIcon(undoButton,HistoryUi.EditorIcon.Undo);
            editorTips.SetToolTip(undoButton,"元に戻す（Ctrl+Z）");
            saveEditsButton=theme.Button("編集版を履歴に保存",delegate { SaveEdits(); },true);
            saveEditsButton.Name="saveHistoryEdits";
            var modes=theme.Group(penMode,cropMode);
            penOptions=theme.Tools(shapeChoice,colorChoice,widthChoice);
            cropOptions=theme.Tools(applyCropButton,cancelCropButton);
            penOptions.WrapContents=cropOptions.WrapContents=false;
            penOptions.Font=cropOptions.Font=Font;
            var optionSlot=new Panel { Margin=Padding.Empty,Anchor=AnchorStyles.Left };
            Size penSize=penOptions.GetPreferredSize(Size.Empty),cropSize=cropOptions.GetPreferredSize(Size.Empty);
            optionSlot.Size=new Size(Math.Max(penSize.Width,cropSize.Width),Math.Max(37,Math.Max(penSize.Height,cropSize.Height)));
            penOptions.AutoSize=cropOptions.AutoSize=false;
            penOptions.Dock=cropOptions.Dock=DockStyle.Fill;
            optionSlot.Controls.Add(penOptions);
            optionSlot.Controls.Add(cropOptions);
            var editTools=theme.Group(optionSlot);
            var actions=theme.Group(undoButton,saveEditsButton);
            penToolbar=theme.Tools(modes,editTools,actions);
            penToolbar.AutoSize=false;
            penToolbar.Dock=DockStyle.Fill;
            penToolbar.Padding=new Padding(10,0,8,3);
            editState.ForeColor=Color.SaddleBrown;
            editState.AutoSize=false;
            editState.Size=new Size(TextRenderer.MeasureText("未保存の編集",editState.Font).Width+10,24);
            editState.TextAlign=ContentAlignment.MiddleCenter;
            editState.Text="";
            imagePanel.Controls.Add(penToolbar,0,1);
            viewport.EditsChanged+=UpdatePenToolbar;
            ConfigurePen(Settings.Defaults(),PenShape.Freehand);
            UpdatePenToolbar();

            TableLayoutPanel historyPanel=BuildHistoryList();
            int toolsWidth=historyPanel.GetControlFromPosition(0,1).GetPreferredSize(Size.Empty).Width;
            int historyMinimumWidth=Math.Max(historyList.MinimumTableWidth,toolsWidth)+historyPanel.Padding.Horizontal;
            const int splitterWidth=7, previewMinimumWidth=355;
            int minimumWidth=historyMinimumWidth+previewMinimumWidth+splitterWidth+Width-ClientSize.Width;
            MinimumSize=new Size(Math.Max(MinimumSize.Width,minimumWidth),MinimumSize.Height);
            panes=new SplitContainer { Dock=DockStyle.Fill,Size=ClientSize,SplitterWidth=splitterWidth,FixedPanel=FixedPanel.Panel1,
                Panel1MinSize=historyMinimumWidth,Panel2MinSize=previewMinimumWidth,
                SplitterDistance=Math.Max(360,historyMinimumWidth),BackColor=theme.Soft };
            panes.Panel1.BackColor=theme.Surface;
            panes.Panel2.BackColor=theme.Surface;
            panes.Paint+=(sender,e)=>
            {
                Rectangle grip=panes.SplitterRectangle;
                HistoryUi.FillRound(e.Graphics,new Rectangle(grip.Left+(grip.Width-3)/2,grip.Top+grip.Height/2-14,3,28),1,theme.Border);
            };
            panes.Panel1.Controls.Add(historyPanel);
            panes.Panel2.Controls.Add(imagePanel);
            imagePanel.Controls.Add(new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty, BackColor=theme.Border },0,2);
            imagePanel.Controls.Add(viewport,0,3);
            layout.Controls.Add(panes,0,0);
            string initialStatus=bmp==null ? "撮影するか、過去のフォルダーを追加してください。" : result;
            if (selectedEntry!=null && string.IsNullOrEmpty(initialStatus)) initialStatus=HistoryStatus(selectedEntry);
            status=new Label { AutoEllipsis=true, Text=initialStatus, Dock=DockStyle.Fill,Height=24,
                ForeColor=Ui.Muted,TextAlign=ContentAlignment.MiddleLeft };
            status.Padding=new Padding(6,0,0,0);
            status.Font=HistoryUi.Small;
            copyButton=theme.Button("画像をコピー",delegate { TryCopy(); });
            saveButton=theme.Button("PNGで保存…",delegate { SaveAs(); });
            copyButton.Enabled=saveButton.Enabled=bmp!=null;
            deleteButton=theme.Button("画像を削除…",DeleteSelectedImage,danger:true);
            deleteButton.Name="deleteHistoryImage";
            deleteButton.Enabled=currentEntry!=null;
            var imageActions=new TableLayoutPanel { Dock=DockStyle.Fill,Margin=Padding.Empty,
                Padding=new Padding(4,5,3,3),ColumnCount=3,RowCount=1,BackColor=theme.Surface };
            imageActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            imageActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            imageActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            imageActions.Controls.Add(status,0,0);
            imageActions.Controls.Add(editState,1,0);
            var singleImageTools=theme.Tools(copyButton,saveButton,deleteButton);
            singleImageTools.WrapContents=false;
            imageActions.Controls.Add(singleImageTools,2,0);
            imageActions.Paint+=(sender,e)=>theme.Separator(e.Graphics,imageActions.ClientRectangle,true);
            imagePanel.Controls.Add(imageActions,0,4);

            excelButton=theme.Button("Excelに出力…",ExportHistoryToExcel,true);
            excelButton.Name="exportHistoryToExcel";
            batchButton=theme.Button("一括操作 ▾",OpenBatchMenu);
            batchButton.Name="batchHistoryActions";
            batchMenu=new ContextMenuStrip();
            batchMenu.Items.Add("PNGで一括保存…",null,SaveCheckedImages);
            batchMenu.Items.Add("一括削除…",null,DeleteCheckedImages).ForeColor=Color.Firebrick;
            var footer=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,
                Padding=new Padding(10,6,8,4),Margin=Padding.Empty,BackColor=theme.Surface };
            footer.Paint+=(sender,e)=>theme.Separator(e.Graphics,footer.ClientRectangle,true);
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var closeButton=theme.Button("閉じる",delegate { Close(); });
            closeButton.Name="closePreview";
            closeButton.Anchor=AnchorStyles.Right;
            var outputTools=theme.Tools(checkedCount,excelButton,batchButton);
            outputTools.Anchor=AnchorStyles.Left;
            outputTools.Dock=DockStyle.None;
            footer.Controls.Add(outputTools,0,0);
            footer.Controls.Add(closeButton,1,0);
            layout.Controls.Add(footer,0,1);
            Controls.Add(layout);
            Action sizeToolbars=delegate
            {
                int headerHeight=ToolbarHeight(header,imagePanel.ClientSize.Width);
                int editHeight=ToolbarHeight(penToolbar,imagePanel.ClientSize.Width);
                if (imagePanel.RowStyles[0].Height!=headerHeight) imagePanel.RowStyles[0].Height=headerHeight;
                if (imagePanel.RowStyles[1].Height!=editHeight) imagePanel.RowStyles[1].Height=editHeight;
            };
            imagePanel.SizeChanged+=delegate { sizeToolbars(); };
            Shown+=delegate { sizeToolbars(); };
            sizeToolbars();
            UpdateExcelChecks();
            if (scrolling) viewport.FitWidth(); else viewport.Fit();
        }
        private static int ToolbarHeight(FlowLayoutPanel toolbar,int width)
        {
            int available=Math.Max(1,width-toolbar.Padding.Horizontal);
            int rowWidth=0,rowHeight=0,total=toolbar.Padding.Vertical;
            foreach (Control control in toolbar.Controls)
            {
                Size size=control.AutoSize ? control.GetPreferredSize(Size.Empty) : control.Size;
                int outerWidth=size.Width+control.Margin.Horizontal;
                int outerHeight=size.Height+control.Margin.Vertical;
                if (rowWidth>0 && rowWidth+outerWidth>available)
                {
                    total+=rowHeight;
                    rowWidth=rowHeight=0;
                }
                rowWidth+=outerWidth;
                rowHeight=Math.Max(rowHeight,outerHeight);
            }
            return total+rowHeight+2;
        }

        internal int HistoryPaneWidth { get { return panes.SplitterDistance; } }

        internal void RestoreHistoryPaneWidth(int width)
        {
            panes.SplitterDistance=Math.Max(panes.Panel1MinSize,Math.Min(width,
                panes.Width-panes.Panel2MinSize-panes.SplitterWidth));
        }

        private void SelectDrawMode(object sender,EventArgs e)
        {
            viewport.CropEnabled=false;
            UpdatePenToolbar();
        }

        private ComboBox PenChoice(string label,int width)
        {
            return new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=width,FlatStyle=theme.Modern ? FlatStyle.Flat : FlatStyle.Standard,
                BackColor=Color.White,ForeColor=Ui.Navy,Anchor=AnchorStyles.Left,AccessibleName=label };
        }

        internal void ConfigurePen(Settings settings,PenShape shape)
        {
            penSettings=settings.Copy();
            viewport.PenSettings=penSettings;
            shapeChoice.SelectedIndex=(int)shape;
            colorChoice.Items.Clear();
            colorChoice.Items.AddRange(penSettings.Colors);
            colorChoice.SelectedIndex=settings.ColorIndex;
            widthChoice.Items.Clear();
            foreach (int width in penSettings.Widths) widthChoice.Items.Add(width+" px");
            widthChoice.SelectedIndex=settings.WidthIndex;
        }

        private void DrawPenColor(object sender,DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index<0) return;
            string label=(string)colorChoice.Items[e.Index];
            var swatch=new Rectangle(e.Bounds.Left+3,e.Bounds.Top+3,13,Math.Max(1,e.Bounds.Height-7));
            using (var brush=new SolidBrush(ColorTranslator.FromHtml(label))) e.Graphics.FillRectangle(brush,swatch);
            e.Graphics.DrawRectangle(Pens.DimGray,swatch);
            var textBounds=Rectangle.FromLTRB(swatch.Right+5,e.Bounds.Top,e.Bounds.Right,e.Bounds.Bottom);
            if ((e.State&DrawItemState.ComboBoxEdit)==0)
                TextRenderer.DrawText(e.Graphics,label,e.Font,textBounds,e.ForeColor,TextFormatFlags.VerticalCenter);
            e.DrawFocusRectangle();
        }

        private void UpdatePenToolbar()
        {
            bool canEdit=currentEntry!=null;
            penToolbar.Enabled=canEdit;
            bool cropping=canEdit && viewport.CropEnabled;
            viewport.PenEnabled=canEdit && !cropping;
            HistoryUi.SelectMode(penMode,canEdit && !cropping);
            HistoryUi.SelectMode(cropMode,cropping);
            penOptions.Visible=!cropping;
            penOptions.Enabled=canEdit && !cropping;
            cropOptions.Visible=cropping;
            applyCropButton.Enabled=cropping && viewport.CanCrop;
            undoButton.Enabled=canEdit && viewport.HasEdits;
            editState.Text=undoButton.Enabled ? "未保存の編集" : "";
            saveEditsButton.Enabled=undoButton.Enabled && !cropping;
            Size size=viewport.ImageSize;
            dimensions.Text=size.IsEmpty ? "" : size.Width+" × "+size.Height+" px";
        }

        private TableLayoutPanel BuildHistoryList()
        {
            var panel=new TableLayoutPanel { Dock=DockStyle.Fill,RowCount=3,ColumnCount=1,Margin=Padding.Empty,Padding=new Padding(10,5,8,0),BackColor=theme.Surface };
            panel.Name="historyPanel";
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            historyCount.Text="履歴（"+historyEntries.Count+"件）";
            panel.Controls.Add(historyCount,0,0);

            historyFolderMenu=new ContextMenuStrip();
            historyFolderMenu.Items.Add("フォルダー管理…",null,ManageHistoryFolders).Name="manageHistoryFolders";
            historyFolderMenu.Items.Add("保存場所を開く",null,OpenHistoryFolder).Name="openHistoryFolder";
            var foldersButton=theme.Button("履歴フォルダー ▾",delegate(object sender,EventArgs e)
            {
                var button=(Button)sender;
                historyFolderMenu.Show(button,new Point(0,button.Height),ToolStripDropDownDirection.BelowRight);
            });
            foldersButton.Name="historyFolderMenuButton";
            foldersButton.ContextMenuStrip=historyFolderMenu;
            var importFolder=theme.Button("画像を取り込む…",ImportImageFolder);
            importFolder.Name="importImageFolder";
            var thumbnailMode=theme.Button("サムネイル",delegate(object sender,EventArgs e)
            {
                ChangeHistoryDisplay((Button)sender);
            });
            thumbnailMode.Name="historyThumbnailMode";
            thumbnailMode.AutoSize=false;
            thumbnailMode.Size=new Size(Math.Max(88,TextRenderer.MeasureText("サムネイル",Font).Width+18),33);
            HistoryUi.SelectMode(thumbnailMode,false);
            var folderTools=theme.Tools(foldersButton,importFolder,thumbnailMode);
            folderTools.WrapContents=false;
            folderTools.Padding=new Padding(0,0,0,6);
            panel.Controls.Add(folderTools,0,1);

            historyList=new HistoryListView(theme)
            {
                View=View.Details, VirtualMode=true, FullRowSelect=true, MultiSelect=false,
                HideSelection=false, ShowItemToolTips=true, Dock=DockStyle.Fill, Margin=Padding.Empty,
                AccessibleName="キャプチャ履歴", AllowDrop=true,
                AccessibleDescription="PNG、JPG、JPEGや画像フォルダーをドロップして取り込めます。"
            };
            historyList.ThumbnailPath=index=>index>=0 && index<historyEntries.Count ? historyEntries[index].FilePath : null;
            historyList.DragEnter+=OnHistoryDragEnter;
            historyList.DragDrop+=OnHistoryDragDrop;
            historyList.Columns.Add("☐ 選択",66);
            historyList.ColumnClick+=delegate(object sender,ColumnClickEventArgs e)
            {
                if (e.Column==0) SetAllExcelChecks(checkedForExcel.Count<historyEntries.Count);
            };
            historyList.Columns.Add("撮影日時",106);
            historyList.Columns.Add("画像サイズ",85);
            historyList.Columns.Add("版",38);
            historyList.SizeColumns(2,"☑ 選択","12/25 23:59:59","99999 × 99999","999");
            historyList.ExportCheckToggled+=ToggleExcelCheck;
            historyList.ExportCheckAllRequested+=delegate { SetAllExcelChecks(true); };
            historyList.RetrieveVirtualItem+=(sender,e)=>
            {
                if (e.ItemIndex>=historyEntries.Count) { e.Item=new ListViewItem(); return; }
                var entry=historyEntries[e.ItemIndex];
                e.Item=new ListViewItem(new[] { checkedForExcel.Contains(entry.FilePath) ? "☑" : "☐",
                    entry.CapturedAt.ToString("MM/dd HH:mm:ss"),
                    entry.Size.IsEmpty ? "—" : entry.Size.Width+" × "+entry.Size.Height,
                    entry.EditNumber==0 ? "元" : entry.EditNumber.ToString("000") });
                e.Item.ToolTipText=entry.FilePath;
            };
            historyList.VirtualListSize=historyEntries.Count;
            historyList.SelectedIndexChanged+=OnHistorySelectionChanged;
            historyList.MouseClick+=(sender,args)=>
            {
                var item=historyList.GetItemAt(args.X,args.Y);
                if (item!=null && item.Index>=0 && item.Index<historyEntries.Count &&
                    historyEntries[item.Index]==currentEntry && currentEntry.IsMissing())
                    SelectHistoryIndex(item.Index);
            };
            Shown+=delegate { RefreshHistoryList(); };
            panel.Controls.Add(historyList,0,2);
            return panel;
        }

        private void ChangeHistoryDisplay(Button thumbnailMode)
        {
            bool thumbnails=!historyList.ThumbnailMode;
            synchronizingHistory=true;
            try { historyList.ThumbnailMode=thumbnails; }
            finally { synchronizingHistory=false; }
            thumbnailMode.AccessibleDescription=thumbnails ? "サムネイル表示中。押すと一覧表示に戻ります。" : "一覧表示中。押すとサムネイル表示に切り替わります。";
            HistoryUi.SelectMode(thumbnailMode,thumbnails);
            RefreshHistoryList();
        }

        private void ToggleExcelCheck(int index)
        {
            if (index<0 || index>=historyEntries.Count) return;
            string path=historyEntries[index].FilePath;
            if (!checkedForExcel.Add(path)) checkedForExcel.Remove(path);
            UpdateExcelChecks();
        }

        private void SetAllExcelChecks(bool check)
        {
            checkedForExcel.Clear();
            if (check)
                foreach (var entry in historyEntries) checkedForExcel.Add(entry.FilePath);
            UpdateExcelChecks();
        }

        private void UpdateExcelChecks()
        {
            int count=checkedForExcel.Count;
            checkedCount.Text="チェック済み "+count+"件";
            string state=count==0 ? "☐" : count==historyEntries.Count ? "☑" : "−";
            historyList.Columns[0].Text=state+" 選択";
            excelButton.Enabled=batchButton.Enabled=count!=0;
            historyList.Invalidate();
        }

        private CaptureHistoryEntry[] CheckedExcelEntries()
        {
            return historyEntries.FindAll(entry=>checkedForExcel.Contains(entry.FilePath)).ToArray();
        }

        private void OpenBatchMenu(object sender,EventArgs e)
        {
            batchMenu.Show(batchButton,new Point(0,0),ToolStripDropDownDirection.AboveRight);
        }

        private void SaveCheckedImages(object sender,EventArgs e)
        {
            var entries=CheckedExcelEntries();
            if (entries.Length==0) return;
            using (var dialog=new FolderBrowserDialog { Description="チェックした画像をPNGで保存するフォルダー",
                SelectedPath=Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                var errors=new List<string>();
                int count=SaveImagesToFolder(entries,dialog.SelectedPath,errors);
                status.Text=count+"件の画像を保存しました。  "+dialog.SelectedPath;
                if (errors.Count>0) ShowBatchErrors("保存できない画像があります。",errors);
            }
        }

        private static int SaveImagesToFolder(CaptureHistoryEntry[] entries,string destination,List<string> errors)
        {
            int count=0;
            foreach (var entry in entries)
            {
                string name=Path.GetFileName(entry.FilePath);
                string temporary=Path.Combine(destination,Guid.NewGuid().ToString("N")+".tmp");
                try
                {
                    try
                    {
                        File.Copy(entry.FilePath,temporary);
                        string output=Path.Combine(destination,name);
                        for (int index=2;;index++)
                        {
                            try { File.Move(temporary,output); break; }
                            catch (IOException) when (File.Exists(output))
                            {
                                output=Path.Combine(destination,Path.GetFileNameWithoutExtension(name)+" ("+index+").png");
                            }
                        }
                        count++;
                    }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { errors.Add(name+" — "+ex.Message); }
            }
            return count;
        }

        private void DeleteCheckedImages(object sender,EventArgs e)
        {
            var entries=CheckedExcelEntries();
            if (entries.Length==0) return;
            var names=new List<string>();
            foreach (var entry in entries)
            {
                if (names.Count==6) break;
                names.Add(Path.GetFileName(entry.FilePath));
            }
            if (HistoryDialog.Show(this,theme,"チェックした"+entries.Length+"件"+
                (entries.Length==historyEntries.Count ? "（一覧の全画像）" : "")+"の画像を削除しますか？\n\n"+
                string.Join("\n",names)+(entries.Length>names.Count ? "\nほか "+(entries.Length-names.Count)+"件" : ""),
                "ScreenInk",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                return;
            if (currentEntry!=null && checkedForExcel.Contains(currentEntry.FilePath) && !ResolveEdits()) return;

            var errors=new List<string>();
            int count=DeleteHistoryEntries(entries,errors);
            status.Text=count+"件の画像を削除しました。";
            if (errors.Count>0) ShowBatchErrors("削除できない画像があります。",errors);
        }

        private int DeleteHistoryEntries(CaptureHistoryEntry[] entries,List<string> errors)
        {
            int count=0;
            foreach (var entry in entries)
            {
                try { history.Delete(entry); count++; }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { errors.Add(Path.GetFileName(entry.FilePath)+" — "+ex.Message); }
            }
            ReloadHistoryEntries();
            return count;
        }

        private void ShowBatchErrors(string message,List<string> errors)
        {
            ShowError(message+"（"+errors.Count+"件）\n\n"+string.Join("\n",errors.GetRange(0,Math.Min(6,errors.Count))));
        }

        private void ExportHistoryToExcel(object sender,EventArgs e)
        {
            if (currentEntry!=null && checkedForExcel.Contains(currentEntry.FilePath))
            {
                var previous=currentEntry;
                if (!ResolveEdits()) return;
                if (currentEntry!=previous)
                {
                    status.Text="編集版を保存しました。Excelに出力する画像をチェックしてください。";
                    return;
                }
            }
            var entries=CheckedExcelEntries();
            if (entries.Length==0) return;
            int percent;
            int compressionLevel,quantizationColors;
            bool resizeImages;
            decimal rowHeight;
            using (var scale=new ExcelScaleDialog(theme))
            {
                if (scale.ShowDialog(this)!=DialogResult.OK) return;
                percent=scale.Percent;
                compressionLevel=scale.CompressionLevel;
                quantizationColors=scale.QuantizationColors;
                resizeImages=scale.ResizeImages;
                rowHeight=scale.RowHeight;
            }
            using (var dialog=new SaveFileDialog { Filter="Excel ブック (*.xlsx)|*.xlsx",DefaultExt="xlsx",
                AddExtension=true,OverwritePrompt=true,
                FileName="ScreenInk_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",System.Globalization.CultureInfo.InvariantCulture)+".xlsx",
                InitialDirectory=Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                if (!string.Equals(Path.GetExtension(dialog.FileName),".xlsx",StringComparison.OrdinalIgnoreCase))
                {
                    ShowError("拡張子は .xlsx を指定してください。");
                    return;
                }
                SaveHistoryExcel(dialog.FileName,entries,percent,compressionLevel,resizeImages,rowHeight,quantizationColors);
            }
        }

        private void SaveHistoryExcel(string filename,CaptureHistoryEntry[] entries,int percent,int compressionLevel,bool resizeImages,decimal rowHeight,int quantizationColors)
        {
            string[] warnings;
            try
            {
                IntPtr previousCursor=Native.SetCursor(Cursors.WaitCursor.Handle);
                UseWaitCursor=true;
                try { warnings=ExcelImageExport.Write(filename,entries,percent,compressionLevel,resizeImages,rowHeight,quantizationColors); }
                finally
                {
                    UseWaitCursor=false;
                    Native.SetCursor(previousCursor==IntPtr.Zero ? Cursors.Default.Handle : previousCursor);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                ShowError("Excelに出力できませんでした。\n"+ex.Message);
                return;
            }

            status.Text=(warnings.Length==0 ? "Excelに出力しました。  " : "一部の圧縮を省略してExcelに出力しました。  ")+filename;
            string warning=warnings.Length==0 ? "" : "\n\n"+string.Join("\n",warnings.Distinct().Take(5));
            HistoryDialog.Show(this,theme,"Excelに出力しました（"+entries.Length+"件）。\n\n"+filename+warning,
                "Excel出力完了",MessageBoxButtons.OK,warnings.Length==0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private void ImportImageFolder(object sender,EventArgs e)
        {
            string source;
            using (var dialog=new FolderBrowserDialog { Description="履歴に取り込む画像（PNG、JPG、JPEG）が入っているフォルダーを選んでください。",
                ShowNewFolderButton=false })
            {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                source=dialog.SelectedPath;
            }

            ImportImages(new[] { source });
        }

        private static string[] GetHistoryDropPaths(DragEventArgs e)
        {
            if ((e.AllowedEffect&DragDropEffects.Copy)==0 || e.Data==null) return Array.Empty<string>();
            return e.Data.GetData(DataFormats.FileDrop,false) as string[] ?? Array.Empty<string>();
        }

        private static void OnHistoryDragEnter(object sender,DragEventArgs e)
        {
            e.Effect=Array.Exists(GetHistoryDropPaths(e),path=>CaptureHistory.IsImportImageFile(path) || Directory.Exists(path))
                ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnHistoryDragDrop(object sender,DragEventArgs e)
        {
            OnHistoryDragEnter(sender,e);
            if (e.Effect!=DragDropEffects.Copy) return;
            string[] paths=GetHistoryDropPaths(e);
            // Let Explorer finish the drop before showing wait feedback or a modal dialog.
            BeginInvoke(new Action(()=>ImportImages(paths)));
        }

        private void ImportImages(string[] sources)
        {
            var errors=new List<string>();
            int count;
            try
            {
                IntPtr previousCursor=Native.SetCursor(Cursors.WaitCursor.Handle);
                try
                {
                    UseWaitCursor=true;
                    count=history.ImportImagePaths(sources,errors);
                    ReloadHistoryEntries();
                }
                finally
                {
                    UseWaitCursor=false;
                    Native.SetCursor(previousCursor==IntPtr.Zero ? Cursors.Default.Handle : previousCursor);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ShowError("画像を取り込めませんでした。\n"+ex.Message);
                return;
            }

            status.Text=count+"件の画像を履歴に取り込みました。";
            string message=status.Text;
            if (errors.Count>0)
                message+="\n取り込めなかった画像: "+errors.Count+"件\n\n"+
                    string.Join("\n",errors.GetRange(0,Math.Min(6,errors.Count)));
            else if (count==0)
                message="取り込める画像（PNG、JPG、JPEG）がありませんでした。";
            HistoryDialog.Show(this,theme,message,"画像の取り込み結果",MessageBoxButtons.OK,
                errors.Count>0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private void ManageHistoryFolders(object sender,EventArgs e)
        {
            try
            {
                using (var dialog=new HistoryFoldersForm(history,ApplyHistoryRetentionDays,theme))
                {
                    if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                    if (dialog.FolderToRemove!=null) RemoveHistoryFolder(dialog.FolderToRemove);
                    else AddHistoryFolders(dialog.FoldersToAdd);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ShowError("履歴フォルダーを変更できませんでした。\n"+ex.Message);
            }
        }

        private void AddHistoryFolders(string[] folders)
        {
            var errors=new List<string>();
            UseWaitCursor=true;
            try
            {
                foreach (string folder in folders)
                {
                    try { history.OpenFolder(folder); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    { errors.Add(Path.GetFileName(folder)+" — "+ex.Message); }
                }
                ReloadHistoryEntries();
            }
            finally { UseWaitCursor=false; }
            if (errors.Count>0) ShowBatchErrors("追加できない履歴フォルダーがあります。",errors);
        }

        private void RemoveHistoryFolder(string folder)
        {
            if (currentEntry!=null && string.Equals(Path.GetDirectoryName(currentEntry.FilePath),folder,
                StringComparison.OrdinalIgnoreCase) && !ResolveEdits()) return;
            history.RemoveFolderFromList(folder);
            ReloadHistoryEntries();
        }

        private bool ApplyHistoryRetentionDays(int days,string[] confirmedFolders)
        {
            string selectedFolder=currentEntry==null ? null : Path.GetDirectoryName(currentEntry.FilePath);
            if (Array.Exists(confirmedFolders,path=>string.Equals(path,selectedFolder,StringComparison.OrdinalIgnoreCase)) &&
                !ResolveEdits()) return false;
            PersistHistoryRetentionDays(days);
            history.SetRetentionDays(days,confirmedFolders);
            ReloadHistoryEntries();
            return true;
        }

        private void ReloadHistoryEntries()
        {
            int previousIndex=historyEntries.IndexOf(currentEntry);
            ReadHistoryEntries();
            if (currentEntry!=null && !historyEntries.Contains(currentEntry))
            {
                currentEntry=null;
                ShowNeighbor(Math.Max(0,previousIndex));
            }
            else if (bitmap==null && historyEntries.Count>0) ShowNeighbor(0);
            else RefreshHistoryList();
        }

        private void ReadHistoryEntries()
        {
            historyList.ClearThumbnails();
            historyEntries.Clear();
            historyEntries.AddRange(history.Snapshot());
            if (checkedForExcel.Count!=0)
                checkedForExcel.IntersectWith(historyEntries.ConvertAll(entry=>entry.FilePath));
        }

        private void OnHistorySelectionChanged(object sender,EventArgs e)
        {
            if (synchronizingHistory || resolvingEdits || historySelectionQueued || historyList.SelectedIndices.Count==0) return;
            int index=historyList.SelectedIndices[0];
            if (index>=historyEntries.Count) return;
            if (!viewport.HasEdits)
            {
                SelectHistoryIndex(index);
                return;
            }

            // Opening a modal dialog inside the native ListView notification can replay the
            // same selection when it returns. Wait for the whole selection change to finish.
            historySelectionQueued=true;
            BeginInvoke(new Action(delegate
            {
                historySelectionQueued=false;
                if (IsDisposed || resolvingEdits || historyList.SelectedIndices.Count==0) return;
                int selected=historyList.SelectedIndices[0];
                if (selected<historyEntries.Count) SelectHistoryIndex(selected);
            }));
        }

        private void SelectHistoryIndex(int index)
        {
            var selected=historyEntries[index];
            if (selected==currentEntry && !selected.IsMissing()) return;
            if (!ResolveEdits()) { RefreshHistoryList(); return; }
            if (!SelectHistoryEntry(selected) && selected==currentEntry && !historyEntries.Contains(selected))
            {
                currentEntry=null;
                ShowNeighbor(index);
            }
            else RefreshHistoryList();
        }

        private void RefreshHistoryList()
        {
            if (historyList==null || IsDisposed) return;
            synchronizingHistory=true;
            try
            {
                historyList.SelectedIndices.Clear();
                historyList.VirtualListSize=historyEntries.Count;
                int index=historyEntries.IndexOf(currentEntry);
                if (index>=0)
                {
                    var row=historyList.Items[index];
                    row.Selected=true;
                    row.Focused=true;
                    historyList.EnsureVisible(index);
                }
                historyCount.Text="履歴（"+historyEntries.Count+"件）";
                deleteButton.Enabled=index>=0;
                UpdateExcelChecks();
                UpdatePenToolbar();
            }
            finally { synchronizingHistory=false; }
        }

        private bool SaveEdits()
        {
            if (!viewport.HasEdits) return true;
            Bitmap edited=null;
            try
            {
                edited=viewport.RenderEditedImage();
                var saved=history.AddEditedImage(currentEntry,edited);
                ReadHistoryEntries();
                ShowHistoryImage(saved,edited);
                edited=null;
                status.Text="編集画像を履歴に保存しました。  "+saved.Result;
                RefreshHistoryList();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is System.Runtime.InteropServices.ExternalException || ex is OutOfMemoryException)
            {
                ShowError("編集画像を保存できませんでした。\n"+ex.Message);
                return false;
            }
            finally { edited?.Dispose(); }
        }

        private bool ResolveEdits()
        {
            if (!viewport.HasEdits) return true;
            if (resolvingEdits) return false;
            resolvingEdits=true;
            try
            {
                using (var dialog=new PendingPreviewEditsDialog(theme,currentEntry?.FilePath))
                {
                    switch (dialog.ShowDialog(this))
                    {
                        case DialogResult.Yes: return SaveEdits();
                        case DialogResult.No: viewport.ClearEdits(); return true;
                        default: return false;
                    }
                }
            }
            finally { resolvingEdits=false; }
        }

        private void DeleteSelectedImage(object sender,EventArgs e)
        {
            var selected=currentEntry;
            if (selected==null) return;
            if (HistoryDialog.Show(this,theme,"表示中の画像を履歴フォルダーから削除しますか？\n\n"+Path.GetFileName(selected.FilePath),
                "ScreenInk",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                return;

            if (!ResolveEdits()) return;
            try { DeleteHistoryEntry(selected); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { ShowError("表示中の画像を削除できませんでした。\n"+ex.Message); }
        }

        private void DeleteHistoryEntry(CaptureHistoryEntry entry)
        {
            int index=historyEntries.IndexOf(entry);
            if (index<0) return;
            history.Delete(entry);
            historyEntries.RemoveAt(index);
            historyList.ClearThumbnails();
            checkedForExcel.Remove(entry.FilePath);
            if (currentEntry==entry)
            {
                currentEntry=null;
                ShowNeighbor(index);
            }
            else RefreshHistoryList();
        }

        private void ShowNeighbor(int index)
        {
            while (historyEntries.Count>0)
            {
                index=Math.Min(index,historyEntries.Count-1);
                int count=historyEntries.Count;
                if (SelectHistoryEntry(historyEntries[index]))
                {
                    RefreshHistoryList();
                    return;
                }
                if (historyEntries.Count==count) break;
            }
            viewport.ClearEdits();
            viewport.SetImage(null);
            bitmap?.Dispose();
            bitmap=null;
            currentEntry=null;
            dimensions.Text="";
            status.Text="表示できる画像がありません。";
            header.Enabled=copyButton.Enabled=saveButton.Enabled=false;
            RefreshHistoryList();
        }

        private bool SelectHistoryEntry(CaptureHistoryEntry entry)
        {
            Bitmap next;
            try
            {
                if (!history.TryLoad(entry,out next))
                {
                    historyEntries.Remove(entry);
                    checkedForExcel.Remove(entry.FilePath);
                    return false;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is System.Runtime.InteropServices.ExternalException || ex is OutOfMemoryException)
            {
                ShowError("履歴から画像を開けませんでした。\n"+ex.Message);
                return false;
            }

            ShowHistoryImage(entry,next);
            return true;
        }

        private void ShowHistoryImage(CaptureHistoryEntry entry,Bitmap next)
        {
            var previous=bitmap;
            bitmap=next;
            currentEntry=entry;
            viewport.ClearEdits();
            viewport.SetImage(bitmap);
            UpdatePenToolbar();
            previous?.Dispose();
            header.Enabled=copyButton.Enabled=saveButton.Enabled=true;
            dimensions.Text=entry.Size.Width+" × "+entry.Size.Height+" px";
            status.Text=HistoryStatus(entry);
            Text=entry.Partial ? "ScreenInk  |  キャプチャ履歴（途中までのスクロール撮影）" : "ScreenInk  |  キャプチャ履歴";
        }

        private static string HistoryStatus(CaptureHistoryEntry entry)
        {
            return entry.CapturedAt.ToString("yyyy/MM/dd HH:mm:ss")+"  /  "+Path.GetFileName(entry.FilePath);
        }

        private void StepZoom(bool increase)
        {
            double current=viewport.ScaleFactor;
            if (increase)
            {
                foreach (double level in ZoomLevels)
                    if (level>current+0.00001) { viewport.SetScale(level); return; }
            }
            else
            {
                for (int index=ZoomLevels.Length-1;index>=0;index--)
                    if (ZoomLevels[index]<current-0.00001) { viewport.SetScale(ZoomLevels[index]); return; }
            }
        }
        private void TryCopy()
        {
            try
            {
                using (var edited=viewport.HasEdits ? viewport.RenderEditedImage() : null)
                    CaptureOutput.Copy(edited ?? bitmap);
                status.Text="クリップボードにコピーしました。";
            }
            catch (Exception ex) { ShowError(ex.Message); }
        }
        private void OpenHistoryFolder(object sender,EventArgs args)
        {
            try
            {
                Directory.CreateDirectory(history.RootDirectory);
                using (Process.Start(new ProcessStartInfo(history.RootDirectory) { UseShellExecute=true })) { }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.ComponentModel.Win32Exception)
            {
                ShowError("履歴フォルダーを開けませんでした。\n"+ex.Message);
            }
        }
        private void SaveAs()
        {
            using (var dialog=new SaveFileDialog { Filter="PNG 画像 (*.png)|*.png",DefaultExt="png",AddExtension=true,
                FileName=CaptureOutput.NewName(),InitialDirectory=Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) })
            {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                try
                {
                    using (var edited=viewport.HasEdits ? viewport.RenderEditedImage() : null)
                        CaptureOutput.WritePng(edited ?? bitmap,dialog.FileName);
                    status.Text=dialog.FileName;
                }
                catch (Exception ex) { ShowError(ex.Message); }
            }
        }
        private void ShowError(string message) { HistoryDialog.Show(this,theme,message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && !ResolveEdits()) e.Cancel=true;
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if (keyData==Keys.Escape)
            {
                if (viewport.CropEnabled) SelectDrawMode(null,EventArgs.Empty);
                else Close();
                return true;
            }
            if (keyData==(Keys.Control|Keys.Z)) { if (undoButton.Enabled) viewport.Undo(); return true; }
            if (keyData==(Keys.Control|Keys.S)) { if (saveEditsButton.Enabled) SaveEdits(); return true; }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                editorTips.Dispose();
                batchMenu?.Dispose();
                historyFolderMenu?.Dispose();
                bitmap?.Dispose();
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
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
        protected Bitmap Image { get { return image; } }
        private bool fit;
        private bool fitWidth;
        internal double ScaleFactor { get; private set; } = 1;
        internal bool FitsWidth { get { return fitWidth; } }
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
                Ui.PaintCheckerboard(e.Graphics,e.ClipRectangle);
            }
            finally { e.Graphics.Restore(state); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (image==null) return;
            var destination=ImageBounds();
            if (ScaleFactor==1)
            {
                e.Graphics.DrawImageUnscaled(image,destination.Location);
                return;
            }
            e.Graphics.InterpolationMode=ScaleFactor>1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
            using (var attributes=new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                e.Graphics.DrawImage(image,destination,0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
            }
        }
    }

    internal sealed class PreviewForm : Form
    {
        private Bitmap bitmap;
        private readonly PreviewInkViewport viewport;
        private readonly Label dimensions=Ui.Text("",10);
        private readonly Button fitWidthButton;
        private readonly CaptureHistory history;
        private readonly List<CaptureHistoryEntry> historyEntries;
        private readonly Label historyCount=Ui.Text("",10,true);
        private HistoryListView historyList;
        private readonly HashSet<string> checkedForExcel=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private CaptureHistoryEntry currentEntry;
        private Button deleteButton,excelButton,checkAllButton,clearChecksButton;
        private readonly Button copyButton,saveButton,saveEditsButton,undoButton;
        private readonly CheckBox penMode;
        private readonly FlowLayoutPanel penToolbar;
        private readonly ComboBox shapeChoice,colorChoice,widthChoice;
        private Settings penSettings;
        private bool synchronizingHistory;
        private readonly Label zoomText=Ui.Text("",10,true);
        private static readonly double[] ZoomLevels={.01,.02,.05,.1,.125,.25,.33,.5,.67,.75,1,1.25,1.5,2,3,4,6,8,12,16,24,32};
        private readonly Label status;
        private readonly FlowLayoutPanel header;
        private readonly string folder;
        internal Action<int> PersistHistoryRetentionDays { private get; set; }
        internal PreviewForm(Bitmap bmp,string result,string folder,CaptureHistory history,bool scrolling=false,
            CaptureHistoryEntry selectedEntry=null)
        {
            bitmap=bmp; this.folder=folder; this.history=history; currentEntry=selectedEntry;
            historyEntries=new List<CaptureHistoryEntry>(history.Snapshot());
            Text="ScreenInk  |  プレビュー"; Icon=Ui.AppIcon(); Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterScreen; ClientSize=new Size(800,540); MinimumSize=new Size(500,360);
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=Padding.Empty,BackColor=Ui.Paper };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            viewport=new PreviewInkViewport(bitmap) { Dock=DockStyle.Fill, Margin=Padding.Empty };
            var smaller=Ui.Button("縮小",delegate { StepZoom(false); });
            var larger=Ui.Button("拡大",delegate { StepZoom(true); });
            viewport.ScaleChanged+=delegate
            {
                double scale=viewport.ScaleFactor;
                zoomText.Text=(scale*100).ToString("0.#")+"%";
                smaller.Enabled=scale>ZoomLevels[0]+0.00001;
                larger.Enabled=scale<ZoomLevels[ZoomLevels.Length-1]-0.00001;
            };
            dimensions.Text=bmp==null ? "" : bmp.Width+" × "+bmp.Height+" px";
            fitWidthButton=Ui.Button("幅に合わせる",delegate { viewport.FitWidth(); });
            fitWidthButton.Visible=scrolling;
            header=Ui.Row(dimensions,Ui.Button("100%表示",delegate { viewport.SetScale(1); }),
                Ui.Button("ウィンドウに合わせる",delegate { viewport.Fit(); }),fitWidthButton,smaller,larger,zoomText);
            header.Padding=new Padding(14,6,10,4); layout.Controls.Add(header,0,0);
            header.Enabled=bmp!=null;

            penMode=new CheckBox { Appearance=Appearance.Button,AutoSize=true,FlatStyle=FlatStyle.Flat,
                MinimumSize=new Size(135,32),TextAlign=ContentAlignment.MiddleCenter,UseVisualStyleBackColor=false,
                Name="previewPenMode", Padding=new Padding(8,1,8,1),Anchor=AnchorStyles.Left };
            penMode.CheckedChanged+=delegate { UpdatePenToolbar(); };
            shapeChoice=PenChoice("図形",124);
            shapeChoice.Items.AddRange(Ink.ShapeNames);
            shapeChoice.SelectedIndexChanged+=delegate { viewport.Shape=(PenShape)shapeChoice.SelectedIndex; };
            colorChoice=PenChoice("色",112);
            colorChoice.DrawMode=DrawMode.OwnerDrawFixed;
            colorChoice.DrawItem+=DrawPenColor;
            colorChoice.SelectedIndexChanged+=delegate
            {
                if (colorChoice.SelectedIndex<0) return;
                penSettings.ColorIndex=colorChoice.SelectedIndex;
                viewport.RefreshPenCursor();
            };
            widthChoice=PenChoice("太さ",72);
            widthChoice.SelectedIndexChanged+=delegate
            {
                if (widthChoice.SelectedIndex<0) return;
                penSettings.WidthIndex=widthChoice.SelectedIndex;
                viewport.RefreshPenCursor();
            };
            undoButton=Ui.Button("元に戻す",delegate { viewport.Undo(); });
            saveEditsButton=Ui.Button("編集を保存",delegate { SaveEdits(); },true);
            saveEditsButton.Name="saveHistoryEdits";
            penToolbar=Ui.Row(penMode,shapeChoice,Ui.Text("色",9),colorChoice,Ui.Text("太さ",9),widthChoice,undoButton,saveEditsButton);
            penToolbar.Padding=new Padding(14,0,10,4);
            layout.Controls.Add(penToolbar,0,1);
            viewport.EditsChanged+=UpdatePenToolbar;
            ConfigurePen(Settings.Defaults(),PenShape.Freehand);
            UpdatePenToolbar();

            var body=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,318));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            body.Controls.Add(BuildHistoryList(),0,0);
            body.Controls.Add(viewport,1,0);
            layout.Controls.Add(body,0,2);
            var bottom=new TableLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,Padding=new Padding(12,4,10,4),ColumnCount=1,RowCount=2 };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            string initialStatus=bmp==null ? "撮影するか、過去のフォルダーを追加してください。" : result;
            if (selectedEntry!=null && string.IsNullOrEmpty(initialStatus)) initialStatus=HistoryStatus(selectedEntry);
            status=new Label { AutoEllipsis=true, Text=initialStatus, Dock=DockStyle.Fill,Height=24,
                ForeColor=Ui.Muted,TextAlign=ContentAlignment.MiddleLeft };
            bottom.Controls.Add(status,0,0);
            copyButton=Ui.Button("コピー",delegate { TryCopy(); });
            saveButton=Ui.Button("名前を付けて保存…",delegate { SaveAs(); });
            copyButton.Enabled=saveButton.Enabled=bmp!=null;
            var buttons=new TableLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var closeButton=Ui.Button("閉じる",delegate { Close(); },true);
            closeButton.Name="closePreview";
            closeButton.Anchor=AnchorStyles.Right;
            buttons.Controls.Add(Ui.Row(copyButton,saveButton),0,0);
            buttons.Controls.Add(closeButton,1,0);
            bottom.Controls.Add(buttons,0,1); layout.Controls.Add(bottom,0,3); Controls.Add(layout);
            if (scrolling) viewport.FitWidth(); else viewport.Fit();
        }
        private static ComboBox PenChoice(string label,int width)
        {
            return new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Width=width,
                Anchor=AnchorStyles.Left,AccessibleName=label };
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
            TextRenderer.DrawText(e.Graphics,label,e.Font,textBounds,e.ForeColor,TextFormatFlags.VerticalCenter);
            e.DrawFocusRectangle();
        }

        private void UpdatePenToolbar()
        {
            bool canEdit=currentEntry!=null;
            penToolbar.Enabled=canEdit;
            viewport.PenEnabled=canEdit && penMode.Checked;
            penMode.Text=penMode.Checked ? "ペンモード ON" : "ペンモード OFF";
            penMode.BackColor=penMode.Checked ? Ui.Teal : Color.White;
            penMode.FlatAppearance.CheckedBackColor=Ui.Teal;
            penMode.ForeColor=penMode.Checked ? Color.White : Ui.Navy;
            undoButton.Enabled=saveEditsButton.Enabled=canEdit && viewport.HasEdits;
        }

        private Control BuildHistoryList()
        {
            var panel=new TableLayoutPanel { Dock=DockStyle.Fill,RowCount=5,ColumnCount=1,Margin=Padding.Empty,Padding=new Padding(8,0,6,0) };
            panel.Name="historyPanel";
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            historyCount.Text="履歴（"+historyEntries.Count+"件）";
            panel.Controls.Add(historyCount,0,0);
            var manageFolder=Ui.Button("履歴フォルダーを管理…",ManageHistoryFolders);
            manageFolder.Name="manageHistoryFolders";
            var openFolder=Ui.Button("エクスプローラーで開く",OpenHistoryFolder);
            openFolder.Name="openHistoryFolder";
            var folderButtons=Ui.Row(manageFolder,openFolder);
            folderButtons.FlowDirection=FlowDirection.TopDown;
            folderButtons.WrapContents=false;
            checkAllButton=Ui.Button("全選択",delegate { SetAllExcelChecks(true); });
            checkAllButton.Name="checkAllHistoryForExcel";
            clearChecksButton=Ui.Button("全解除",delegate { SetAllExcelChecks(false); });
            clearChecksButton.Name="clearExcelHistoryChecks";
            panel.Controls.Add(folderButtons,0,1);
            panel.Controls.Add(Ui.Row(checkAllButton,clearChecksButton),0,2);

            historyList=new HistoryListView
            {
                View=View.Details, VirtualMode=true, FullRowSelect=true, MultiSelect=false,
                HideSelection=false, ShowItemToolTips=true, Dock=DockStyle.Fill, Margin=Padding.Empty,
                AccessibleName="キャプチャ履歴"
            };
            historyList.Columns.Add("出力",44);
            historyList.Columns.Add("撮影日時",111);
            historyList.Columns.Add("画像サイズ",86);
            historyList.Columns.Add("版",38);
            historyList.ExportCheckToggled+=ToggleExcelCheck;
            historyList.RetrieveVirtualItem+=(sender,e)=>
            {
                if (e.ItemIndex>=historyEntries.Count) { e.Item=new ListViewItem(); return; }
                var entry=historyEntries[e.ItemIndex];
                e.Item=new ListViewItem(new[] { checkedForExcel.Contains(entry.FilePath) ? "☑" : "☐",
                    entry.CapturedAt.ToString("MM/dd HH:mm:ss"),
                    entry.Size.IsEmpty ? "" : entry.Size.Width+" × "+entry.Size.Height,
                    entry.EditNumber==0 ? "元" : entry.EditNumber.ToString("000") });
                e.Item.ToolTipText=entry.FilePath;
            };
            historyList.VirtualListSize=historyEntries.Count;
            historyList.SelectedIndexChanged+=delegate
            {
                if (synchronizingHistory || historyList.SelectedIndices.Count==0) return;
                int index=historyList.SelectedIndices[0];
                if (index<historyEntries.Count) SelectHistoryIndex(index);
            };
            historyList.MouseClick+=(sender,args)=>
            {
                var item=historyList.GetItemAt(args.X,args.Y);
                if (item!=null && item.Index>=0 && item.Index<historyEntries.Count &&
                    historyEntries[item.Index]==currentEntry && currentEntry.IsMissing())
                    SelectHistoryIndex(item.Index);
            };
            Shown+=delegate { RefreshHistoryList(); };
            panel.Controls.Add(historyList,0,3);
            deleteButton=Ui.Button("選択画像を削除…",DeleteSelectedImage);
            deleteButton.Name="deleteHistoryImage";
            deleteButton.Enabled=currentEntry!=null;
            excelButton=Ui.Button("Excelに出力…",ExportHistoryToExcel);
            excelButton.Name="exportHistoryToExcel";
            UpdateExcelChecks();
            var historyActions=Ui.Row(excelButton,deleteButton);
            historyActions.FlowDirection=FlowDirection.TopDown;
            historyActions.WrapContents=false;
            panel.Controls.Add(historyActions,0,4);
            return panel;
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
            checkAllButton.Enabled=count<historyEntries.Count;
            clearChecksButton.Enabled=count!=0;
            excelButton.Enabled=count!=0;
            excelButton.Text=count==0 ? "Excelに出力…" : "Excelに出力（"+count+"件）…";
            historyList.Invalidate();
        }

        private CaptureHistoryEntry[] CheckedExcelEntries()
        {
            return historyEntries.FindAll(entry=>checkedForExcel.Contains(entry.FilePath)).ToArray();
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
                try
                {
                    UseWaitCursor=true;
                    ExcelImageExport.Write(dialog.FileName,entries);
                    status.Text="Excelに出力しました。  "+dialog.FileName;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                {
                    ShowError("Excelに出力できませんでした。\n"+ex.Message);
                }
                finally { UseWaitCursor=false; }
            }
        }

        private void ManageHistoryFolders(object sender,EventArgs e)
        {
            try
            {
                using (var dialog=new HistoryFoldersForm(history,ApplyHistoryRetentionDays))
                {
                    if (dialog.ShowDialog(this)==DialogResult.OK)
                        ToggleHistoryFolder(dialog.SelectedFolder);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ShowError("履歴フォルダーを変更できませんでした。\n"+ex.Message);
            }
        }

        private void ToggleHistoryFolder(string folder)
        {
            if (history.IsFolderOpen(folder))
            {
                if (currentEntry!=null && string.Equals(Path.GetDirectoryName(currentEntry.FilePath),folder,
                    StringComparison.OrdinalIgnoreCase) && !ResolveEdits()) return;
                history.RemoveFolderFromList(folder);
            }
            else history.OpenFolder(folder);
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
            historyEntries.Clear();
            historyEntries.AddRange(history.Snapshot());
            if (checkedForExcel.Count!=0)
                checkedForExcel.IntersectWith(historyEntries.ConvertAll(entry=>entry.FilePath));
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
                    historyList.Items[index].Selected=true;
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
            using (var dialog=new PendingPreviewEditsDialog())
            {
                switch (dialog.ShowDialog(this))
                {
                    case DialogResult.Yes: return SaveEdits();
                    case DialogResult.No: viewport.ClearEdits(); return true;
                    default: return false;
                }
            }
        }

        private void DeleteSelectedImage(object sender,EventArgs e)
        {
            var selected=currentEntry;
            if (selected==null) return;
            if (MessageBox.Show(this,"選択した画像ファイルを履歴フォルダーから削除しますか？",
                "ScreenInk",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                return;

            if (!ResolveEdits()) return;
            try { DeleteHistoryEntry(selected); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { ShowError("選択した画像を削除できませんでした。\n"+ex.Message); }
        }

        private void DeleteHistoryEntry(CaptureHistoryEntry entry)
        {
            int index=historyEntries.IndexOf(entry);
            if (index<0) return;
            history.Delete(entry);
            historyEntries.RemoveAt(index);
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
            bitmap?.Dispose();
            bitmap=null;
            currentEntry=null;
            viewport.ClearEdits();
            viewport.SetImage(null);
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
            previous?.Dispose();
            header.Enabled=copyButton.Enabled=saveButton.Enabled=true;
            dimensions.Text=entry.Size.Width+" × "+entry.Size.Height+" px";
            fitWidthButton.Visible=entry.Scrolling || viewport.FitsWidth;
            status.Text=HistoryStatus(entry);
            Text=entry.Partial ? "ScreenInk  |  途中までのスクロール撮影" : "ScreenInk  |  プレビュー";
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
        private void ShowError(string message) { MessageBox.Show(this,message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && !ResolveEdits()) e.Cancel=true;
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if (keyData==Keys.Escape) { Close(); return true; }
            if (keyData==(Keys.Control|Keys.Z)) { if (undoButton.Enabled) viewport.Undo(); return true; }
            if (keyData==(Keys.Control|Keys.S)) { if (saveEditsButton.Enabled) SaveEdits(); return true; }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) bitmap?.Dispose();
        }
    }
    internal sealed class PendingPreviewEditsDialog : Form
    {
        internal PendingPreviewEditsDialog()
        {
            Text="ScreenInk";
            Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog; MinimizeBox=MaximizeBox=ShowInTaskbar=false;
            ClientSize=new Size(380,100); BackColor=Ui.Paper;
            var save=Ui.Button("保存",delegate { DialogResult=DialogResult.Yes; },true);
            var discard=Ui.Button("破棄",delegate { DialogResult=DialogResult.No; });
            var cancel=Ui.Button("キャンセル",delegate { DialogResult=DialogResult.Cancel; });
            cancel.DialogResult=DialogResult.Cancel;
            CancelButton=cancel;
            var layout=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,
                Padding=new Padding(14), WrapContents=false };
            layout.Controls.Add(Ui.Text("未保存の描画を履歴に保存しますか？"));
            layout.Controls.Add(Ui.Row(save,discard,cancel));
            Controls.Add(layout);
            ActiveControl=cancel;
        }
    }

}

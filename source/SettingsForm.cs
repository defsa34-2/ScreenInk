using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class SettingsForm : Form
    {
        private readonly Settings draft;
        private readonly Func<Settings,string> apply;
        private readonly Action<bool> listen;
        private readonly Panel host=new Panel { Dock=DockStyle.Fill, Padding=new Padding(22,16,20,8) };
        private readonly List<Control> pages=new List<Control>();
        private readonly List<Button> nav=new List<Button>();
        private readonly ComboBox colors=Combo(), widths=Combo(), output=Combo();
        private readonly NumericUpDown number=new NumericUpDown { Minimum=1,Maximum=128,Width=64,TextAlign=HorizontalAlignment.Center };
        private readonly NumericUpDown laserSeconds=new NumericUpDown
        {
            Minimum=Settings.MinLaserTrailMilliseconds/1000m,Maximum=Settings.MaxLaserTrailMilliseconds/1000m,
            DecimalPlaces=1,Increment=0.1m,Width=70
        };
        private readonly TrackBar opacity=new TrackBar { Minimum=5,Maximum=95,TickFrequency=10,Width=236 };
        private readonly Label percent=Ui.Text("");
        private readonly Panel sample=new Panel { Height=52,Dock=DockStyle.Top,BackColor=Color.White,Margin=new Padding(0,4,0,0) };
        private readonly TextBox folder=new TextBox { Dock=DockStyle.Fill };
        private readonly ListView list=new ListView { View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false,Dock=DockStyle.Fill,BorderStyle=BorderStyle.FixedSingle };
        private static ComboBox Combo() { return new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=122,Margin=new Padding(0,5,8,0) }; }

        internal SettingsForm(Settings current,Func<Settings,string> apply,Action<bool> listen,string file)
        {
            draft=current.Copy(); this.apply=apply; this.listen=listen;
            Text="ScreenInk  |  設定"; Icon=Ui.AppIcon(); Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterScreen; BackColor=Ui.Paper;
            ClientSize=new Size(780,520); MinimumSize=new Size(680,480);
            var frame=new TableLayoutPanel { Dock=DockStyle.Fill,RowCount=2,ColumnCount=2,Margin=Padding.Empty,Padding=Padding.Empty };
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,154)); frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent,100)); frame.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var rail=new FlowLayoutPanel { Dock=DockStyle.Fill,BackColor=Ui.Navy,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(12,18,8,0),Margin=Padding.Empty };
            var brand=Ui.Text("ScreenInk",18,true); brand.ForeColor=Ui.Mint; brand.Margin=new Padding(6,0,0,25);
            rail.Controls.Add(brand);
            string[] names={"ペン","キャプチャ・保存","ショートカット","全般"};
            for (int i=0;i<names.Length;i++)
            {
                int index=i;
                var b=new Button { Text=names[i],TextAlign=ContentAlignment.MiddleLeft,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,
                    BackColor=Ui.Navy,Width=128,Height=38,Padding=new Padding(7,0,0,0),Margin=new Padding(0,0,0,4),Cursor=Cursors.Hand };
                b.FlatAppearance.BorderSize=0; b.Click+=delegate { SelectPage(index); }; nav.Add(b); rail.Controls.Add(b);
            }
            pages.Add(PenPage()); pages.Add(CapturePage()); pages.Add(ShortcutPage()); pages.Add(GeneralPage(file));
            foreach (var p in pages) host.Controls.Add(p);
            frame.Controls.Add(rail,0,0); frame.SetRowSpan(rail,2); frame.Controls.Add(host,1,0);
            var footer=new FlowLayoutPanel { FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Fill,AutoSize=true,BackColor=Color.White,Padding=new Padding(8),Margin=Padding.Empty };
            var save=Ui.Button("設定を保存",Save,true);
            var cancel=Ui.Button("キャンセル",delegate { Close(); });
            footer.Controls.Add(save); footer.Controls.Add(cancel); frame.Controls.Add(footer,1,1);
            Controls.Add(frame); CancelButton=cancel; SelectPage(0);
        }
        private void SelectPage(int n)
        {
            for (int i=0;i<pages.Count;i++) { pages[i].Visible=i==n; nav[i].BackColor=i==n ? Ui.Teal : Ui.Navy; }
        }
        private static TableLayoutPanel Page(string title)
        {
            var p=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Margin=Padding.Empty };
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); Add(p,Ui.Text(title,18,true)); return p;
        }
        private static void Add(TableLayoutPanel p,Control c)
        {
            int n=p.RowStyles.Count; p.RowCount=n+1; p.RowStyles.Add(new RowStyle(SizeType.AutoSize)); p.Controls.Add(c,0,n);
        }
        private static Label Label(string s)
        {
            var l=Ui.Text(s,10,true); l.Margin=new Padding(0,11,0,2); return l;
        }
        private Control PenPage()
        {
            var p=Page("ペン"); Add(p,Label("線の色"));
            colors.DrawMode=DrawMode.OwnerDrawFixed;
            colors.DrawItem+=delegate(object sender,DrawItemEventArgs e)
            {
                e.DrawBackground(); if (e.Index<0) return;
                string value=(string)colors.Items[e.Index];
                var chip=new Rectangle(e.Bounds.X+4,e.Bounds.Y+4,15,Math.Max(8,e.Bounds.Height-8));
                using (var brush=new SolidBrush(ColorTranslator.FromHtml(value))) e.Graphics.FillRectangle(brush,chip);
                e.Graphics.DrawRectangle(Pens.Gray,chip);
                TextRenderer.DrawText(e.Graphics,value,e.Font,new Point(e.Bounds.X+24,e.Bounds.Y),e.ForeColor); e.DrawFocusRectangle();
            };
            colors.SelectedIndexChanged+=delegate { if (colors.SelectedIndex>=0) { draft.ColorIndex=colors.SelectedIndex; sample.Invalidate(); } };
            widths.SelectedIndexChanged+=delegate { if (widths.SelectedIndex>=0) { draft.WidthIndex=widths.SelectedIndex; number.Value=draft.Width; sample.Invalidate(); } };
            SyncColors(draft.ColorIndex); SyncWidths(draft.WidthIndex);
            Add(p,Ui.Row(colors,Ui.Button("追加",delegate { PickColor(false); }),Ui.Button("変更",delegate { PickColor(true); }),Ui.Button("削除",delegate { RemoveColor(); })));
            Add(p,Label("線幅（px）"));
            Add(p,Ui.Row(widths,number,Ui.Button("追加",delegate { EditWidth(false); }),Ui.Button("変更",delegate { EditWidth(true); }),Ui.Button("削除",delegate { RemoveWidth(); })));
            Add(p,Label("線の不透明度"));
            opacity.Value=draft.Opacity; percent.Text=draft.Opacity+" %";
            opacity.ValueChanged+=delegate { draft.Opacity=opacity.Value; percent.Text=draft.Opacity+" %"; sample.Invalidate(); };
            Add(p,Ui.Row(opacity,percent));
            sample.Paint+=delegate(object sender,PaintEventArgs e)
            {
                var g=e.Graphics;
                Ui.PaintCheckerboard(g,e.ClipRectangle);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                float w=sample.Width;
                using (var pen=new Pen(Color.FromArgb((draft.Opacity*255+50)/100,draft.InkColor),draft.Width) { StartCap=LineCap.Round,EndCap=LineCap.Round })
                    g.DrawBezier(pen,16,32,w*.34f,-12,w*.56f,65,w-16,20);
            };
            Add(p,sample);
            Add(p,Label("レーザーの軌跡が消えるまで（秒）"));
            laserSeconds.Value=draft.LaserTrailMilliseconds/1000m;
            Add(p,Ui.Row(laserSeconds,Ui.Text("マウスボタンを離してからの時間",9)));

            var scroll=new Panel { Dock=DockStyle.Fill,AutoScroll=true,Margin=Padding.Empty };
            p.AutoScroll=false;
            p.AutoSize=true;
            p.AutoSizeMode=AutoSizeMode.GrowAndShrink;
            p.Dock=DockStyle.Top;
            scroll.Controls.Add(p);
            return scroll;
        }
        private void SyncColors(int index)
        {
            colors.Items.Clear(); colors.Items.AddRange(draft.Colors); colors.SelectedIndex=index;
        }
        private void SyncWidths(int index)
        {
            widths.Items.Clear(); foreach (var w in draft.Widths) widths.Items.Add(w+" px"); widths.SelectedIndex=index;
        }
        private void PickColor(bool replace)
        {
            using (var d=new ColorDialog { FullOpen=true,Color=draft.InkColor })
            {
                if (d.ShowDialog(this)!=DialogResult.OK) return;
                string value="#"+(d.Color.ToArgb() & 0xffffff).ToString("X6");
                var values=draft.Colors.ToList(); int index=values.IndexOf(value);
                if (index<0) { index=replace ? draft.ColorIndex : values.Count; if (replace) values[index]=value; else values.Add(value); }
                draft.Colors=values.ToArray(); SyncColors(index);
            }
        }
        private void RemoveColor()
        {
            if (draft.Colors.Length==1) { Info("色を1つ以上残してください。"); return; }
            var values=draft.Colors.ToList(); int i=draft.ColorIndex;
            values.RemoveAt(i); draft.Colors=values.ToArray(); SyncColors(Math.Min(i,values.Count-1));
        }
        private void EditWidth(bool replace)
        {
            var values=draft.Widths.ToList(); int value=(int)number.Value, i=values.IndexOf(value);
            if (i<0) { i=replace ? draft.WidthIndex : values.Count; if (replace) values[i]=value; else values.Add(value); }
            draft.Widths=values.ToArray(); SyncWidths(i);
        }
        private void RemoveWidth()
        {
            if (draft.Widths.Length==1) { Info("線幅を1つ以上残してください。"); return; }
            var values=draft.Widths.ToList(); int i=draft.WidthIndex;
            values.RemoveAt(i); draft.Widths=values.ToArray(); SyncWidths(Math.Min(i,values.Count-1));
        }
        private Control CapturePage()
        {
            var p=Page("キャプチャ・保存");
            Add(p,Label("キャプチャモード"));
            var mode=Combo();
            mode.Width=175;
            mode.Items.AddRange(Settings.CaptureLabels);
            mode.SelectedIndex=(int)draft.CaptureMode;
            mode.SelectedIndexChanged+=delegate { draft.CaptureMode=(CaptureMode)mode.SelectedIndex; };
            Add(p,Ui.Row(mode));
            Add(p,Label("キャプチャした画像の出力先"));
            output.Width=265; output.Items.AddRange(new object[]{"クリップボード","PNG ファイル","クリップボード ＋ PNG ファイル"});
            output.SelectedIndex=(int)draft.Output; Add(p,Ui.Row(output));
            Add(p,Label("PNG の保存フォルダー")); folder.Text=draft.Folder; Add(p,folder);
            Add(p,Ui.Row(Ui.Button("フォルダーを選択…",delegate
            {
                using (var d=new FolderBrowserDialog { SelectedPath=folder.Text,Description="キャプチャした PNG の保存先" })
                    if (d.ShowDialog(this)==DialogResult.OK) folder.Text=d.SelectedPath;
            })));
            Add(p,Label("スクロール撮影の照合誤差（%）"));
            var tolerance=new NumericUpDown { Minimum=0, Maximum=40, Value=draft.ScrollTolerance, Width=70 };
            tolerance.ValueChanged+=delegate { draft.ScrollTolerance=(int)tolerance.Value; };
            Add(p,Ui.Row(tolerance,Ui.Text("0% は厳密照合のみ",9)));
            return p;
        }
        private Control ShortcutPage()
        {
            var p=Page("ショートカット"); Add(p,Ui.Text("変更する操作を選び、新しいキーの組み合わせを入力します。",9));
            list.Columns.Add("操作",185); list.Columns.Add("キー",170);
            for (int i=0;i<draft.Shortcuts.Length;i++) list.Items.Add(new ListViewItem(new[] { Settings.Labels[(int)draft.Shortcuts[i].Action],draft.Shortcuts[i].ToString() }));
            int n=p.RowStyles.Count; p.RowCount=n+1; p.RowStyles.Add(new RowStyle(SizeType.Percent,100)); p.Controls.Add(list,0,n);
            list.DoubleClick+=delegate { SetKey(); };
            Add(p,Ui.Row(Ui.Button("割り当てを変更…",delegate { SetKey(); }),Ui.Button("割り当てを解除",delegate
            {
                if (list.SelectedIndices.Count==0) return;
                int i=list.SelectedIndices[0]; UpdateKey(i,new Binding(draft.Shortcuts[i].Action,Keys.None,Keys.None));
            }),Ui.Button("既定のキーに戻す",delegate
            {
                draft.ResetShortcuts();
                for (int i=0;i<draft.Shortcuts.Length;i++)
                    list.Items[i].SubItems[1].Text=draft.Shortcuts[i].ToString();
            })));
            list.Items[0].Selected=true; return p;
        }
        private void SetKey()
        {
            if (list.SelectedIndices.Count==0) return;
            int i=list.SelectedIndices[0]; listen(false);
            try { using (var d=new KeyDialog(draft.Shortcuts[i].Action)) if (d.ShowDialog(this)==DialogResult.OK) UpdateKey(i,d.Result); }
            finally { listen(true); }
        }
        private void UpdateKey(int i,Binding b)
        {
            if (b.Key!=Keys.None && draft.Shortcuts.Any(v=>v.Action!=b.Action && v.Key==b.Key && v.Modifiers==b.Modifiers))
            { Info("このキーは別の操作に割り当て済みです。"); return; }
            draft.Shortcuts[i]=b; list.Items[i].SubItems[1].Text=b.ToString();
        }
        private Control GeneralPage(string file)
        {
            var p=Page("全般");
            Add(p,Label("外観（キャプチャ履歴・履歴フォルダー管理）"));
            var appearance=Combo();
            appearance.Font=Font;
            appearance.Anchor=AnchorStyles.Left;
            appearance.Name="historyAppearance";
            appearance.Items.AddRange(new object[] { "通常","モダン" });
            appearance.SelectedIndex=draft.HistoryAppearance==HistoryAppearance.Standard ? 0 : 1;
            var palette=Combo();
            palette.Font=Font;
            palette.Anchor=AnchorStyles.Left;
            palette.Name="historyColor";
            palette.Items.AddRange(new object[] { "グリーン","グレー","ブルー" });
            palette.SelectedIndex=(int)draft.HistoryColor;
            palette.Enabled=appearance.SelectedIndex==1;
            appearance.SelectedIndexChanged+=delegate
            {
                draft.HistoryAppearance=appearance.SelectedIndex==0 ? HistoryAppearance.Standard : HistoryAppearance.Modern;
                palette.Enabled=appearance.SelectedIndex==1;
            };
            palette.SelectedIndexChanged+=delegate { draft.HistoryColor=(HistoryColor)palette.SelectedIndex; };
            var appearanceRow=Ui.Row(appearance,Ui.Text("モダンの配色",9),palette);
            appearanceRow.MinimumSize=new Size(0,Math.Max(appearance.PreferredHeight,palette.PreferredHeight)+14);
            Add(p,appearanceRow);
            var appearanceHint=Ui.Text("設定を保存すると、次にキャプチャ履歴を開いたときに反映します。",9);
            appearanceHint.Name="historyAppearanceHint";
            Add(p,appearanceHint);
            Add(p,Label("診断ログ"));
            var log=new CheckBox { Text="調査用ログを出力する",Checked=draft.Logging,AutoSize=true };
            log.CheckedChanged+=delegate { draft.Logging=log.Checked; }; Add(p,log);
            Add(p,Ui.Text("操作の種類、出力結果、エラーを記録します。",9));
            Add(p,Label("設定ファイル")); Add(p,new TextBox { Text=file,ReadOnly=true,Dock=DockStyle.Top });
            return p;
        }
        private void Info(string message) { MessageBox.Show(this,message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Information); }
        private void Save(object sender,EventArgs args)
        {
            draft.Output=(OutputMode)output.SelectedIndex; draft.Folder=Environment.ExpandEnvironmentVariables(folder.Text.Trim());
            try
            {
                if (draft.Output!=OutputMode.Clipboard)
                {
                    if (string.IsNullOrWhiteSpace(draft.Folder) || !Path.IsPathRooted(draft.Folder) || Path.GetPathRoot(draft.Folder).Length<2 || draft.Folder.Length<3 || (draft.Folder[1]==':' && draft.Folder[2]!='\\' && draft.Folder[2]!='/'))
                        throw new IOException("保存先を絶対パスで指定してください。");
                    draft.Folder=Path.GetFullPath(draft.Folder);
                }
                if (string.IsNullOrWhiteSpace(draft.Folder)) draft.Folder=Settings.Defaults().Folder;
                draft.LaserTrailMilliseconds=(int)(laserSeconds.Value*1000m);
                string problem=apply(draft);
                if (problem!=null) { Info(problem); return; }
                Close();
            }
            catch (Exception ex) { Info(ex.Message); }
        }
    }
}

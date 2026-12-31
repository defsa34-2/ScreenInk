using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ScreenInk
{
    internal class HistoryDialog : Form
    {
        private readonly FlowLayoutPanel actions;

        protected HistoryDialog(HistoryUi theme,string caption,string heading,string message,string detail=null,Control input=null)
        {
            Text=caption;
            Font=Ui.Body;
            AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MinimizeBox=MaximizeBox=ShowInTaskbar=ShowIcon=false;
            BackColor=theme.Card;

            const int width=450, inset=16, textWidth=width-2*inset-18;
            var body=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,
                WrapContents=false,AutoScroll=true,Width=width,Padding=new Padding(inset,12,inset,9) };
            int height=body.Padding.Vertical;
            var title=AddText(body,heading,textWidth,12,theme.Modern ? theme.Accent : SystemColors.ControlText,true);
            height+=title.Height+title.Margin.Vertical;
            if (!string.IsNullOrEmpty(message))
            {
                var paragraph=AddText(body,message,textWidth,10,theme.Modern ? Ui.Navy : SystemColors.ControlText);
                height+=paragraph.Height+paragraph.Margin.Vertical;
            }
            if (!string.IsNullOrEmpty(detail))
            {
                var file=AddText(body,detail,textWidth,9,theme.Modern ? Ui.Muted : SystemColors.ControlText);
                file.Name="pendingEditsFilename";
                height+=file.Height+file.Margin.Vertical;
            }

            if (input!=null)
            {
                input.MaximumSize=new Size(textWidth,0);
                input.Width=textWidth;
                body.Controls.Add(input);
                height+=input.GetPreferredSize(new Size(textWidth,0)).Height+input.Margin.Vertical;
            }

            actions=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=48,FlowDirection=FlowDirection.RightToLeft,
                WrapContents=false,Padding=new Padding(12,6,12,4),BackColor=theme.Surface };
            actions.Paint+=(sender,e)=>theme.Separator(e.Graphics,actions.ClientRectangle,true);
            Controls.Add(body);
            Controls.Add(actions);
            ClientSize=new Size(width,Math.Min(height,input==null ? 280 : 460)+actions.Height);
        }

        private static Label AddText(FlowLayoutPanel body,string text,int width,int size,Color color,bool bold=false)
        {
            var label=Ui.Text(text,size,bold);
            label.UseMnemonic=false;
            label.MaximumSize=new Size(width,0);
            label.ForeColor=color;
            label.Margin=new Padding(0,0,0,6);
            Size preferred=label.GetPreferredSize(new Size(width,0));
            label.AutoSize=false;
            label.Size=new Size(width,preferred.Height);
            body.Controls.Add(label);
            return label;
        }

        protected void SetActions(Button defaultButton,Button cancelButton,params Button[] buttons)
        {
            // The flow is right-aligned, but tab order and the visible order run left to right.
            for (int i=buttons.Length-1;i>=0;i--)
            {
                buttons[i].TabIndex=i;
                HistoryUi.ShowDialogFocus(buttons[i]);
                actions.Controls.Add(buttons[i]);
            }
            AcceptButton=defaultButton;
            CancelButton=cancelButton;
            ActiveControl=defaultButton;
        }

        internal static DialogResult Show(Form owner,HistoryUi theme,string message,string caption,
            MessageBoxButtons buttons,MessageBoxIcon icon,MessageBoxDefaultButton defaultButton=MessageBoxDefaultButton.Button1)
        {
            if (!theme.Modern || SystemInformation.HighContrast)
                return MessageBox.Show(owner,message,caption,buttons,icon,defaultButton);

            string heading=caption;
            if (caption=="ScreenInk")
            {
                int nextLine=message.IndexOf('\n');
                heading=nextLine<0 ? message : message.Substring(0,nextLine);
                message=nextLine<0 ? "" : message.Substring(nextLine+1).TrimStart('\n');
            }
            using (var dialog=new HistoryDialog(theme,caption,heading,message))
            {
                if (buttons==MessageBoxButtons.YesNo)
                {
                    var yes=theme.Button("はい",null,danger:true);
                    yes.DialogResult=DialogResult.Yes;
                    var no=theme.Button("いいえ",null);
                    no.DialogResult=DialogResult.No;
                    dialog.SetActions(defaultButton==MessageBoxDefaultButton.Button2 ? no : yes,no,yes,no);
                }
                else
                {
                    var ok=theme.Button("OK",null,primary:true);
                    ok.DialogResult=DialogResult.OK;
                    dialog.SetActions(ok,ok,ok);
                }
                return dialog.ShowDialog(owner);
            }
        }
    }

    internal sealed class ExcelScaleDialog : HistoryDialog
    {
        private readonly NumericUpDown scale,rowHeight;
        internal decimal RowHeight { get { return rowHeight.Value; } }
        private readonly ComboBox compression,quantization;
        private readonly CheckBox resize;
        internal int CompressionLevel { get { return !compression.Enabled ? 0 : compression.SelectedIndex==2 ? 4 : compression.SelectedIndex==1 ? 2 : 0; } }
        internal int QuantizationColors { get { return !quantization.Enabled ? 0 : quantization.SelectedIndex==1 ? 256 : quantization.SelectedIndex==2 ? 128 : quantization.SelectedIndex==3 ? 64 : 0; } }
        internal bool ResizeImages { get { return resize.Checked && Percent<100; } }
        internal int Percent { get { return (int)scale.Value; } }

        internal ExcelScaleDialog(HistoryUi theme)
            : this(theme,new NumericUpDown { Minimum=1,Maximum=int.MaxValue,Value=100,Width=96,AccessibleName="出力倍率 (%)" },
                new ComboBox { Width=146,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="PNGの可逆圧縮",Name="compression" },
                new ComboBox { Width=146,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="PNGの減色",Name="quantization" },
                new CheckBox { Text="貼り付け倍率に合わせて画像も縮小する",AutoSize=true,Anchor=AnchorStyles.Left },
                new NumericUpDown { Minimum=ExcelImageExport.MinRowPoints,Maximum=ExcelImageExport.MaxRowPoints,
                    Value=ExcelImageExport.DefaultRowPoints,DecimalPlaces=2,Increment=0.25m,Width=96,AccessibleName="行の高さ (pt)" }) { }

        private static Control ExportOptions(NumericUpDown scale,ComboBox compression,ComboBox quantization,CheckBox resize,NumericUpDown rowHeight)
        {
            var options=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true };
            options.Controls.Add(Ui.Row(Ui.Text("倍率"),scale,Ui.Text("%")));
            options.Controls.Add(resize);
            options.Controls.Add(Ui.Row(Ui.Text("行の高さ"),rowHeight,Ui.Text("pt")));
            var rowHeightHint=Ui.Text("出力先のExcelシートの1行の高さです。画像間の空行計算に使います。",9);
            rowHeightHint.ForeColor=Ui.Muted;
            rowHeightHint.MaximumSize=new Size(435,0);
            options.Controls.Add(rowHeightHint);
            bool hasQuant=ExternalPngTools.IsAvailable(ExternalPngTools.Pngquant);
            bool hasOxi=ExternalPngTools.IsAvailable(ExternalPngTools.Oxipng);
            quantization.Enabled=hasQuant;
            compression.Enabled=hasOxi;
            options.Controls.Add(Ui.Row(Ui.Text("PNG減色"),quantization,Ui.Text(hasQuant ? "利用可能" : "未検出",9)));
            var quantHint=Ui.Text(hasQuant ? "pngquant：減色すると画像の色が変わる場合があります。" :
                "pngquant.exe を別途取得し、ScreenInk.exe と同じフォルダーに配置してください。",9);
            quantHint.MaximumSize=new Size(386,0);
            quantHint.ForeColor=Ui.Muted;
            options.Controls.Add(quantHint);
            options.Controls.Add(Ui.Row(Ui.Text("PNG可逆圧縮"),compression,Ui.Text(hasOxi ? "利用可能" : "未検出",9)));
            var oxiHint=Ui.Text(hasOxi ? "Oxipng：画質を変えずに容量を削減します。" :
                "oxipng.exe を別途取得し、ScreenInk.exe と同じフォルダーに配置してください。",9);
            oxiHint.MaximumSize=new Size(386,0);
            oxiHint.ForeColor=Ui.Muted;
            options.Controls.Add(oxiHint);
            return options;
        }

        private ExcelScaleDialog(HistoryUi theme,NumericUpDown scale,ComboBox compression,ComboBox quantization,CheckBox resize,NumericUpDown rowHeight)
            : base(theme,"Excel出力","Excel出力設定","すべての画像に同じ倍率を適用します。100%は原寸です。",
                input:ExportOptions(scale,compression,quantization,resize,rowHeight))
        {
            this.scale=scale;
            this.compression=compression;
            this.quantization=quantization;
            this.resize=resize;
            this.rowHeight=rowHeight;
            compression.Items.AddRange(new object[] { "なし","標準 (-o 2)","強め (-o 4)" });
            compression.SelectedIndex=0;
            quantization.Items.AddRange(new object[] { "なし","256色","128色","64色" });
            quantization.SelectedIndex=0;
            resize.Enabled=scale.Value<100;
            scale.ValueChanged+=delegate { resize.Enabled=scale.Value<100; };
            var next=theme.Button("次へ",null,primary:true);
            next.DialogResult=DialogResult.OK;
            var cancel=theme.Button("キャンセル",null);
            cancel.DialogResult=DialogResult.Cancel;
            SetActions(next,cancel,next,cancel);
            ActiveControl=scale;
        }
    }

    internal sealed class PendingPreviewEditsDialog : HistoryDialog
    {
        internal PendingPreviewEditsDialog(HistoryUi theme,string filename)
            : base(theme,"未保存の編集","編集内容を履歴に保存しますか？",
                "「履歴に保存」で、元の画像を残して編集版を追加します。\n"+
                "「変更を破棄」で、今回の編集を取り消します。",
                "編集中の画像  "+Path.GetFileName(filename))
        {
            var save=theme.Button("履歴に保存",null);
            save.Name="savePendingEdits";
            save.DialogResult=DialogResult.Yes;
            var discard=theme.Button("変更を破棄",null,danger:true);
            discard.Name="discardPendingEdits";
            discard.DialogResult=DialogResult.No;
            var cancel=theme.Button("キャンセル",null);
            cancel.Name="cancelPendingEdits";
            cancel.DialogResult=DialogResult.Cancel;
            SetActions(cancel,cancel,save,discard,cancel);
        }
    }
}

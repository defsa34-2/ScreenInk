using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class ExcelExportForm : Form
    {
        private readonly ListView images;
        private readonly Label count;
        private readonly Button export;
        private readonly string saveFolder;
        internal string ExportedPath { get; private set; }

        internal ExcelExportForm(CaptureHistoryEntry[] entries,string saveFolder)
        {
            this.saveFolder=saveFolder;
            Text="ScreenInk  |  Excel出力";
            Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(710,420); MinimumSize=new Size(590,280); ShowInTaskbar=false;

            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=3, Padding=new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(Ui.Text("Excelに載せる画像をチェックしてください。上から順に出力します。",9),0,0);

            images=new ListView { Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true, CheckBoxes=true,
                ShowItemToolTips=true, AccessibleName="Excelに出力する履歴画像" };
            images.Columns.Add("撮影日時",151);
            images.Columns.Add("版",52);
            images.Columns.Add("ファイル名",260);
            images.Columns.Add("履歴フォルダー",144);
            images.BeginUpdate();
            try
            {
                foreach (var entry in ExcelImageExport.InExportOrder(entries))
                    images.Items.Add(new ListViewItem(new[] {
                        entry.CapturedAt.ToString("yyyy/MM/dd HH:mm:ss"),
                        entry.EditNumber==0 ? "元" : entry.EditNumber.ToString("000",CultureInfo.InvariantCulture),
                        Path.GetFileName(entry.FilePath),Path.GetFileName(Path.GetDirectoryName(entry.FilePath))
                    }) { Tag=entry, ToolTipText=entry.FilePath });
            }
            finally { images.EndUpdate(); }
            layout.Controls.Add(images,0,1);

            count=Ui.Text("",9);
            export=Ui.Button("Excelに出力…",Export,true);
            export.Name="writeExcel";
            var cancel=Ui.Button("閉じる",delegate { Close(); });
            cancel.DialogResult=DialogResult.Cancel;
            CancelButton=cancel; AcceptButton=export;
            images.ItemChecked+=delegate { UpdateCount(); };
            UpdateCount();
            layout.Controls.Add(Ui.Row(count,export,cancel),0,2);
            Controls.Add(layout);
        }

        private void UpdateCount()
        {
            count.Text="選択 "+images.CheckedItems.Count+" 件";
            export.Enabled=images.CheckedItems.Count!=0;
        }

        private void Export(object sender,EventArgs e)
        {
            var entries=images.CheckedItems.Cast<ListViewItem>()
                .Select(item=>(CaptureHistoryEntry)item.Tag).ToArray();
            if (entries.Length==0) return;
            using (var dialog=new SaveFileDialog { Filter="Excel ブック (*.xlsx)|*.xlsx",DefaultExt="xlsx",
                AddExtension=true,OverwritePrompt=true,
                FileName="ScreenInk_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",CultureInfo.InvariantCulture)+".xlsx",
                InitialDirectory=Directory.Exists(saveFolder) ? saveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
            {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                if (!string.Equals(Path.GetExtension(dialog.FileName),".xlsx",StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this,"拡張子は .xlsx を指定してください。","ScreenInk",
                        MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    UseWaitCursor=true;
                    ExcelImageExport.Write(dialog.FileName,entries);
                    ExportedPath=dialog.FileName;
                    DialogResult=DialogResult.OK;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                {
                    MessageBox.Show(this,"Excelに出力できませんでした。\n"+ex.Message,"ScreenInk",
                        MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
                finally { UseWaitCursor=false; }
            }
        }
    }
}

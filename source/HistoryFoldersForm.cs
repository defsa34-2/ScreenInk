using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class HistoryFoldersForm : Form
    {
        private readonly CaptureHistory history;
        private readonly ListView folders;
        private readonly Button keep,open;

        internal string SelectedFolder
        {
            get { return folders.SelectedItems.Count==0 ? null : (string)folders.SelectedItems[0].Tag; }
        }

        internal HistoryFoldersForm(CaptureHistory history)
        {
            this.history=history;
            Text="ScreenInk  |  履歴フォルダー";
            Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(590,360); MinimumSize=new Size(490,250); ShowInTaskbar=false;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1,RowCount=2, Padding=new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            folders=new ListView { Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true, MultiSelect=false,
                HideSelection=false, AccessibleName="履歴フォルダー" };
            folders.Columns.Add("フォルダー",225);
            folders.Columns.Add("最終作業日",135);
            folders.Columns.Add("自動削除",100);
            foreach (var folder in history.ListFolders().Select(path=>new { Path=path, LastWork=history.GetLastWorkDate(path) })
                .OrderByDescending(folder=>folder.LastWork).ThenByDescending(folder=>folder.Path,StringComparer.OrdinalIgnoreCase))
            {
                folders.Items.Add(new ListViewItem(new[] { Path.GetFileName(folder.Path),
                    folder.LastWork.ToString("yyyy/MM/dd HH:mm"), ProtectionText(history.IsProtected(folder.Path)) }) { Tag=folder.Path });
            }
            keep=Ui.Button("自動削除しない",ToggleProtection);
            open=Ui.Button("一覧に追加",AddSelected,true);
            var close=Ui.Button("閉じる",delegate { Close(); });
            close.DialogResult=DialogResult.Cancel;
            CancelButton=close; AcceptButton=open;
            folders.SelectedIndexChanged+=delegate { UpdateButtons(); };
            folders.DoubleClick+=AddSelected;
            UpdateButtons();
            layout.Controls.Add(folders,0,0);
            layout.Controls.Add(Ui.Row(keep,open,close),0,1);
            Controls.Add(layout);
        }

        private static string ProtectionText(bool protectedFolder)
        {
            return protectedFolder ? "対象外" : "対象";
        }

        private void UpdateButtons()
        {
            string path=SelectedFolder;
            keep.Enabled=open.Enabled=path!=null;
            keep.Text=path!=null && history.IsProtected(path) ? "自動削除の対象に戻す" : "自動削除しない";
        }

        private void ToggleProtection(object sender,EventArgs e)
        {
            string folder=SelectedFolder;
            if (folder==null) return;
            try
            {
                bool protect=!history.IsProtected(folder);
                history.SetProtected(folder,protect);
                folders.SelectedItems[0].SubItems[2].Text=ProtectionText(protect);
                UpdateButtons();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show(this,"自動削除の設定を変更できませんでした。\n"+ex.Message,"ScreenInk",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }

        private void AddSelected(object sender,EventArgs e)
        {
            if (SelectedFolder!=null) DialogResult=DialogResult.OK;
        }
    }
}

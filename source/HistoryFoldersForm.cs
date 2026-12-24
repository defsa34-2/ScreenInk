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
        private readonly Button keep,toggleFolder;

        internal string SelectedFolder
        {
            get { return folders.SelectedItems.Count==0 ? null : (string)folders.SelectedItems[0].Tag; }
        }

        internal HistoryFoldersForm(CaptureHistory history)
        {
            this.history=history;
            Text="ScreenInk  |  履歴フォルダー";
            Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(610,360); MinimumSize=new Size(560,250); ShowInTaskbar=false;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1,RowCount=3, Padding=new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            folders=new ListView { Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true, MultiSelect=false,
                HideSelection=false, AccessibleName="履歴フォルダー" };
            folders.Columns.Add("フォルダー",225);
            folders.Columns.Add("最終作業日",135);
            folders.Columns.Add("自動削除",100);
            folders.Columns.Add("履歴一覧",100);
            foreach (string folder in history.ListFolders().OrderByDescending(path=>Path.GetFileName(path),StringComparer.Ordinal))
            {
                folders.Items.Add(new ListViewItem(new[] { Path.GetFileName(folder),
                    history.GetLastWorkDate(folder).ToString("yyyy/MM/dd HH:mm"), ProtectionText(history.IsProtected(folder)),
                    history.IsCurrentFolder(folder) ? "今回分" : history.IsFolderOpen(folder) ? "追加済み" : "" })
                    { Tag=folder });
            }
            keep=Ui.Button("自動削除しない",ToggleProtection);
            toggleFolder=Ui.Button("一覧に追加",ToggleSelectedFolder,true);
            var close=Ui.Button("閉じる",delegate { Close(); });
            close.DialogResult=DialogResult.Cancel;
            CancelButton=close; AcceptButton=toggleFolder;
            folders.SelectedIndexChanged+=delegate { UpdateButtons(); };
            folders.DoubleClick+=ToggleSelectedFolder;
            UpdateButtons();
            layout.Controls.Add(folders,0,0);
            var notes=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, ColumnCount=2, RowCount=2,
                Margin=new Padding(0,5,0,4) };
            notes.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            notes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            notes.Controls.Add(Ui.Text("自動削除",9,true),0,0);
            notes.Controls.Add(Ui.Text("「対象」は最終作業日から保持日数が経過すると削除されます。\n"+
                "「対象外」または保持日数が0日の場合は自動削除されません。",9),1,0);
            notes.Controls.Add(Ui.Text("履歴一覧",9,true),0,1);
            notes.Controls.Add(Ui.Text("「今回分」は今回の起動分、「追加済み」は表示中の過去分です。\n"+
                "一覧から外しても、画像ファイルは残ります。",9),1,1);
            layout.Controls.Add(notes,0,1);
            layout.Controls.Add(Ui.Row(keep,toggleFolder,close),0,2);
            Controls.Add(layout);
        }

        private static string ProtectionText(bool protectedFolder)
        {
            return protectedFolder ? "対象外" : "対象";
        }

        private void UpdateButtons()
        {
            string path=SelectedFolder;
            keep.Enabled=path!=null;
            toggleFolder.Enabled=path!=null && !history.IsCurrentFolder(path);
            toggleFolder.Text=path!=null && history.IsFolderOpen(path) ? "一覧から外す" : "一覧に追加";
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

        private void ToggleSelectedFolder(object sender,EventArgs e)
        {
            if (toggleFolder.Enabled) DialogResult=DialogResult.OK;
        }
    }
}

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
        private readonly NumericUpDown retention;
        private readonly Func<int,string[],bool> applyRetention;

        internal string SelectedFolder
        {
            get { return folders.SelectedItems.Count==0 ? null : (string)folders.SelectedItems[0].Tag; }
        }

        internal HistoryFoldersForm(CaptureHistory history,Func<int,string[],bool> applyRetention)
        {
            this.history=history;
            this.applyRetention=applyRetention;
            Text="ScreenInk  |  履歴フォルダー";
            Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(610,398); MinimumSize=new Size(560,290); ShowInTaskbar=false;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1,RowCount=4, Padding=new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            retention=new NumericUpDown { Minimum=0, Maximum=int.MaxValue, Value=history.RetentionDays, Width=92,
                Anchor=AnchorStyles.Left, AccessibleName="全体の保持日数", Name="historyRetentionDays" };
            var apply=Ui.Button("適用",ApplyRetention);
            apply.Name="applyHistoryRetention";
            layout.Controls.Add(Ui.Row(Ui.Text("全体の保持日数",9,true),retention,Ui.Text("日（0で自動削除なし）",9),apply),0,0);
            folders=new ListView { Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true, MultiSelect=false,
                HideSelection=false, AccessibleName="履歴フォルダー" };
            folders.Columns.Add("フォルダー",225);
            folders.Columns.Add("最終作業日",135);
            folders.Columns.Add("自動削除",100);
            folders.Columns.Add("履歴一覧",100);
            keep=Ui.Button("自動削除しない",ToggleProtection);
            toggleFolder=Ui.Button("一覧に追加",ToggleSelectedFolder,true);
            var close=Ui.Button("閉じる",delegate { Close(); });
            close.DialogResult=DialogResult.Cancel;
            CancelButton=close; AcceptButton=toggleFolder;
            folders.SelectedIndexChanged+=delegate { UpdateButtons(); };
            folders.DoubleClick+=ToggleSelectedFolder;
            RefreshFolders();
            layout.Controls.Add(folders,0,1);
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
            layout.Controls.Add(notes,0,2);
            layout.Controls.Add(Ui.Row(keep,toggleFolder,close),0,3);
            Controls.Add(layout);
        }

        private void RefreshFolders()
        {
            string selected=SelectedFolder;
            folders.BeginUpdate();
            try
            {
                folders.Items.Clear();
                foreach (string folder in history.ListFolders().OrderByDescending(path=>Path.GetFileName(path),StringComparer.Ordinal))
                {
                    var item=new ListViewItem(new[] { Path.GetFileName(folder),
                        history.GetLastWorkDate(folder).ToString("yyyy/MM/dd HH:mm"), ProtectionText(history.IsProtected(folder)),
                        history.IsCurrentFolder(folder) ? "今回分" : history.IsFolderOpen(folder) ? "追加済み" : "" })
                        { Tag=folder };
                    folders.Items.Add(item);
                    if (string.Equals(selected,folder,StringComparison.OrdinalIgnoreCase)) item.Selected=true;
                }
            }
            finally { folders.EndUpdate(); }
            UpdateButtons();
        }

        private void ApplyRetention(object sender,EventArgs e)
        {
            int days=(int)retention.Value;
            if (days==history.RetentionDays) return;
            try
            {
                string[] candidates=history.GetDeletionCandidates(days);
                if (candidates.Length>0 &&
                    MessageBox.Show(this,"保持日数を適用すると、"+candidates.Length+"件のフォルダーが削除対象になります。\n"+
                        "フォルダー内の履歴画像も削除されます。続けますか？",
                        "ScreenInk",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                    return;

                if (applyRetention(days,candidates)) RefreshFolders();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                MessageBox.Show(this,"保持日数の適用に失敗しました。\n"+ex.Message,"ScreenInk",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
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

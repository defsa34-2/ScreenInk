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
        private readonly Button keep,removeProtection,toggleFolder,apply;
        private readonly Label selectedCount;
        private readonly NumericUpDown retention;
        private readonly CheckBox autoDelete;
        private readonly Func<int,string[],bool> applyRetention;

        internal string SelectedFolder
        {
            get { return folders.SelectedItems.Count==1 ? (string)folders.SelectedItems[0].Tag : null; }
        }

        internal HistoryFoldersForm(CaptureHistory history,Func<int,string[],bool> applyRetention)
        {
            this.history=history;
            this.applyRetention=applyRetention;
            Text="ScreenInk  |  履歴フォルダーの管理"; Icon=Ui.AppIcon();
            Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(820,480); MinimumSize=new Size(665,405); ShowInTaskbar=false; BackColor=Ui.Paper;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=5, Padding=new Padding(16) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,118));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            layout.Controls.Add(Ui.Row(Ui.Text("履歴フォルダー",12,true),
                Ui.Text("Ctrl＋クリックで複数選択・Shift＋クリックで範囲選択",9)),0,0);

            folders=new ListView { Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true, MultiSelect=true,
                HideSelection=false, AccessibleName="履歴フォルダー" };
            folders.Columns.Add("フォルダー名 ↓",162);
            folders.Columns.Add("画像数",70);
            folders.Columns.Add("最終作業日",145);
            folders.Columns.Add("自動削除",90);
            folders.Columns.Add("履歴一覧への表示",128);
            layout.Controls.Add(folders,0,1);

            keep=Ui.Button("対象外にする",delegate { SetSelectionProtection(true); });
            keep.Name="protectSelectedFolders";
            removeProtection=Ui.Button("対象に戻す",delegate { SetSelectionProtection(false); });
            removeProtection.Name="unprotectSelectedFolders";
            selectedCount=Ui.Text("",9);
            toggleFolder=Ui.Button("履歴一覧に追加",ToggleSelectedFolder,true);
            var actions=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actions.Controls.Add(Ui.Row(Ui.Text("自動削除",9,true),keep,removeProtection,selectedCount),0,0);
            actions.Controls.Add(toggleFolder,1,0);
            layout.Controls.Add(actions,0,2);

            autoDelete=new CheckBox { Text="自動削除を有効にする", Checked=history.RetentionDays>0,
                AutoSize=true, Anchor=AnchorStyles.Left, Name="historyAutoDelete" };
            retention=new NumericUpDown { Minimum=1, Maximum=int.MaxValue, Value=history.RetentionDays==0 ? 30 : history.RetentionDays,
                Width=92, Anchor=AnchorStyles.Left, AccessibleName="保持日数", Name="historyRetentionDays" };
            apply=Ui.Button("適用",ApplyRetention);
            apply.Name="applyHistoryRetention";
            var settings=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,
                BackColor=Color.White,Padding=new Padding(10),Margin=new Padding(0,6,0,4) };
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.Controls.Add(Ui.Text("全体の自動削除設定",11,true),0,0);
            settings.Controls.Add(Ui.Text("「対象」のフォルダーは最終作業日を基準に整理します。今回分は起動中は削除されません。",9),0,1);
            settings.Controls.Add(Ui.Row(autoDelete,Ui.Text("保持日数",9),retention,Ui.Text("日",9),apply),0,2);
            layout.Controls.Add(settings,0,3);
            var close=Ui.Button("閉じる",delegate { Close(); });
            close.Anchor=AnchorStyles.Right; close.DialogResult=DialogResult.Cancel;
            CancelButton=close;
            layout.Controls.Add(close,0,4);
            Controls.Add(layout);

            autoDelete.CheckedChanged+=delegate { UpdateRetentionControls(); };
            retention.TextChanged+=delegate { UpdateRetentionControls(); };
            retention.ValueChanged+=delegate { UpdateRetentionControls(); };
            folders.SelectedIndexChanged+=delegate { UpdateButtons(); };
            folders.DoubleClick+=ToggleSelectedFolder;
            RefreshFolders();
            UpdateRetentionControls();
        }

        private void RefreshFolders()
        {
            var selected=folders.SelectedItems.Cast<ListViewItem>().Select(item=>(string)item.Tag)
                .ToArray();
            folders.BeginUpdate();
            try
            {
                folders.Items.Clear();
                foreach (string folder in history.ListFolders().OrderByDescending(path=>Path.GetFileName(path),StringComparer.Ordinal))
                {
                    bool protect=history.IsProtected(folder);
                    var item=new ListViewItem(new[] { Path.GetFileName(folder),history.CountImages(folder)+" 件",
                        history.GetLastWorkDate(folder).ToString("yyyy/MM/dd HH:mm"),protect ? "対象外" : "対象",
                        history.IsCurrentFolder(folder) ? "今回分" : history.IsFolderOpen(folder) ? "追加済み" : "未追加" })
                        { Tag=folder,UseItemStyleForSubItems=false };
                    if (protect) item.SubItems[3].ForeColor=Ui.Teal;
                    folders.Items.Add(item);
                    if (selected.Contains(folder,StringComparer.OrdinalIgnoreCase)) item.Selected=true;
                }
            }
            finally { folders.EndUpdate(); }
            UpdateButtons();
        }

        private void UpdateRetentionControls()
        {
            retention.Enabled=autoDelete.Checked;
            int days=0;
            bool valid=!autoDelete.Checked || (int.TryParse(retention.Text,out days) && days>0);
            apply.Enabled=valid && days!=history.RetentionDays;
        }

        private void ApplyRetention(object sender,EventArgs e)
        {
            int days=autoDelete.Checked ? (int)retention.Value : 0;
            if (days==history.RetentionDays) return;
            try
            {
                string[] candidates=history.GetDeletionCandidates(days);
                if (candidates.Length>0 &&
                    MessageBox.Show(this,"保持日数を適用すると、"+candidates.Length+"件のフォルダーと中の画像が削除されます。\n\n"+
                        string.Join("\n",candidates.Take(6).Select(path=>Path.GetFileName(path)))+
                        (candidates.Length>6 ? "\nほか "+(candidates.Length-6)+" 件" : "")+"\n\n続けますか？",
                        "ScreenInk",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                    return;

                if (applyRetention(days,candidates)) RefreshFolders();
                UpdateRetentionControls();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                MessageBox.Show(this,"保持日数の適用に失敗しました。\n"+ex.Message,"ScreenInk",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }

        private void UpdateButtons()
        {
            var selection=folders.SelectedItems.Cast<ListViewItem>().ToArray();
            selectedCount.Text=selection.Length+"件選択";
            keep.Enabled=selection.Any(item=>item.SubItems[3].Text=="対象");
            removeProtection.Enabled=selection.Any(item=>item.SubItems[3].Text=="対象外");
            string path=SelectedFolder;
            bool current=path!=null && history.IsCurrentFolder(path);
            toggleFolder.Enabled=path!=null && !current;
            toggleFolder.Text=current ? "今回分を表示中"
                : path!=null && history.IsFolderOpen(path) ? "履歴一覧から外す" : "履歴一覧に追加";
        }

        private void SetSelectionProtection(bool protect)
        {
            var errors=new System.Collections.Generic.List<string>();
            foreach (ListViewItem item in folders.SelectedItems)
            {
                string path=(string)item.Tag;
                try
                {
                    history.SetProtected(path,protect);
                    item.SubItems[3].Text=protect ? "対象外" : "対象";
                    item.SubItems[3].ForeColor=protect ? Ui.Teal : Ui.Navy;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { errors.Add(item.Text+" — "+ex.Message); }
            }
            UpdateButtons();
            if (errors.Count>0)
                MessageBox.Show(this,"設定を変更できないフォルダーがあります。\n"+string.Join("\n",errors),
                    "ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }

        private void ToggleSelectedFolder(object sender,EventArgs e)
        {
            if (toggleFolder.Enabled) DialogResult=DialogResult.OK;
        }
    }
}

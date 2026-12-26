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
        private readonly HistoryUi theme;
        private readonly HistoryTable folders;
        private readonly Button keep,removeProtection,toggleFolder,apply;
        private readonly Label selectedCount,folderCount;
        private readonly NumericUpDown retention;
        private readonly CheckBox autoDelete;
        private readonly Func<int,string[],bool> applyRetention;

        internal string[] FoldersToAdd { get; private set; } = Array.Empty<string>();
        internal string FolderToRemove { get; private set; }

        internal HistoryFoldersForm(CaptureHistory history,Func<int,string[],bool> applyRetention,HistoryUi appearance)
        {
            theme=appearance ?? HistoryUi.Green;
            this.history=history;
            this.applyRetention=applyRetention;
            Text="ScreenInk  |  履歴フォルダーの管理"; Icon=Ui.AppIcon();
            Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(865,560); MinimumSize=new Size(690,435); ShowInTaskbar=false; BackColor=theme.Surface;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(17,12,17,6) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,62));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,116));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,45));

            var intro=new FlowLayoutPanel { Dock=DockStyle.Fill,Margin=Padding.Empty,
                FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(2,0,0,0) };
            var heading=Ui.Text("履歴フォルダーの管理");
            heading.Font=HistoryUi.Heading;
            heading.Margin=new Padding(0,0,0,1);
            intro.Controls.Add(heading);
            var help=Ui.Text("過去のフォルダーをキャプチャ履歴の一覧に追加できます。",9);
            help.ForeColor=Ui.Muted;
            intro.Controls.Add(help);
            layout.Controls.Add(intro,0,0);

            var folderCard=new HistoryCard(theme) { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(12,3,12,3),
                Margin=new Padding(0,0,0,4) };
            folderCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            folderCard.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            folderCard.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            folderCard.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
            folderCount=Ui.Text("履歴フォルダー",11,true);
            var selectionHelp=Ui.Text("Ctrl＋クリックで複数選択・Shift＋クリックで範囲選択",9);
            selectionHelp.ForeColor=Ui.Muted;
            var cardHeading=theme.Tools(folderCount,selectionHelp);
            cardHeading.Padding=new Padding(8,0,0,0);
            folderCard.Controls.Add(cardHeading,0,0);
            layout.Controls.Add(folderCard,0,1);

            folders=new HistoryTable(theme,true) { Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=true,
                HideSelection=false,AccessibleName="履歴フォルダー",Margin=Padding.Empty };
            folders.Columns.Add("フォルダー名 ↓",162);
            folders.Columns.Add("画像数",70);
            folders.Columns.Add("最終作業日",145);
            folders.Columns.Add("自動削除",90);
            folders.Columns.Add("履歴一覧への表示",128);
            folders.SizeColumns(0,"20261225_999","99999 件","2026/12/25 23:59","対象外","追加済み");
            int folderMinimumWidth=folders.MinimumTableWidth+layout.Padding.Horizontal+folderCard.Padding.Horizontal+Width-ClientSize.Width;
            MinimumSize=new Size(Math.Max(MinimumSize.Width,folderMinimumWidth),MinimumSize.Height);
            folderCard.Controls.Add(folders,0,1);

            keep=theme.Button("対象外にする",delegate { SetSelectionProtection(true); });
            keep.Name="protectSelectedFolders";
            removeProtection=theme.Button("対象に戻す",delegate { SetSelectionProtection(false); });
            removeProtection.Name="unprotectSelectedFolders";
            selectedCount=Ui.Text("",9);
            toggleFolder=theme.Button("履歴一覧に追加",ApplyFolderSelection,true);
            toggleFolder.Name="applyHistoryFolderSelection";
            var actions=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,
                Padding=new Padding(0,3,0,0),Margin=Padding.Empty,BackColor=theme.Card };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var policyTools=theme.Tools(Ui.Text("自動削除",9,true),keep,removeProtection,selectedCount);
            policyTools.BackColor=theme.Card;
            actions.Controls.Add(policyTools,0,0);
            actions.Controls.Add(toggleFolder,1,0);
            folderCard.Controls.Add(actions,0,2);

            autoDelete=new HistoryToggle(theme,true) { Text="自動削除を有効にする",Checked=history.RetentionDays>0,
                Font=Font,AutoSize=false,MinimumSize=new Size(0,30),Anchor=AnchorStyles.Left,Name="historyAutoDelete",Cursor=Cursors.Hand };
            autoDelete.MinimumSize=autoDelete.Size=autoDelete.GetPreferredSize(Size.Empty);
            retention=new NumericUpDown { Minimum=1, Maximum=int.MaxValue, Value=history.RetentionDays==0 ? 30 : history.RetentionDays,
                Width=82, Anchor=AnchorStyles.Left, AccessibleName="保持日数", Name="historyRetentionDays" };
            apply=theme.Button("適用",ApplyRetention);
            apply.Name="applyHistoryRetention";
            var settings=new HistoryCard(theme) { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,
                Padding=new Padding(12,7,12,4),Margin=new Padding(0,4,0,4) };
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.Controls.Add(Ui.Text("全体の自動削除設定",11,true),0,0);
            var retentionHelp=Ui.Text("「対象」のうち、最終作業日から保持日数が経過したフォルダーを整理します。今回分は起動中は削除されません。",9);
            retentionHelp.ForeColor=Ui.Muted;
            settings.Controls.Add(retentionHelp,0,1);
            var retentionTools=theme.Tools(autoDelete,Ui.Text("保持日数",9),retention,Ui.Text("日",9),apply);
            retentionTools.BackColor=theme.Card;
            settings.Controls.Add(retentionTools,0,2);
            layout.Controls.Add(settings,0,2);
            var close=theme.Button("閉じる",delegate { Close(); });
            close.Anchor=AnchorStyles.Right; close.DialogResult=DialogResult.Cancel;
            CancelButton=close;
            layout.Controls.Add(close,0,3);
            Controls.Add(layout);

            autoDelete.CheckedChanged+=delegate { UpdateRetentionControls(); };
            retention.TextChanged+=delegate { UpdateRetentionControls(); };
            retention.ValueChanged+=delegate { UpdateRetentionControls(); };
            folders.SelectedIndexChanged+=delegate { UpdateButtons(); };
            folders.DoubleClick+=delegate
            {
                if (folders.SelectedItems.Count==1) ApplyFolderSelection(folders,EventArgs.Empty);
            };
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
                    folders.Items.Add(item);
                    if (selected.Contains(folder,StringComparer.OrdinalIgnoreCase)) item.Selected=true;
                }
            }
            finally { folders.EndUpdate(); }
            folderCount.Text="履歴フォルダー（"+folders.Items.Count+"件）";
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
                    HistoryDialog.Show(this,theme,"保持日数を適用すると、"+candidates.Length+"件のフォルダーと中の画像が削除されます。\n\n"+
                        string.Join("\n",candidates.Take(6).Select(path=>Path.GetFileName(path)))+
                        (candidates.Length>6 ? "\nほか "+(candidates.Length-6)+" 件" : "")+"\n\n続けますか？",
                        "ScreenInk",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                    return;

                if (applyRetention(days,candidates)) RefreshFolders();
                UpdateRetentionControls();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                HistoryDialog.Show(this,theme,"保持日数の適用に失敗しました。\n"+ex.Message,"ScreenInk",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }

        private void UpdateButtons()
        {
            var selection=folders.SelectedItems.Cast<ListViewItem>().ToArray();
            selectedCount.Text=selection.Length+"件選択";
            keep.Enabled=selection.Any(item=>item.SubItems[3].Text=="対象");
            removeProtection.Enabled=selection.Any(item=>item.SubItems[3].Text=="対象外");
            var paths=selection.Select(item=>(string)item.Tag).ToArray();
            string single=paths.Length==1 ? paths[0] : null;
            bool current=single!=null && history.IsCurrentFolder(single);
            bool remove=single!=null && history.IsFolderOpen(single) && !current;
            toggleFolder.Enabled=remove || paths.Any(CanAddFolder);
            toggleFolder.Text=current ? "今回分を表示中" : remove ? "履歴一覧から外す" : "履歴一覧に追加";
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
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { errors.Add(item.Text+" — "+ex.Message); }
            }
            UpdateButtons();
            if (errors.Count>0)
                HistoryDialog.Show(this,theme,"設定を変更できないフォルダーがあります。\n"+string.Join("\n",errors),
                    "ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }

        private bool CanAddFolder(string path)
        {
            return !history.IsCurrentFolder(path) && !history.IsFolderOpen(path);
        }

        private void ApplyFolderSelection(object sender,EventArgs e)
        {
            if (!toggleFolder.Enabled) return;
            var paths=folders.SelectedItems.Cast<ListViewItem>().Select(item=>(string)item.Tag).ToArray();
            FoldersToAdd=paths.Where(CanAddFolder).ToArray();
            FolderToRemove=FoldersToAdd.Length==0 && paths.Length==1 ? paths[0] : null;
            DialogResult=DialogResult.OK;
        }
    }
}

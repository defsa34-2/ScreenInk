using System;
using System.Drawing;
using System.Windows.Forms;

namespace ScreenInk
{
    internal static class Ui
    {
        internal static readonly Color Navy=Color.FromArgb(22,42,48), Teal=Color.FromArgb(15,100,88),
            Mint=Color.FromArgb(147,240,202), Paper=Color.FromArgb(247,249,248), Muted=Color.FromArgb(82,101,103);
        internal static readonly Font Body=new Font("Yu Gothic UI",10f);
        internal static Label Text(string text,int size=10,bool bold=false)
        {
            return new Label { Text=text, AutoSize=true, Font=new Font("Yu Gothic UI",size,bold ? FontStyle.Bold : FontStyle.Regular),
                ForeColor=Navy, Margin=new Padding(0,4,6,4), Anchor=AnchorStyles.Left };
        }
        internal static Button Button(string caption,EventHandler click,bool primary=false)
        {
            var b=new Button { Text=caption,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                FlatStyle=FlatStyle.Flat, UseVisualStyleBackColor=false, BackColor=primary ? Teal : Color.White,
                ForeColor=primary ? Color.White : Navy, Padding=new Padding(9,3,9,3), Margin=new Padding(0,2,6,2), Cursor=Cursors.Hand };
            b.FlatAppearance.BorderColor=primary ? Teal : Color.FromArgb(195,209,205);
            b.Click+=click; return b;
        }
        internal static FlowLayoutPanel Row(params Control[] items)
        {
            var row=new FlowLayoutPanel { AutoSize=true, Dock=DockStyle.Top, WrapContents=true, Margin=new Padding(0,1,0,6) };
            row.Controls.AddRange(items); return row;
        }
        internal static Icon AppIcon() { return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone(); }
    }

    internal sealed class KeyDialog : Form
    {
        internal Binding Result;
        private readonly Command action;
        private readonly Label status;
        internal KeyDialog(Command action)
        {
            this.action=action;
            Text="キーの割り当て"; Font=Ui.Body; AutoScaleMode=AutoScaleMode.Dpi; ShowInTaskbar=false;
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=MinimizeBox=false;
            StartPosition=FormStartPosition.CenterParent; ClientSize=new Size(436,174); BackColor=Ui.Paper;
            var panel=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,Padding=new Padding(18),WrapContents=false };
            panel.Controls.Add(Ui.Text(Settings.Labels[(int)action],15,true));
            status=Ui.Text("設定するキーの組み合わせを押してください。"); panel.Controls.Add(status);
            panel.Controls.Add(Ui.Text("Ctrl / Alt / Shift との組み合わせ、または F キー単独",9));
            panel.Controls.Add(Ui.Button("キャンセル",delegate { DialogResult=DialogResult.Cancel; }));
            Controls.Add(panel);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            var key=keyData & Keys.KeyCode; var mods=keyData & Keys.Modifiers;
            if (key==Keys.Escape) { DialogResult=DialogResult.Cancel; return true; }
            if (key==Keys.ControlKey || key==Keys.ShiftKey || key==Keys.Menu) return true;
            if (!Binding.Valid(key,mods)) { status.Text="このキーは使用できません。別の組み合わせを押してください。"; return true; }
            Result=new Binding(action,key,mods); DialogResult=DialogResult.OK; return true;
        }
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;

namespace ScreenInk
{
    internal static class Ui
    {
        internal static readonly Color Navy=Color.FromArgb(22,42,48), Teal=Color.FromArgb(15,100,88),
            Mint=Color.FromArgb(147,240,202), Paper=Color.FromArgb(247,249,248), Muted=Color.FromArgb(82,101,103),
            Border=Color.FromArgb(214,225,224);
        internal static readonly Font Body=new Font("Yu Gothic UI",10f);
        private static readonly Bitmap Checkerboard=CreateCheckerboard(Color.White,Color.WhiteSmoke);
        private static readonly Bitmap PreviewCheckerboard=CreateCheckerboard(
            Color.FromArgb(245,247,247),Color.FromArgb(222,228,228));

        private static Bitmap CreateCheckerboard(Color light,Color dark)
        {
            const int square=12;
            var tile=new Bitmap(square*2,square*2);
            using (var graphics=Graphics.FromImage(tile))
            {
                using (var brush=new SolidBrush(dark))
                {
                    graphics.Clear(light);
                    graphics.FillRectangle(brush,0,0,square,square);
                    graphics.FillRectangle(brush,square,square,square,square);
                }
            }
            return tile;
        }

        internal static void PaintCheckerboard(Graphics graphics,Rectangle bounds,bool preview=false)
        {
            using (var brush=new TextureBrush(preview ? PreviewCheckerboard : Checkerboard))
                graphics.FillRectangle(brush,bounds);
        }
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

        internal static Bitmap ColorSwatch(Color color)
        {
            var swatch=new Bitmap(16,16);
            using (var graphics=Graphics.FromImage(swatch))
            using (var brush=new SolidBrush(color))
            {
                graphics.FillRectangle(brush,1,1,14,14);
                graphics.DrawRectangle(Pens.DimGray,1,1,13,13);
            }
            return swatch;
        }

        internal static Icon WindowInkIcon()
        {
            using (var image=new Bitmap(32,32))
            using (var graphics=Graphics.FromImage(image))
            using (var frame=new Pen(Color.White,2.5f))
            {
                graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.FillEllipse(Brushes.RoyalBlue,1,1,30,30);
                graphics.DrawRectangle(frame,7,9,18,14);
                graphics.DrawLine(frame,8,13,24,13);
                IntPtr handle=image.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { Native.DestroyIcon(handle); }
            }
        }

        internal static Icon ScrollIcon()
        {
            using (var image=new Bitmap(32,32))
            using (var graphics=Graphics.FromImage(image))
            using (var background=new SolidBrush(Teal))
            using (var marker=new Pen(Color.White,3.5f))
            {
                graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.FillEllipse(background,1,1,30,30);
                marker.StartCap=marker.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                marker.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;
                graphics.DrawLine(marker,16,7,16,23);
                graphics.DrawLines(marker,new[] { new Point(10,18),new Point(16,24),new Point(22,18) });
                IntPtr handle=image.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { Native.DestroyIcon(handle); }
            }
        }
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

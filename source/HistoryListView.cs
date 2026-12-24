using System;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class HistoryListView : ListView
    {
        internal event Action<int> ExportCheckToggled;

        protected override void WndProc(ref Message message)
        {
            const int leftDown=0x0201, leftUp=0x0202, leftDoubleClick=0x0203;
            if ((message.Msg==leftDown || message.Msg==leftUp || message.Msg==leftDoubleClick) && Columns.Count>0)
            {
                long position=message.LParam.ToInt64();
                int x=(short)(position&0xffff);
                int y=(short)((position>>16)&0xffff);
                if (x>=0 && x<Columns[0].Width)
                {
                    var item=GetItemAt(x,y);
                    if (item!=null)
                    {
                        if (message.Msg==leftDown)
                        {
                            Focus();
                            ExportCheckToggled?.Invoke(item.Index);
                        }
                        return;
                    }
                }
            }
            base.WndProc(ref message);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData==Keys.Space && SelectedIndices.Count==1)
            {
                ExportCheckToggled?.Invoke(SelectedIndices[0]);
                e.SuppressKeyPress=true;
            }
            base.OnKeyDown(e);
        }
    }
}

using System;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class HistoryListView : HistoryTable
    {
        internal HistoryListView(HistoryUi theme) : base(theme,false) { }

        internal event Action<int> ExportCheckToggled;
        internal event Action ExportCheckAllRequested;

        protected override void WndProc(ref Message message)
        {
            const int leftDown=0x0201, leftUp=0x0202, leftDoubleClick=0x0203;
            if ((message.Msg==leftDown || message.Msg==leftUp || message.Msg==leftDoubleClick) && Columns.Count>0)
            {
                long position=message.LParam.ToInt64();
                int x=(short)(position&0xffff);
                int y=(short)((position>>16)&0xffff);
                if (x>=0 && x<Columns[0].Width && ClientRectangle.Contains(x,y))
                {
                    int index=RowAt(y);
                    if (index>=0)
                    {
                        if (message.Msg==leftDown) ExportCheckToggled?.Invoke(index);
                        return;
                    }
                }
            }
            base.WndProc(ref message);
        }

        private int RowAt(int y)
        {
            if (VirtualListSize==0 || TopItem==null) return -1;
            int first=TopItem.Index;
            var bounds=GetItemRect(first);
            if (y<bounds.Top || bounds.Height==0) return -1;
            int index=first+(y-bounds.Top)/bounds.Height;
            return index<VirtualListSize ? index : -1;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData==(Keys.Control|Keys.A))
            {
                ExportCheckAllRequested?.Invoke();
                e.SuppressKeyPress=true;
            }
            else if (e.KeyData==Keys.Space && SelectedIndices.Count==1)
            {
                ExportCheckToggled?.Invoke(SelectedIndices[0]);
                e.SuppressKeyPress=true;
            }
            base.OnKeyDown(e);
        }
    }
}

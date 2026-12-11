using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class Hotkeys : NativeWindow, IDisposable
    {
        private const int Base=100, EscapeId=200;
        private readonly HashSet<int> active = new HashSet<int>();
        internal event Action<Command> Pressed;
        internal event Action EscapePressed, DisplayChanged;
        internal Hotkeys()
        {
            CreateHandle(new CreateParams { Caption="ScreenInk Shortcuts", ExStyle=0x80 });
        }
        internal readonly Dictionary<Command,string> Failures = new Dictionary<Command,string>();
        internal void Register(IEnumerable<Binding> bindings)
        {
            Clear();
            Failures.Clear();
            foreach (var binding in bindings.Where(b=>b.Key!=Keys.None))
            {
                uint mods=0x4000; // MOD_NOREPEAT
                if ((binding.Modifiers & Keys.Control)!=0) mods|=2;
                if ((binding.Modifiers & Keys.Alt)!=0) mods|=1;
                if ((binding.Modifiers & Keys.Shift)!=0) mods|=4;
                int id=Base+(int)binding.Action;
                if (Native.RegisterHotKey(Handle,id,mods,(uint)binding.Key)) active.Add(id);
                else
                {
                    int error=Marshal.GetLastWin32Error();
                    string reason=error==1409 ? "使用中" : "登録失敗 / Windows エラー "+error;
                    Failures[binding.Action]=Settings.Labels[(int)binding.Action]+"  ("+binding+")  "+reason;
                }
            }
        }
        internal void Clear()
        {
            foreach (var id in active) Native.UnregisterHotKey(Handle,id);
            active.Clear();
        }
        private bool escape;
        internal void SetEscape(bool on)
        {
            if (on && !escape) escape=Native.RegisterHotKey(Handle,EscapeId,0x4000,(uint)Keys.Escape);
            if (!on && escape) { Native.UnregisterHotKey(Handle,EscapeId); escape=false; }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x312)
            {
                int id=m.WParam.ToInt32();
                if (id==EscapeId && escape) EscapePressed?.Invoke();
                else if (active.Contains(id)) Pressed?.Invoke((Command)(id-Base));
                return;
            }
            if (m.Msg==0x7E) DisplayChanged?.Invoke();
            base.WndProc(ref m);
        }
        public void Dispose() { Clear(); SetEscape(false); DestroyHandle(); }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class Hotkeys : NativeWindow, IDisposable
    {
        private const int Base=100, EscapeId=200, ShowMenuMessage=0x8001, OutsideClickMessage=0x8002, MouseDiagnosticMessage=0x8003;
        private const int LeftDown=0x201, RightDown=0x204, RightUp=0x205, MiddleDown=0x207, ExtraDown=0x20B;
        [Flags]
        private enum MouseModifiers { None=0, Ctrl=1, Alt=2, Shift=4, Windows=8 }
        private const int ConsumedFlag=0x10, OpenFlag=0x20, PostFailedFlag=0x40;
        private delegate IntPtr MouseHook(int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll",SetLastError=true)]
        private static extern IntPtr SetWindowsHookEx(int kind,MouseHook callback,IntPtr module,uint thread);
        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        private readonly MouseHook mouseCallback;
        private IntPtr mouseHook;
        private bool menuClickHeld;
        private readonly HashSet<int> active = new HashSet<int>();
        internal event Action<Command> Pressed;
        internal event Action EscapePressed, DisplayChanged;
        internal event Action<Point> MenuRequested, MousePressed;
        internal event Action<string> Diagnostic;
        internal bool MouseDiagnosticsEnabled { get; set; }
        internal bool MouseMenuRegistered { get { return mouseHook!=IntPtr.Zero; } }
        private bool menuVisible, toolUsesEscape, escape;
        internal bool MenuVisible
        {
            get { return menuVisible; }
            set { menuVisible=value; UpdateEscapeRegistration(); }
        }
        internal Hotkeys()
        {
            CreateHandle(new CreateParams { Caption="ScreenInk Shortcuts", ExStyle=0x80 });
            mouseCallback=HandleMouse;
        }
        internal bool StartMouseMenu()
        {
            mouseHook=SetWindowsHookEx(14,mouseCallback,GetModuleHandle(null),0);
            int error=mouseHook==IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
            if (MouseDiagnosticsEnabled) Diagnostic?.Invoke("マウス監視 登録="+(mouseHook!=IntPtr.Zero)+" error="+error);
            return mouseHook!=IntPtr.Zero;
        }
        private IntPtr HandleMouse(int code,IntPtr message,IntPtr data)
        {
            if (code<0) return CallNextHookEx(IntPtr.Zero,code,message,data);

            int button=message.ToInt32();
            if (button==RightDown || button==RightUp)
            {
                var modifiers=button==RightDown || MouseDiagnosticsEnabled ? ReadMouseModifiers() : MouseModifiers.None;
                bool menuModifiers=modifiers==(MouseModifiers.Ctrl | MouseModifiers.Alt);
                bool consumed=RouteMenuMouseButton(button,menuModifiers,out bool openMenu);
                if (MouseDiagnosticsEnabled)
                {
                    int flags=(int)modifiers | (consumed ? ConsumedFlag : 0) | (openMenu ? OpenFlag : 0);
                    PostMessage(Handle,MouseDiagnosticMessage,new IntPtr(button),new IntPtr(flags));
                }
                if (openMenu && !PostMousePoint(ShowMenuMessage,data) && MouseDiagnosticsEnabled)
                    PostMessage(Handle,MouseDiagnosticMessage,new IntPtr(button),new IntPtr(PostFailedFlag));
                if (consumed) return new IntPtr(1);
            }
            if (MenuVisible && (button==LeftDown || button==RightDown || button==MiddleDown || button==ExtraDown))
                PostMousePoint(OutsideClickMessage,data);
            return CallNextHookEx(IntPtr.Zero,code,message,data);
        }
        private bool PostMousePoint(int message,IntPtr data)
        {
            // MSLLHOOKSTRUCT begins with a screen-coordinate POINT.
            int x=Marshal.ReadInt32(data,0), y=Marshal.ReadInt32(data,4);
            return PostMessage(Handle,message,new IntPtr(x),new IntPtr(y));
        }
        private static MouseModifiers ReadMouseModifiers()
        {
            MouseModifiers modifiers=MouseModifiers.None;
            if (IsDown(Keys.ControlKey)) modifiers|=MouseModifiers.Ctrl;
            if (IsDown(Keys.Menu)) modifiers|=MouseModifiers.Alt;
            if (IsDown(Keys.ShiftKey)) modifiers|=MouseModifiers.Shift;
            if (IsDown(Keys.LWin) || IsDown(Keys.RWin)) modifiers|=MouseModifiers.Windows;
            return modifiers;
        }
        private static bool IsDown(Keys key) { return GetAsyncKeyState((int)key)<0; }

        private bool RouteMenuMouseButton(int button,bool menuModifiers,out bool openMenu)
        {
            openMenu=false;
            if (button==RightDown)
            {
                menuClickHeld=menuModifiers;
                openMenu=menuClickHeld;
                return menuClickHeld;
            }
            if (button!=RightUp || !menuClickHeld) return false;
            menuClickHeld=false;
            return true;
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
        internal void SetEscape(bool on)
        {
            toolUsesEscape=on;
            UpdateEscapeRegistration();
        }
        private void UpdateEscapeRegistration()
        {
            bool needed=toolUsesEscape || menuVisible;
            if (needed && !escape)
            {
                escape=Native.RegisterHotKey(Handle,EscapeId,0x4000,(uint)Keys.Escape);
                int error=escape ? 0 : Marshal.GetLastWin32Error();
                if (MouseDiagnosticsEnabled) Diagnostic?.Invoke("Esc 登録="+escape+" error="+error);
            }
            if (!needed && escape)
            {
                Native.UnregisterHotKey(Handle,EscapeId);
                escape=false;
                if (MouseDiagnosticsEnabled) Diagnostic?.Invoke("Esc 登録解除");
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==MouseDiagnosticMessage)
            {
                int flags=m.LParam.ToInt32();
                if ((flags & PostFailedFlag)!=0) Diagnostic?.Invoke("メニュー表示要求の送信失敗");
                else Diagnostic?.Invoke("右ボタン "+(m.WParam.ToInt32()==RightDown ? "Down" : "Up")+
                    " modifiers="+(MouseModifiers)(flags & 0x0F)+" consume="+((flags & ConsumedFlag)!=0)+
                    " show="+((flags & OpenFlag)!=0));
                return;
            }
            if (m.Msg==ShowMenuMessage || m.Msg==OutsideClickMessage)
            {
                var point=new Point(m.WParam.ToInt32(),m.LParam.ToInt32());
                if (m.Msg==ShowMenuMessage) MenuRequested?.Invoke(point);
                else MousePressed?.Invoke(point);
                return;
            }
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
        public void Dispose()
        {
            if (mouseHook!=IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
            MenuVisible=false;
            Clear(); SetEscape(false); DestroyHandle();
        }
    }
}

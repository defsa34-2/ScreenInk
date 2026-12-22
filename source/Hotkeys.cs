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
        private const int Base=100, EscapeId=200, ShowMenuMessage=0x8001, OutsideClickMessage=0x8002;
        private const int LeftDown=0x201, RightDown=0x204, RightUp=0x205, MiddleDown=0x207, ExtraDown=0x20B;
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
            return mouseHook!=IntPtr.Zero;
        }
        private IntPtr HandleMouse(int code,IntPtr message,IntPtr data)
        {
            if (code<0) return CallNextHookEx(IntPtr.Zero,code,message,data);

            int button=message.ToInt32();
            if (button==RightDown || button==RightUp)
            {
                bool menuModifiers=button==RightDown && IsDown(Keys.ControlKey) && IsDown(Keys.Menu) &&
                    !IsDown(Keys.ShiftKey) && !IsDown(Keys.LWin) && !IsDown(Keys.RWin);
                if (RouteMenuMouseButton(button,menuModifiers,out bool openMenu))
                {
                    if (openMenu) PostMousePoint(ShowMenuMessage,data);
                    return new IntPtr(1);
                }
            }
            if (MenuVisible && (button==LeftDown || button==RightDown || button==MiddleDown || button==ExtraDown))
                PostMousePoint(OutsideClickMessage,data);
            return CallNextHookEx(IntPtr.Zero,code,message,data);
        }
        private void PostMousePoint(int message,IntPtr data)
        {
            // MSLLHOOKSTRUCT begins with a screen-coordinate POINT.
            int x=Marshal.ReadInt32(data,0), y=Marshal.ReadInt32(data,4);
            PostMessage(Handle,message,new IntPtr(x),new IntPtr(y));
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
            if (needed && !escape) escape=Native.RegisterHotKey(Handle,EscapeId,0x4000,(uint)Keys.Escape);
            if (!needed && escape) { Native.UnregisterHotKey(Handle,EscapeId); escape=false; }
        }
        protected override void WndProc(ref Message m)
        {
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

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ScreenInk")]
[assembly: AssemblyProduct("ScreenInk")]
[assembly: AssemblyDescription("画面に直接書き込めるキャプチャツール")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace ScreenInk
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            string name=@"Local\ScreenInk_7B5D4DB7_"+WindowsIdentity.GetCurrent().User.Value;
            using (var mutex=new Mutex(true,name,out first))
            {
                if (!first) return;
                try
                {
                    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                    var store=new Store(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ScreenInk"));
                    string notice;
                    var settings=store.Load(out notice);
                    using (var app=new TrayApp(store,settings))
                    {
                        if (notice!=null) MessageBox.Show(notice,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        Application.Run(app);
                    }
                }
                catch (Exception ex) { MessageBox.Show(ex.Message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Error); }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly Store store;
        private Settings settings;
        private readonly Hotkeys hotkeys=new Hotkeys();
        private readonly Overlay overlay;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu=new ContextMenuStrip();
        private readonly Icon icon=Ui.AppIcon();
        private readonly Dictionary<Command,ToolStripMenuItem> commands=new Dictionary<Command,ToolStripMenuItem>();
        private readonly ToolStripMenuItem keyStatus=new ToolStripMenuItem("ショートカットの登録状況…");
        private readonly ToolStripMenuItem captureModes=new ToolStripMenuItem("キャプチャモード");
        private readonly System.Windows.Forms.Timer captureDelay=new System.Windows.Forms.Timer { Interval=110 };
        private Rectangle pendingArea;
        private IntPtr pendingWindow;
        private bool drawing,busy,exiting,disposed;
        private SettingsForm editor;
        private PreviewForm preview;

        internal TrayApp(Store store,Settings settings)
        {
            this.store=store; this.settings=settings;
            overlay=new Overlay(settings);
            overlay.Selected+=StartCapture; overlay.Cancelled+=CancelTool;
            hotkeys.Pressed+=Run; hotkeys.EscapePressed+=CancelTool;
            hotkeys.DisplayChanged+=delegate
            {
                captureDelay.Stop(); busy=false; overlay.ChangeDesktop(); RestoreMode();
            };
            Add(Command.Draw); Add(Command.Color); Add(Command.Width); Add(Command.Undo); Add(Command.Clear);
            menu.Items.Add(new ToolStripSeparator());
            Add(Command.Capture);
            foreach (CaptureMode mode in Enum.GetValues(typeof(CaptureMode)))
            {
                captureModes.DropDownItems.Add(Settings.CaptureLabels[(int)mode],null,delegate { ChangeCaptureMode(mode); });
            }
            menu.Items.Add(captureModes);
            menu.Items.Add(new ToolStripSeparator()); Add(Command.Settings);
            keyStatus.Click+=delegate { MessageBox.Show(string.Join("\n",hotkeys.Failures.Values),"ショートカットの登録状況",MessageBoxButtons.OK,MessageBoxIcon.Information); };
            menu.Items.Add(keyStatus);
            menu.Items.Add("終了",null,delegate { ExitThread(); });
            menu.Opening+=delegate { UpdateMenu(); };
            tray=new NotifyIcon { Text="ScreenInk  |  通常モード",Icon=icon,ContextMenuStrip=menu,Visible=true };
            tray.DoubleClick+=delegate { Run(Command.Settings); };
            captureDelay.Tick+=delegate { captureDelay.Stop(); FinishCapture(); };
            hotkeys.Register(settings.Shortcuts);
            if (hotkeys.Failures.Count>0)
                Balloon("一部のショートカットを登録できませんでした","トレイの「ショートカットの登録状況」で確認できます。");
            else Balloon("ScreenInk を起動しました","描画切替  "+KeyName(Command.Draw)+"\n右クリックで設定を開けます。");
            store.Log("起動"); Application.ThreadException+=ThreadError;
        }
        private void ThreadError(object sender,ThreadExceptionEventArgs e)
        {
            store.Log("操作エラー "+e.Exception); captureDelay.Stop(); busy=false; drawing=false;
            overlay.HideLayer(); hotkeys.SetEscape(false);
            MessageBox.Show(e.Exception.Message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        private string KeyName(Command cmd) { return settings.Shortcuts[(int)cmd].ToString(); }
        private void Add(Command cmd)
        {
            var item=new ToolStripMenuItem(Settings.Labels[(int)cmd],null,delegate { Run(cmd); });
            menu.Items.Add(item); commands[cmd]=item;
        }
        private void UpdateMenu()
        {
            foreach (var pair in commands)
                pair.Value.ShortcutKeyDisplayString=settings.Shortcuts[(int)pair.Key].Key==Keys.None ? "" : KeyName(pair.Key);
            commands[Command.Draw].Checked=drawing;
            commands[Command.Capture].Text="キャプチャ（"+Settings.CaptureLabels[(int)settings.CaptureMode]+"）";
            captureModes.Enabled=editor==null && !busy;
            for (int index=0;index<captureModes.DropDownItems.Count;index++)
                ((ToolStripMenuItem)captureModes.DropDownItems[index]).Checked=index==(int)settings.CaptureMode;
            keyStatus.Visible=hotkeys.Failures.Count>0;
            commands[Command.Color].Text="次のペン色   "+settings.Colors[settings.ColorIndex];
            commands[Command.Width].Text="次の線幅   "+settings.Width+" px";
        }
        private void Balloon(string title,string message)
        { tray.ShowBalloonTip(1800,title,message,ToolTipIcon.Info); }
        private void RestoreMode()
        {
            if (exiting || busy || editor!=null || preview!=null) return;
            overlay.SetMode(drawing ? ToolMode.Draw : ToolMode.Normal);
            hotkeys.SetEscape(drawing);
            tray.Text=drawing ? "ScreenInk  |  描画モード" : "ScreenInk  |  通常モード";
        }
        private void CancelTool()
        {
            if (overlay.Mode==ToolMode.Draw) drawing=false;
            RestoreMode();
        }
        internal void Run(Command cmd)
        {
            if (exiting || busy) return;
            if (editor!=null) { if (cmd==Command.Settings && editor.Enabled) editor.Activate(); return; }
            if (preview!=null)
            {
                if (!preview.Enabled) return;
                preview.Close();
            }
            store.Log("操作 "+cmd);
            switch (cmd)
            {
                case Command.Draw: drawing=!drawing; RestoreMode(); break;
                case Command.Undo: overlay.EndGesture(); overlay.Ink.Undo(); RestoreMode(); break;
                case Command.Clear: overlay.EndGesture(); overlay.Ink.Clear(); RestoreMode(); break;
                case Command.Color: case Command.Width: CyclePen(cmd); break;
                case Command.Capture: BeginCapture(); break;
                case Command.Settings: OpenSettings(); break;
            }
        }
        private void BeginCapture()
        {
            if (settings.CaptureMode==CaptureMode.Desktop)
            {
                StartCapture(SystemInformation.VirtualScreen,IntPtr.Zero);
                return;
            }
            bool region=settings.CaptureMode==CaptureMode.Region;
            overlay.SetMode(region ? ToolMode.Region : ToolMode.Window);
            hotkeys.SetEscape(true);
            tray.Text=region ? "ScreenInk  |  範囲をドラッグ" : "ScreenInk  |  ウィンドウをクリック";
        }
        private void ChangeCaptureMode(CaptureMode mode)
        {
            if (busy || editor!=null || settings.CaptureMode==mode) return;
            var next=settings.Copy();
            next.CaptureMode=mode;
            try
            {
                store.Save(next);
                settings=next;
                overlay.Settings=next;
                if (overlay.Mode==ToolMode.Region || overlay.Mode==ToolMode.Window) RestoreMode();
            }
            catch (Exception ex)
            {
                store.Log("キャプチャモードの保存に失敗 "+ex);
                Balloon("キャプチャモードを保存できませんでした",ex.Message);
            }
        }
        private void CyclePen(Command cmd)
        {
            var next=settings.Copy();
            if (cmd==Command.Color) next.ColorIndex=(next.ColorIndex+1)%next.Colors.Length;
            else next.WidthIndex=(next.WidthIndex+1)%next.Widths.Length;
            try { store.Save(next); settings=next; overlay.Settings=next; overlay.UpdatePen(); }
            catch (Exception ex) { store.Log("ペン設定エラー "+ex); Balloon("ペン設定を更新できませんでした",ex.Message); }
            if (!drawing) Balloon("ペン",settings.Colors[settings.ColorIndex]+"  /  "+settings.Width+" px");
        }
        private void OpenSettings()
        {
            overlay.HideLayer(); hotkeys.SetEscape(false);
            editor=new SettingsForm(settings,ApplySettings,delegate(bool on)
            { if (on) hotkeys.Register(settings.Shortcuts); else hotkeys.Clear(); },store.FilePath);
            editor.FormClosed+=delegate { editor=null; RestoreMode(); };
            editor.Show(); editor.Activate();
        }
        private string ApplySettings(Settings candidate)
        {
            var changed=candidate.Shortcuts.Where(b=>settings.Shortcuts.Any(old=>old.Action==b.Action &&
                (old.Key!=b.Key || old.Modifiers!=b.Modifiers))).Select(b=>b.Action).ToArray();
            if (changed.Length>0)
            {
                var previouslyUnavailable=hotkeys.Failures.Keys.Except(changed).ToArray();
                hotkeys.Register(candidate.Shortcuts);
                var errors=hotkeys.Failures.Where(kv=>!previouslyUnavailable.Contains(kv.Key)).Select(kv=>kv.Value).ToArray();
                if (errors.Length>0)
                {
                    hotkeys.Register(settings.Shortcuts);
                    return "登録できないショートカットがあります。\n\n"+string.Join("\n",errors);
                }
            }
            try { store.Save(candidate); }
            catch { if (changed.Length>0) hotkeys.Register(settings.Shortcuts); throw; }
            settings=candidate; overlay.Settings=settings; overlay.UpdatePen(); store.Log("設定保存");
            return null;
        }
        private void StartCapture(Rectangle area,IntPtr window)
        {
            if (busy) return;
            pendingArea=Rectangle.Intersect(area,SystemInformation.VirtualScreen);
            if (pendingArea.Width<=0 || pendingArea.Height<=0) { CancelTool(); return; }
            pendingWindow=window; busy=true; overlay.HideLayer(); hotkeys.SetEscape(false);
            captureDelay.Start();
        }
        private void FinishCapture()
        {
            Bitmap image=null;
            try
            {
                image=CaptureOutput.Take(pendingArea,pendingWindow,overlay.Ink,out var usedScreen);
                var errors=new List<string>();
                string result=CaptureOutput.Deliver(image,settings,errors);
                if (pendingWindow!=IntPtr.Zero && usedScreen)
                {
                    result="画面に見えている範囲を取得  /  "+result;
                    store.Log("ウィンドウ描画を取得できないため表示範囲を使用");
                }
                store.Log("キャプチャ "+image.Width+"x"+image.Height+" "+settings.Output+" 失敗件数="+errors.Count);
                if (settings.Preview || errors.Count>0)
                {
                    preview=new PreviewForm(image,result,settings.Folder); image=null;
                    preview.FormClosed+=delegate { preview=null; RestoreMode(); };
                    preview.Show(); preview.Activate();
                }
                if (errors.Count>0)
                {
                    store.Log(string.Join(" / ",errors));
                    MessageBox.Show(preview,string.Join("\n\n",errors)+"\n\nプレビューから再試行できます。","ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex) { store.Log("キャプチャ失敗 "+ex); MessageBox.Show(ex.Message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
            finally { image?.Dispose(); busy=false; RestoreMode(); }
        }
        protected override void ExitThreadCore()
        {
            exiting=true; captureDelay.Stop(); editor?.Close(); preview?.Close(); base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed=true;
                Application.ThreadException-=ThreadError; store.Log("終了"); exiting=true;
                tray.Visible=false; tray.Dispose(); menu.Dispose(); icon.Dispose(); captureDelay.Dispose();
                editor?.Dispose(); preview?.Dispose(); hotkeys.Dispose(); overlay.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

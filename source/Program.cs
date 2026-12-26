using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ScreenInk")]
[assembly: AssemblyProduct("ScreenInk")]
[assembly: AssemblyDescription("画面に直接書き込めるキャプチャツール")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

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
        private readonly CaptureHistory history;
        private Settings settings;
        private readonly Hotkeys hotkeys=new Hotkeys();
        private readonly Overlay overlay;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu=new ContextMenuStrip();
        private readonly Icon icon=Ui.AppIcon();
        private readonly Icon scrollingIcon=Ui.ScrollIcon();
        private readonly Icon windowInkIcon=Ui.WindowInkIcon();
        private const int ColorsPerGroup=12;
        private readonly ToolStripMenuItem inkScope=new ToolStripMenuItem();
        private readonly ToolStripMenuItem penMenu=new ToolStripMenuItem("ペン");
        private readonly ToolStripMenuItem shapeMenu=new ToolStripMenuItem("図形");
        private readonly ToolStripMenuItem colorMenu=new ToolStripMenuItem("ペン色");
        private readonly List<ToolStripMenuItem> colorChoices=new List<ToolStripMenuItem>();
        private string[] displayedColors=Array.Empty<string>();
        private readonly ToolStripMenuItem widthMenu=new ToolStripMenuItem("線幅");
        private int[] displayedWidths=Array.Empty<int>();
        private readonly ToolStripMenuItem desktopInkItem=new ToolStripMenuItem("画面全体");
        private readonly ToolStripMenuItem windowInkItem=new ToolStripMenuItem("アクティブウィンドウ");
        private readonly Dictionary<Command,ToolStripMenuItem> commands=new Dictionary<Command,ToolStripMenuItem>();
        private readonly ToolStripMenuItem keyStatus=new ToolStripMenuItem("ショートカットの登録状況…");
        private readonly ToolStripMenuItem captureModes=new ToolStripMenuItem("キャプチャモード");
        private readonly ToolStripMenuItem historyMenu=new ToolStripMenuItem("キャプチャ履歴を開く");
        private readonly ToolStripMenuItem autoPreviewMenu=new ToolStripMenuItem("キャプチャ後に画像を表示する");
        private readonly ToolStripMenuItem finishScroll=new ToolStripMenuItem("ここまで撮影");
        private readonly ToolStripMenuItem cancelScroll=new ToolStripMenuItem("スクロール撮影を取り消す");
        private readonly System.Windows.Forms.Timer captureDelay=new System.Windows.Forms.Timer { Interval=110 };
        private Rectangle pendingArea;
        private IntPtr pendingWindow;
        private IntPtr popupForeground;
        private readonly Stopwatch popupOpening=new Stopwatch();
        private bool drawing,laser,busy,exiting,disposed;
        private SettingsForm editor;
        private PreviewForm preview;
        private Size? previewSize;
        private int? previewHistoryWidth;
        private ScrollCapture scrollCapture;
        private bool selectingScroll;
        private Rectangle scrollArea;

        internal TrayApp(Store store,Settings settings)
        {
            this.store=store; this.settings=settings;
            history=new CaptureHistory(store.DirectoryPath,settings.CaptureHistoryRetentionDays,store.Log);
            overlay=new Overlay(settings);
            overlay.Selected+=RegionSelected; overlay.Cancelled+=CancelTool;
            overlay.ScrollTargetSelected+=StartScrollCapture;
            hotkeys.Pressed+=command=>Run(command); hotkeys.EscapePressed+=HandleEscape;
            hotkeys.DisplayChanged+=delegate
            {
                captureDelay.Stop(); CancelScroll(); busy=false; overlay.ChangeDesktop(); RestoreMode();
            };
            Add(Command.Draw); Add(Command.Laser);
            desktopInkItem.Click+=delegate { Run(Command.FollowWindow,false); };
            windowInkItem.Click+=delegate { Run(Command.FollowWindow,true); };
            inkScope.DropDownItems.Add(desktopInkItem);
            inkScope.DropDownItems.Add(windowInkItem);
            menu.Items.Add(inkScope);
            Add(Command.Color,colorMenu.DropDownItems);
            colorMenu.DropDownItems.Add(new ToolStripSeparator());
            ((ToolStripDropDownMenu)colorMenu.DropDown).ShowCheckMargin=true;
            penMenu.DropDownItems.Add(colorMenu);
            ((ToolStripDropDownMenu)widthMenu.DropDown).ShowCheckMargin=true;
            penMenu.DropDownItems.Add(widthMenu);
            for (int index=0;index<Ink.ShapeNames.Length;index++)
            {
                var shape=(PenShape)index;
                shapeMenu.DropDownItems.Add(Ink.ShapeNames[index],null,delegate { overlay.Shape=shape; });
            }
            penMenu.DropDownItems.Add(shapeMenu);
            menu.Items.Add(penMenu);
            menu.Items.Add(new ToolStripSeparator());
            Add(Command.ToggleInk); Add(Command.Undo); Add(Command.Clear);
            menu.Items.Add(new ToolStripSeparator());
            Add(Command.Capture);
            foreach (CaptureMode mode in Enum.GetValues(typeof(CaptureMode)))
            {
                captureModes.DropDownItems.Add(Settings.CaptureLabels[(int)mode],null,delegate { ChangeCaptureMode(mode); });
            }
            menu.Items.Add(captureModes);
            Add(Command.ScrollCapture);
            historyMenu.Click+=delegate { OpenHistory(); };
            menu.Items.Add(historyMenu);
            autoPreviewMenu.Click+=delegate { ToggleAutoPreview(); };
            menu.Items.Add(autoPreviewMenu);
            finishScroll.Click+=delegate { FinishScrollHere(); };
            cancelScroll.Click+=delegate { CancelTool(); };
            menu.Items.Add(finishScroll);
            menu.Items.Add(cancelScroll);
            menu.Items.Add(new ToolStripSeparator()); Add(Command.Settings);
            keyStatus.Click+=delegate { MessageBox.Show(string.Join("\n",hotkeys.Failures.Values),"ショートカットの登録状況",MessageBoxButtons.OK,MessageBoxIcon.Information); };
            menu.Items.Add(keyStatus);
            menu.Items.Add("終了",null,delegate { ExitThread(); });
            menu.Opening+=delegate { TraceMenu("Opening"); UpdateMenu(); };
            menu.Closing+=(sender,args)=>
            {
                args.Cancel|=ShouldKeepPointerMenuOpen(args.CloseReason,Native.GetForegroundWindow(),popupForeground,
                    popupOpening.IsRunning && popupOpening.ElapsedMilliseconds<250);
                if (store.Logging) TraceMenu("Closing reason="+args.CloseReason+" cancel="+args.Cancel);
            };
            menu.Opened+=delegate
            {
                if (popupForeground!=IntPtr.Zero) popupOpening.Restart();
                overlay.SetMenuInputPaused(true);
                hotkeys.MenuVisible=true;
                bool raised=Native.SetWindowPos(menu.Handle,new IntPtr(-1),0,0,0,0,0x13); // Topmost, keep position/size, no activation.
                if (store.Logging) TraceMenu("Opened bounds="+menu.Bounds+" topmost="+raised);
            };
            menu.Closed+=(sender,args)=>
            {
                if (store.Logging) TraceMenu("Closed reason="+args.CloseReason);
                popupForeground=IntPtr.Zero;
                popupOpening.Reset();
                hotkeys.MenuVisible=false;
                overlay.SetMenuInputPaused(false);
            };
            tray=new NotifyIcon { Text="ScreenInk  |  通常モード",Icon=icon,ContextMenuStrip=menu,Visible=true };
            tray.MouseDown+=(sender,args)=>{ if (store.Logging) TraceMenu("トレイ Down button="+args.Button); };
            tray.MouseUp+=(sender,args)=>{ if (store.Logging) TraceMenu("トレイ Up button="+args.Button); };
            tray.MouseClick+=TrayMouseClick;
            tray.DoubleClick+=delegate
            {
                if (menu.Visible) menu.Close();
                Run(Command.Settings);
            };
            captureDelay.Tick+=delegate { captureDelay.Stop(); FinishCapture(); };
            hotkeys.Register(settings.Shortcuts);
            hotkeys.MouseDiagnosticsEnabled=store.Logging;
            hotkeys.Diagnostic+=TraceMenu;
            hotkeys.MenuRequested+=ShowMenuAtPointer;
            hotkeys.MousePressed+=CloseMenuOutsidePointer;
            if (!hotkeys.StartMouseMenu()) store.Log("Ctrl + Alt + 右クリックを登録できませんでした");
            if (hotkeys.Failures.Count>0)
                Balloon("一部のショートカットを登録できませんでした","トレイの「ショートカットの登録状況」で確認できます。");
            else Balloon("ScreenInk を起動しました","描画切替  "+KeyName(Command.Draw)+"\n右クリックで設定を開けます。");
            store.Log("起動"); Application.ThreadException+=ThreadError;
        }
        private void ThreadError(object sender,ThreadExceptionEventArgs e)
        {
            store.Log("操作エラー "+e.Exception); captureDelay.Stop(); CancelScroll(); busy=false; drawing=false; laser=false;
            overlay.HideLayer(); hotkeys.SetEscape(false);
            MessageBox.Show(e.Exception.Message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        private Binding Shortcut(Command cmd) { return settings.Shortcuts.First(binding=>binding.Action==cmd); }
        private string KeyName(Command cmd) { return Shortcut(cmd).ToString(); }
        private void Add(Command cmd,ToolStripItemCollection items=null)
        {
            var item=new ToolStripMenuItem(Settings.Labels[(int)cmd],null,delegate { Run(cmd); });
            (items??menu.Items).Add(item); commands[cmd]=item;
        }
        private void UpdateMenu()
        {
            foreach (var pair in commands)
                pair.Value.ShortcutKeyDisplayString=Shortcut(pair.Key).Key==Keys.None ? "" : KeyName(pair.Key);
            commands[Command.Draw].Checked=drawing && overlay.InkVisible;
            inkScope.Enabled=!busy && editor==null;
            desktopInkItem.Checked=!overlay.FollowWindow;
            windowInkItem.Checked=overlay.FollowWindow;
            inkScope.Text=overlay.FollowWindow ? "描画先（アクティブウィンドウ）" : "描画先（画面全体）";
            inkScope.ShortcutKeyDisplayString=Shortcut(Command.FollowWindow).Key==Keys.None ? "" : KeyName(Command.FollowWindow);
            string inkTarget=overlay.FollowWindow ? "このウィンドウの線" : "画面全体の線";
            commands[Command.Undo].Text=inkTarget+"を1本戻す";
            commands[Command.Clear].Text=inkTarget+"をすべて消す";
            commands[Command.Laser].Checked=laser;
            commands[Command.ToggleInk].Text=overlay.InkVisible ? "線を非表示" : "線を表示";
            foreach (var item in commands.Values) item.Enabled=!busy && editor==null;
            finishScroll.Visible=scrollCapture!=null;
            cancelScroll.Visible=scrollCapture!=null || selectingScroll;
            commands[Command.Capture].Text="キャプチャ（"+Settings.CaptureLabels[(int)settings.CaptureMode]+"）";
            captureModes.Enabled=editor==null && !busy;
            historyMenu.Enabled=editor==null && !busy;
            autoPreviewMenu.Enabled=editor==null && !busy;
            autoPreviewMenu.Checked=settings.Preview;
            for (int index=0;index<captureModes.DropDownItems.Count;index++)
                ((ToolStripMenuItem)captureModes.DropDownItems[index]).Checked=index==(int)settings.CaptureMode;
            keyStatus.Visible=hotkeys.Failures.Count>0;
            penMenu.Enabled=!busy && editor==null;
            UpdatePenPalette();
            UpdatePenWidths();
            for (int index=0;index<shapeMenu.DropDownItems.Count;index++)
                ((ToolStripMenuItem)shapeMenu.DropDownItems[index]).Checked=index==(int)overlay.Shape;
            shapeMenu.Text="図形（"+Ink.ShapeNames[(int)overlay.Shape]+"）";
        }
        private void UpdatePenPalette()
        {
            if (!displayedColors.SequenceEqual(settings.Colors))
            {
                ClearPenPalette();
                displayedColors=(string[])settings.Colors.Clone();
                for (int start=0;start<displayedColors.Length;start+=ColorsPerGroup)
                {
                    int end=Math.Min(start+ColorsPerGroup,displayedColors.Length);
                    ToolStripItemCollection items=colorMenu.DropDownItems;
                    if (displayedColors.Length>ColorsPerGroup)
                    {
                        var group=new ToolStripMenuItem("色 "+(start+1)+"〜"+end);
                        items.Add(group);
                        items=group.DropDownItems;
                        ((ToolStripDropDownMenu)group.DropDown).ShowCheckMargin=true;
                    }

                    for (int index=start;index<end;index++)
                    {
                        int selected=index;
                        var item=new ToolStripMenuItem(displayedColors[index])
                        {
                            Image=Ui.ColorSwatch(ColorTranslator.FromHtml(displayedColors[index]))
                        };
                        item.Click+=delegate { Run(Command.Color,penIndex:selected); };
                        items.Add(item);
                        colorChoices.Add(item);
                    }
                }
            }

            int current=settings.ColorIndex;
            for (int index=0;index<colorChoices.Count;index++)
                colorChoices[index].Checked=index==current;
            penMenu.Image=colorMenu.Image=colorChoices[current].Image;
            colorMenu.Text="ペン色（現在 "+displayedColors[current]+"）";
        }

        private void UpdatePenWidths()
        {
            if (!displayedWidths.SequenceEqual(settings.Widths))
            {
                var items=widthMenu.DropDownItems;
                while (items.Count>0)
                {
                    var item=items[items.Count-1];
                    items.RemoveAt(items.Count-1);
                    item.Dispose();
                }
                displayedWidths=(int[])settings.Widths.Clone();
                for (int index=0;index<displayedWidths.Length;index++)
                {
                    int selected=index;
                    items.Add(displayedWidths[index]+" px",null,delegate { Run(Command.Width,penIndex:selected); });
                }
            }

            for (int index=0;index<widthMenu.DropDownItems.Count;index++)
                ((ToolStripMenuItem)widthMenu.DropDownItems[index]).Checked=index==settings.WidthIndex;
            widthMenu.Text="線幅（現在 "+settings.Width+" px）";
        }

        private void ClearPenPalette()
        {
            penMenu.Image=null;
            colorMenu.Image=null;
            foreach (var item in colorChoices)
            {
                var swatch=item.Image;
                item.Image=null;
                swatch?.Dispose();
            }
            colorChoices.Clear();
            var items=colorMenu.DropDownItems;
            while (items.Count>2)
            {
                var item=items[items.Count-1];
                items.RemoveAt(items.Count-1);
                item.Dispose();
            }
        }

        private void Balloon(string title,string message)
        { tray.ShowBalloonTip(1800,title,message,ToolTipIcon.Info); }
        private void RestoreMode()
        {
            if (exiting || busy || editor!=null || preview!=null) return;
            var mode=laser ? ToolMode.Laser : drawing && overlay.InkVisible ? ToolMode.Draw : ToolMode.Normal;
            ToolMode previous=overlay.Mode;
            overlay.SetMode(mode);
            if (store.Logging) TraceMenu("モード "+previous+" -> "+mode+" followWindow="+overlay.FollowWindow);
            UpdateTrayIcon();
            hotkeys.SetEscape(mode!=ToolMode.Normal);
            string scope=overlay.FollowWindow ? "ウィンドウごと" : "画面全体";
            string state=mode==ToolMode.Draw ? "描画" : overlay.InkVisible ? "通常" : "線を非表示";
            tray.Text=mode==ToolMode.Laser ? "ScreenInk  |  レーザーポインター" :
                "ScreenInk  |  "+scope+"（"+state+"）";
        }
        private void UpdateTrayIcon()
        {
            tray.Icon=scrollCapture!=null ? scrollingIcon : overlay.FollowWindow ? windowInkIcon : icon;
        }
        private void TraceMenu(string message)
        {
            if (!store.Logging) return;
            store.Log("メニュー診断 "+message+" | mode="+overlay.Mode+" visible="+menu.Visible+
                " foreground=0x"+Native.GetForegroundWindow().ToInt64().ToString("X"));
        }
        private void TrayMouseClick(object sender,MouseEventArgs e)
        {
            if (store.Logging) TraceMenu("トレイ Click button="+e.Button);
            if (e.Button==MouseButtons.Left)
                ShowMenu(Cursor.Position,ToolStripDropDownDirection.AboveLeft);
        }
        private void ShowMenuAtPointer(Point position)
        {
            if (store.Logging) TraceMenu("右クリック表示要求 受信 point="+position);
            ShowMenu(position,ToolStripDropDownDirection.Default);
        }
        private void ShowMenu(Point position,ToolStripDropDownDirection direction)
        {
            if (exiting) return;
            if (menu.Visible) menu.Close();
            popupForeground=Native.GetForegroundWindow();
            popupOpening.Restart();
            menu.Show(position,direction);
            if (!menu.Visible)
            {
                popupForeground=IntPtr.Zero;
                popupOpening.Reset();
            }
            TraceMenu("Show完了");
        }
        private static bool ShouldKeepPointerMenuOpen(ToolStripDropDownCloseReason reason,IntPtr foreground,
            IntPtr originalForeground,bool stillOpening)
        {
            // A standalone drop-down can receive a focus-change close request even
            // when the application that was foreground at Show() still owns focus.
            return reason==ToolStripDropDownCloseReason.AppFocusChange &&
                originalForeground!=IntPtr.Zero && foreground==originalForeground && stillOpening;
        }
        private void CloseMenuOutsidePointer(Point position)
        {
            if (!menu.Visible) return;
            popupOpening.Stop();
            bool inside=ContainsMenuPoint(menu,position);
            if (store.Logging) TraceMenu("クリック位置 "+(inside ? "メニュー内" : "メニュー外")+" point="+position);
            if (!inside) menu.Close(ToolStripDropDownCloseReason.AppClicked);
        }
        private static bool ContainsMenuPoint(ToolStripDropDown popup,Point position)
        {
            if (!popup.Visible) return false;
            return popup.Bounds.Contains(position) || popup.Items.OfType<ToolStripMenuItem>()
                .Any(item=>item.HasDropDownItems && ContainsMenuPoint(item.DropDown,position));
        }
        private void HandleEscape()
        {
            TraceMenu("Esc 受信");
            if (menu.Visible) { menu.Close(); return; }
            if (scrollCapture!=null) FinishScrollHere();
            else CancelTool();
        }
        private void FinishScrollHere()
        {
            scrollCapture?.FinishHere();
        }
        private void CancelTool()
        {
            if (selectingScroll || scrollCapture!=null) { CancelScroll(); RestoreMode(); return; }
            if (overlay.Mode==ToolMode.Draw) drawing=false;
            if (overlay.Mode==ToolMode.Laser) { laser=false; drawing=false; }
            RestoreMode();
        }
        internal void Run(Command cmd,bool? followWindow=null,int? penIndex=null)
        {
            if (exiting) return;
            if (scrollCapture!=null && cmd==Command.ScrollCapture)
            {
                FinishScrollHere();
                return;
            }
            if (busy) return;
            if (editor!=null) { if (cmd==Command.Settings && editor.Enabled) editor.Activate(); return; }
            if (preview!=null)
            {
                if (!preview.Enabled) return;
                preview.Close();
                if (preview!=null) return;
            }
            selectingScroll=false;
            store.Log("操作 "+cmd);
            switch (cmd)
            {
                case Command.Draw:
                    drawing=laser || !drawing || !overlay.InkVisible;
                    laser=false;
                    if (drawing) overlay.InkVisible=true;
                    RestoreMode();
                    break;
                case Command.FollowWindow:
                    overlay.FollowWindow=followWindow ?? !overlay.FollowWindow;
                    RestoreMode();
                    break;
                case Command.Laser: laser=!laser; RestoreMode(); break;
                case Command.ToggleInk: overlay.InkVisible=!overlay.InkVisible; RestoreMode(); break;
                case Command.Undo: overlay.EditInk(false); RestoreMode(); break;
                case Command.Clear: overlay.EditInk(true); RestoreMode(); break;
                case Command.Color: case Command.Width: ChangePen(cmd,penIndex); break;
                case Command.Capture: BeginCapture(); break;
                case Command.ScrollCapture:
                    selectingScroll=true;
                    overlay.SetMode(ToolMode.Region);
                    hotkeys.SetEscape(true);
                    tray.Text="ScreenInk  |  撮影範囲をドラッグ";
                    break;
                case Command.Settings: OpenSettings(); break;
            }
        }
        private void RegionSelected(Rectangle area,IntPtr window)
        {
            if (!selectingScroll) { StartCapture(area,window); return; }
            scrollArea=Rectangle.Intersect(area,SystemInformation.VirtualScreen);
            if (scrollArea.Width<16 || scrollArea.Height<80)
            {
                Balloon("撮影範囲が小さすぎます","幅16 px、高さ80 px以上の範囲を指定してください。");
                overlay.SetMode(ToolMode.Region);
                return;
            }
            overlay.SetMode(ToolMode.ScrollTarget,scrollArea);
            tray.Text="ScreenInk  |  スクロール対象をクリック";
        }
        private void StartScrollCapture(Point target)
        {
            selectingScroll=false;
            overlay.HideLayer();
            var window=Native.RootAt(target);
            if (!Native.CoversVisibleArea(window,scrollArea,target))
            {
                RestoreMode();
                MessageBox.Show("撮影範囲を対象ウィンドウの内側に指定してください。","ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            Native.SetForegroundWindow(window);
            busy=true;
            tray.Text="ScreenInk  |  スクロール撮影中 (Esc / マウス移動で終了)";
            scrollCapture=new ScrollCapture(scrollArea,target,window,()=>menu.Visible,FinishScrollCapture,settings.ScrollTolerance);
            UpdateTrayIcon();
        }
        private void CancelScroll()
        {
            selectingScroll=false;
            if (scrollCapture==null) return;
            scrollCapture.Dispose();
            scrollCapture=null;
            busy=false;
            UpdateTrayIcon();
        }
        private void FinishScrollCapture(Bitmap image,string reason)
        {
            CancelScroll();
            if (image==null)
            {
                RestoreMode();
                if (reason!=null) MessageBox.Show(reason,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            try { PresentCapture(image,true,reason); }
            catch (Exception ex)
            {
                store.Log("スクロールキャプチャ失敗 "+ex);
                MessageBox.Show(ex.Message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally { RestoreMode(); }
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
                if (overlay.Mode==ToolMode.Region || overlay.Mode==ToolMode.Window || overlay.Mode==ToolMode.ScrollTarget)
                {
                    selectingScroll=false;
                    RestoreMode();
                }
            }
            catch (Exception ex)
            {
                store.Log("キャプチャモードの保存に失敗 "+ex);
                Balloon("キャプチャモードを保存できませんでした",ex.Message);
            }
        }
        private void ChangePen(Command cmd,int? penIndex)
        {
            int current=cmd==Command.Color ? settings.ColorIndex : settings.WidthIndex;
            if (penIndex==current) return;
            var next=settings.Copy();
            if (cmd==Command.Color) next.ColorIndex=penIndex ?? (next.ColorIndex+1)%next.Colors.Length;
            else next.WidthIndex=penIndex ?? (next.WidthIndex+1)%next.Widths.Length;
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
            settings=candidate; overlay.Settings=settings; overlay.UpdatePen();
            hotkeys.MouseDiagnosticsEnabled=store.Logging;
            store.Log("設定保存");
            TraceMenu("診断有効 マウス監視="+hotkeys.MouseMenuRegistered);
            return null;
        }
        private void SaveHistoryRetentionDays(int days)
        {
            var next=settings.Copy();
            next.CaptureHistoryRetentionDays=days;
            store.Save(next);
            settings=next;
            overlay.Settings=next;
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
            try
            {
                var image=CaptureOutput.Take(pendingArea,pendingWindow,overlay.PaintCapture,out var usedScreen);
                PresentCapture(image,false,null,pendingWindow!=IntPtr.Zero && usedScreen);
            }
            catch (Exception ex) { store.Log("キャプチャ失敗 "+ex); MessageBox.Show(ex.Message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
            finally { busy=false; RestoreMode(); }
        }
        private void PresentCapture(Bitmap image,bool scrolling,string reason,bool windowFallback=false)
        {
            try
            {
                var errors=new List<string>();
                string result=reason==null ? CaptureOutput.Deliver(image,settings,errors) : "途中までの画像 — "+reason;
                if (windowFallback)
                {
                    result="画面に見えている範囲を取得  /  "+result;
                    store.Log("ウィンドウ描画を取得できないため表示範囲を使用");
                }
                store.Log("キャプチャ "+image.Width+"x"+image.Height+" "+settings.Output+" 失敗件数="+errors.Count);
                CaptureHistoryEntry recorded=null;
                try { recorded=history.Add(image,result,scrolling,reason!=null); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                    ex is System.Runtime.InteropServices.ExternalException)
                {
                    store.Log("キャプチャ履歴の保存に失敗 "+ex);
                    Balloon("キャプチャ履歴を保存できませんでした",ex.Message);
                }
                if (settings.Preview || errors.Count>0 || reason!=null)
                {
                    preview=new PreviewForm(image,result,settings.Folder,history,scrolling,recorded,HistoryUi.For(settings));
                    image=null;
                    ShowPreview(reason!=null);
                }
                if (errors.Count>0)
                {
                    store.Log(string.Join(" / ",errors));
                    MessageBox.Show(preview,string.Join("\n\n",errors)+"\n\nプレビューから再試行できます。","ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
            }
            finally { image?.Dispose(); }
        }
        private void ToggleAutoPreview()
        {
            if (exiting || busy || editor!=null) return;
            var next=settings.Copy();
            next.Preview=!next.Preview;
            try
            {
                store.Save(next);
                settings=next;
                overlay.Settings=next;
                autoPreviewMenu.Checked=next.Preview;
                store.Log("キャプチャ後のプレビュー表示="+next.Preview);
            }
            catch (Exception ex)
            {
                store.Log("プレビュー設定の保存に失敗 "+ex);
                Balloon("プレビュー設定を保存できませんでした",ex.Message);
            }
        }

        private void OpenHistory()
        {
            if (exiting || busy || editor!=null) return;
            if (preview!=null) { preview.Activate(); return; }

            Bitmap image=null;
            try
            {
                foreach (var entry in history.Snapshot())
                {
                    if (!history.TryLoad(entry,out image)) continue;
                    preview=new PreviewForm(image,"",settings.Folder,history,entry.Scrolling,entry,HistoryUi.For(settings));
                    image=null;
                    overlay.HideLayer();
                    ShowPreview(entry.Partial);
                    return;
                }
                preview=new PreviewForm(null,"",settings.Folder,history,false,null,HistoryUi.For(settings));
                overlay.HideLayer();
                ShowPreview(false);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is System.Runtime.InteropServices.ExternalException || ex is OutOfMemoryException)
            {
                store.Log("キャプチャ履歴を開けませんでした "+ex);
                MessageBox.Show(ex.Message,"ScreenInk",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally { image?.Dispose(); }
        }

        private void ShowPreview(bool partial)
        {
            hotkeys.SetEscape(false);
            var window=preview;
            window.ConfigurePen(settings,overlay.Shape);
            window.PersistHistoryRetentionDays=SaveHistoryRetentionDays;
            if (previewSize.HasValue) window.Size=previewSize.Value;
            if (previewHistoryWidth.HasValue) window.RestoreHistoryPaneWidth(previewHistoryWidth.Value);
            if (partial) window.Text="ScreenInk  |  キャプチャ履歴（途中までのスクロール撮影）";
            window.FormClosed+=delegate
            {
                Size size=window.WindowState==FormWindowState.Normal ? window.Size : window.RestoreBounds.Size;
                if (size.Width>0 && size.Height>0) previewSize=size;
                previewHistoryWidth=window.HistoryPaneWidth;
                preview=null;
                RestoreMode();
            };
            window.Show(); window.Activate();
        }

        protected override void ExitThreadCore()
        {
            if (preview!=null)
            {
                if (!preview.Enabled) return;
                preview.Close();
                if (preview!=null) return;
            }
            exiting=true; captureDelay.Stop(); CancelScroll(); editor?.Close(); base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed=true;
                Application.ThreadException-=ThreadError; store.Log("終了"); exiting=true; CancelScroll();
                tray.Visible=false; tray.Dispose(); ClearPenPalette(); menu.Dispose(); icon.Dispose(); scrollingIcon.Dispose(); windowInkIcon.Dispose(); captureDelay.Dispose();
                editor?.Dispose(); preview?.Dispose(); history.Dispose(); hotkeys.Dispose(); overlay.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

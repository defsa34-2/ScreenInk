using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Serialization;

namespace ScreenInk
{
    public enum Command { Draw, Color, Width, Capture, Settings, Undo, Clear, ScrollCapture, Region, Window, Desktop, FollowWindow, Laser, ToggleInk }
    public enum CaptureMode { Region, Window, Desktop }
    public enum OutputMode { Clipboard, File, Both }
    public enum HistoryAppearance { Modern, Standard }
    public enum HistoryColor { Green, Gray, Blue }
    internal enum ToolMode { Normal, Draw, Region, Window, ScrollTarget, Laser }

    public sealed class Binding
    {
        [XmlAttribute] public Command Action;
        [XmlAttribute] public Keys Key;
        [XmlAttribute] public Keys Modifiers;
        public Binding() { }
        public Binding(Command action, Keys key, Keys modifiers)
        {
            Action = action; Key = key; Modifiers = modifiers;
        }
        public Binding Copy() { return new Binding(Action, Key, Modifiers); }
        public override string ToString()
        {
            if (Key == Keys.None) return "未割り当て";
            var parts = new List<string>();
            if ((Modifiers & Keys.Control) != 0) parts.Add("Ctrl");
            if ((Modifiers & Keys.Alt) != 0) parts.Add("Alt");
            if ((Modifiers & Keys.Shift) != 0) parts.Add("Shift");
            parts.Add(new KeysConverter().ConvertToInvariantString(Key));
            return string.Join(" + ", parts);
        }
        public static bool Valid(Keys key, Keys mods)
        {
            if (key == Keys.None) return mods == Keys.None;
            if ((mods & ~(Keys.Control | Keys.Alt | Keys.Shift)) != 0) return false;
            if ((int)key < 8 || (int)key > 254 || !Enum.IsDefined(typeof(Keys), key)) return false;
            if (new[] { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.Escape, Keys.LWin, Keys.RWin,
                Keys.LShiftKey, Keys.RShiftKey, Keys.LControlKey, Keys.RControlKey, Keys.LMenu, Keys.RMenu,
                Keys.F12, Keys.ProcessKey, Keys.Packet }.Contains(key)) return false;
            return mods != Keys.None || (key >= Keys.F1 && key <= Keys.F24);
        }
    }

    public sealed class Settings
    {
        public string[] Colors;
        public int[] Widths;
        public int ColorIndex, WidthIndex, Opacity;
        public bool Preview, Logging;
        public string Folder;
        public OutputMode Output;
        public CaptureMode CaptureMode;
        public int ScrollTolerance = 15;
        public int CaptureHistoryRetentionDays;
        public HistoryAppearance HistoryAppearance;
        public HistoryColor HistoryColor;
        internal const int MinLaserTrailMilliseconds=100, MaxLaserTrailMilliseconds=10000;
        public int LaserTrailMilliseconds=900;
        public Binding[] Shortcuts;
        public int ShortcutDefaultsVersion;
        private const int CurrentShortcutDefaultsVersion=1;

        public static readonly string[] Labels = { "描画 / 通常モード", "次のペン色", "次の線幅", "キャプチャ", "設定を開く", "線を1本戻す", "すべての線を消す", "スクロールキャプチャ", "", "", "",
            "ウィンドウごとに描画", "レーザーポインター", "線の表示 / 非表示" };
        internal static readonly string[] CaptureLabels = { "範囲", "ウィンドウ", "全画面" };
        public static Settings Defaults()
        {
            var settings = new Settings {
                Colors = new[] { "#FF455E", "#FFD23F", "#24CF9A", "#4599FF", "#A97CFF", "#FFFFFF" },
                Widths = new[] { 3, 6, 12, 24 }, WidthIndex = 1, Opacity = 65, Preview = true,
                Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ScreenInk"),
                Output = OutputMode.Clipboard
            };
            settings.ResetShortcuts();
            return settings;
        }
        internal void ResetShortcuts()
        {
            const Keys modifiers=Keys.Control | Keys.Shift;
            Keys[] keys={ Keys.D, Keys.C, Keys.T, Keys.R, Keys.O, Keys.Z, Keys.X, Keys.G };
            Shortcuts=keys.Select((key,index)=>new Binding((Command)index,key,modifiers))
                .Concat(new[] {
                    new Binding(Command.FollowWindow,Keys.W,modifiers),
                    new Binding(Command.Laser,Keys.L,modifiers),
                    new Binding(Command.ToggleInk,Keys.H,modifiers)
                }).ToArray();
            ShortcutDefaultsVersion=CurrentShortcutDefaultsVersion;
        }
        public Settings Copy()
        {
            var copy = (Settings)MemberwiseClone();
            copy.Colors = (string[])Colors.Clone(); copy.Widths = (int[])Widths.Clone();
            copy.Shortcuts = Shortcuts.Select(b => b.Copy()).ToArray();
            return copy;
        }
        public Color InkColor { get { return ColorTranslator.FromHtml(Colors[ColorIndex]); } }
        public int Width { get { return Widths[WidthIndex]; } }
        internal void Validate()
        {
            var defaults = Defaults();
            if (Colors == null || !Colors.Any(c => IsColor(c))) Colors = defaults.Colors;
            Colors = Colors.Where(IsColor).Select(c => c.ToUpperInvariant()).Distinct().ToArray();
            if (Widths == null || !Widths.Any(w => w >= 1 && w <= 128)) Widths = defaults.Widths;
            Widths = Widths.Where(w => w >= 1 && w <= 128).Distinct().ToArray();
            ColorIndex = Math.Max(0, Math.Min(ColorIndex, Colors.Length - 1));
            WidthIndex = Math.Max(0, Math.Min(WidthIndex, Widths.Length - 1));
            Opacity = Math.Max(5, Math.Min(95, Opacity));
            ScrollTolerance = Math.Max(0, Math.Min(40, ScrollTolerance));
            CaptureHistoryRetentionDays=Math.Max(0,CaptureHistoryRetentionDays);
            LaserTrailMilliseconds=Math.Max(MinLaserTrailMilliseconds,Math.Min(MaxLaserTrailMilliseconds,LaserTrailMilliseconds));
            if (string.IsNullOrWhiteSpace(Folder)) Folder = defaults.Folder;
            var supplied = (Shortcuts ?? new Binding[0]).Where(b => b != null && Binding.Valid(b.Key, b.Modifiers)).ToList();
            // The old range shortcut becomes the single capture shortcut.
            if (!supplied.Any(b => b.Action == Command.Capture))
            {
                var legacy = supplied.FirstOrDefault(b => b.Action == Command.Region);
                if (legacy != null) supplied.Add(new Binding(Command.Capture, legacy.Key, legacy.Modifiers));
            }
            var bindings=defaults.Shortcuts.ToDictionary(d=>d.Action,d=>supplied.FirstOrDefault(b=>b.Action==d.Action));
            var reserved=new HashSet<(Keys Key,Keys Modifiers)>(bindings.Values
                .Where(b=>b!=null && b.Key!=Keys.None).Select(b=>(b.Key,b.Modifiers)));
            bool upgrade=ShortcutDefaultsVersion<CurrentShortcutDefaultsVersion;
            Shortcuts=defaults.Shortcuts.Select(d=>
            {
                var assigned=bindings[d.Action];
                bool useNewDefault=upgrade && (d.Action==Command.Undo || d.Action==Command.Clear ||
                    d.Action==Command.FollowWindow || d.Action==Command.Laser || d.Action==Command.ToggleInk);
                if (assigned!=null && (assigned.Key!=Keys.None || !useNewDefault)) return assigned;
                return reserved.Add((d.Key,d.Modifiers)) ? d : new Binding(d.Action,Keys.None,Keys.None);
            }).ToArray();
            ShortcutDefaultsVersion=Math.Max(ShortcutDefaultsVersion,CurrentShortcutDefaultsVersion);
        }
        internal static bool IsColor(string s)
        {
            int rgb;
            return s != null && s.Length == 7 && s[0] == '#' && int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb);
        }
    }

    internal sealed class Store
    {
        internal readonly string DirectoryPath;
        internal string FilePath { get { return Path.Combine(DirectoryPath, "settings.xml"); } }
        internal bool Logging;
        private readonly XmlSerializer serializer = new XmlSerializer(typeof(Settings));
        internal Store(string directory) { DirectoryPath = directory; }

        internal Settings Load(out string notice)
        {
            notice = null;
            if (File.Exists(FilePath))
            {
                try
                {
                    using (var reader = XmlReader.Create(FilePath, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 1000000 }))
                    {
                        var s = (Settings)serializer.Deserialize(reader);
                        s.Validate(); Logging = s.Logging; return s;
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is XmlException)
                {
                    string backup = FilePath + "." + Guid.NewGuid().ToString("N") + ".bak";
                    File.Copy(FilePath, backup);
                    notice = "設定ファイルを読み込めなかったため、元のファイルを退避して初期設定に戻しました。\n" + backup;
                }
            }
            var initial = Settings.Defaults();
            Save(initial);
            return initial;
        }
        internal void Save(Settings settings)
        {
            Directory.CreateDirectory(DirectoryPath);
            string temp = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    serializer.Serialize(stream, settings); stream.Flush(true);
                }
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
                else File.Move(temp, FilePath);
                Logging = settings.Logging;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        internal void Log(string message)
        {
            if (!Logging) return;
            try
            {
                string log = Path.Combine(DirectoryPath, "ScreenInk.log");
                if (File.Exists(log) && new FileInfo(log).Length >= 1024 * 1024)
                {
                    string old = log + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(log, old);
                }
                File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

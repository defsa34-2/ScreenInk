using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace ScreenInk
{
    internal sealed class CaptureHistoryEntry
    {
        internal string FilePath { get; }
        internal DateTime CapturedAt { get; }
        internal Size Size { get; }
        internal string Result { get; }
        internal bool Scrolling { get; }
        internal bool Partial { get; }

        internal CaptureHistoryEntry(string path,Size size,string result,bool scrolling,bool partial)
        {
            FilePath=path; Size=size; Result=result; Scrolling=scrolling; Partial=partial;
            CapturedAt=File.GetCreationTime(path);
        }

        internal bool IsMissing()
        {
            try { File.GetAttributes(FilePath); return false; }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal Bitmap Load()
        {
            using (var stream=File.OpenRead(FilePath))
            using (var image=new Bitmap(stream))
                return image.Clone(new Rectangle(Point.Empty,image.Size),image.PixelFormat);
        }
    }

    internal sealed class CaptureHistory : IDisposable
    {
        private const string LockName="session.lock";
        private readonly string root;
        private readonly Action<string> log;
        private readonly LinkedList<CaptureHistoryEntry> entries=new LinkedList<CaptureHistoryEntry>();
        private string session;
        private FileStream sessionLock;
        private int generations;

        internal string RootDirectory { get { return root; } }
        internal int Count { get { return entries.Count; } }
        internal CaptureHistoryEntry[] Snapshot() { return entries.ToArray(); }

        internal CaptureHistory(string settingsFolder,int generations,Action<string> log)
        {
            root=Path.Combine(settingsFolder,"CaptureHistory");
            this.generations=generations;
            this.log=log;
            PruneSessions();
        }

        internal CaptureHistoryEntry Add(Bitmap image,string result,bool scrolling,bool partial)
        {
            if (sessionLock==null)
            {
                string folder=Path.Combine(root,"session-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                try
                {
                    sessionLock=new FileStream(Path.Combine(folder,LockName),FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    session=folder;
                }
                catch
                {
                    TryFileAction(()=>Directory.Delete(folder,true));
                    throw;
                }
            }

            bool first=entries.Count==0;
            string path=Path.Combine(session,CaptureOutput.NewName());
            CaptureOutput.WritePng(image,path);
            var entry=new CaptureHistoryEntry(path,image.Size,result,scrolling,partial);
            entries.AddFirst(entry);
            if (first && generations>0) PruneSessions();
            return entry;
        }

        internal bool TryLoad(CaptureHistoryEntry entry,out Bitmap image)
        {
            try { image=entry.Load(); return true; }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            entries.Remove(entry);
            image=null;
            return false;
        }

        internal void Delete(CaptureHistoryEntry entry)
        {
            if (!entries.Contains(entry)) return;
            try { File.Delete(entry.FilePath); }
            catch (DirectoryNotFoundException) { }
            entries.Remove(entry);
        }

        internal void SetGenerations(int value)
        {
            if (generations==value) return;
            generations=value;
            PruneSessions();
        }

        private void PruneSessions()
        {
            if (!Directory.Exists(root)) return;
            TryFileAction(delegate
            {
                int keep=Math.Max(0,generations-(session==null ? 0 : 1));
                var older=Directory.EnumerateDirectories(root,"session-*")
                    .Where(folder=>folder!=session && IsSessionDirectory(folder))
                    .OrderByDescending(Directory.GetCreationTimeUtc)
                    .ThenByDescending(folder=>folder,StringComparer.Ordinal)
                    .Skip(keep).ToArray();
                foreach (string folder in older)
                    TryFileAction(delegate
                    {
                        if (IsInactiveSession(folder)) Directory.Delete(folder,true);
                    });
            });
        }

        private static bool IsSessionDirectory(string folder)
        {
            string name=Path.GetFileName(folder);
            return name.StartsWith("session-",StringComparison.Ordinal) &&
                Guid.TryParseExact(name.Substring(8),"N",out _) &&
                (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0;
        }

        private static bool IsInactiveSession(string folder)
        {
            string marker=Path.Combine(folder,LockName);
            if (!File.Exists(marker))
                return Directory.GetCreationTimeUtc(folder)<=DateTime.UtcNow.AddDays(-1);

            try
            {
                using (File.Open(marker,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) { }
                return true;
            }
            catch (IOException) { return false; } // A live instance may still own the session.
        }

        private void TryFileAction(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { log("キャプチャ履歴の一時フォルダーを処理できませんでした。 "+ex.Message); }
        }

        private void CloseSession(bool delete)
        {
            sessionLock?.Dispose();
            sessionLock=null;
            string folder=session;
            session=null;
            if (delete && folder!=null) TryFileAction(()=>Directory.Delete(folder,true));
        }

        public void Dispose()
        {
            CloseSession(generations==0 || entries.Count==0);
            entries.Clear();
        }
    }
}

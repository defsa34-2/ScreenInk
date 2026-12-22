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
        internal DateTime CapturedAt { get; }=DateTime.Now;
        internal Size Size { get; }
        internal string Result { get; }
        internal bool Scrolling { get; }
        internal bool Partial { get; }

        internal CaptureHistoryEntry(string path,Size size,string result,bool scrolling,bool partial)
        {
            FilePath=path; Size=size; Result=result; Scrolling=scrolling; Partial=partial;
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
        private int limit;

        internal int Count { get { return entries.Count; } }
        internal CaptureHistoryEntry[] Snapshot() { return entries.ToArray(); }

        internal CaptureHistory(string settingsFolder,int limit,Action<string> log)
        {
            root=Path.Combine(settingsFolder,"CaptureHistory");
            this.limit=limit;
            this.log=log;
            CleanAbandonedSessions();
        }

        internal CaptureHistoryEntry Add(Bitmap image,string result,bool scrolling,bool partial)
        {
            if (limit==0) return null;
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
                    TryCleanup(()=>Directory.Delete(folder,true));
                    throw;
                }
            }
            string path=Path.Combine(session,CaptureOutput.NewName());
            CaptureOutput.WritePng(image,path);
            var entry=new CaptureHistoryEntry(path,image.Size,result,scrolling,partial);
            entries.AddFirst(entry);
            Trim();
            return entry;
        }

        internal void SetLimit(int value)
        {
            limit=value;
            Trim();
            if (limit==0) CloseSession();
        }

        private void Trim()
        {
            while (limit>=0 && entries.Count>limit)
            {
                var entry=entries.Last.Value;
                entries.RemoveLast();
                TryCleanup(()=>File.Delete(entry.FilePath));
            }
        }

        private void CleanAbandonedSessions()
        {
            if (!Directory.Exists(root)) return;
            TryCleanup(delegate
            {
                foreach (string folder in Directory.EnumerateDirectories(root,"session-*"))
                {
                    string name=Path.GetFileName(folder);
                    if (!name.StartsWith("session-",StringComparison.Ordinal) ||
                        !Guid.TryParseExact(name.Substring(8),"N",out _) ||
                        (File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0) continue;
                    TryCleanup(()=>RemoveAbandonedSession(folder));
                }
            });
        }

        private static void RemoveAbandonedSession(string folder)
        {
            string marker=Path.Combine(folder,LockName);
            if (File.Exists(marker))
            {
                try { using (File.Open(marker,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) { } }
                catch (IOException) { return; } // Another instance may still own the session.
            }
            else if (Directory.GetCreationTimeUtc(folder)>DateTime.UtcNow.AddDays(-1))
                return; // A newly created session may not have its marker yet.

            Directory.Delete(folder,true);
        }

        private void TryCleanup(Action cleanup)
        {
            try { cleanup(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { log("キャプチャ履歴の一時ファイルを削除できませんでした。 "+ex.Message); }
        }

        private void CloseSession()
        {
            sessionLock?.Dispose();
            sessionLock=null;
            if (session==null) return;
            string folder=session;
            session=null;
            TryCleanup(()=>Directory.Delete(folder,true));
        }

        public void Dispose()
        {
            entries.Clear();
            CloseSession();
        }
    }
}

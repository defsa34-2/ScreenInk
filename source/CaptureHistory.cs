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

        internal static CaptureHistoryEntry FromFile(string path)
        {
            using (var stream=File.OpenRead(path))
            using (var reader=new BinaryReader(stream))
            {
                byte[] header=reader.ReadBytes(24);
                if (header.Length!=24 || header[0]!=137 || header[1]!=80 || header[2]!=78 || header[3]!=71 ||
                    header[12]!=73 || header[13]!=72 || header[14]!=68 || header[15]!=82)
                    return null;
                int width=ReadDimension(header,16), height=ReadDimension(header,20);
                if (width<=0 || height<=0) return null;
                string name=Path.GetFileNameWithoutExtension(path);
                bool partial=name.EndsWith("_partial",StringComparison.Ordinal);
                bool scrolling=partial || name.EndsWith("_scroll",StringComparison.Ordinal);
                return new CaptureHistoryEntry(path,new Size(width,height),"前回以前のキャプチャ",scrolling,partial);
            }
        }

        private static int ReadDimension(byte[] header,int offset)
        {
            return (header[offset]<<24) | (header[offset+1]<<16) | (header[offset+2]<<8) | header[offset+3];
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
        private readonly List<CaptureHistoryEntry> archived=new List<CaptureHistoryEntry>();
        private string session;
        private FileStream sessionLock;
        private int limit, generations;

        internal int Count { get { return limit==0 ? 0 : entries.Count+archived.Count; } }
        internal CaptureHistoryEntry[] Snapshot()
        {
            return limit==0 ? Array.Empty<CaptureHistoryEntry>() : entries.Concat(archived).ToArray();
        }

        internal CaptureHistory(string settingsFolder,int limit,int generations,Action<string> log)
        {
            root=Path.Combine(settingsFolder,"CaptureHistory");
            this.limit=limit;
            this.generations=generations;
            this.log=log;
            RefreshArchive();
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
                    TryFileAction(()=>Directory.Delete(folder,true));
                    throw;
                }
            }

            bool first=entries.Count==0;
            string suffix=partial ? "_partial" : scrolling ? "_scroll" : "";
            string path=Path.Combine(session,Path.GetFileNameWithoutExtension(CaptureOutput.NewName())+suffix+".png");
            CaptureOutput.WritePng(image,path);
            var entry=new CaptureHistoryEntry(path,image.Size,result,scrolling,partial);
            entries.AddFirst(entry);
            Trim();
            if (first && generations>0) RefreshArchive();
            return entry;
        }

        internal void SetLimits(int count,int sessions)
        {
            bool retentionChanged=generations!=sessions;
            limit=count;
            generations=sessions;
            Trim();
            if (limit==0) CloseSession(true);
            if (retentionChanged) RefreshArchive();
        }

        private void Trim()
        {
            while (limit>=0 && entries.Count>limit)
            {
                var entry=entries.Last.Value;
                entries.RemoveLast();
                TryFileAction(()=>File.Delete(entry.FilePath));
            }
        }

        private void RefreshArchive()
        {
            archived.Clear();
            if (!Directory.Exists(root)) return;
            TryFileAction(delegate
            {
                int keep=Math.Max(0,generations-(session==null ? 0 : 1));
                var folders=Directory.EnumerateDirectories(root,"session-*")
                    .Where(folder=>folder!=session && IsSessionDirectory(folder))
                    .OrderByDescending(Directory.GetCreationTimeUtc)
                    .ThenByDescending(folder=>folder,StringComparer.Ordinal)
                    .ToArray();
                foreach (string folder in folders)
                {
                    if (!IsInactiveSession(folder)) continue;
                    if (keep==0)
                    {
                        TryFileAction(()=>Directory.Delete(folder,true));
                        continue;
                    }
                    keep--;
                    TryFileAction(delegate
                    {
                        foreach (string path in Directory.EnumerateFiles(folder,"ScreenInk_*.png"))
                        {
                            TryFileAction(delegate
                            {
                                var entry=CaptureHistoryEntry.FromFile(path);
                                if (entry!=null) archived.Add(entry);
                            });
                        }
                    });
                }
                archived.Sort((left,right)=>right.CapturedAt.CompareTo(left.CapturedAt));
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
            archived.Clear();
        }
    }
}

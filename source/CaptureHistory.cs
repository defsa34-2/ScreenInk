using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ScreenInk
{
    internal sealed class CaptureHistoryEntry
    {
        internal const string TimestampFormat="yyyyMMdd_HHmmss_fff";
        internal string FilePath { get; }
        internal DateTime CapturedAt { get; }
        internal int EditNumber { get; }
        internal Size Size { get; private set; }
        internal string Result { get; }
        internal bool Scrolling { get; }
        internal bool Partial { get; }

        internal CaptureHistoryEntry(string path,Size size,string result,bool scrolling,bool partial)
        {
            FilePath=path; Size=size; Result=result; Scrolling=scrolling; Partial=partial;
            string name=Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith("ScreenInk_",StringComparison.Ordinal)) name=name.Substring(10);
            if (name.Length>=19 && DateTime.TryParseExact(name.Substring(0,19),TimestampFormat,
                CultureInfo.InvariantCulture,DateTimeStyles.None,out var timestamp))
            {
                CapturedAt=timestamp;
                EditNumber=ReadEditNumber(name);
            }
            else CapturedAt=File.GetCreationTime(path);
        }

        internal static int ReadEditNumber(string name)
        {
            return name.Length==23 && name[19]=='_' &&
                int.TryParse(name.Substring(20),NumberStyles.None,CultureInfo.InvariantCulture,out var number)
                ? number : 0;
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
            {
                Size=image.Size;
                return image.Clone(new Rectangle(Point.Empty,image.Size),image.PixelFormat);
            }
        }
    }

    internal sealed class CaptureHistory : IDisposable
    {
        private const string LockName="session.lock", WorkName="last-work", KeepName="keep";
        private readonly string root;
        private readonly Action<string> log;
        private readonly List<CaptureHistoryEntry> entries=new List<CaptureHistoryEntry>();
        private readonly HashSet<string> openedFolders=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string session;
        private FileStream sessionLock;
        private int retentionDays;
        private DateTime lastPrunedDay;

        internal string RootDirectory { get { return root; } }
        internal int RetentionDays { get { return retentionDays; } }

        internal CaptureHistoryEntry[] Snapshot()
        {
            return entries.OrderByDescending(entry=>entry.CapturedAt)
                .ThenBy(entry=>Path.GetDirectoryName(entry.FilePath),StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry=>entry.EditNumber).ToArray();
        }

        internal CaptureHistory(string settingsFolder,int retentionDays,Action<string> log)
        {
            root=Path.Combine(settingsFolder,"CaptureHistory");
            this.retentionDays=retentionDays;
            this.log=log;
            PruneSessions();
        }

        internal CaptureHistoryEntry Add(Bitmap image,string result,bool scrolling,bool partial)
        {
            if (sessionLock==null) StartSession();

            DateTime timestamp=DateTime.Now;
            string path;
            while (true)
            {
                path=Path.Combine(session,timestamp.ToString(CaptureHistoryEntry.TimestampFormat,CultureInfo.InvariantCulture)+".png");
                if (CaptureOutput.TryWriteNewPng(image,path)) break;
                timestamp=timestamp.AddMilliseconds(1);
            }
            return RecordImage(path,image,result,scrolling,partial);
        }

        internal static bool IsImportImageFile(string path)
        {
            return IsPng(path) || IsJpeg(path);
        }

        internal int ImportImagePaths(IEnumerable<string> sources,List<string> errors)
        {
            // Collect the paths first so a history folder drop cannot pick up the copies it creates.
            var paths=new List<string>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string source in sources)
            {
                try
                {
                    if ((File.GetAttributes(source)&FileAttributes.Directory)!=0)
                    {
                        var images=Directory.EnumerateFiles(source).Where(IsImportImageFile)
                            .OrderBy(path=>Path.GetFileName(path),StringComparer.OrdinalIgnoreCase);
                        foreach (string image in images)
                            if (seen.Add(image)) paths.Add(image);
                    }
                    else if (IsImportImageFile(source) && seen.Add(source)) paths.Add(source);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { errors.Add(source+" — "+ex.Message); }
            }
            int count=0;
            foreach (string path in paths)
            {
                string name=Path.GetFileName(path);
                try
                {
                    if ((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                        throw new IOException("リンク先の画像は取り込めません。");
                    using (var stream=File.OpenRead(path))
                    using (var image=new Bitmap(stream))
                    {
                        Guid format=IsPng(path) ? ImageFormat.Png.Guid : ImageFormat.Jpeg.Guid;
                        if (image.RawFormat.Guid!=format)
                            throw new IOException("画像形式と拡張子が一致しません。");
                        Add(image,"取り込み元: "+name,false,false);
                    }
                    count++;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                    ex is System.Runtime.InteropServices.ExternalException || ex is OutOfMemoryException)
                { errors.Add(name+" — "+ex.Message); }
            }
            return count;
        }

        internal CaptureHistoryEntry AddEditedImage(CaptureHistoryEntry source,Bitmap image)
        {
            if (!entries.Contains(source) || source.IsMissing())
                throw new IOException("編集元の画像が履歴にありません。");

            string folder=Path.GetDirectoryName(source.FilePath);
            ValidateFolder(folder);
            string stem=source.CapturedAt.ToString(CaptureHistoryEntry.TimestampFormat,CultureInfo.InvariantCulture);
            int last=Directory.EnumerateFiles(folder,stem+"_*.png")
                .Select(path=>CaptureHistoryEntry.ReadEditNumber(Path.GetFileNameWithoutExtension(path)))
                .DefaultIfEmpty().Max();
            for (int index=last+1;index<=999;index++)
            {
                string path=Path.Combine(folder,stem+"_"+index.ToString("000",CultureInfo.InvariantCulture)+".png");
                if (CaptureOutput.TryWriteNewPng(image,path))
                    return RecordImage(path,image,Path.GetFileName(path),source.Scrolling,source.Partial);
            }
            throw new IOException("この画像の編集版の連番が上限に達しました。");
        }

        private CaptureHistoryEntry RecordImage(string path,Bitmap image,string result,bool scrolling,bool partial)
        {
            TryFileAction(()=>File.WriteAllText(Path.Combine(Path.GetDirectoryName(path),WorkName),""));
            var entry=new CaptureHistoryEntry(path,image.Size,result,scrolling,partial);
            entries.Add(entry);
            if (lastPrunedDay!=DateTime.Today) PruneSessions();
            return entry;
        }

        private void StartSession()
        {
            Directory.CreateDirectory(root);
            string prefix=DateTime.Today.ToString("yyyyMMdd",CultureInfo.InvariantCulture)+"_";
            int last=Directory.EnumerateDirectories(root,prefix+"*").Select(Path.GetFileName)
                .Where(name=>name.Length==12 && name.StartsWith(prefix,StringComparison.Ordinal))
                .Select(name=>int.TryParse(name.Substring(9),NumberStyles.None,CultureInfo.InvariantCulture,out var value)
                    ? value : 0).DefaultIfEmpty().Max();
            for (int index=last+1;index<=999;index++)
            {
                string folder=Path.Combine(root,prefix+index.ToString("000",CultureInfo.InvariantCulture));
                if (Directory.Exists(folder)) continue;
                Directory.CreateDirectory(folder);
                string marker=Path.Combine(folder,LockName);
                try
                {
                    sessionLock=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    session=folder;
                    return;
                }
                catch (IOException) when (File.Exists(marker)) { }
            }
            throw new IOException("本日の履歴フォルダーの連番が上限に達しました。");
        }

        internal bool IsCurrentFolder(string folder)
        {
            return session!=null && string.Equals(session,folder,StringComparison.OrdinalIgnoreCase);
        }

        internal bool IsFolderOpen(string folder)
        {
            return openedFolders.Contains(folder);
        }

        internal void RemoveFolderFromList(string folder)
        {
            if (!openedFolders.Remove(folder)) return;
            entries.RemoveAll(entry=>string.Equals(Path.GetDirectoryName(entry.FilePath),folder,StringComparison.OrdinalIgnoreCase));
        }

        internal void OpenFolder(string folder)
        {
            ValidateFolder(folder);
            if (IsCurrentFolder(folder) || IsFolderOpen(folder)) return;
            var archived=Directory.EnumerateFiles(folder,"*.png")
                .Where(IsPng)
                .Where(path=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
                .OrderByDescending(path=>path,StringComparer.OrdinalIgnoreCase)
                .Select(path=>new CaptureHistoryEntry(path,ReadPngSize(path),Path.GetFileName(path),false,false)).ToArray();
            entries.AddRange(archived);
            openedFolders.Add(folder);
        }

        private static readonly byte[] PngHeader={137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82};

        private Size ReadPngSize(string path)
        {
            try
            {
                // The first PNG chunk (IHDR) contains the dimensions before any compressed pixel data.
                using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,256))
                using (var reader=new BinaryReader(stream))
                {
                    byte[] header=reader.ReadBytes(24);
                    if (header.Length!=24) return Size.Empty;
                    for (int i=0;i<PngHeader.Length;i++)
                        if (header[i]!=PngHeader[i]) return Size.Empty;
                    int width=ReadBigEndianInt32(header,16);
                    int height=ReadBigEndianInt32(header,20);
                    return width>0 && height>0 ? new Size(width,height) : Size.Empty;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                log("Could not read capture dimensions: "+path+" "+ex.Message);
                return Size.Empty;
            }
        }

        private static int ReadBigEndianInt32(byte[] bytes,int offset)
        {
            return (bytes[offset]<<24)|(bytes[offset+1]<<16)|(bytes[offset+2]<<8)|bytes[offset+3];
        }

        internal string[] ListFolders()
        {
            return Directory.Exists(root)
                ? Directory.EnumerateDirectories(root).Where(IsSessionDirectory).ToArray()
                : Array.Empty<string>();
        }

        internal int CountImages(string folder)
        {
            return Directory.EnumerateFiles(folder,"*.png").Count(path=>IsPng(path) &&
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
        }

        internal DateTime GetLastWorkDate(string folder)
        {
            var files=Directory.EnumerateFiles(folder,"*.png").Where(IsPng)
                .Select(File.GetLastWriteTime);
            string marker=Path.Combine(folder,WorkName);
            if (File.Exists(marker)) files=files.Concat(new[] { File.GetLastWriteTime(marker) });
            return files.DefaultIfEmpty(Directory.GetCreationTime(folder)).Max();
        }

        internal bool IsProtected(string folder)
        {
            return File.Exists(Path.Combine(folder,KeepName));
        }

        internal void SetProtected(string folder,bool keep)
        {
            ValidateFolder(folder);
            string marker=Path.Combine(folder,KeepName);
            if (keep)
            {
                using (File.Open(marker,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) { }
            }
            else File.Delete(marker);
        }

        private void ValidateFolder(string folder)
        {
            if (!string.Equals(Path.GetDirectoryName(folder),root,StringComparison.OrdinalIgnoreCase) ||
                !IsSessionDirectory(folder))
                throw new IOException("ScreenInkの履歴フォルダーを選択してください。");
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

        internal string[] GetDeletionCandidates(int days)
        {
            if (days==0) return Array.Empty<string>();
            DateTime today=DateTime.Today;
            var candidates=new List<string>();
            foreach (string folder in ListFolders())
                TryFileAction(delegate { if (CanPrune(folder,today,days)) candidates.Add(folder); });
            return candidates.ToArray();
        }

        internal void SetRetentionDays(int value,string[] confirmedFolders)
        {
            if (retentionDays==value) return;
            retentionDays=value;
            PruneSessions(confirmedFolders);
        }

        private void PruneSessions(string[] confirmedFolders=null)
        {
            DateTime today=DateTime.Today;
            lastPrunedDay=today;
            if (retentionDays==0) return;
            TryFileAction(delegate
            {
                foreach (string folder in confirmedFolders ?? ListFolders())
                {
                    TryFileAction(delegate
                    {
                        if (!CanPrune(folder,today,retentionDays)) return;
                        Directory.Delete(folder,true);
                        RemoveFolderFromList(folder);
                    });
                }
            });
        }

        private bool CanPrune(string folder,DateTime today,int days)
        {
            if (IsCurrentFolder(folder) || !Directory.Exists(folder) || !IsSessionDirectory(folder) ||
                IsProtected(folder) || (today-GetLastWorkDate(folder).Date).Days<days || !IsInactiveSession(folder))
                return false;

            // Leave unrelated files and subdirectories alone.
            return Directory.GetDirectories(folder).Length==0 && Directory.GetFiles(folder).All(path=>
                (IsPng(path) || Path.GetFileName(path)==LockName || Path.GetFileName(path)==WorkName) &&
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
        }

        private static bool IsJpeg(string path)
        {
            string extension=Path.GetExtension(path);
            return extension.Equals(".jpg",StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".jpeg",StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPng(string path)
        {
            return string.Equals(Path.GetExtension(path),".png",StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSessionDirectory(string folder)
        {
            string name=Path.GetFileName(folder);
            bool dated=name.Length==12 && name[8]=='_' &&
                DateTime.TryParseExact(name.Substring(0,8),"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) &&
                int.TryParse(name.Substring(9),NumberStyles.None,CultureInfo.InvariantCulture,out var index) && index>0;
            return dated && (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0;
        }

        private static bool IsInactiveSession(string folder)
        {
            string marker=Path.Combine(folder,LockName);
            if (!File.Exists(marker)) return true;
            try
            {
                using (File.Open(marker,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) { }
                return true;
            }
            catch (IOException) { return false; }
        }

        private void TryFileAction(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { log("キャプチャ履歴フォルダーを処理できませんでした。 "+ex.Message); }
        }

        public void Dispose()
        {
            sessionLock?.Dispose();
            sessionLock=null;
            if (session!=null)
            {
                TryFileAction(delegate
                {
                    if (!IsProtected(session) && !Directory.EnumerateFiles(session,"*.png").Any() &&
                        Directory.GetFileSystemEntries(session).All(path=>
                            Path.GetFileName(path)==LockName || Path.GetFileName(path)==WorkName))
                        Directory.Delete(session,true);
                });
            }
            session=null;
            entries.Clear();
            openedFolders.Clear();
        }
    }
}

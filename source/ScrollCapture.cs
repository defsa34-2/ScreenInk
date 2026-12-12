using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenInk
{
    internal sealed class ScrollStitcher : IDisposable
    {
        private const int MaxPixels = 32000000;
        private const int MaxHeight = 30000;
        private readonly List<Bitmap> strips = new List<Bitmap>();
        private readonly int width;
        private Bitmap pending;
        private ulong[] pendingRows;
        private int pendingStart;
        internal int FixedTop { get; private set; }
        internal int FixedBottom { get; private set; }
        internal int Height { get; private set; }
        internal int Steps { get; private set; }

        internal ScrollStitcher(Bitmap first,ulong[] rows=null)
        {
            width=first.Width;
            pending=first.Clone(new Rectangle(Point.Empty,first.Size),PixelFormat.Format24bppRgb);
            pendingRows=rows??Rows(first);
            Height=first.Height;
        }

        internal bool CanAppend(int shift)
        {
            return Height+shift<=MaxHeight && (long)width*(Height+shift)<=MaxPixels;
        }

        internal bool TryAppend(Bitmap frame,int shift,int top,int bottom,ulong[] rows=null,int alternateSeam=-1)
        {
            if (!CanAppend(shift)) return false;
            rows=rows??Rows(frame);
            int seam=FindSeam(rows,shift,top,bottom);
            if (seam<0 && alternateSeam>=Math.Max(top,pendingStart-shift) &&
                alternateSeam<pendingRows.Length-bottom-shift)
                seam=alternateSeam;
            if (seam<0) return false;

            // Commit the previous frame only up to a verified overlap inside the body.
            // The latest frame remains pending, so only that frame may supply the footer.
            int previousEnd=seam+shift;
            var next=frame.Clone(new Rectangle(Point.Empty,frame.Size),PixelFormat.Format24bppRgb);
            try
            {
                if (previousEnd>pendingStart)
                    strips.Add(pending.Clone(new Rectangle(0,pendingStart,width,previousEnd-pendingStart),PixelFormat.Format24bppRgb));
            }
            catch { next.Dispose(); throw; }
            pending.Dispose();
            pending=next;
            pendingRows=rows;
            pendingStart=seam;
            FixedTop=top;
            FixedBottom=bottom;
            Height+=shift;
            Steps++;
            return true;
        }
        internal int PendingStart { get { return pendingStart; } }

        private int FindSeam(ulong[] nextRows,int shift,int top,int bottom)
        {
            const int matchingRowsPerSide=4;
            int start=Math.Max(top,pendingStart-shift);
            int end=pendingRows.Length-bottom-shift;
            int center=(start+end)/2;
            int runStart=start, nearest=-1, nearestDistance=int.MaxValue;
            for (int row=start;row<end;row++)
            {
                if (pendingRows[row+shift]!=nextRows[row])
                {
                    runStart=row+1;
                    continue;
                }
                if (row-runStart+1<matchingRowsPerSide*2) continue;
                int seam=Math.Max(runStart+matchingRowsPerSide,Math.Min(center,row+1-matchingRowsPerSide));
                int distance=Math.Abs(seam-center);
                if (distance>=nearestDistance) continue;
                nearest=seam;
                nearestDistance=distance;
                if (distance==0) break;
            }
            return nearest;
        }

        internal Bitmap Build()
        {
            var result=new Bitmap(width,Height,PixelFormat.Format24bppRgb);
            try
            {
                using (var graphics=Graphics.FromImage(result))
                {
                    int y=0;
                    foreach (var strip in strips)
                    {
                        graphics.DrawImageUnscaled(strip,0,y);
                        y+=strip.Height;
                    }
                    graphics.DrawImage(pending,new Rectangle(0,y,width,pending.Height-pendingStart),
                        new Rectangle(0,pendingStart,width,pending.Height-pendingStart),GraphicsUnit.Pixel);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        // Exact row fingerprints preserve the position of text and thin rules.
        // The comparison searches only offsets with a usable overlap.
        internal static ulong[] Rows(Bitmap image)
        {
            var rows=new ulong[image.Height];
            var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try
            {
                var row=new byte[image.Width*3];
                for (int y=0;y<rows.Length;y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    ulong hash=14695981039346656037UL;
                    foreach (byte value in row) hash=unchecked((hash^value)*1099511628211UL);
                    rows[y]=hash;
                }
            }
            finally { image.UnlockBits(data); }
            return rows;
        }

        internal static int FindShift(ulong[] before,ulong[] after,int top,int bottom)
        {
            int movingHeight=before.Length-top-bottom;
            int minimumOverlap=Math.Max(28,movingHeight/5);
            int bestShift=0;
            double bestScore=0, secondScore=0;
            for (int shift=1;shift<=movingHeight-minimumOverlap;shift++)
            {
                int length=movingHeight-shift;
                int matched=0, movingMatches=0;
                for (int y=top;y<top+length;y++)
                {
                    if (before[y+shift]!=after[y]) continue;
                    matched++;
                    if (before[y]==after[y]) continue;
                    movingMatches++;
                }
                double score=matched/(double)length;
                if (score<.96 || movingMatches<8) continue;
                var distinctRows=new HashSet<ulong>();
                for (int y=top;y<top+length && distinctRows.Count<5;y++)
                    if (before[y+shift]==after[y] && before[y]!=after[y]) distinctRows.Add(after[y]);
                if (distinctRows.Count<5) continue;
                if (score>bestScore)
                {
                    secondScore=bestScore;
                    bestScore=score;
                    bestShift=shift;
                }
                else secondScore=Math.Max(secondScore,score);
            }
            return bestScore-secondScore>=.015 ? bestShift : 0;
        }

        // Uniform blank rows alone do not identify a fixed header or footer.
        internal static int FixedEdge(ulong[] before,ulong[] after,bool fromBottom)
        {
            int unchanged=0;
            var fingerprints=new HashSet<ulong>();
            while (unchanged<before.Length/4)
            {
                int row=fromBottom ? before.Length-1-unchanged : unchanged;
                if (before[row]!=after[row]) break;
                fingerprints.Add(after[row]);
                unchanged++;
            }
            return fingerprints.Count>=4 ? unchanged : 0;
        }

        internal static int StationaryBottom(ulong[] before,ulong[] after)
        {
            int bottom=before.Length;
            int limit=bottom-before.Length/4;
            while (bottom>limit && before[bottom-1]==after[bottom-1]) bottom--;
            return before.Length-bottom;
        }

        // A thin margin or separator can survive the matching tolerance.
        // Keep it out of each appended strip when it stays fixed but fails the body alignment.
        internal static int FixedBottomForShift(ulong[] before,ulong[] after,int shift,int top,int stationaryRows)
        {
            int height=before.Length;
            int start=Math.Max(height-stationaryRows,top+shift+28);
            int firstMismatch=height, mismatches=0;
            for (int row=start;row<height;row++)
            {
                if (before[row]==after[row-shift]) continue;
                if (firstMismatch==height) firstMismatch=row;
                mismatches++;
            }
            int span=height-firstMismatch;
            return mismatches>=3 && mismatches*2>=span ? span : 0;
        }

        internal static int ChangingBottomForShift(ulong[] before,ulong[] after,int shift,int top)
        {
            int end=before.Length-shift;
            int start=Math.Max(top,end-before.Length/4);
            int matchRun=0, mismatches=0;
            for (int row=end-1;row>=start;row--)
            {
                if (before[row+shift]!=after[row])
                {
                    mismatches++;
                    matchRun=0;
                }
                else if (++matchRun>=8)
                {
                    int suffix=end-row-matchRun;
                    return mismatches>=3 && mismatches*2>=suffix ? suffix : 0;
                }
            }
            return 0;
        }

        // The header can acquire a shadow, shrink, or appear only after scrolling.
        // Find a shared body below it without requiring its pixels to stay identical.
        internal static int FindShiftBelowHeader(ulong[] before,ulong[] after,int bottom,out int top)
        {
            int bodyEnd=before.Length-bottom;
            int maxTop=HeaderLimit(before.Length);
            int minimumOverlap=Math.Max(40,bodyEnd/4);
            int bestShift=0;
            double bestScore=0, secondScore=0;
            top=0;
            for (int shift=1;shift<=bodyEnd-minimumOverlap;shift++)
            {
                int overlapEnd=bodyEnd-shift;
                int matched=0;
                var informative=new HashSet<ulong>();
                int candidateTop=-1;
                double score=0;
                for (int y=overlapEnd-1;y>=0;y--)
                {
                    if (before[y+shift]==after[y])
                    {
                        matched++;
                        if (before[y]!=after[y] && informative.Count<8) informative.Add(after[y]);
                    }
                    int length=overlapEnd-y;
                    if (y<=maxTop && length>=minimumOverlap && informative.Count>=8 && matched*100>=length*98)
                    {
                        candidateTop=y;
                        // Prefer support from a larger overlap over a small, equally good patch.
                        score=matched/(double)length + .15*matched/bodyEnd;
                    }
                }
                if (candidateTop<0) continue;
                if (score>bestScore)
                {
                    secondScore=bestScore;
                    bestScore=score;
                    bestShift=shift;
                    top=candidateTop;
                }
                else secondScore=Math.Max(secondScore,score);
            }
            if (bestScore-secondScore>=.02) return bestShift;
            top=0;
            return 0;
        }

        internal static int HeaderLimit(int height)
        {
            return Math.Min(height*2/5,240);
        }

        // When both ends repaint, require a long, distinctive run in the shared body.
        internal static int FindBodyShift(ulong[] before,ulong[] after,out int top,out int bottom)
        {
            int height=before.Length;
            int minimum=Math.Max(40,height/4);
            int bestShift=0, bestLength=0, secondLength=0;
            top=bottom=0;
            for (int shift=1;shift<=height-minimum;shift++)
            {
                int overlapEnd=height-shift;
                int start=0, longest=0, matchStart=0;
                var features=new HashSet<ulong>();
                for (int row=0;row<overlapEnd;row++)
                {
                    if (before[row+shift]!=after[row])
                    {
                        start=row+1;
                        features.Clear();
                        continue;
                    }
                    if (before[row]!=after[row] && features.Count<8) features.Add(after[row]);
                    int length=row+1-start;
                    if (length>=minimum && length>longest && features.Count>=8 &&
                        start<=HeaderLimit(height) && overlapEnd-row-1<=height/4)
                    {
                        longest=length;
                        matchStart=start;
                    }
                }
                if (longest>bestLength)
                {
                    secondLength=bestLength;
                    bestLength=longest;
                    bestShift=shift;
                    top=matchStart;
                    bottom=overlapEnd-matchStart-longest;
                }
                else secondLength=Math.Max(secondLength,longest);
            }
            if (bestLength-secondLength>=Math.Max(6,height/50)) return bestShift;
            top=bottom=0;
            return 0;
        }

        public void Dispose()
        {
            foreach (var strip in strips) strip.Dispose();
            pending.Dispose();
            strips.Clear();
        }
    }

    internal sealed class ScrollCapture : IDisposable
    {
        private readonly Func<bool> paused;
        private readonly Func<bool> pointerMoved;
        private readonly Func<bool> targetVisible;
        private readonly Func<Bitmap> grab;
        private readonly Action wheelDown;
        private readonly Action<Bitmap,string> completed;
        private readonly int tolerance;
        private readonly Timer timer=new Timer { Interval=190 };
        private readonly Timer cursorTimer;
        private readonly ScrollStatus status;
        private readonly ScrollPointer pointer;
        private IntPtr originalCursor;
        private bool cursorApplied;
        private ScrollStitcher stitcher;
        private ulong[] previous, candidate;
        private ScrollTiles previousTiles;
        private int stableFrames, ticks, unchanged;
        private int stableBodyFrames, headerMask;
        private bool stopped, wheelSent;

        internal ScrollCapture(Rectangle area,Point target,IntPtr window,Func<bool> paused,Action<Bitmap,string> completed,int tolerance=0)
            : this(area,target,window,paused,completed,tolerance,new ScrollPointer(area,target,window))
        { }

        private ScrollCapture(Rectangle area,Point target,IntPtr window,Func<bool> paused,
            Action<Bitmap,string> completed,int tolerance,ScrollPointer pointer)
            : this(paused,
                () => Native.CoversVisibleArea(window,area,target) && Native.GetForegroundWindow()==window,
                () => Native.Grab(area), pointer.WheelDown, completed,tolerance,pointer.HasMoved)
        {
            this.pointer=pointer;
            try
            {
                pointer.Park();
                status=ScrollStatus.ShowOutside(area,target);
                cursorTimer=new Timer { Interval=40 };
                cursorTimer.Tick+=delegate { if (!FinishIfPointerMoved()) UpdateCursor(); };
                UpdateCursor();
                cursorTimer.Start();
            }
            catch { Dispose(); throw; }
        }

        internal ScrollCapture(Func<bool> paused,Func<bool> targetVisible,Func<Bitmap> grab,Action wheelDown,Action<Bitmap,string> completed,int tolerance=0,Func<bool> pointerMoved=null)
        {
            this.paused=paused;
            this.pointerMoved=pointerMoved;
            this.targetVisible=targetVisible;
            this.grab=grab;
            this.wheelDown=wheelDown;
            this.completed=completed;
            this.tolerance=tolerance;
            timer.Tick+=Tick;
            timer.Start();
        }

        private bool FinishIfPointerMoved()
        {
            if (stopped) return true;
            if (pointerMoved==null || !pointerMoved()) return false;
            FinishHere();
            return true;
        }

        private void UpdateCursor()
        {
            if (stopped || paused() || !targetVisible())
            {
                RestoreCursor();
                return;
            }
            IntPtr indicator=Cursors.PanSouth.Handle;
            IntPtr previousCursor=Native.SetCursor(indicator);
            if (previousCursor!=indicator)
            {
                originalCursor=previousCursor;
                cursorApplied=true;
            }
        }

        private void RestoreCursor()
        {
            if (!cursorApplied) return;
            if (Native.GetCursor()==Cursors.PanSouth.Handle)
                Native.SetCursor(originalCursor==IntPtr.Zero ? Cursors.Default.Handle : originalCursor);
            cursorApplied=false;
        }

        private void Tick(object sender,EventArgs args)
        {
            if (FinishIfPointerMoved() || paused() || Native.ScrollModifiersDown()) return;
            try
            {
                if (!targetVisible())
                {
                    Finish("対象ウィンドウが移動したか、別のウィンドウが手前に表示されました。");
                    return;
                }
                using (var frame=grab())
                {
                    var rows=ScrollStitcher.Rows(frame);
                    stableFrames=Same(candidate,rows,0) ? stableFrames+1 : 1;
                    stableBodyFrames=Same(candidate,rows,ScrollStitcher.HeaderLimit(rows.Length),rows.Length/4) ? stableBodyFrames+1 : 1;
                    candidate=rows;
                    ticks++;
                    // Wait for smooth scrolling and delayed paint to settle.
                    if (stableFrames<3 && (ticks<6 || stableBodyFrames<4))
                    {
                        if (ticks>=15) Finish("表示が更新され続けたため、撮影を停止しました。");
                        return;
                    }

                    if (stitcher==null)
                    {
                        stitcher=new ScrollStitcher(frame,rows);
                        previous=rows;
                        if (tolerance>0) previousTiles=new ScrollTiles(frame);
                    }
                    else if (wheelSent && Same(previous,rows,headerMask,stitcher.FixedBottom))
                    {
                        if (++unchanged>=2)
                        {
                            if (stitcher.Steps==0 && pointer!=null && pointer.ReturnToTarget()) unchanged=0;
                            else
                            {
                                Finish(stitcher.Steps==0 ? "対象がスクロールしませんでした。" : null);
                                return;
                            }
                        }
                    }
                    else
                    {
                        int top=stitcher.FixedTop, bottom=stitcher.FixedBottom;
                        int shift=ScrollStitcher.FindShift(previous,rows,top,bottom);
                        if (shift==0 && stitcher.Steps==0)
                        {
                            top=ScrollStitcher.FixedEdge(previous,rows,false);
                            bottom=ScrollStitcher.StationaryBottom(previous,rows);
                            if (top+bottom>0) shift=ScrollStitcher.FindShift(previous,rows,top,bottom);
                        }
                        if (shift==0)
                        {
                            shift=ScrollStitcher.FindShiftBelowHeader(previous,rows,bottom,out int dynamicTop);
                            if (shift>0) top=dynamicTop;
                        }
                        bool bodyOnly=shift==0;
                        if (bodyOnly) shift=ScrollStitcher.FindBodyShift(previous,rows,out top,out bottom);
                        var tiles=tolerance>0 ? new ScrollTiles(frame) : null;
                        if (shift==0 && tiles!=null)
                        {
                            top=stitcher.FixedTop;
                            bottom=stitcher.FixedBottom;
                            if (stitcher.Steps==0)
                            {
                                top=ScrollStitcher.FixedEdge(previous,rows,false);
                                bottom=ScrollStitcher.StationaryBottom(previous,rows);
                            }
                            shift=previousTiles.FindShift(tiles,top,bottom,tolerance);
                        }
                        if (shift==0)
                        {
                            Finish("画像の重なりを確認できませんでした。撮影する枠や範囲を変更してください。");
                            return;
                        }
                        if (!bodyOnly)
                        {
                            int stationaryRows=ScrollStitcher.StationaryBottom(previous,rows);
                            int fixedBottom=ScrollStitcher.FixedBottomForShift(previous,rows,shift,top,stationaryRows);
                            if (bottom==0 && fixedBottom==0)
                                fixedBottom=ScrollStitcher.ChangingBottomForShift(previous,rows,shift,top);
                            if (fixedBottom>0 || stitcher.Steps==0) bottom=fixedBottom;
                        }
                        if (!stitcher.CanAppend(shift))
                        {
                            Finish("合成画像のサイズ上限に達しました。");
                            return;
                        }
                        int alternateSeam=tiles==null ? -1 :
                            previousTiles.FindSeam(tiles,shift,Math.Max(top,stitcher.PendingStart-shift),bottom,tolerance);
                        if (!stitcher.TryAppend(frame,shift,top,bottom,rows,alternateSeam))
                        {
                            Finish("本文内で安全に接合できる位置を確認できませんでした。");
                            return;
                        }
                        previous=rows;
                        previousTiles=tiles;
                        headerMask=Math.Max(headerMask,top);
                        unchanged=0;
                    }
                    if (FinishIfPointerMoved()) return;
                    wheelDown();
                    wheelSent=true;
                    candidate=null;
                    stableFrames=stableBodyFrames=ticks=0;
                }
            }
            catch (Exception ex) when (!stopped) { Finish("スクロール撮影を停止しました。"+ex.Message); }
        }

        private static bool Same(ulong[] a,ulong[] b,int fromRow,int bottom=0)
        {
            if (a==null || a.Length!=b.Length) return false;
            for (int i=fromRow;i<a.Length-bottom;i++) if (a[i]!=b[i]) return false;
            return true;
        }

        internal void FinishHere()
        {
            Finish("指定した位置まで撮影しました。");
        }

        internal void Finish(string reason)
        {
            if (stopped) return;
            stopped=true;
            timer.Stop();
            cursorTimer?.Stop();
            status?.Hide();
            RestoreCursor();
            pointer?.ReturnToTarget();
            Bitmap image=null;
            try { image=stitcher?.Build(); }
            catch (Exception ex) { reason="画像を合成できませんでした。"+ex.Message; }
            completed(image,reason);
        }

        public void Dispose()
        {
            stopped=true;
            timer.Dispose();
            cursorTimer?.Dispose();
            status?.Dispose();
            RestoreCursor();
            pointer?.ReturnToTarget();
            stitcher?.Dispose();
        }
    }
}

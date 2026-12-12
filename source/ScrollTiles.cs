using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ScreenInk
{
    // A changed scrollbar or one misaligned pane should not invalidate an entire row.
    internal sealed class ScrollTiles
    {
        private const int Columns=16;
        private readonly int height;
        private readonly ulong[] tiles;

        internal ScrollTiles(Bitmap bitmap)
        {
            height=bitmap.Height;
            tiles=new ulong[height*Columns];
            var data=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try
            {
                var pixels=new byte[bitmap.Width*3];
                for (int y=0;y<height;y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),pixels,0,pixels.Length);
                    for (int column=0;column<Columns;column++)
                    {
                        int start=bitmap.Width*column/Columns*3;
                        int end=bitmap.Width*(column+1)/Columns*3;
                        ulong hash=14695981039346656037UL;
                        for (int i=start;i<end;i++) hash=unchecked((hash^pixels[i])*1099511628211UL);
                        tiles[y*Columns+column]=hash;
                    }
                }
            }
            finally { bitmap.UnlockBits(data); }
        }

        internal int FindShift(ScrollTiles next,int top,int bottom,int tolerance)
        {
            int available=height-top-bottom;
            int minimumOverlap=Math.Max(40,available/3);
            int best=0;
            double bestScore=double.NegativeInfinity, secondScore=double.NegativeInfinity;
            var features=new HashSet<ulong>();
            for (int shift=1;shift<=available-minimumOverlap;shift++)
            {
                int overlap=available-shift;
                // Match the interior when the fixed boundaries are only estimates.
                int margin=overlap/10;
                int start=(top+margin)*Columns;
                int end=(top+overlap-margin)*Columns;
                int count=end-start;
                int differences=0, moving=0, offset=shift*Columns;
                features.Clear();
                for (int tile=start;tile<end;tile++)
                {
                    ulong value=next.tiles[tile];
                    if (tiles[tile+offset]!=value)
                    {
                        differences++;
                    }
                    else if (tiles[tile]!=value)
                    {
                        moving++;
                        if (features.Count<32) features.Add(value);
                    }
                }
                if (differences*100>tolerance*count || moving<16 || features.Count<8) continue;
                double score=1-differences/(double)count + features.Count*.002;
                if (score>bestScore)
                {
                    secondScore=bestScore;
                    bestScore=score;
                    best=shift;
                }
                else secondScore=Math.Max(secondScore,score);
            }
            // Repeating grid lines can produce equivalent shifts; leave the capture partial.
            return bestScore-secondScore>=.006 ? best : 0;
        }

        internal int FindSeam(ScrollTiles next,int shift,int top,int bottom,int tolerance)
        {
            const int radius=4;
            int overlapEnd=height-bottom-shift;
            int interior=(overlapEnd-top)/5;
            int center=(top+overlapEnd)/2;
            int best=-1, bestDifferences=int.MaxValue;
            for (int row=top+interior+radius;row<=overlapEnd-interior-radius;row++)
            {
                int differences=0;
                int start=(row-radius)*Columns;
                int end=(row+radius)*Columns;
                for (int i=start;i<end;i++)
                    if (tiles[i+shift*Columns]!=next.tiles[i]) differences++;
                if (differences*100>tolerance*(end-start)) continue;
                if (differences<bestDifferences ||
                    (differences==bestDifferences && Math.Abs(row-center)<Math.Abs(best-center)))
                {
                    best=row;
                    bestDifferences=differences;
                }
            }
            return best;
        }
    }
}

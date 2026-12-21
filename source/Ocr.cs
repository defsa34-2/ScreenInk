using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ScreenInk
{
    internal static class Ocr
    {
        internal static async Task<string> ReadAsync(Bitmap image,CancellationToken cancellation)
        {
            string folder=Path.Combine(Path.GetDirectoryName(typeof(Ocr).Assembly.Location),"ocr");
            string executable=Path.Combine(folder,"tesseract.exe");
            if (!File.Exists(executable) ||
                !File.Exists(Path.Combine(folder,"tessdata","jpn.traineddata")) ||
                !File.Exists(Path.Combine(folder,"tessdata","eng.traineddata")))
                throw new InvalidOperationException("OCRに必要なファイルが見つかりません。配布ZIPの中身をすべて同じ場所に展開してください。");

            using (var png=new MemoryStream())
            {
                WriteOcrImage(image,png);
                string text=await RecognizePngAsync(executable,folder,png,3,cancellation).ConfigureAwait(false);
                if (text.Length!=0) return text;

                // Grids and isolated labels can be skipped by automatic page segmentation.
                cancellation.ThrowIfCancellationRequested();
                png.SetLength(0);
                png.Position=0;
                image.Save(png,ImageFormat.Png);
                return await RecognizePngAsync(executable,folder,png,11,cancellation).ConfigureAwait(false);
            }
        }

        private static async Task<string> RecognizePngAsync(string executable,string folder,Stream png,
            int segmentationMode,CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            png.Position=0;
            var start=new ProcessStartInfo
            {
                FileName=executable,
                WorkingDirectory=folder,
                Arguments="stdin stdout --tessdata-dir tessdata -l jpn+eng --oem 1 --psm "+segmentationMode,
                UseShellExecute=false,
                CreateNoWindow=true,
                RedirectStandardInput=true,
                RedirectStandardOutput=true,
                RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,
                StandardErrorEncoding=Encoding.UTF8
            };
            using (var process=Process.Start(start))
            using (var inputStream=process.StandardInput.BaseStream)
            {
                var output=process.StandardOutput.ReadToEndAsync();
                var errors=process.StandardError.ReadToEndAsync();
                var input=SendImageAsync(png,inputStream,cancellation);
                var timer=Stopwatch.StartNew();
                try
                {
                    while (!process.WaitForExit(100))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (timer.Elapsed>=TimeSpan.FromMinutes(2))
                            throw new TimeoutException("文字の読み取りが時間内に終わりませんでした。範囲を小さくしてお試しください。");
                    }
                    await Task.WhenAll(output,errors).ConfigureAwait(false);
                    if (process.ExitCode!=0)
                    {
                        string error=errors.Result.Trim();
                        throw new InvalidOperationException("OCRエンジンが読み取りに失敗しました。"+
                            (error.Length==0 ? "" : Environment.NewLine+error.Substring(0,Math.Min(400,error.Length))));
                    }
                    return output.Result.Trim().Replace("\r\n","\n").Replace("\n",Environment.NewLine);
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        try { process.Kill(); }
                        catch (InvalidOperationException) when (process.HasExited) { }
                    }
                    try { await input.ConfigureAwait(false); }
                    catch (IOException) { }
                    catch (OperationCanceledException) { }
                }
            }
        }

        private static void WriteOcrImage(Bitmap image,Stream destination)
        {
            // Enlarge small captures for OCR while bounding the temporary bitmap size.
            const long maxEnlargedPixels=12000000;
            const int maxEnlargedSide=8192;
            if ((long)image.Width*image.Height*4>maxEnlargedPixels ||
                image.Width>maxEnlargedSide/2 || image.Height>maxEnlargedSide/2)
            {
                image.Save(destination,ImageFormat.Png);
                return;
            }

            using (var enlarged=new Bitmap(image.Width*2,image.Height*2,PixelFormat.Format24bppRgb))
            {
                using (var graphics=Graphics.FromImage(enlarged))
                using (var attributes=new ImageAttributes())
                {
                    graphics.Clear(Color.White);
                    graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode=PixelOffsetMode.Half;
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    graphics.DrawImage(image,new Rectangle(0,0,enlarged.Width,enlarged.Height),
                        0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
                }
                enlarged.Save(destination,ImageFormat.Png);
            }
        }

        private static async Task SendImageAsync(Stream image,Stream input,CancellationToken cancellation)
        {
            using (input)
                await image.CopyToAsync(input,81920,cancellation).ConfigureAwait(false);
        }
    }

    internal sealed class OcrForm : Form
    {
        private readonly TextBox result;
        private readonly Label status;
        private readonly Button copy;

        internal OcrForm(Bitmap image)
        {
            Text="ScreenInk  |  読み取った文字";
            Font=Ui.Body;
            AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterParent;
            ShowInTaskbar=false;
            MinimizeBox=false;
            ClientSize=new Size(640,410);
            MinimumSize=new Size(380,260);

            status=new Label { Dock=DockStyle.Fill,AutoSize=true,Text="日本語・英語の文字を読み取っています…" };
            result=new TextBox { Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical,Enabled=false };
            copy=Ui.Button("文字をコピー",CopyText,true);
            copy.Enabled=false;
            result.TextChanged+=delegate { copy.Enabled=result.TextLength>0; };
            var close=Ui.Button("閉じる",delegate { Close(); });
            CancelButton=close;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(12),BackColor=Ui.Paper };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(status,0,0);
            layout.Controls.Add(result,0,1);
            layout.Controls.Add(Ui.Row(copy,close),0,2);
            Controls.Add(layout);
            Shown+=async delegate { await RecognizeAsync(image); };
        }

        private async Task RecognizeAsync(Bitmap image)
        {
            using (var cancellation=new CancellationTokenSource())
            {
                FormClosedEventHandler closed=delegate { cancellation.Cancel(); };
                FormClosed+=closed;
                try
                {
                    string text;
                    using (var snapshot=(Bitmap)image.Clone())
                        text=await Task.Run(()=>Ocr.ReadAsync(snapshot,cancellation.Token));
                    if (IsDisposed || cancellation.IsCancellationRequested) return;
                    result.Enabled=true;
                    result.Text=text;
                    status.Text=text.Length==0 ? "文字を検出できませんでした。" : "読み取った文字は編集できます。";
                    if (text.Length>0) result.Focus();
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    if (!IsDisposed && !cancellation.IsCancellationRequested)
                        status.Text="文字を読み取れませんでした。"+Environment.NewLine+ex.Message;
                }
                finally { FormClosed-=closed; }
            }
        }

        private void CopyText(object sender,EventArgs e)
        {
            if (result.TextLength==0) return;
            try
            {
                var text=new DataObject(DataFormats.UnicodeText,result.Text);
                Clipboard.SetDataObject(text,true,8,75);
                status.Text="文字をクリップボードにコピーしました。";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                status.Text="コピーに失敗しました。もう一度お試しください。";
            }
        }
    }
}

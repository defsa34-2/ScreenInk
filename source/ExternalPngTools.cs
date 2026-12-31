using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace ScreenInk
{
    // Only look beside ScreenInk.exe. Never search PATH or download executables.
    internal static class ExternalPngTools
    {
        internal const string Oxipng="oxipng.exe", Pngquant="pngquant.exe";
        internal static string ExecutablePath(string name)
        {
            if (name!=Oxipng && name!=Pngquant) throw new ArgumentException(nameof(name));
            return Path.Combine(Path.GetDirectoryName(typeof(ExternalPngTools).Assembly.Location),name);
        }

        internal static bool IsAvailable(string name) { return File.Exists(ExecutablePath(name)); }

        internal static int Run(string name,string arguments)
        {
            string executable=ExecutablePath(name);
            if (!File.Exists(executable)) throw new IOException(name+" が見つかりません。");
            var start=new ProcessStartInfo(executable,arguments)
            {
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(executable)
            };
            try
            {
                using (var process=Process.Start(start))
                {
                    if (process==null) throw new IOException(name+" を起動できませんでした。");
                    if (!process.WaitForExit(120000))
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        process.WaitForExit(5000);
                        throw new IOException(name+" の処理がタイムアウトしました。");
                    }
                    return process.ExitCode;
                }
            }
            catch (Win32Exception ex) { throw new IOException(name+" を実行できませんでした。",ex); }
        }
    }

    // One instance per export. A failing tool is skipped for the remaining images
    // so that an unavailable executable does not repeatedly delay the export.
    internal sealed class PngOptimization
    {
        private int compressionLevel,colors;
        private readonly List<string> warnings=new List<string>();
        internal string[] Warnings { get { return warnings.ToArray(); } }

        internal PngOptimization(int compressionLevel,int colors)
        {
            if (compressionLevel!=0 && compressionLevel!=2 && compressionLevel!=4)
                throw new ArgumentOutOfRangeException(nameof(compressionLevel));
            if (colors!=0 && colors!=256 && colors!=128 && colors!=64)
                throw new ArgumentOutOfRangeException(nameof(colors));
            this.compressionLevel=compressionLevel;
            this.colors=colors;
            if (compressionLevel!=0 && !ExternalPngTools.IsAvailable(ExternalPngTools.Oxipng))
                Disable(false,"ファイルが見つかりません。");
            if (colors!=0 && !ExternalPngTools.IsAvailable(ExternalPngTools.Pngquant))
                Disable(true,"ファイルが見つかりません。");
        }

        private void Disable(bool quantize,string reason)
        {
            if (quantize) colors=0;
            else compressionLevel=0;
            warnings.Add((quantize ? "pngquant（減色）" : "Oxipng（可逆圧縮）")+"："+reason+" 残りはこの処理を省略しました。");
        }

        internal void Copy(Stream original,Stream output,Size size)
        {
            if (compressionLevel==0 && colors==0) { original.CopyTo(output); return; }
            string directory=Path.Combine(Path.GetTempPath(),"ScreenInk-png-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                // External tools receive only a scratch copy, never the history file itself.
                string current=Path.Combine(directory,"input.png");
                using (var input=new FileStream(current,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    original.CopyTo(input);

                if (colors!=0)
                    current=Optimize(current,Path.Combine(directory,"quantized.png"),size,true);
                if (compressionLevel!=0)
                    current=Optimize(current,Path.Combine(directory,"optimized.png"),size,false);
                using (var final=File.OpenRead(current)) final.CopyTo(output);
            }
            finally
            {
                try { Directory.Delete(directory,true); }
                catch (IOException) { warnings.Add("画像圧縮用の一時フォルダーを削除できませんでした。"); }
                catch (UnauthorizedAccessException) { warnings.Add("画像圧縮用の一時フォルダーを削除できませんでした。"); }
            }
        }

        private string Optimize(string input,string candidate,Size size,bool quantize)
        {
            string name=quantize ? ExternalPngTools.Pngquant : ExternalPngTools.Oxipng;
            string arguments=quantize
                ? "--skip-if-larger --output \""+candidate+"\" "+colors.ToString(CultureInfo.InvariantCulture)+" -- \""+input+"\""
                : "-o "+compressionLevel.ToString(CultureInfo.InvariantCulture)+" --quiet --out \""+candidate+"\" -- \""+input+"\"";
            try
            {
                int result=ExternalPngTools.Run(name,arguments);
                // pngquant uses 98 for a non-beneficial size and 99 for a quality refusal.
                if (quantize && (result==98 || result==99)) return input;
                if (result!=0) throw new IOException("終了コード: "+result.ToString(CultureInfo.InvariantCulture));
                if (!File.Exists(candidate))
                {
                    // Oxipng can choose not to output a non-beneficial image.
                    if (!quantize) return input;
                    throw new IOException("処理結果の画像がありません。");
                }
                if (new FileInfo(candidate).Length>=new FileInfo(input).Length) return input;
                using (var stream=File.OpenRead(candidate))
                using (var image=Image.FromStream(stream,false,true))
                {
                    if (image.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Png.Guid || image.Size!=size)
                        throw new IOException("処理結果のPNG形式または画像サイズが不正です。");
                }
                return candidate;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                ex is OutOfMemoryException || ex is System.Runtime.InteropServices.ExternalException)
            {
                Disable(quantize,ex.Message);
                return input;
            }
        }
    }
}

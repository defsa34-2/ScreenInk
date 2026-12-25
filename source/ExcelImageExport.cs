using System;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace ScreenInk
{
    internal static class ExcelImageExport
    {
        private const string OfficeRelationships="http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        private static readonly XNamespace Sheet="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace Drawing="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
        private static readonly XNamespace DrawingMain="http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly XNamespace Relationship="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PackageRelationship="http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace ContentType="http://schemas.openxmlformats.org/package/2006/content-types";
        private const int DefaultRowPoints=15, EmusPerPoint=12700, BlankRows=3, EmusPerPixel=9525, MaxRows=1048576;

        internal static CaptureHistoryEntry[] InExportOrder(CaptureHistoryEntry[] entries)
        {
            return entries.OrderBy(entry=>entry.CapturedAt)
                .ThenBy(entry=>Path.GetDirectoryName(entry.FilePath),StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry=>entry.EditNumber)
                .ThenBy(entry=>entry.FilePath,StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static void Write(string destination,CaptureHistoryEntry[] entries,int percent,bool optimizePng)
        {
            if (percent<1) throw new ArgumentOutOfRangeException(nameof(percent));
            if (entries.Length==0) throw new ArgumentException("出力する画像を選択してください。",nameof(entries));

            destination=Path.GetFullPath(destination);
            string temporary=Path.Combine(Path.GetDirectoryName(destination),Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using (var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using (var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                    WriteWorkbook(archive,InExportOrder(entries),percent,optimizePng);

                if (File.Exists(destination)) File.Replace(temporary,destination,null);
                else File.Move(temporary,destination);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static void WriteWorkbook(ZipArchive archive,CaptureHistoryEntry[] entries,int percent,bool optimizePng)
        {
            var anchors=new XElement(Drawing+"wsDr",
                new XAttribute(XNamespace.Xmlns+"xdr",Drawing),
                new XAttribute(XNamespace.Xmlns+"a",DrawingMain),
                new XAttribute(XNamespace.Xmlns+"r",Relationship));
            var imageLinks=Relationships();
            int imageRow=0;
            for (int index=0;index<entries.Length;index++)
            {
                var entry=entries[index];
                string filename=Path.GetFileName(entry.FilePath);
                string imagePart="image"+(index+1).ToString(CultureInfo.InvariantCulture)+".png";
                Size size=EmbedImage(archive,entry.FilePath,imagePart,optimizePng);
                long width=ScaleDimension(size.Width,percent), height=ScaleDimension(size.Height,percent);
                const int rowHeight=DefaultRowPoints*EmusPerPoint;
                long imageRows=(height+rowHeight-1)/rowHeight;
                if (imageRow+imageRows>MaxRows)
                    throw new IOException("選択した画像をExcelの1シートに収められませんでした。");

                string id="rId"+(index+1).ToString(CultureInfo.InvariantCulture);
                anchors.Add(ImageAnchor(index+1,id,filename,imageRow,width,height));
                imageLinks.Add(Link(id,"image","../media/"+imagePart));
                imageRow+=(int)imageRows+BlankRows;
            }

            WriteXml(archive,"[Content_Types].xml",new XElement(ContentType+"Types",
                DefaultType("rels","application/vnd.openxmlformats-package.relationships+xml"),
                DefaultType("xml","application/xml"),DefaultType("png","image/png"),
                OverrideType("/xl/workbook.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
                OverrideType("/xl/worksheets/sheet1.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"),
                OverrideType("/xl/drawings/drawing1.xml","application/vnd.openxmlformats-officedocument.drawing+xml")));
            WriteXml(archive,"_rels/.rels",Relationships(Link("rId1","officeDocument","xl/workbook.xml")));
            WriteXml(archive,"xl/workbook.xml",new XElement(Sheet+"workbook",
                new XElement(Sheet+"sheets",
                    new XElement(Sheet+"sheet",new XAttribute("name","キャプチャ"),new XAttribute("sheetId",1),
                        new XAttribute(Relationship+"id","rId1")))));
            WriteXml(archive,"xl/_rels/workbook.xml.rels",Relationships(Link("rId1","worksheet","worksheets/sheet1.xml")));
            WriteXml(archive,"xl/worksheets/sheet1.xml",new XElement(Sheet+"worksheet",
                new XElement(Sheet+"sheetFormatPr",new XAttribute("defaultRowHeight",DefaultRowPoints)),
                new XElement(Sheet+"sheetData"),
                new XElement(Sheet+"drawing",new XAttribute(Relationship+"id","rId1"))));
            WriteXml(archive,"xl/worksheets/_rels/sheet1.xml.rels",Relationships(Link("rId1","drawing","../drawings/drawing1.xml")));
            WriteXml(archive,"xl/drawings/drawing1.xml",anchors);
            WriteXml(archive,"xl/drawings/_rels/drawing1.xml.rels",imageLinks);
        }

        private static Size EmbedImage(ZipArchive archive,string path,string imagePart,bool optimizePng)
        {
            try
            {
                using (var source=File.OpenRead(path))
                {
                    int width,height;
                    using (var image=Image.FromStream(source,false,false))
                    {
                        if (image.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Png.Guid)
                            throw new IOException("PNG形式の画像ではありません。");
                        width=image.Width;
                        height=image.Height;
                    }
                    source.Position=0;
                    using (var output=archive.CreateEntry("xl/media/"+imagePart,CompressionLevel.NoCompression).Open())
                    {
                        if (optimizePng) CopyOptimizedPng(path,source,output);
                        else source.CopyTo(output);
                    }
                    return new Size(width,height);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is OutOfMemoryException || ex is System.Runtime.InteropServices.ExternalException)
            {
                throw new IOException("画像を読み込めませんでした。\n"+Path.GetFileName(path)+"\n"+ex.Message,ex);
            }
        }

        private static void CopyOptimizedPng(string path,Stream original,Stream output)
        {
            string executable=Path.Combine(Path.GetDirectoryName(typeof(ExcelImageExport).Assembly.Location),"oxipng.exe");
            if (!File.Exists(executable))
                throw new IOException("oxipng.exe が見つかりません。配布ZIPを展開して使用してください。");
            string optimized=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".png");
            try
            {
                var start=new ProcessStartInfo(executable,"-o 2 --quiet --out \""+optimized+"\" -- \""+path+"\"")
                { UseShellExecute=false,CreateNoWindow=true };
                using (var process=Process.Start(start))
                {
                    if (!process.WaitForExit(120000))
                    {
                        process.Kill();
                        process.WaitForExit();
                        throw new IOException("PNGの圧縮がタイムアウトしました。");
                    }
                    if (process.ExitCode!=0)
                        throw new IOException("OxipngでPNGを圧縮できませんでした。終了コード: "+process.ExitCode);
                }
                if (File.Exists(optimized) && new FileInfo(optimized).Length<original.Length)
                {
                    using (var stream=File.OpenRead(optimized)) stream.CopyTo(output);
                }
                else original.CopyTo(output);
            }
            catch (System.ComponentModel.Win32Exception ex)
            { throw new IOException("Oxipngを起動できませんでした。",ex); }
            finally { if (File.Exists(optimized)) File.Delete(optimized); }
        }

        private static long ScaleDimension(int pixels,int percent)
        {
            return (long)Math.Max(1,Math.Round((decimal)pixels*percent*EmusPerPixel/100));
        }

        private static XElement ImageAnchor(int index,string id,string filename,int row,long width,long height)
        {
            return new XElement(Drawing+"oneCellAnchor",
                new XElement(Drawing+"from",new XElement(Drawing+"col",0),new XElement(Drawing+"colOff",0),
                    new XElement(Drawing+"row",row),new XElement(Drawing+"rowOff",0)),
                new XElement(Drawing+"ext",new XAttribute("cx",width),new XAttribute("cy",height)),
                new XElement(Drawing+"pic",
                    new XElement(Drawing+"nvPicPr",
                        new XElement(Drawing+"cNvPr",new XAttribute("id",index),new XAttribute("name",filename)),
                        new XElement(Drawing+"cNvPicPr",
                            new XElement(DrawingMain+"picLocks",new XAttribute("noChangeAspect",1)))),
                    new XElement(Drawing+"blipFill",new XElement(DrawingMain+"blip",new XAttribute(Relationship+"embed",id)),
                        new XElement(DrawingMain+"stretch",new XElement(DrawingMain+"fillRect"))),
                    new XElement(Drawing+"spPr",
                        new XElement(DrawingMain+"xfrm",
                            new XElement(DrawingMain+"off",new XAttribute("x",0),new XAttribute("y",0)),
                            new XElement(DrawingMain+"ext",new XAttribute("cx",width),new XAttribute("cy",height))),
                        new XElement(DrawingMain+"prstGeom",new XAttribute("prst","rect"),new XElement(DrawingMain+"avLst")))),
                new XElement(Drawing+"clientData"));
        }

        private static XElement DefaultType(string extension,string type)
        {
            return new XElement(ContentType+"Default",new XAttribute("Extension",extension),new XAttribute("ContentType",type));
        }

        private static XElement OverrideType(string part,string type)
        {
            return new XElement(ContentType+"Override",new XAttribute("PartName",part),new XAttribute("ContentType",type));
        }

        private static XElement Relationships(params XElement[] links) { return new XElement(PackageRelationship+"Relationships",links); }

        private static XElement Link(string id,string type,string target)
        {
            return new XElement(PackageRelationship+"Relationship",new XAttribute("Id",id),
                new XAttribute("Type",OfficeRelationships+type),new XAttribute("Target",target));
        }

        private static void WriteXml(ZipArchive archive,string path,XElement document)
        {
            using (var output=archive.CreateEntry(path).Open())
                document.Save(output,SaveOptions.DisableFormatting);
        }
    }
}

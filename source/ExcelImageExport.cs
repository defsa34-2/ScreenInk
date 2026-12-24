using System;
using System.Drawing;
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
        private const int MaxWidth=780, RowPixels=20, EmusPerPixel=9525, MaxRows=1048576;

        internal static CaptureHistoryEntry[] InExportOrder(CaptureHistoryEntry[] entries)
        {
            return entries.OrderBy(entry=>entry.CapturedAt)
                .ThenBy(entry=>Path.GetDirectoryName(entry.FilePath),StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry=>entry.EditNumber)
                .ThenBy(entry=>entry.FilePath,StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static void Write(string destination,CaptureHistoryEntry[] entries)
        {
            if (entries.Length==0) throw new ArgumentException("出力する画像を選択してください。",nameof(entries));

            destination=Path.GetFullPath(destination);
            string temporary=Path.Combine(Path.GetDirectoryName(destination),Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using (var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using (var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                    WriteWorkbook(archive,InExportOrder(entries));

                if (File.Exists(destination)) File.Replace(temporary,destination,null);
                else File.Move(temporary,destination);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static void WriteWorkbook(ZipArchive archive,CaptureHistoryEntry[] entries)
        {
            var rows=new XElement(Sheet+"sheetData");
            var anchors=new XElement(Drawing+"wsDr",
                new XAttribute(XNamespace.Xmlns+"xdr",Drawing),
                new XAttribute(XNamespace.Xmlns+"a",DrawingMain),
                new XAttribute(XNamespace.Xmlns+"r",Relationship));
            var imageLinks=Relationships();
            int captionRow=0;
            for (int index=0;index<entries.Length;index++)
            {
                var entry=entries[index];
                string filename=Path.GetFileName(entry.FilePath);
                string imagePart="image"+(index+1).ToString(CultureInfo.InvariantCulture)+".png";
                Size size=EmbedImage(archive,entry.FilePath,imagePart);
                int imageRow=captionRow+1;
                int imageRows=(int)Math.Ceiling(size.Height/(double)RowPixels);
                if (imageRow+imageRows>=MaxRows)
                    throw new IOException("選択した画像をExcelの1シートに収められませんでした。");

                int captionCellRow=captionRow+1;
                rows.Add(new XElement(Sheet+"row",new XAttribute("r",captionCellRow),
                    new XElement(Sheet+"c",new XAttribute("r","A"+captionCellRow.ToString(CultureInfo.InvariantCulture)),
                        new XAttribute("t","inlineStr"),new XElement(Sheet+"is",new XElement(Sheet+"t",filename)))));
                string id="rId"+(index+1).ToString(CultureInfo.InvariantCulture);
                anchors.Add(ImageAnchor(index+1,id,filename,imageRow,size));
                imageLinks.Add(Link(id,"image","../media/"+imagePart));
                captionRow=imageRow+imageRows+2;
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
                new XElement(Sheet+"sheetFormatPr",new XAttribute("defaultRowHeight",15)),
                new XElement(Sheet+"cols",new XElement(Sheet+"col",new XAttribute("min",1),new XAttribute("max",1),
                    new XAttribute("width",115),new XAttribute("customWidth",1))),
                rows,new XElement(Sheet+"drawing",new XAttribute(Relationship+"id","rId1"))));
            WriteXml(archive,"xl/worksheets/_rels/sheet1.xml.rels",Relationships(Link("rId1","drawing","../drawings/drawing1.xml")));
            WriteXml(archive,"xl/drawings/drawing1.xml",anchors);
            WriteXml(archive,"xl/drawings/_rels/drawing1.xml.rels",imageLinks);
        }

        private static Size EmbedImage(ZipArchive archive,string path,string imagePart)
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
                        source.CopyTo(output);
                    double scale=Math.Min(1,MaxWidth/(double)width);
                    return new Size(Math.Max(1,(int)Math.Round(width*scale)),Math.Max(1,(int)Math.Round(height*scale)));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is OutOfMemoryException || ex is System.Runtime.InteropServices.ExternalException)
            {
                throw new IOException("画像を読み込めませんでした。\n"+Path.GetFileName(path)+"\n"+ex.Message,ex);
            }
        }

        private static XElement ImageAnchor(int index,string id,string filename,int row,Size size)
        {
            int width=checked(size.Width*EmusPerPixel);
            long height=(long)size.Height*EmusPerPixel;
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

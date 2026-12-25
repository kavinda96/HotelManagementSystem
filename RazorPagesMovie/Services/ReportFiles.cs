using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace RazorPagesMovie.Services;

public static class ReportFiles
{
    public static string Cell(object? value){
        var raw=value is decimal amount?amount.ToString(CultureInfo.InvariantCulture):ReportTable.Display(value);
        if(value is string && raw.TrimStart().FirstOrDefault() is '=' or '-' or '+' or '@')raw="'"+raw;
        return "\""+raw.Replace("\"","\"\"")+"\"";
    }
    public static byte[] Csv(ReportTable table){
        using var file=new MemoryStream();
        using(var writer=new StreamWriter(file,new UTF8Encoding(true),leaveOpen:true)){
            writer.WriteLine(string.Join(",",table.Headers.Select(Cell)));
            foreach(var row in table.Rows)writer.WriteLine(string.Join(",",row.Select(Cell)));
        }
        return file.ToArray();
    }
    public static byte[] Workbook(ReportTable table){
        using var file=new MemoryStream();
        using(var zip=new ZipArchive(file,ZipArchiveMode.Create,true)){
            void Part(string name,string text){
                using var w=new StreamWriter(zip.CreateEntry(name).Open());w.Write(text);
            }
            const string ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            string Link(string type,string path)=>$"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='{rel}/{type}' Target='{path}'/></Relationships>";
            Part("[Content_Types].xml","<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='xml' ContentType='application/xml'/><Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/><Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/></Types>");
            Part("_rels/.rels",Link("officeDocument","xl/workbook.xml"));
            Part("xl/_rels/workbook.xml.rels",Link("worksheet","worksheets/sheet1.xml"));
            Part("xl/workbook.xml",$"<workbook xmlns='{ns}' xmlns:r='{rel}'><sheets><sheet name='KEEPER' sheetId='1' r:id='rId1'/></sheets></workbook>");
            using var stream=zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
            using var xml=XmlWriter.Create(stream);
            void Start(string name)=>xml.WriteStartElement(name,ns);
            Start("worksheet");Start("sheetData");
            foreach(var row in table.Rows.Prepend<object?[]>(table.Headers)){
                Start("row");
                foreach(var value in row){
                    Start("c");
                    if(value is int or long or decimal)xml.WriteElementString("v",ns,Convert.ToString(value,CultureInfo.InvariantCulture));
                    else if(value!=null){
                        xml.WriteAttributeString("t","inlineStr");Start("is");
                        xml.WriteElementString("t",ns,new string(ReportTable.Display(value).Where(XmlConvert.IsXmlChar).Take(32767).ToArray()));
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            xml.WriteEndElement();xml.WriteEndElement();
        }
        return file.ToArray();
    }
    public static byte[] Pdf(ManagementReports report,IEnumerable<ReportTable> tables){
        _=MailWorker.Fonts.Value;
        using var doc=new PdfDocument();
        var normal=new XFont("Arial",9);
        var bold=new XFont("Arial",11,XFontStyleEx.Bold);
        var purple=new XSolidBrush(XColor.FromArgb(85,46,136));
        XGraphics? g=null;
        double y=0;
        void Line(string line,bool title=false){
            if(g==null||y>790){
                g?.Dispose();
                var page=doc.AddPage();page.Size=PdfSharp.PageSize.A4;
                g=XGraphics.FromPdfPage(page);
                g.DrawString($"KEEPER   /   {report.Hotel}    •    {doc.PageCount}",bold,purple,30,36);
                g.DrawString($"{ManagementReports.Sections[report.View]}    {report.Start:dd MMM yyyy} – {report.End.AddDays(-1):dd MMM yyyy}",normal,XBrushes.Black,30,54);
                y=80;
            }
            g.DrawString(line,title?bold:normal,title?purple:XBrushes.Black,30,y);y+=title?22:14;
        }
        foreach(var table in tables){
            Line(table.Title,true);
            if(table.Rows.Count==0)Line("No matching records");
            foreach(var row in table.Rows){
                var text=string.Join("    ",table.Headers.Select((h,i)=>h+"  "+ReportTable.Display(row[i]))).Replace('\n',' ').Replace('\r',' ');
                while(text.Length>0){
                    var count=Math.Min(text.Length,100);
                    while(count>1&&count*10>520&&(g==null||g.MeasureString(text[..count],normal).Width>527))count--;
                    Line(text[..count]);text=text[count..];
                }
                y+=6;
            }
        }
        g?.Dispose();using var stream=new MemoryStream();doc.Save(stream,false);return stream.ToArray();
    }
}
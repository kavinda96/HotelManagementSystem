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
        var sections=tables.ToList();
        var wide=sections.Any(t=>t.Headers.Length>7);
        var normal=new XFont("Arial",8.5);
        var heading=new XFont("Arial",8.5,XFontStyleEx.Bold);
        var title=new XFont("Arial",12,XFontStyleEx.Bold);
        var purple=new XSolidBrush(XColor.FromArgb(83,43,135));
        var ink=new XSolidBrush(XColor.FromArgb(36,32,60));
        var stripe=new XSolidBrush(XColor.FromArgb(246,244,251));
        var edge=new XPen(XColor.FromArgb(215,209,232),.5);
        const double left=28,line=12,pad=5;
        double width=0,bottom=0,y=0;
        XGraphics g=null!;
        void NewPage(){
            g?.Dispose();
            var page=doc.AddPage();
            page.Size=PdfSharp.PageSize.A4;
            if(wide)page.Orientation=PdfSharp.PageOrientation.Landscape;
            width=page.Width.Point-left*2;
            bottom=page.Height.Point-42;
            g=XGraphics.FromPdfPage(page);
            g.DrawString("KEEPER   /   "+ManagementReports.Sections[report.View],title,purple,left,31);
            var dates=$"{report.Start:dd MMM yyyy} – {report.End.AddDays(-1):dd MMM yyyy}";
            g.DrawString(dates,heading,ink,left+width-g.MeasureString(dates,heading).Width,31);
            y=47;
            foreach(var part in Wrap(report.Hotel,normal,width)){
                g.DrawString(part,normal,ink,left,y);
                y+=line;
            }
            g.DrawLine(edge,left,bottom+10,left+width,bottom+10);
            g.DrawString($"KEEPER     /     Page {doc.PageCount}",normal,purple,left,bottom+25);
            y+=10;
        }

        string[] Wrap(string value,XFont font,double available){
            var lines=new List<string>();
            var current="";
            foreach(var word in value.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)){
                var next=current.Length==0?word:current+" "+word;
                if(g.MeasureString(next,font).Width<=available){current=next;continue;}
                if(current.Length>0)lines.Add(current);
                current="";
                foreach(var rune in word.EnumerateRunes()){
                    var candidate=current+rune.ToString();
                    if(current.Length>0 && g.MeasureString(candidate,font).Width>available){
                        lines.Add(current);
                        current="";
                    }
                    current+=rune.ToString();
                }
            }
            if(current.Length>0||lines.Count==0)lines.Add(current);
            return lines.ToArray();
        }

        NewPage();
        foreach(var table in sections){
            var columns=Enumerable.Range(0,table.Headers.Length).ToArray();
            var numeric=columns.Select(i=>table.Rows.Any(r=>r[i] is decimal or int or long)).ToArray();
            var weights=columns.Select(i=>Math.Clamp(
                Math.Max(g.MeasureString(table.Headers[i],heading).Width,
                    table.Rows.Take(60).Select(r=>g.MeasureString(ReportTable.Display(r[i]).Replace('\n',' ').Replace('\r',' '),normal).Width).DefaultIfEmpty().Max())
                    +2*pad,50,145)).ToArray();
            var spare=width-40*columns.Length;
            var widths=weights.Select(w=>40+spare*w/weights.Sum()).ToArray();
            var labels=columns.Select(i=>Wrap(table.Headers[i],heading,widths[i]-2*pad)).ToArray();
            var headerHeight=labels.Max(a=>a.Length)*line+2*pad;

            void Grid(string[][] cells,int offset,int count,bool header,bool shaded){
                var h=count*line+2*pad;
                var font=header?heading:normal;
                var x=left;
                g.DrawRectangle(header?purple:shaded?stripe:XBrushes.White,left,y,width,h);
                foreach(var i in columns){
                    g.DrawRectangle(edge,x,y,widths[i],h);
                    for(int j=0;j<count && offset+j<cells[i].Length;j++){
                        var text=cells[i][offset+j];
                        if(text.Length==0)continue;
                        var pos=numeric[i]?x+widths[i]-pad-g.MeasureString(text,font).Width:x+pad;
                        g.DrawString(text,font,header?XBrushes.White:ink,pos,y+pad+9+j*line);
                    }
                    x+=widths[i];
                }
                y+=h;
            }
            void Header(bool continued){
                g.DrawString(table.Title+(continued?" (continued)":""),title,purple,left,y+12);
                y+=21;
                Grid(labels,0,labels.Max(a=>a.Length),true,false);
            }
            if(y+21+headerHeight+line+2*pad>bottom)NewPage();
            Header(false);
            if(table.Rows.Count==0){
                g.DrawString("No matching records",normal,ink,left+pad,y+14);
                y+=22;
            }
            for(int index=0;index<table.Rows.Count;index++){
                var row=table.Rows[index];
                var cells=columns.Select(i=>Wrap(ReportTable.Display(row[i]),normal,widths[i]-2*pad)).ToArray();
                var lines=cells.Max(a=>a.Length);
                if(index>0 && y+lines*line+2*pad>bottom){NewPage();Header(true);}
                for(int offset=0;offset<lines;){
                    var fit=(int)((bottom-y-2*pad)/line);
                    if(fit<1)throw new InvalidOperationException("Report header exceeds page capacity.");
                    var count=Math.Min(fit,lines-offset);
                    Grid(cells,offset,count,false,index%2==1);
                    offset+=count;
                    if(offset<lines){NewPage();Header(true);}
                }
            }
            y+=16;
        }
        g.Dispose();
        using var stream=new MemoryStream();
        doc.Save(stream,false);
        return stream.ToArray();
    }
}

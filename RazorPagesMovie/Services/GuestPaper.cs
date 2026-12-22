using System.Net;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace RazorPagesMovie.Services;

// The queue rebuilds these rows from the authorized stay. No browser HTML enters the attachment.
public sealed record GuestPaper(string Hotel, string Title, string Reference, string Contact,
    string Guest, string Dates, string Rooms, string Footer)
{
    public static readonly string[] Terms = [
        "Check-in time is at 2:00 PM and check-out time is at 11:00 AM.",
        "Guests are responsible for any damages to the property.",
        "Please present your ID upon check-in.",
        "Management reserves the right to refuse service."
    ];
    public List<string[]> Charges { get; } = [];
    public List<string[]> Payments { get; } = [];
    public List<string[]> Totals { get; } = [];
    public string Currency { get; init; } = "";
    public string Closing { get; init; } = "Thank you for staying with us.";
    public string Total { get; init; } = "";
    public string[] ChargeHeader => ["Description","Qty","Rate",$"Amount ({Currency})"];
    public string[] PaymentHeader => ["Date","Receipt","Method","Amount"];
    public string[] ChargeTotal => [$"Total · {Currency}",Total];

    public string Html(string? signature = null)
    {
        static string E(string? value) => WebUtility.HtmlEncode(value ?? "").Replace("\n","<br>");
        var html = new StringBuilder("<article style='max-width:740px;margin:auto;background:white;color:#16354b;border-top:4px solid #087b78;font:14px/1.5 Arial,sans-serif;overflow-wrap:anywhere'>");
        void Pair(string left,string right,string style) =>
            html.Append($"<table role='presentation' width='100%' style='table-layout:fixed;{style}'><tr><td style='padding:14px;vertical-align:top'>{left}</td><td style='padding:14px;vertical-align:top'>{right}</td></tr></table>");
        Pair($"<b style='font: bold 25px Georgia'>{E(Hotel)}</b><br>{E(Contact)}",
            $"<div style='text-align:right'><b style='color:#096966;text-transform:uppercase;letter-spacing:2px'>{E(Title)}</b><br><strong>{E(Reference)}</strong></div>","");
        var recipient=Total.Length>0?"BILLED TO":"GUEST";
        Pair($"<b style='color:#096966'>{recipient}</b><br>{E(Guest)}",
            $"<b style='color:#096966'>STAY DATES</b><br>{E(Dates)}<br>{E(Rooms)}","background:#f2f7f8");
        void Table(string[] labels,List<string[]> rows,IEnumerable<string[]> totals)
        {
            html.Append("<table width='100%' style='border-collapse:collapse;font-size:13px;margin:16px 0'>");
            void Row(string[] cells,string tag,bool total=false)
            {
                html.Append("<tr>");
                for(int i=0;i<cells.Length;i++){
                    var align=i==cells.Length-1 || (labels[0]=="Description" && i>0)?"right":"left";
                    var rule=total?"2px solid #15394c":"1px solid #d6e4e6";
                    var span=total && i==0?3:1;
                    html.Append($"<{tag} colspan='{span}' style='padding:8px 4px;text-align:{align};border-bottom:{rule}'>{E(cells[i])}</{tag}>");
                }
                html.Append("</tr>");
            }
            html.Append("<thead>"); Row(labels,"th"); html.Append("</thead><tbody>");
            foreach(var row in rows)Row(row,"td");
            html.Append("</tbody><tfoot>");
            foreach(var row in totals)Row(row,"th",true);
            html.Append("</tfoot></table>");
        }
        if(Total.Length>0)Table(ChargeHeader,Charges,[ChargeTotal]);
        html.Append("<h3>Payment history</h3>");
        if(Payments.Count==0)html.Append("<p>No payments recorded</p>");
        Table(PaymentHeader,Payments,Totals);
        if(Total.Length==0)html.Append("<p>This receipt confirms payments to date.</p>");
        html.Append("<b>Terms and conditions</b><div style='font-size:12px;color:#4d6575'>");
        foreach(var term in Terms)html.Append(E(term)+"<br>");
        html.Append(E(Footer)+"</div><p style='text-align:center;color:#096966'>").Append(E(Closing)).Append("</p>");
        if(!string.IsNullOrWhiteSpace(signature))html.Append("<p>"+E(signature)+"</p>");
        return html.Append("</article>").ToString();
    }

    public byte[] Pdf()
    {
        using var pdf=new PdfDocument();
        var ink=new XSolidBrush(XColor.FromArgb(22,53,75));
        var teal=new XSolidBrush(XColor.FromArgb(9,105,102));
        var wash=new XSolidBrush(XColor.FromArgb(242,247,248));
        var normal=new XFont("Arial",10);
        var bold=new XFont("Arial",10,XFontStyleEx.Bold);
        var large=new XFont("Arial",17,XFontStyleEx.Bold);
        XGraphics g=null!;
        double y=0;
        void Page(){
            g?.Dispose();
            var page=pdf.AddPage();
            page.Size=PdfSharp.PageSize.A4;
            g=XGraphics.FromPdfPage(page);
            g.DrawRectangle(teal,40,36,515,3);
            g.DrawString(Reference+"   /   "+pdf.PageCount,normal,ink,40,816);
            y=52;
        }
        IEnumerable<string> Wrap(string text,XFont font,double width){
            foreach(var line in text.Replace("\r","").Split('\n')){
                var part="";
                foreach(var rune in line.EnumerateRunes()){
                    var value=rune.ToString();
                    if(g.MeasureString(part+value,font).Width>width){
                        var split=part.LastIndexOf(' ');
                        if(split<=0)split=part.Length;
                        yield return part[..split];
                        part=part[split..].TrimStart();
                    }
                    part+=value;
                }
                yield return part;
            }
        }
        void Row(string[] cells,int[] widths,XFont font,XBrush color,int rightFrom=4,bool shaded=false){
            var columns=cells.Select((s,i)=>Wrap(s,font,widths[i]-12).ToArray()).ToArray();
            var height=font==large?22:14;
            var count=columns.Max(x=>x.Length);
            if(y+count*height+10>790 && count*height<710)Page();
            y+=5;
            for(int line=0;line<count;line++){
                if(y+height>790)Page();
                if(shaded)g.DrawRectangle(wash,40,y,515,height);
                double x=40;
                for(int i=0;i<cells.Length;i++){
                    if(line<columns[i].Length){
                        var text=columns[i][line];
                        var left=i>=rightFrom?x+widths[i]-6-g.MeasureString(text,font).Width:x+6;
                        if(text.Length>0)g.DrawString(text,font,color,left,y+height-3);
                    }
                    x+=widths[i];
                }
                y+=height;
            }
            y+=5;
        }
        void Table(string[] header,List<string[]> rows,IEnumerable<string[]> totals,int[] widths,int right){
            void Head(){
                Row(header,widths,bold,ink,right);
                g.DrawLine(XPens.SlateGray,40,y,555,y);
            }
            if(y>720)Page();
            Head();
            foreach(var row in rows){
                if(y+row.Select((s,i)=>Wrap(s,normal,widths[i]-12).Count()).Max()*14+10>790){Page();Head();}
                Row(row,widths,normal,ink,right);
                g.DrawLine(XPens.LightGray,40,y,555,y);
            }
            foreach(var total in totals){
                if(y>750)Page();
                g.DrawLine(XPens.Black,40,y,555,y);
                Row(total,[345,170],bold,ink,1);
                g.DrawLine(XPens.Black,40,y,555,y);
            }
            y+=12;
        }
        Page();
        Row([Hotel,Title.ToUpperInvariant()],[300,215],large,ink,1);
        Row([Contact,Reference],[300,215],normal,ink,1);
        Row([Total.Length>0?"BILLED TO":"GUEST","STAY DATES"],[250,265],bold,teal,4,true);
        Row([Guest,Dates+"\n"+Rooms],[250,265],normal,ink,4,true);
        y+=12;
        if(Total.Length>0)Table(ChargeHeader,Charges,[ChargeTotal],[230,45,100,140],1);
        if(y>690)Page();
        Row(["Payment history"],[515],bold,ink);
        if(Payments.Count==0)Row(["No payments recorded"],[515],normal,ink);
        Table(PaymentHeader,Payments,Totals,[125,155,102,133],3);
        if(Total.Length==0)Row(["This receipt confirms payments to date."],[515],normal,ink);
        if(y>670)Page();
        Row(["Terms and conditions"],[515],bold,ink);
        Row([string.Join("\n",Terms)+"\n"+Footer],[515],normal,ink);
        Row([Closing],[515],bold,teal);
        g.Dispose();
        using var buffer=new MemoryStream();
        pdf.Save(buffer,false);
        return buffer.ToArray();
    }
}

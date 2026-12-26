using System.Net;
using System.Text;
using Letter=RazorPagesMovie.Pages.Billing.IndexModel.Letter;

namespace RazorPagesMovie.Services;

public static class HotelEmail
{
    static string Safe(string? value)=>WebUtility.HtmlEncode(value??"").Replace("\n","<br>");
    public static string Render(Letter letter,int stay,string? signature)
    {
        if(letter.Paper is {} paper)return paper.Html(signature);
        var (category,headline,hint,color)=letter.Kind switch {
            "direct"=>("Reservations",letter.Title,"Direct booking · "+letter.Hotel,"#6542bf"),
            "confirmation"=>("Reservation","Your stay is confirmed","Your dates and reservation number are inside.","#6542bf"),
            "checkin"=>("Welcome","You’re checked in","We hope you enjoy your stay.","#087264"),
            "arrival"=>("Before you arrive","We’re ready to welcome you","A few details for a smooth check-in.","#246391"),
            "receipt"=>("Payment receipt","Payment received","Your updated payment history is ready.","#087264"),
            "refund"=>("Refund receipt","Refund recorded","Review the amount and method below.","#225b92"),
            "checkout"=>("Departure","Thank you for staying with us","Your checkout confirmation and payment history.","#6240a7"),
            "invoice"=>("Final invoice","Your invoice is ready","Your itemized PDF is attached for your records.","#087264"),
            "cancel" when letter.Title=="No-show statement"=>("Reservation update","We missed you","Please review your arrival status.","#91501b"),
            "cancel"=>("Reservation update","Cancellation confirmed","Your booking status and refund information.","#91501b"),
            "invite"=>("Team invitation","Welcome to the team","Activate your staff account within 24 hours.","#6542bf"),
            "recovery"=>("Account security","Reset your password","Use the private code below to recover access.","#91501b"),
            _=>("Connection test","Email is connected","This is a test of your hotel’s email settings.","#087264")
        };

        var content=new StringBuilder();
        if(letter.Guest!=null){
            content.Append($"""
                <p style="margin:0 0 16px;font-size:18px"><strong>Dear {Safe(letter.Guest)},</strong></p>
                <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="background:#f4f3fa;border-radius:12px;margin-bottom:20px">
                <tr><td style="padding:15px;color:#52516c;font-size:13px">Check-in<br><strong style="font-size:15px;color:#211c37">{letter.Arrival:dd MMM yyyy}</strong></td>
                <td style="padding:15px;color:#52516c;font-size:13px">Check-out<br><strong style="font-size:15px;color:#211c37">{letter.Departure:dd MMM yyyy}</strong></td></tr></table>
                """);
            if(letter.Kind=="invoice")
                content.Append($"<p style='color:{color}'><strong>{Safe(letter.Title)}</strong> &nbsp; · &nbsp; PDF attached</p>");
            foreach(var raw in letter.Content){
                var line=raw.Trim();
                if(line.Length==0)continue;
                if(line.StartsWith("Total: ") || line.StartsWith("Net paid: ") || line.StartsWith("Credit: ") || line.StartsWith("Balance due: ")){
                    var split=line.IndexOf(':');
                    content.Append($"<table role='presentation' width='100%' cellspacing='0' style='background:#f3f6fa;color:{color};font-weight:bold'><tr><td style='padding:10px'>{Safe(line[..split])}</td><td align='right' style='padding:10px'>{Safe(line[(split+1)..])}</td></tr></table>");
                }else if(line.Contains(" · ") && (line.Contains(" × ") || line.Split(" · ").Length>=4)){
                    var index=line.LastIndexOf(line.Contains(" × ")?" = ":" · ",StringComparison.Ordinal);
                    if(index>0){
                        content.Append($"<table role='presentation' width='100%' cellspacing='0' style='border-bottom:1px solid #e6e4ee;font-size:14px'><tr><td style='padding:10px 0'>{Safe(line[..index])}</td><td align='right' style='padding:10px 0 10px 8px'><strong>{Safe(line[(index+3)..])}</strong></td></tr></table>");
                    }else content.Append($"<p>{Safe(line)}</p>");
                }else content.Append($"<p style='margin:14px 0'>{Safe(line)}</p>");
            }
        }else if(letter.Kind is "invite" or "recovery" && letter.Body.LastIndexOf(": ",StringComparison.Ordinal) is var pos && pos>=0){
            content.Append($"<p>{Safe(letter.Body[..pos])}</p><div style='font:15px/1.6 monospace;word-break:break-all;background:#f4f3fa;padding:18px;border-radius:12px'>{Safe(letter.Body[(pos+2)..])}</div><p>Keep this code private. If you weren’t expecting this email, contact your hotel administrator.</p>");
        }else content.Append($"<p>{Safe(letter.Body)}</p>");

        return $"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head>
            <body style="margin:0;background:#f4f3f8;font-family:Arial,sans-serif;color:#25223b">
            <div style="display:none;max-height:0;overflow:hidden">{Safe(hint)}</div>
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0"><tr><td align="center" style="padding:24px 10px">
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:600px;background:#ffffff;border-radius:18px;overflow:hidden;text-align:left">
            <tr><td style="background:#24183e;color:#ffffff;padding:22px 26px;font-size:19px;font-weight:bold;border-bottom:4px solid {color}">{Safe(letter.Hotel)}</td></tr>
            <tr><td style="padding:28px 26px;line-height:1.6;overflow-wrap:anywhere">
            <div style="font-size:12px;letter-spacing:1.4px;text-transform:uppercase;color:{color};font-weight:bold">{category}{(stay>0?$" &nbsp; · &nbsp; #{stay}":"")}</div>
            <h1 style="font-size:27px;line-height:1.2;margin:10px 0 24px;color:#24183e">{Safe(headline)}</h1>
            {content}
            </td></tr><tr><td style="border-top:1px solid #ebe9f3;padding:20px 26px;color:#57526d;font-size:14px;line-height:1.6">{Safe(string.IsNullOrWhiteSpace(signature)?letter.Hotel:signature)}</td></tr>
            </table></td></tr></table></body></html>
            """;
    }
}

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Net.Mail;
using System.Net;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using BillingPage=RazorPagesMovie.Pages.Billing.IndexModel;

namespace RazorPagesMovie.Services;

public sealed class MailWorker(IServiceScopeFactory scopes,MailQueue queue,IConfiguration config,ILogger<MailWorker> log):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop){
        while(!stop.IsCancellationRequested){
            try{
                await using var all=scopes.CreateAsyncScope();
                var root=all.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                var hotels=await root.Set<Hotel>().AsNoTracking().Select(h=>new{h.Id,h.TenantId}).ToListAsync(stop);
                foreach(var h in hotels){
                    try{await RunHotel(h.TenantId,h.Id,stop);}
                    catch(Exception e) when(!stop.IsCancellationRequested){log.LogError("Hotel mail unavailable ({Type})",e.GetType().Name);}
                }
            }catch(Exception e) when(!stop.IsCancellationRequested){log.LogError("Mail discovery failed ({Type})",e.GetType().Name);}
            await Task.Delay(TimeSpan.FromSeconds(30),stop);
        }
    }

    internal async Task RunHotel(Guid tenant,Guid hotel,CancellationToken stop){
        await using var scope=scopes.CreateAsyncScope();
        var services=scope.ServiceProvider;
        var db=services.GetRequiredService<RazorPagesMovieContext>();
        await db.BindJobAsync(tenant,hotel,stop);
        db.Actor="mail-worker";
        db.Access=StaffAccess.Cashier;
        db.Staff=new StaffStore(db);
        await db.Staff.Load();
        var cfg=db.Staff.State.Mail;
        if(!cfg.Enabled)return;
        if(cfg.Automatic.Contains("arrival")){
            var tomorrow=ReservationBookingGuard.HotelToday(db).Date.AddDays(1);
            var arrivals=await db.Reservations.AsNoTracking().Where(x=>x.validity==1 && x.status==0 &&
                x.CheckInDate>=tomorrow && x.CheckInDate<tomorrow.AddDays(1) && x.Email!=null).Select(x=>x.Id).ToListAsync(stop);
            foreach(var id in arrivals)queue.TryAdd(db,new("arrival",id,"Scheduler",Auto:true),tomorrow.ToString("yyyyMMdd"));
        }
        foreach(var path in queue.Files(db)){
            stop.ThrowIfCancellationRequested();
            try{
                using var claim=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
                var job=queue.Read(db,path);
                if(job.State=="Sending" && job.Updated<DateTime.UtcNow.AddMinutes(-5))
                    queue.Write(db,path,job with{State="Unconfirmed",Updated=DateTime.UtcNow,Code=null});
                if(job.State!="Queued")continue;
                await db.Staff.Load();
                cfg=db.Staff.State.Mail;
                if(!cfg.Enabled)return;
                var sending=false;
                try{
                    if(job.Auto && !cfg.Automatic.Contains(job.Kind) || job.Created<DateTime.UtcNow.AddDays(-1)){
                        queue.Write(db,path,job with{State="Skipped",Updated=DateTime.UtcNow,Code=null});continue;
                    }
                    var letter=await Prepare(db,services,job);
                    if(letter==null || !HotelMail.Address(letter.Address) || job.Stamp!=null && letter.Stamp!=job.Stamp){
                        queue.Write(db,path,job with{State="Check booking or address",Updated=DateTime.UtcNow,Code=null});continue;
                    }
                    job=job with{Stamp=letter.Stamp,Attempts=job.Attempts+1};
                    if(!HotelMail.Allowed(config,cfg.Host) || cfg.Port is not (587 or 2525))throw new InvalidOperationException();
                    using var client=new SmtpClient(cfg.Host,cfg.Port){EnableSsl=true,Credentials=new NetworkCredential(cfg.Sender,queue.Secret(db,cfg).Unprotect(cfg.Password))};
                    using var message=Build(cfg,letter,job.Stay);
                    queue.Write(db,path,job with{State="Sending",Updated=DateTime.UtcNow,Code=null});
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
                    timeout.CancelAfter(TimeSpan.FromSeconds(20));
                    sending=true;
                    await client.SendMailAsync(message,timeout.Token);
                    queue.Write(db,path,job with{State="Accepted by SMTP",Updated=DateTime.UtcNow,Code=null});
                }catch(Exception e){
                    log.LogWarning("Mail job {Id} failed ({Type})",job.Id,e.GetType().Name);
                    queue.Write(db,path,job with{State=sending?"Unconfirmed":"Failed",Updated=DateTime.UtcNow,Code=null});
                }
            }catch(Exception e){log.LogWarning("Delivery record busy or unavailable ({Type})",e.GetType().Name);}
        }
    }

    static async Task<BillingPage.Letter?> Prepare(RazorPagesMovieContext db,IServiceProvider services,MailJob job){
        var hotel=await services.GetRequiredService<IHotelInfoService>().GetHotelNameAsync();
        if(job.Kind=="test")return new("test","Email configuration test",hotel,"Your KEEPER mail connection works.",db.Staff!.State.Mail.Sender);
        if(job.Kind=="invite"){
            if(job.Code==null || !Guid.TryParse(job.Code.Split('.')[2],out var id) ||
                !db.Staff!.State.Invites.TryGetValue(id,out var invitation) || invitation.Until<=DateTime.UtcNow)return null;
            return new("invite","KEEPER staff invitation",hotel,"Open /Join on your hotel's KEEPER site within 24 hours. Activation code: "+job.Code,invitation.Email);
        }
        var stay=await db.Reservations.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==job.Stay);
        if(stay==null || !HotelMail.Address(stay.Email?.Trim()))return null;
        if(job.Kind=="arrival" && stay.CheckInDate.Date!=ReservationBookingGuard.HotelToday(db).Date.AddDays(1) && job.Auto)return null;
        var desk=new FinancialDesk(db);
        await desk.LoadPayments(stay.Id);
        var page=ActivatorUtilities.CreateInstance<BillingPage>(services);
        return await page.Compose(job.Kind,stay,new PaymentStatement(desk,stay,stay.TotalFinalAmount));
    }

    public static MailMessage Build(HotelMail cfg,BillingPage.Letter letter,int stay){
        var mail=new MailMessage(new MailAddress(cfg.Sender,letter.Hotel),new MailAddress(letter.Address)){
            Subject=letter.Title+(stay>0 && letter.Kind!="invoice"?" · Reservation #"+stay:""),SubjectEncoding=Encoding.UTF8};
        var body=letter.Body+(string.IsNullOrWhiteSpace(cfg.Signature)?"":"\n\n"+cfg.Signature);
        var html="<div style='font:16px/1.6 Arial;color:#262040;max-width:640px;margin:auto;border-top:5px solid #6938ad;padding:24px'><h2>"+
            WebUtility.HtmlEncode(letter.Title)+"</h2>"+WebUtility.HtmlEncode(body).Replace("\n","<br>")+"</div>";
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(body,Encoding.UTF8,"text/plain"));
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html,Encoding.UTF8,"text/html"));
        if(letter.Kind=="invoice")mail.Attachments.Add(new Attachment(new MemoryStream(InvoicePdf(body)), $"Invoice-{stay}.pdf","application/pdf"));
        return mail;
    }

    static readonly Lazy<bool> Fonts=new(()=>{PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows=true;return true;});
    static byte[] InvoicePdf(string body){
        _=Fonts.Value;
        using var pdf=new PdfDocument();
        var font=new XFont("Arial",11);
        var heading=new XFont("Arial",17,XFontStyleEx.Bold);
        XGraphics? g=null;
        double y=0;
        void Next(){
            g?.Dispose();
            var page=pdf.AddPage();
            page.Size=PdfSharp.PageSize.A4;
            g=XGraphics.FromPdfPage(page);
            g.DrawString("INVOICE",heading,XBrushes.Indigo,42,52);
            g.DrawString(pdf.PageCount.ToString(),font,XBrushes.Gray,528,52);
            y=84;
        }
        Next();
        foreach(var line in body.Split('\n')){
            var part="";
            foreach(var element in line.EnumerateRunes()){
                if(g!.MeasureString(part+element.ToString(),font).Width>506){
                    g.DrawString(part,font,XBrushes.Black,42,y);y+=17;if(y>790)Next();part="";
                }
                part+=element.ToString();
            }
            if(part.Length>0)g!.DrawString(part,font,XBrushes.Black,42,y);
            y+=17;if(y>790)Next();
        }
        g!.Dispose();
        using var buffer=new MemoryStream();
        pdf.Save(buffer,false);
        return buffer.ToArray();
    }
}

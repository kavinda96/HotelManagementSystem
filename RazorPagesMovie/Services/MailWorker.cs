using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Net.Mail;
using System.Net;
using System.Text;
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
                StaffProduction.Beat(nameof(MailWorker));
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
        if(!cfg.Enabled && !queue.CustomerOnly)return;
        if(queue.Live && cfg.Enabled && db.Staff.State.DailyReportTo is {} target && HotelMail.Address(target)){
            var clock=ReservationBookingGuard.HotelLocalTime(DateTime.UtcNow,db.HotelTimeZoneId);
            if(clock.Hour>=db.Staff.State.DailyReportHour)
                queue.TryAdd(db,new("manager",0,"Scheduler",Code:target),clock.ToString("yyyyMMdd"));
        }
        if(!queue.CustomerOnly && cfg.Automatic.Contains("arrival")){
            var tomorrow=ReservationBookingGuard.HotelToday(db).Date.AddDays(1);
            var arrivals=await db.Reservations.AsNoTracking().Where(x=>x.validity==1 && x.status==0 &&
                x.CheckInDate>=tomorrow && x.CheckInDate<tomorrow.AddDays(1) && x.Email!=null).Select(x=>x.Id).ToListAsync(stop);
            foreach(var id in arrivals)queue.TryAdd(db,new("arrival",id,"Scheduler",Auto:true),tomorrow.ToString("yyyyMMdd"));
        }
        foreach(var row in queue.Pending(db)){
            stop.ThrowIfCancellationRequested();
            try{
                var path=row;
                var job=queue.Read(db,path);
                if(queue.CustomerOnly){
                    if(job.Kind!="customer" && !(job.Auto && MailQueue.StayNotice(job.Kind)))continue;
                }else if(job.Kind=="customer")continue;
                if(job.State=="Sending" && job.Updated<DateTime.UtcNow.AddMinutes(-5))
                    queue.Write(db,path,job with{State="Unconfirmed",Updated=DateTime.UtcNow,Code=null});
                if(job.State!="Queued")continue;
                await db.Staff.Load();
                cfg=db.Staff.State.Mail;
                if(queue.CustomerOnly && (job.Kind=="customer" ? !queue.CustomerEnabled(cfg) : !cfg.Enabled)){
                    queue.Write(db,path,job with{State="Skipped",Updated=DateTime.UtcNow});continue;
                }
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
                    path=queue.Write(db,path,job with{State="Sending",Updated=DateTime.UtcNow,Code=null});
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
        if(job.Kind=="manager"){
            if(job.Code==null||db.Staff!.State.DailyReportTo!=job.Code)return null;
            var today=ReservationBookingGuard.HotelToday(db).Date;
            if(ReservationBookingGuard.HotelLocalTime(job.Created,db.HotelTimeZoneId).Date!=today)return null;
            var report=new ManagementReports(db);
            await report.Build("daily",today,today,new(),CancellationToken.None);
            if(report.Warning!=null)return null;
            var body=new StringBuilder("Daily Manager Report · "+today.ToString("dd MMM yyyy")+"\nYesterday’s sales and receipts · today’s desk\n");
            foreach(var card in report.Cards)body.AppendLine(card.Label+"  "+card.Value);
            foreach(var key in new[]{"totals","methods","occupancy","requests"}){
                var table=report.Tables[key];
                body.AppendLine().AppendLine(table.Title).AppendLine(string.Join(" · ",table.Headers));
                foreach(var row in table.Rows)body.AppendLine(string.Join(" · ",row.Select(ReportTable.Display)));
            }
            foreach(var state in report.Tables["care"].Rows.GroupBy(x=>x[2]))body.AppendLine("Housekeeping · "+state.Key+"  "+state.Count());
            return new("direct","Daily Manager Report · "+today.ToString("dd MMM yyyy"),hotel,body.ToString(),job.Code);
        }
        if((job.Kind is "direct" or "customer") && job.Direct is {} direct)
            return new("direct",direct.Title,hotel,direct.Text,direct.To);
        if(job.Kind=="test")return new("test","Email configuration test",hotel,"Your hotel can send email from KEEPER. Check the sender name and signature below before turning on automatic guest messages.",db.Staff!.State.Mail.Sender);
        if(job.Kind=="invite"){
            if(job.Code==null || !Guid.TryParse(job.Code.Split('.')[2],out var id) ||
                !db.Staff!.State.Invites.TryGetValue(id,out var invitation) || invitation.Until<=DateTime.UtcNow)return null;
            return new("invite","KEEPER staff invitation",hotel,"Open /Join on your hotel's KEEPER site within 24 hours. Activation code: "+job.Code,invitation.Email);
        }
        var stay=await db.Reservations.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==job.Stay);
        if(stay==null || stay.validity==TestStayVoid.Voided || !HotelMail.Address(stay.Email?.Trim()))return null;
        if(MailQueue.StayNotice(job.Kind) && await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM dbo.BookingRequests
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND JSON_VALUE(Document,'$.Simulation')='true'
            AND TRY_CONVERT(int,JSON_VALUE(Document,'$.StayId'))={job.Stay}
            """).AnyAsync())return null;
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
        var html=HotelEmail.Render(letter,stay,cfg.Signature);
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(body,Encoding.UTF8,"text/plain"));
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html,Encoding.UTF8,"text/html"));
        if(letter.Paper is {} paper){
            _=Fonts.Value;
            var filename=letter.Kind=="invoice"?"Invoice":letter.Kind=="checkout"?"Checkout-confirmation":letter.Kind=="refund"?"Refund":"Receipt";
            mail.Attachments.Add(new Attachment(new MemoryStream(paper.Pdf()), $"{filename}-{stay}.pdf","application/pdf"));
        }
        return mail;
    }

    internal static readonly Lazy<bool> Fonts=new(()=>{PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows=true;return true;});
}

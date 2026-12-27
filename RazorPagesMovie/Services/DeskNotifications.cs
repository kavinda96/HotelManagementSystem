using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;

namespace RazorPagesMovie.Services;

public static class DeskNotifications
{
    record Item(string Id,string Kind,string Title,string Description,string Url,int Count=1);
    public static async Task<string> Load(RazorPagesMovieContext db,IUrlHelper url,IServiceProvider services)
    {
        if(!db.RequiresPropertyScope || db.ActiveHotelId==null || string.IsNullOrEmpty(db.Actor))return "";
        try{
            var review=db.CanVisit("/Reserve/Delete");
            var approve=review && (db.Rights is {} rights ? rights.Has("approve") && rights.Has("cancel"):db.CanManageProperty);
            var messages=db.CanVisit("/Reserve/Index") && db.CanVisit("/Billing/Index") &&
                (db.Rights?.Has("guest.view")??db.CanManageProperty);
            var owner=db.Rights?.Owner==true && db.CanVisit("/PropertySettings");
            if(db.Rights?.Page("/Stock")!=true && db.Rights?.Page("/Expenses")!=true && !review && !messages && !owner && !db.CanVisit("/BookingRequests"))return "";
            var today=ReservationBookingGuard.HotelToday(db).Date;
            var tomorrow=today.AddDays(1);
            var active=db.Reservations.AsNoTracking().Where(r=>r.validity==1);
            var items=new List<Item>();
            string QueueKey(string kind,IEnumerable<int> ids) =>
                $"{kind}-{today:yyyyMMdd}-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",",ids.Order()))));
            if(db.Rights?.Page("/Stock")==true){
                var stock=await new StockStore(db).Alerts(today,services.GetService<Microsoft.Extensions.Caching.Memory.IMemoryCache>());
                if(stock.Low>0)items.Add(new($"stock-{today:yyyyMMdd}-{stock.Version}","pending","Low stock","Review minimum levels",url.Page("/Stock",new{tab="Items",low=true})!,stock.Low));
                if(stock.Due>0)items.Add(new($"expiry-{today:yyyyMMdd}-{stock.Version}","late","Stock expiry","Expired or due within 30 days",url.Page("/Stock",new{tab="Lots",due=true})!,stock.Due));
            }
            if(db.Rights?.Page("/Expenses")==true){
                var alerts=await new ExpenseStore(db).Attention(today,services.GetService<Microsoft.Extensions.Caching.Memory.IMemoryCache>());
                if(alerts.Pending>0)items.Add(new($"costs-{alerts.Version}","pending","Expense approvals","Review submitted bills",url.Page("/Expenses",new{tab="Approvals"})!,alerts.Pending));
                if(alerts.Late>0)items.Add(new($"bills-{today:yyyyMMdd}-{alerts.Version}","late","Overdue bills","Check outstanding supplier payments",url.Page("/Expenses",new{status="Overdue"})!,alerts.Late));
            }
            if(db.CanVisit("/BookingRequests")){
                var requests=await db.Database.SqlQuery<string>($"""
                    SELECT CONCAT(Ref,':',Revision,':',CASE WHEN Deadline<=DATEADD(hour,2,SYSUTCDATETIME()) THEN 1 ELSE 0 END) AS [Value]
                    FROM dbo.BookingRequests WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
                    AND Status IN ('PendingApproval','AwaitingAdvancePayment') AND Deadline>SYSUTCDATETIME() ORDER BY Ref
                    """).ToListAsync();
                if(requests.Count>0){
                    var stamp=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|",requests))));
                    items.Add(new("requests-"+stamp,"pending","Booking requests","Review requests and payment deadlines",url.Page("/BookingRequests",new{status="Attention"})!,requests.Count));
                }
            }
            if(approve && db.Staff is {} staff){
                var pending=staff.State.Releases.Where(x=>x.Value.Actor!=db.Actor).Select(x=>x.Key).ToArray();
                if(pending.Length>0){
                    var approvals=await active.Where(s=>s.status==0 && pending.Contains(s.Id)).Select(s=>s.Id).ToListAsync();
                    var count=approvals.Count;
                    if(count>0)items.Add(new(QueueKey("pending",approvals),"pending","Pending approvals","Review cancellation and no-show requests",url.Page("/Reserve/Delete",new{view="pending"})!,count));
                }
            }
            if(review){
                var late=await active.Where(s=>s.status==0 && s.CheckInDate<today).Select(s=>s.Id).ToListAsync();
                var count=late.Count;
                if(count>0)items.Add(new(QueueKey("late",late),"late","Overdue arrivals","Check arrivals and review missed stays",url.Page("/Reserve/Delete",new{view="late"})!,count));
            }
            string? history=owner?url.Page("/PropertySettings",new{tab="history"}):null;
            var unavailable=false;
            List<MailJob> jobs=[];
            if(messages || owner){
                try{jobs=services.GetRequiredService<MailQueue>().NotificationJobs(db,today);}
                catch(Exception ex){
                    unavailable=true;
                    services.GetRequiredService<ILogger<MailQueue>>().LogWarning("Notification history unavailable ({Type})",ex.GetType().Name);
                }
            }
            if(history!=null){
                var failed=jobs.Take(100).Where(j=>j.State is "Failed" or "Unconfirmed" or "Check booking or address")
                    .Count(j=>!jobs.Any(next=>next.Created>j.Created && next.Stay==j.Stay && next.Kind==j.Kind &&
                        next.Stamp==j.Stamp && next.State is "Accepted by SMTP" or "Queued" or "Sending"));
                if(failed>0)items.Add(new($"failed-{today:yyyyMMdd}-{failed}-{jobs.Max(x=>x.Updated).Ticks}","failed","Email needs attention","Check delivery history before retrying",history,failed));
            }
            if(messages && !unavailable){
                var after=tomorrow.AddDays(1);
                var due=await active.Where(r=>(r.status==ReservationLifecycle.Booked && r.CheckInDate>=tomorrow && r.CheckInDate<after) ||
                    ((r.status==ReservationLifecycle.CheckedOut || r.status==ReservationLifecycle.Finalized) &&
                       r.RealCheckOutDate>=today && r.RealCheckOutDate<tomorrow))
                    .OrderBy(r=>r.Id).Select(r=>new{r.Id,r.CustomerName,r.status}).ToListAsync();
                var handled=jobs.Where(j=>j.State is "Accepted by SMTP" or "Sending" or "Queued")
                    .Where(j=>ReservationBookingGuard.HotelLocalTime(DateTime.SpecifyKind(j.Updated,DateTimeKind.Utc),db.HotelTimeZoneId).Date==today)
                    .Select(j=>(j.Stay,j.Kind)).ToHashSet();
                foreach(var row in due){
                    var arrival=row.status==ReservationLifecycle.Booked;
                    var kind=arrival?"arrival":"checkout";
                    if(handled.Contains((row.Id,kind)))continue;
                    items.Add(new($"{today:yyyyMMdd}-{kind}-{row.Id}",kind,arrival?"Arrival reminder":"Checkout confirmation",
                        $"#{row.Id} · {row.CustomerName}",url.Page("/Billing/Index",new{id=row.Id,document=kind})!));
                }
            }
            var scope=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{db.ActiveTenantId}/{db.ActiveHotelId}/{db.Actor}")));
            return JsonSerializer.Serialize(new{scope,items,history,unavailable},JsonSerializerOptions.Web);
        }catch(Exception ex){
            services.GetRequiredService<ILogger<MailQueue>>().LogWarning("Notification centre unavailable ({Type})",ex.GetType().Name);
            return "{\"unavailable\":true,\"items\":[]}";
        }
    }
}

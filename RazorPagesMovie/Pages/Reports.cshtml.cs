using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

public sealed class ReportsModel(RazorPagesMovieContext db):ReportPeriod
{
    public ManagementReports? Analytics {get;private set;}
    public ReportTable? Current {get;private set;}
    public string Selected="";
    public int Number,Size;
    public bool Owner=>db.Rights?.Owner==true;
    public bool Access(string key)=>db.Rights is {} rights && rights.Has("reports") && rights.Profile.Rooms==null &&
        key switch {
            "profit"=>rights.Page("/Expenses")&&rights.Has("guest.view"),
            "delivery"=>rights.Owner,
            "guests"=>rights.Has("guest.view")&&rights.Has("finance.read"),
            "operations"=>rights.Has("housekeeping")&&rights.Has("approve"),
            "daily"=>rights.Has("housekeeping")&&rights.Has("finance.read")&&rights.Has("guest.view")&&rights.Has("direct.review"),
            "sources"=>rights.Has("partners")&&rights.Has("finance.read")&&rights.Has("direct.review")&&rights.Has("guest.view"),
            "stays"=>rights.Has("guest.view")&&rights.Has("direct.review")&&rights.Has("finance.read"),
            "overview"=>rights.Has("finance.read")&&rights.Has("guest.view"),
            "revenue" or "forecast"=>rights.Has("finance.read"),
            _=>false
        };
    public string? Address=>db.Staff?.State.DailyReportTo;
    public int Hour=>db.Staff?.State.DailyReportHour??7;
    [TempData]public string? Note {get;set;}
    public async Task<IActionResult> OnPostScheduleAsync(Guid property,long revision,string? recipient,int hour,bool enabled){
        if(!Owner||!db.RequiresPropertyScope||db.ActiveHotelId!=property||db.Staff is not {} owner)return Forbid();
        if(!ModelState.IsValid||hour is <0 or >23||enabled&&(string.IsNullOrWhiteSpace(recipient)||recipient.Length>160||!HotelMail.Address(recipient)))return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync();
        await owner.Load(true);
        if(!await owner.Owner(db.Actor)||!await owner.Member(db.Actor))return Forbid();
        if(revision!=owner.Version)return StatusCode(409);
        owner.State.DailyReportHour=hour;
        owner.State.DailyReportTo=enabled?recipient:null;
        await owner.Save("Daily manager report",property.ToString(),enabled?"Delivery enabled":"Delivery disabled",false);
        await tx.CommitAsync();
        Note="Report schedule saved.";
        return RedirectToPage(new{analytics="true",view="delivery"});
    }

    public string Q(string key)=>Request.Query[key].ToString().Trim();
    string? Filter(string key)=>Q(key)==""?null:Q(key);
    public string Link(params (string Key,string? Value)[] changes){
        var values=Request.Query.Where(x=>x.Key!="download").ToDictionary(x=>x.Key,x=>(string?)x.Value.ToString(),StringComparer.OrdinalIgnoreCase);
        values["analytics"]="true";values["number"]="1";
        foreach(var pair in changes)values[pair.Key]=pair.Value;
        return Url.Page("/Reports")+QueryString.Create(values).ToString();
    }
    async Task<IActionResult> Explore(DateTime? from,DateTime? to,CancellationToken token){
        var view=Filter("view")??"overview";
        if(db.Rights==null)return Forbid();
        if(!Access(view)&&Filter("view")==null&&Filter("download")==null)
            view=ManagementReports.Sections.Keys.FirstOrDefault(Access)??view;
        if(!Access(view))return Forbid();
        if(!SetDates(db,Q("range")=="custom"?from:null,Q("range")=="custom"?to:null))return BadRequest();
        var start=Today.AddDays(1-Today.Day);
        var end=Today;
        switch(Q("range")){
            case "today":start=Today;break;
            case "yesterday":start=end=Today.AddDays(-1);break;
            case "week":start=Today.AddDays(-((int)Today.DayOfWeek+6)%7);break;
            case "lastweek":end=Today.AddDays(-((int)Today.DayOfWeek+6)%7-1);start=end.AddDays(-6);break;
            case "lastmonth":end=start.AddDays(-1);start=start.AddMonths(-1);break;
            case "year":start=new(Today.Year,1,1);break;
            case "lastyear":start=new(Today.Year-1,1,1);end=start.AddYears(1).AddDays(-1);break;
            case "7":case "30":case "60":case "90":start=Today;end=Today.AddDays(int.Parse(Q("range"))-1);break;
            case "custom":start=From;end=To;break;
            case "" when view=="forecast":start=Today;end=Today.AddDays(29);break;
        }
        if(!SetDates(db,start,end))return BadRequest();
        var report=Analytics=new ManagementReports(db);
        var filter=view is "daily" or "delivery" or "profit"?new ReportFilter():new ReportFilter(Filter("currency"),Filter("source"),Filter("room"),Filter("type"),Filter("partner"),
            view=="revenue"?Filter("method"):null,view=="revenue"?Filter("staff"):null,Filter("status"));
        await report.Build(view,start,end,filter,token);
        if(report.Warning!=null)return Page();
        if(view=="operations"&&Owner){
            var tab=report.Tables["deliveryHistory"]=new("Email delivery · latest 100","Updated","Type","State","Attempts");
            var queue=HttpContext.RequestServices.GetRequiredService<MailQueue>();
            foreach(var job in queue.History(db)){
                var day=ReservationBookingGuard.HotelLocalTime(job.Updated,db.HotelTimeZoneId);
                if(ManagementReports.Inside(day,report.Start,report.End))tab.Add(day.ToString("yyyy-MM-dd HH:mm"),job.Kind,job.State,job.Attempts);
            }
        }
        if(report.Tables.Count==0)return Page();
        Selected=report.Tables.ContainsKey(Q("table"))?Q("table"):report.Tables.First().Key;
        var table=Current=report.Tables[Selected];
        if(!(view=="daily"&&Q("download")=="pdf")&&Filter("search") is {} term)table.Rows.RemoveAll(x=>!x.Any(v=>ReportTable.Display(v).Contains(term,StringComparison.OrdinalIgnoreCase)));
        if(int.TryParse(Q("sort"),out int column)&&column>=0&&column<table.Headers.Length){
            table.Rows.Sort((x,y)=>System.Collections.Comparer.DefaultInvariant.Compare(x[column],y[column]));
            if(Q("dir")=="desc")table.Rows.Reverse();
        }
        Size=Q("size") switch{"25"=>25,"50"=>50,"100"=>100,_=>10};
        Number=int.TryParse(Q("number"),out int n)?Math.Clamp(n,1,Math.Max(1,(table.Rows.Count+Size-1)/Size)):1;
        var name=$"KEEPER-{Selected}-{report.Start:yyyyMMdd}";
        if(Q("download")=="csv")return File(ReportFiles.Csv(table),"text/csv",name+".csv");
        if(Q("download")=="xlsx")return File(ReportFiles.Workbook(table),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",name+".xlsx");
        if(Q("download")=="pdf"){
            IEnumerable<ReportTable> tables=view=="daily"?report.Tables.Values:new[]{table};
            if(tables.Sum(t=>t.Rows.Count)>2000)return BadRequest("Choose a smaller period or download Excel.");
            return File(ReportFiles.Pdf(report,tables),"application/pdf",name+".pdf");
        }
        return Page();
    }
    public int Arrivals, Departures, Guests, Occupied, Capacity;
    public List<(DateTime Date,int Rooms)> Outlook {get;}=[];
    public record Sales(string Currency,int Count,decimal Room,decimal Food,decimal Drinks,decimal Extras,decimal Total);
    public List<Sales> Totals {get;}=[];
    public async Task<IActionResult> OnGetAsync(DateTime? from,DateTime? to,CancellationToken token)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty || db.ActiveHotelId==null || db.ActiveTenantId==null) return Forbid();
        if(Q("analytics").Equals("true",StringComparison.OrdinalIgnoreCase)||Q("download")!="")return await Explore(from,to,token);
        if(!SetDates(db,from,to)) return BadRequest("Choose up to 366 consecutive days.");
        var tomorrow=Today.AddDays(1);
        var live=db.Reservations.Where(s=>s.validity==1);
        Arrivals=await live.CountAsync(s=>s.status==ReservationLifecycle.Booked && s.CheckInDate>=Today && s.CheckInDate<tomorrow,token);
        Departures=await live.CountAsync(s=>s.status==ReservationLifecycle.CheckedIn && s.ExpectedCheckOutDate>=Today && s.ExpectedCheckOutDate<tomorrow,token);
        Guests=await live.Where(s=>s.status==ReservationLifecycle.CheckedIn).SumAsync(s=>s.GuestCount,token);
        var rooms=await AccommodationCatalogue.Sellable(db,Today,tomorrow)
            .Where(r=>!db.AccommodationUnits.Any(u=>u.RoomId==r.Id && u.Retired))
            .Select(r=>r.Id).ToListAsync(token);
        Capacity=rooms.Count;
        var end=Today.AddDays(7);
        var stays=await (from a in db.RoomReservationcs
            join s in live on a.ResevationId equals s.Id
            where a.Status==1 && (s.status==ReservationLifecycle.Booked || s.status==ReservationLifecycle.CheckedIn)
                && a.CheckInDate<end && a.CheckOutDate>Today
            select new {a.RoomId,a.CheckInDate,a.CheckOutDate,s.status}).ToListAsync(token);
        Occupied=stays.Where(a=>a.status==ReservationLifecycle.CheckedIn && a.CheckInDate<tomorrow)
            .Select(a=>a.RoomId).Intersect(rooms).Count();
        for(int i=0;i<7;i++)
        {
            var day=Today.AddDays(i);
            Outlook.Add((day,stays.Where(a=>a.CheckInDate<day.AddDays(1) && a.CheckOutDate>day)
                .Select(a=>a.RoomId).Distinct().Count()));
        }

        // HMS owns the final bill. Never add a second journal or POS total to it.
        var until=To.AddDays(1);
        var invoices=live.Where(s=>s.status==ReservationLifecycle.Finalized &&
            s.RealCheckOutDate>=From && s.RealCheckOutDate<until);
        var totals=await invoices.GroupBy(s=>s.SelectedCurrency)
            .Select(g=>new {Currency=g.Key,Count=g.Count(),Total=g.Sum(s=>s.TotalFinalAmount)}).ToListAsync(token);
        var charges=await (from b in db.BillingTransactions
            join s in invoices on b.InvoiceNo equals (long?)s.Id
            where b.tranStatus==1
            group b by new {s.SelectedCurrency,Type=b.Category=="1"?"Food":b.Category=="2"?"Drinks":
                b.Category=="3" && (b.BillingItem==null || b.BillingItem=="")?"Room":"Extras"} into g
            select new {g.Key.SelectedCurrency,g.Key.Type,Value=g.Sum(b=>b.ItemPrice*b.ItemQty)??0}).ToListAsync(token);
        foreach(var item in totals.OrderBy(t=>t.Currency))
        {
            decimal Sum(string type)=>charges.Where(c=>c.SelectedCurrency==item.Currency && c.Type==type).Sum(c=>c.Value);
            Totals.Add(new(item.Currency??"Unspecified",item.Count,Sum("Room"),Sum("Food"),Sum("Drinks"),Sum("Extras"),item.Total));
        }
        return Page();
    }
}

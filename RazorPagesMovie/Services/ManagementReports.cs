using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

internal sealed record PurchaseDate(Guid RequestId,DateTime BusinessDate);

// All views, exports and scheduled summaries consume this same property-bound projection.
public sealed partial class FinancialDesk
{
    internal PaymentStatement Statement(Reservations stay, decimal charges, IEnumerable<JournalRow> rows, IEnumerable<StayReceipt> receipts)
        =>new(new FinancialDesk(db){Rows=rows.ToList(),Receipts=receipts.ToList()},stay,charges);
}

public sealed class ReportTable(string title,params string[] headers)
{
    public string Title {get;}=title;
    public string[] Headers {get;}=headers;
    public List<object?[]> Rows {get;}=[];
    public void Add(params object?[] row)=>Rows.Add(row);
    public static string Display(object? value)=>value switch{
        decimal x=>x.ToString("N2",CultureInfo.InvariantCulture),
        DateTime d=>d.ToString("yyyy-MM-dd"),null=>"—",_=>value.ToString()??""};
}

public sealed record ReportFilter(string? Currency=null,string? Source=null,string? Room=null,string? Type=null,
    string? Partner=null,string? Method=null,string? Staff=null,string? Status=null);

public sealed partial class ManagementReports(RazorPagesMovieContext db)
{
    // Physical nights only. Contract dates, charges and financial periods remain unchanged.
    internal static DateTime OccupancyEnd(Reservations stay, DateTime assignedEnd)
    {
        var actual = stay.RealCheckOutDate.Date;
        return stay.status is ReservationLifecycle.CheckedOut or ReservationLifecycle.Finalized
            && actual != default && actual >= stay.CheckInDate.Date && actual < assignedEnd.Date
            ? actual : assignedEnd.Date;
    }

    public static readonly Dictionary<string,string> Sections=new(){
        ["overview"]="Business overview",["daily"]="Daily Manager Report",["stays"]="Reservations",
        ["revenue"]="Revenue & payments",["sources"]="Sources & partners",["guests"]="Guests",
        ["profit"]="Profitability",["operations"]="Operations & staff",["forecast"]="Forecast",["delivery"]="Exports & schedules"};
    public readonly Dictionary<string,ReportTable> Tables=new();
    public readonly Dictionary<string,string[]> Options=new();
    public readonly List<(string Label,string Value,string Report,string Help)> Cards=[];
    public int StayedNights { get; private set; }
    public int SellableNights { get; private set; }
    public readonly List<(string Label,decimal Value,string Report)> Bars=[];
    public readonly List<(string Chart,string Currency,string Label,decimal Total,string Report)> Trends=[];
    public IReadOnlyDictionary<string,string> TypeLabels {get;private set;} = new Dictionary<string,string>();
    public static string RoomTypeLabel(IReadOnlyDictionary<string,string> labels,string code)
    {
        var name=RoomTypeNames.Display(labels,code);
        if(string.IsNullOrWhiteSpace(name))return "Unclassified";
        if(name==code && (Guid.TryParse(code,out _) || long.TryParse(code,out _) ||
            code.Length>=32 && Guid.TryParse(code[^32..],out _)))return "Unclassified";
        return name;
    }
    public Dictionary<string,string> StaffLabels {get;}=new(StringComparer.OrdinalIgnoreCase);
    public static string StaffLabel(string? display,string? email){
        if(!string.IsNullOrWhiteSpace(display)&&!Guid.TryParse(display,out _))return display.Trim();
        return !string.IsNullOrWhiteSpace(email)&&email.Contains('@')?email.Trim():"Unknown staff";
    }
    public string StaffText(string actor)=>StaffLabels.TryGetValue(actor,out var label)?label:
        actor switch {"System" or "system" or "SYSTEM"=>"System","Anonymous" or "anonymous"=>"Anonymous",_=>"Unknown staff"};
    public string? Warning;
    public string Caption="";
    public string Hotel="";
    public DateTime Today,Start,End;
    public string View="";
    public static bool IsCollection(StayReceipt line)=>line.Tender is "Bank" or "Cash" or "Card" && line.Kind is not ("MoveDeposit" or "ReceiveDeposit" or "OpeningLine");
    public static decimal? Divide(decimal value,int count)=>count==0?null:decimal.Round(value/count,2,MidpointRounding.AwayFromZero);
    public static (decimal Receipts,decimal Refunds,decimal Net) CashTotals(IEnumerable<decimal> values){
        decimal received=0,returned=0;
        foreach(var amount in values)if(amount>0)received+=amount;else returned+=amount;
        return (received,returned,received+returned);
    }
    public static decimal? Percent(int n,int total)=>Divide(100m*n,total);
    public static bool Inside(DateTime date,DateTime start,DateTime end)=>date>=start&&date<end;
    static string F(object? x)=>ReportTable.Display(x);
    ReportTable Table(string key,string title,params string[] headers)=>Tables[key]=new(title,headers);
    void Card(string label,object? number,string report,string help)=>Cards.Add((label,F(number),report,help));
    static bool Match(string? filter,string? value)=>string.IsNullOrWhiteSpace(filter)||filter==value;
    void Choices(string key,IEnumerable<string?> values)=>Options[key]=values.Where(x=>!string.IsNullOrWhiteSpace(x)).Select(x=>x!).Distinct().Order().ToArray();
    public sealed record Manual(int StayId,long Id,long? Original,string Currency,string Kind,string Tender,decimal Amount,DateTime RecordedUtc,string? Memo,string Actor);
    public sealed record GuestCard(Guid Id,string FullName,string Preferences);
    public sealed record CareEvent(int RoomId,DateTime RecordedUtc,string Actor,string State);
    public sealed record Commission(int StayId,decimal? Fee);
    public sealed record Registration(int ReservationId,Guid GuestId,int Slot);
    sealed record Unit(int Id,string Number,string Type);
    sealed record Stay(Reservations R,Unit[] Units,string Source,string Partner,string Status,string Currency,
        decimal? Value,PaymentStatement Bill,DateTime Released,string Actor,StaySnapshot? Snapshot)
    {
        public bool Live=>R.validity==1;
        public DateTime Arrival=>R.CheckInDate.Date;
        public DateTime Departure=>R.ExpectedCheckOutDate.Date;
        public string Rooms=>string.Join(", ",Units.Select(x=>x.Number));
        public int Nights=>Math.Max(0,(Departure-Arrival).Days);
        public string Ref=>"#"+R.Id;
        public bool Sold=>Live && R.status!=0;
    }
    sealed record Money(Stay Stay,DateTime Date,string Ref,StayReceipt Row);
    public async Task Build(string view,DateTime from,DateTime to,ReportFilter filter,CancellationToken ct)
    {
        if(!db.RequiresPropertyScope||db.ActiveTenantId==null||db.ActiveHotelId==null)throw new UnauthorizedAccessException();
        var tenant=db.ActiveTenantId;
        var hotel=db.ActiveHotelId;
        Hotel=await db.Set<Hotel>().Where(h=>h.Id==hotel && h.TenantId==tenant).Select(h=>h.Name).SingleAsync(ct);
        View=view;
        Today=ReservationBookingGuard.HotelToday(db).Date;
        Start=view=="daily"?Today.AddDays(-1):from.Date;
        End=view=="daily"?Today:to.Date.AddDays(1);
        if(view=="delivery")return;
        int days=(End-Start).Days;
        var previous=Start.AddDays(-days);
        var limit=view=="daily"?Today.AddDays(7):End;
        var zone=HotelClock.Zone(db.HotelTimeZoneId);
        DateTime Local(DateTime utc)=>TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc,DateTimeKind.Utc),zone);
        DateTime Utc(DateTime local)=>TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local,DateTimeKind.Unspecified),zone);
        var min=Utc(previous);var max=Utc(limit);
        var scope=db.Reservations.AsNoTracking();
        var manualQuery=db.Database.SqlQuery<Manual>($"""
            SELECT StayId,Id,Original,Currency,Kind,Tender,Amount,RecordedUtc,Memo,Actor
            FROM dbo.EffectiveStayReceipts WHERE TenantId={tenant} AND HotelId={hotel}
            """);
        var journals=db.Database.SqlQuery<JournalRow>($"""
            SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
            FROM dbo.FinancialJournal WHERE TenantId={tenant} AND HotelId={hotel} AND StayId IS NOT NULL
            """);
        var paidIds=await manualQuery.Where(r=>r.RecordedUtc>=min&&r.RecordedUtc<max).Select(r=>r.StayId).Distinct().ToListAsync(ct);
        paidIds.AddRange(await journals.Where(r=>r.RecordedUtc>=min&&r.RecordedUtc<max).Select(r=>r.StayId!.Value).Distinct().ToListAsync(ct));
        var changed=await db.Revisions.Where(r=>r.RecordedUtc>=min&&r.RecordedUtc<max).Select(r=>r.ReservationId).Distinct().ToListAsync(ct);
        paidIds.AddRange(changed);
        var related=paidIds.Distinct().ToArray();
        var data=await scope.Where(s=>s.CheckInDate<limit && s.ExpectedCheckOutDate>=previous ||
            s.CreatedDate>=previous&&s.CreatedDate<limit || s.RealCheckOutDate>=previous&&s.RealCheckOutDate<limit ||
            related.Contains(s.Id) || s.validity==1 && (view=="daily"||view=="revenue"||view=="overview"||view=="stays" && (s.status==0||s.status==1)))
            .OrderBy(s=>s.Id).Take(15001).ToListAsync(ct);
        if(data.Count>15000){Warning="This report exceeds 15,000 stays. No partial totals are shown.";return;}
        var ids=data.Select(x=>x.Id).ToArray();
        var invoices=ids.Select(x=>(long?)x).ToArray();
        var inventory=await db.Room.AsNoTracking().ToListAsync(ct);
        var units=inventory.ToDictionary(x=>x.Id,x=>new Unit(x.Id,x.RoomNo??x.Id.ToString(),x.RoomType??"Unknown"));
        var assignments=(await db.RoomReservationcs.AsNoTracking().Where(x=>ids.Contains(x.ResevationId)).ToListAsync(ct)).ToLookup(x=>x.ResevationId);
        var revisions=(await db.Revisions.AsNoTracking().Where(x=>ids.Contains(x.ReservationId))
            .OrderByDescending(x=>x.Id).Select(x=>new{x.ReservationId,x.RecordedUtc,x.Actor,x.Action,x.Snapshot}).ToListAsync(ct)).ToLookup(x=>x.ReservationId);
        var labels=await SourcePricing.Labels(db,ids);
        var partners=await db.ThirdPartyHandlers.AsNoTracking().ToDictionaryAsync(x=>x.Id,x=>x.CompanyName,ct);
        var charges=(await db.BillingTransactions.AsNoTracking().Where(x=>x.tranStatus==1&&invoices.Contains(x.InvoiceNo)).ToListAsync(ct)).ToLookup(x=>(int)x.InvoiceNo!.Value);
        var receipts=(await manualQuery.Where(r=>ids.Contains(r.StayId)).ToListAsync(ct)).ToLookup(x=>x.StayId);
        var ledger=(await journals.Where(r=>ids.Contains(r.StayId!.Value)).ToListAsync(ct)).ToLookup(x=>x.StayId!.Value);
        var desk=new FinancialDesk(db);
        var stays=new List<Stay>();
        foreach(var r in data){
            var rev=revisions[r.Id];
            var latest=rev.FirstOrDefault();
            var release=rev.FirstOrDefault(x=>x.Action is "Cancel" or "NoShow");
            var lines=assignments[r.Id].Where(x=>x.Status==1||r.validity==2).ToArray();
            var row=new ReservationViewModel{Id=r.Id,CheckInDate=r.CheckInDate,ExpectedCheckOutDate=r.ExpectedCheckOutDate,
                SelectedCurrency=r.SelectedCurrency,SelectedRooms=r.SelectedRooms};
            decimal? value=latest==null?ReservationAmounts.Legacy(row,lines):ReservationAmounts.Accepted(row,latest.Snapshot);
            var partner=r.ThirdPartyHandlerId is int id?partners.GetValueOrDefault(id,"Unlisted partner"):"Direct";
            var bill=desk.Statement(r,r.status==3?r.TotalFinalAmount:charges[r.Id].Sum(x=>x.ItemPrice*x.ItemQty)??0m,
                ledger[r.Id],receipts[r.Id].Select(x=>new StayReceipt{Id=x.Id,Original=x.Original,Currency=x.Currency,Kind=x.Kind,
                    Tender=x.Tender,Amount=x.Amount,RecordedUtc=x.RecordedUtc,Memo=x.Memo??"",Actor=x.Actor}));
            var state=r.validity==TestStayVoid.Voided?"Test reservation voided":r.validity==2?(release?.Action=="NoShow"?"No-show":"Cancelled"):
                r.status switch{0=>"Booked",1=>"Checked in",2=>"Checked out",3=>"Finalized",_=>"Other"};
            stays.Add(new(r,lines.Select(x=>x.RoomId).Distinct().Where(units.ContainsKey).Select(i=>units[i]).ToArray(),
                labels.GetValueOrDefault(r.Id,partner),partner,state,r.SelectedCurrency??"Unspecified",value,bill,
                release==null?DateTime.MinValue:Local(release.RecordedUtc),rev.LastOrDefault()?.Actor??r.UserId??"Unknown",
                latest==null?null:JsonSerializer.Deserialize<StaySnapshot>(latest.Snapshot)));
        }

        bool Period(DateTime date)=>Inside(date,Start,End);
        Choices("currency",stays.Select(x=>x.Currency));
        Choices("source",stays.Select(x=>x.Source));
        Choices("partner",stays.Select(x=>x.Partner));
        Choices("status",stays.Select(x=>x.Status));
        Choices("room",units.Values.Select(x=>x.Number));
        var roomNames=await RoomTypeNames.Load(db);
        TypeLabels=units.Values.Select(x=>x.Type).Distinct().ToDictionary(k=>k,k=>RoomTypeLabel(roomNames,k));
        Options["type"]=TypeLabels.Keys.Where(k=>!string.IsNullOrWhiteSpace(k)).OrderBy(k=>TypeLabels[k]).ToArray();
        bool Selected(Unit u)=>Match(filter.Room,u.Number)&&Match(filter.Type,u.Type);
        // Physical inventory includes competing reservations even when a sales filter hides them.
        var inventoryStays=stays.Where(s=>s.Live).ToArray();
        bool SelectedNight(Night night)=>(filter.Room==null && filter.Type==null) ||
            (units.TryGetValue(night.RoomId,out var unit) && Selected(unit));
        stays=stays.Where(x=>Match(filter.Currency,x.Currency)&&Match(filter.Source,x.Source)&&Match(filter.Partner,x.Partner)
            &&Match(filter.Status,x.Status)&&(filter.Room==null&&filter.Type==null||x.Units.Any(Selected))).ToList();
        var payments=stays.SelectMany(s=>s.Bill.Lines.Where(l=>IsCollection(l.Row))
            .Select(l=>new Money(s,Local(l.Row.RecordedUtc),l.Number,l.Row))).Where(x=>Inside(x.Date,previous,End)).ToList();
        if(view=="revenue"){
            Choices("method",payments.Select(x=>x.Row.Tender));
            Choices("staff",payments.Select(x=>x.Row.Actor));
        }
        var money=payments.Where(x=>Match(filter.Method,x.Row.Tender)&&Match(filter.Staff,x.Row.Actor)).ToArray();
        var cash=money.Where(x=>Period(x.Date)).ToArray();
        // Preserve historical cash movements, but never count a test void as a stay or cancellation.
        stays.RemoveAll(x=>x.R.validity==TestStayVoid.Voided);
        var live=stays.Where(x=>x.Live).ToArray();
        var arrivals=live.Where(x=>Period(x.Arrival)).ToArray();
        var sales=live.Where(x=>x.R.status==3&&Period(x.R.RealCheckOutDate)).ToArray();
        var released=stays.Where(x=>!x.Live&&Period(x.Released)).ToArray();
        var bookings=stays.Where(x=>Period(x.R.CreatedDate)).ToArray();
        var overlap=live.Where(x=>x.Arrival<End&&x.Departure>Start).ToArray();
        var open=live.Where(x=>x.R.status is 2 or 3&&(x.Bill.Due!=0||x.Bill.OnAccount!=0)).ToList();
        decimal Category(Stay s,string category)=>charges[s.R.Id].Where(b=>b.Category==category &&
            (category!="3"||string.IsNullOrEmpty(b.BillingItem))).Sum(b=>b.ItemPrice*b.ItemQty)??0m;
        void Register(string key,string title,IEnumerable<Stay> source){
            var table=Table(key,title,"Reference","Guest","Arrival","Departure","Rooms","People","Status","Source","Currency","Booked","Nights","Lead days");
            foreach(var x in source.OrderBy(x=>x.Arrival))
                table.Add(x.Ref,x.R.CustomerName,x.Arrival,x.Departure,x.Rooms,x.R.GuestCount,x.Status,x.Source,x.Currency,x.Value,x.Nights,(x.Arrival-x.R.CreatedDate.Date).Days);
        }
        Caption="Dates use hotel time. Booking value is separate from finalized sales and cash. Room filters select whole reservations for invoices and booking totals. Nightly rates use only matching rooms.";
        if(view is "overview" or "daily" or "revenue"){
            var summary=Table("totals","Financial summary","Currency","Finalized sales","Collections","Refunds & corrections","Net received","Open balances now","Credit now");
            var compare=Table("compare","Previous equal period","Currency","Prior sales","Sales change","Prior net receipts","Net change");
            var currencies=sales.Select(x=>x.Currency).Concat(money.Select(x=>x.Row.Currency)).Concat(open.Select(x=>x.Currency))
                .Concat(live.Where(x=>x.R.status==3&&Inside(x.R.RealCheckOutDate,previous,Start)).Select(x=>x.Currency)).Distinct().Order();
            foreach(var c in currencies){
                var sold=sales.Where(x=>x.Currency==c).Sum(x=>x.R.TotalFinalAmount);
                var values=cash.Where(x=>x.Row.Currency==c).Select(x=>x.Row.Amount).ToArray();
                var (received,returned,net)=CashTotals(values);
                var balance=open.Where(x=>x.Currency==c).Sum(x=>Math.Max(0,x.Bill.Due)+Math.Max(0,x.Bill.OnAccount));
                var prior=live.Where(x=>x.Currency==c&&x.R.status==3&&Inside(x.R.RealCheckOutDate,previous,Start)).Sum(x=>x.R.TotalFinalAmount);
                var priorPaid=money.Where(x=>x.Row.Currency==c&&x.Date<Start).Sum(x=>x.Row.Amount);
                summary.Add(c,sold,received,returned,net,balance,
                    open.Where(x=>x.Currency==c).Sum(x=>Math.Max(0,-x.Bill.Due)));
                compare.Add(c,prior,sold-prior,priorPaid,net-priorPaid);
                Card("Sales · "+c,sold,"invoices","Finalized invoices by checkout date");
                Card("Net received · "+c,net,"payments","Payments and deposits less refunds and corrections on the date recorded");
                Card("Outstanding · "+c,balance,"balances","Current checked-out and finalized debt including amounts on account");
            }
            var inv=Table("invoices","Finalized invoices","Reference","Checkout","Source","Currency","Room lines","Food","Drinks","Other & adjustments","Total");
            foreach(var x in sales){
                var room=Category(x,"3");var food=Category(x,"1");var drink=Category(x,"2");
                inv.Add(x.Ref,x.R.RealCheckOutDate,x.Source,x.Currency,room,food,drink,x.R.TotalFinalAmount-room-food-drink,x.R.TotalFinalAmount);
            }
            if(view=="overview")Table("mix","Revenue per available room · checkout basis","Currency","Room nights available","Invoiced total","TRevPAR");
            var detail=Table("payments","Guest payments","Receipt","Reference","Date","Method","Activity","Currency","Net","Staff");
            foreach(var x in cash.OrderByDescending(x=>x.Date))detail.Add(x.Ref,x.Stay.Ref,x.Date,x.Row.Tender,x.Row.Kind,x.Row.Currency,x.Row.Amount,x.Row.Actor);
            var methods=Table("methods","Payment methods","Currency","Tender","Entries","Net");
            foreach(var g in cash.GroupBy(x=>(x.Row.Currency,x.Row.Tender))){
                methods.Add(g.Key.Currency,g.Key.Tender,g.Count(),g.Sum(x=>x.Row.Amount));
            }
            var balances=Table("balances","Outstanding balances and credits now","Reference","Partner","Currency","Folio due","On account");
            foreach(var x in open)balances.Add(x.Ref,x.Partner,x.Currency,x.Bill.Due,x.Bill.OnAccount);
            var daily=Table("daily","Daily sales and monthly breakdown","Month","Date","Currency","Invoices","Sales");
            foreach(var g in sales.GroupBy(x=>(Day:x.R.RealCheckOutDate.Date,x.Currency)).OrderBy(x=>x.Key.Day))
                daily.Add(g.Key.Day.ToString("yyyy-MM"),g.Key.Day,g.Key.Currency,g.Count(),g.Sum(x=>x.R.TotalFinalAmount));
            foreach(var g in sales.GroupBy(x=>(x.Currency,x.Source)))
                Trends.Add(("Revenue by channel",g.Key.Currency,g.Key.Source,g.Sum(x=>x.R.TotalFinalAmount),"invoices"));
            foreach(var g in cash.GroupBy(x=>(x.Row.Currency,x.Row.Tender)))
                Trends.Add(("Net collections",g.Key.Currency,g.Key.Tender,g.Sum(x=>x.Row.Amount),"payments"));
            foreach(var g in sales.GroupBy(x=>(x.Currency,Date:x.R.RealCheckOutDate.ToString(days>31?"yyyy-MM":"yyyy-MM-dd"))).OrderBy(x=>x.Key.Date))
                Trends.Add(("Finalized sales",g.Key.Currency,g.Key.Date,g.Sum(x=>x.R.TotalFinalAmount),"daily"));
            var monthly=Table("monthly","Monthly sales","Month","Currency","Invoices","Sales");
            foreach(var g in sales.GroupBy(x=>(Month:x.R.RealCheckOutDate.ToString("yyyy-MM"),x.Currency)).OrderBy(x=>x.Key.Month))
                monthly.Add(g.Key.Month,g.Key.Currency,g.Count(),g.Sum(x=>x.R.TotalFinalAmount));
        }
        if(view=="revenue"){
            Caption+=" Tender filters apply to collections. Staff filters apply to collections and shift events. Advances held are current pre-arrival net receipts.";
            var shifts=Table("shifts","Cash counts by accounting day","Day","Journal","Cashier","Currency","Expected","Counted","Short / (over)");
            var audit=Table("audit","Closing and reconciliation events","Day","Journal","Actor","Activity","Currency");
            var entries=await db.Database.SqlQuery<JournalRow>($"""
                SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
                FROM dbo.FinancialJournal WHERE TenantId={tenant} AND HotelId={hotel}
                AND BusinessDate>={Start} AND BusinessDate<{End} AND Kind IN ('Count','Float','Close','ApproveVariance','Reconcile')
                """).ToListAsync(ct);
            foreach(var entry in entries.Where(x=>Match(filter.Currency,x.Currency)&&Match(filter.Staff,x.Actor))){
                audit.Add(entry.BusinessDate,"J"+entry.Id,entry.Actor,entry.Kind,entry.Currency);
                if(entry.Kind=="Count")shifts.Add(entry.BusinessDate,"J"+entry.Id,entry.Actor,entry.Currency,
                    -JournalRules.Net([entry],"Cash"),JournalRules.Net([entry],"Safe"),JournalRules.Net([entry],"Variance"));
            }
            var retained=Table("fees","Suggested fees at release","Reference","Type","Release","Currency","Advance","Suggested fee");
            foreach(var x in released){
                if(db.Staff?.State.ReleaseQuotes.TryGetValue(x.R.Id,out var q)==true)
                    retained.Add(x.Ref,x.Status,x.Released,q.Currency,q.Paid,q.Fee);
            }
            var deposits=Table("deposits","Advances held before arrival","Reference","Arrival","Currency","Booking","Net held","Estimated remaining");
            foreach(var x in live.Where(x=>x.R.status==0&&x.Bill.Received>0))
                deposits.Add(x.Ref,x.Arrival,x.Currency,x.Value,x.Bill.Received,x.Value-x.Bill.Received);
            foreach(var kind in new[]{"Advances","Refunds","Cashiers"}){
                var tab=Table(kind,kind,"Date","Reference","Receipt","Staff","Method","Currency","Value");
                foreach(var x in cash.Where(x=>kind=="Cashiers"||(kind=="Advances"?x.Row.Kind=="Deposit":x.Row.IsRefund)))
                    tab.Add(x.Date,x.Stay.Ref,x.Ref,x.Row.Actor,x.Row.Tender,x.Row.Currency,x.Row.Amount);
            }
            var disc=Table("discounts","Discounts on finalized stays","Reference","Checkout","Currency","Rate","Recorded discount");
            foreach(var s in sales.Where(s=>s.R.DiscountRate!=0||s.R.DiscountedPrice!=0))
                disc.Add(s.Ref,s.R.RealCheckOutDate,s.Currency,s.R.DiscountRate,s.R.DiscountedPrice);
        }
        if(view is "stays" or "daily" or "overview"){
            var a=view=="daily"?live.Where(x=>x.Arrival==Today):arrivals;
            var d=live.Where(x=>view=="daily"?x.Departure==Today:Period(x.Departure));
            Register("arrivals","Scheduled arrivals",a);
            Register("departures","Expected departures",d);
            Card("Arrivals",a.Count(),"arrivals","Scheduled arrival date");
            Card("Departures",d.Count(),"departures","Expected departure date");
            Register("releases","Cancellations and no-shows",released);
            Card("Released",released.Length,"releases","Cancellation and no-show actions recorded during this period");
            var attention=live.Where(x=>x.R.status==0&&x.Arrival<Today||x.R.status==1&&x.Departure<Today);
            Register("attention","Overdue arrivals and departures",attention);
            Card("Needs attention",attention.Count(),"attention","Open stays past arrival or expected departure");
            if(view=="stays"){
                Register("register","Reservation register",overlap);
                Register("pickup","Bookings created",bookings);
                Register("house","In house now",live.Where(x=>x.R.status==1));
                Register("missed","No-shows",released.Where(x=>x.Status=="No-show"));
                var stats=Table("metrics","Booking cohort","Currency","Created","Cancelled","Cancellation %","Average booking","Average lead days","Lost planned nights");
                foreach(var g in bookings.GroupBy(x=>x.Currency))
                    stats.Add(g.Key,g.Count(),g.Count(x=>!x.Live),Percent(g.Count(x=>!x.Live),g.Count()),g.All(x=>x.Value.HasValue)?Divide(g.Sum(x=>x.Value!.Value),g.Count()):null,
                        Divide(g.Sum(x=>(x.Arrival-x.R.CreatedDate.Date).Days),g.Count()),g.Where(x=>!x.Live).Sum(x=>x.Snapshot?.Nights.Any(n=>n.Split)==true ? x.Nights : x.Nights*x.Units.Length));
            }
        }

        if(view is "overview" or "daily" or "forecast" or "stays" or "profit"){
            var capacity=inventory.Where(x=>x.IsAvailable==1&&Selected(units[x.Id])).ToArray();
            var retired=(await db.AccommodationUnits.Where(x=>x.Retired).Select(x=>x.RoomId).ToListAsync(ct)).ToHashSet();
            var types=await db.AccommodationTypes.AsNoTracking().ToListAsync(ct);
            var blocks=await db.InventoryBlocks.AsNoTracking().Where(x=>x.Start<limit&&x.End>Start).ToListAsync(ct);
            var occupancy=Table("occupancy","Daily room inventory","Night","Available capacity","Stayed","Reserved","Free","Occupied %","On books %");
            var byRoom=Table("rooms","Room performance","Room","Type","Capacity nights","Stayed nights","Booked nights","Occupied %");
            var byType=Table("types","Room type performance","Type","Capacity nights","Stayed nights","Booked nights","Occupied %");
            var counts=new Dictionary<int,int[]>();
            var nights=new Dictionary<(int,DateTime),bool>();
            foreach(var x in inventoryStays)
                foreach(var a in assignments[x.R.Id].Where(a=>a.Status==1))
                {
                    var until = OccupancyEnd(x.R, a.CheckOutDate);
                    for(var date=a.CheckInDate.Date<Start?Start:a.CheckInDate.Date;date<until&&date<limit;date=date.AddDays(1)){
                        var k=(a.RoomId,date);
                        nights[k]=nights.GetValueOrDefault(k)||x.Sold;
                    }
                }
            var first=view=="daily"?Today:Start;
            for(var day=first;day<limit;day=day.AddDays(1)){
                int available=0,sold=0,held=0;
                var tomorrow=day.AddDays(1);
                foreach(var room in capacity){
                    if(retired.Contains(room.Id)||types.Any(t=>t.LegacyKey==room.RoomType&&(t.Retired||t.ActiveFrom>day||t.ActiveUntil<tomorrow))||
                        blocks.Any(b=>b.RoomId==room.Id&&b.Start<tomorrow&&b.End>day&&b.ReleasedUtc==null))continue;
                    if(!counts.TryGetValue(room.Id,out var c))counts[room.Id]=c=new int[3];
                    c[0]++;available++;
                    if(!nights.TryGetValue((room.Id,day),out var stayed))continue;
                    if(stayed&&day<=Today){sold++;c[1]++;}else{held++;c[2]++;}
                }
                occupancy.Add(day,available,sold,held,available-sold-held,Percent(sold,available),Percent(sold+held,available));
                if(Bars.Count<31)Bars.Add((day.ToString("dd MMM"),Percent(sold+held,available)??0,"occupancy"));
            }
            foreach(var pair in counts){
                var u=units[pair.Key];var c=pair.Value;
                byRoom.Add(u.Number,TypeLabels[u.Type],c[0],c[1],c[2],Percent(c[1],c[0]));
            }
            foreach(var g in counts.GroupBy(x=>units[x.Key].Type))
                byType.Add(TypeLabels[g.Key],g.Sum(x=>x.Value[0]),g.Sum(x=>x.Value[1]),g.Sum(x=>x.Value[2]),Percent(g.Sum(x=>x.Value[1]),g.Sum(x=>x.Value[0])));
            int supply=counts.Values.Sum(x=>x[0]),used=counts.Values.Sum(x=>x[1]),reserved=counts.Values.Sum(x=>x[2]);
            if(view=="profit"||view=="daily"&&(db.Rights?.Page("/Expenses")==true||db.Actor=="mail-worker")){
                var (stock,book)=await new ExpenseStore(db).ReadRegisters(ct);
                var costs=new List<(DateTime Date,string Currency,string Category,string Supplier,string Actor,decimal Cost,decimal Paid)>();
                var dates=await db.Database.SqlQuery<PurchaseDate>($"""
                    SELECT RequestId,BusinessDate FROM dbo.FinancialJournal
                    WHERE TenantId={tenant} AND HotelId={hotel} AND Kind LIKE 'Supply%'
                    """).ToDictionaryAsync(x=>x.RequestId,x=>x.BusinessDate,ct);
                foreach(var p in PurchaseLine.Project(book,stock)){
                    var date=dates.GetValueOrDefault(p.Key,p.Date);
                    if(Period(date) && (p.Cost!=0||p.Paid!=0))
                        costs.Add((date,p.Currency,p.Category,p.Supplier,p.Actor,p.Cost,p.Paid));
                }
                var drawer=await db.Database.SqlQuery<JournalRow>($"""
                    SELECT Id,RequestId,Fingerprint,BusinessDate,RecordedUtc,Actor,Kind,StayId,Original,Currency,Rate,Memo,[Statistics],Entries
                    FROM dbo.FinancialJournal WHERE TenantId={tenant} AND HotelId={hotel}
                    AND BusinessDate>={Start} AND BusinessDate<{End} AND StayId IS NULL
                    """).ToListAsync(ct);
                foreach(var row in drawer){
                    var value=JournalRules.Net([row],"Expense");
                    if(value!=0)costs.Add((row.BusinessDate,row.Currency,"Shift drawer","—",row.Actor,value,value));
                }
                var profit=Table("profit","Operating result","Currency","Sales","Costs","Profit","Margin %","CPOR","GOPPAR");
                var flow=Table("flow","Net movement","Currency","Guest receipts","Payments out","Net");
                var dues=Table("dues","Outstanding now","Supplier","Reference","Currency","Due","Balance","Days overdue");
                var openBills=book.Bills.Values.Where(b=>!b.Void&&b.Review==""&&b.Balance>0).ToArray();
                foreach(var b in openBills.OrderBy(b=>b.Data.Due))
                    dues.Add(b.Data.Supplier??"—",b.Data.Reference??b.Data.Name,b.Data.Currency,b.Data.Due,b.Balance,b.Data.Due.HasValue?Math.Max(0,(Today-b.Data.Due.Value).Days):null);
                Card("Overdue bills",openBills.Count(x=>x.Data.Due<Today),"dues","Current approved supplier balances");
                foreach(var c in costs.Select(x=>x.Currency).Concat(sales.Select(x=>x.Currency)).Concat(cash.Select(x=>x.Row.Currency)).Distinct().Order()){
                    decimal revenue=sales.Where(x=>x.Currency==c).Sum(x=>x.R.TotalFinalAmount);
                    decimal guestNet=cash.Where(x=>x.Row.Currency==c).Sum(x=>x.Row.Amount);
                    var spend=costs.Where(x=>x.Currency==c).Sum(x=>x.Cost);
                    var paid=costs.Where(x=>x.Currency==c).Sum(x=>x.Paid);
                    var result=revenue-spend;
                    profit.Add(c,revenue,spend,result,revenue==0?null:100*result/revenue,view=="daily"||used==0?null:spend/used,view=="daily"||supply==0?null:result/supply);
                    flow.Add(c,guestNet,paid,guestNet-paid);
                    Card("Costs · "+c,spend,"profit","Operating bills, stock consumed, variances and drawer expenses");
                    Card("Operating profit · "+c,result,"profit","Finalized sales less recorded costs");
                    Card("Net movement · "+c,guestNet-paid,"flow","Guest receipts less disbursements");
                }
                if(view=="profit"){
                    Options.Clear();
                    Bars.Clear();
                    var months=Table("resultsMonthly","Monthly performance","Month","Currency","Sales","Cost","Profit","Payments out");
                    foreach(var currency in costs.Select(x=>x.Currency).Concat(sales.Select(x=>x.Currency)).Distinct().Order()){
                        foreach(var cat in costs.Where(x=>x.Currency==currency&&x.Cost!=0).GroupBy(x=>x.Category).OrderByDescending(g=>g.Sum(x=>x.Cost)).Take(10))
                            Trends.Add(("Largest cost categories",currency,cat.Key,cat.Sum(x=>x.Cost),"breakdown"));
                        for(var month=Start.AddDays(1-Start.Day);month<End;month=month.AddMonths(1)){
                            var next=month.AddMonths(1);
                            var slice=costs.Where(x=>x.Currency==currency&&x.Date>=month&&x.Date<next).ToArray();
                            decimal total=sales.Where(x=>x.Currency==currency&&x.R.RealCheckOutDate>=month&&x.R.RealCheckOutDate<next).Sum(x=>x.R.TotalFinalAmount);
                            var spent=slice.Sum(x=>x.Cost);
                            months.Add(month.ToString("yyyy-MM"),currency,total,spent,total-spent,slice.Sum(x=>x.Paid));
                        }
                    }
                    Caption="All hotel activity by currency. Finalized sales less operating bills, stock issues, waste, count adjustments and drawer expenses. Journal dates apply where available, otherwise register dates. Reversals affect the reversal period. CPOR uses stayed nights and GOPPAR uses available nights. These are operational estimates.";
                    var breakdown=Table("breakdown","Expense analysis","Month","Category","Supplier","Staff","Currency","Cost","Paid");
                    foreach(var g in costs.GroupBy(x=>(Month:x.Date.ToString("yyyy-MM"),x.Category,x.Supplier,x.Actor,x.Currency)).OrderByDescending(g=>g.Key.Month))
                        breakdown.Add(g.Key.Month,g.Key.Category,g.Key.Supplier,g.Key.Actor,g.Key.Currency,g.Sum(x=>x.Cost),g.Sum(x=>x.Paid));
                }
            }
            if(view=="forecast"){
                var pressure=Table("pressure","High and low occupancy dates","Night","Booked %","Free","Signal");
                foreach(var row in occupancy.Rows){
                    if(row[6] is decimal pct && (pct>=85||pct<=35))
                        pressure.Add(row[0],pct,row[4],pct>=85?"High demand":"Low occupancy");
                }
            }
            Card("On books %",Percent(used+reserved,supply),"occupancy","Distinct stayed and reserved physical room nights divided by current sellable capacity. Excludes pending requests.");
            Caption+=" Occupancy and free rooms include all booking sources, currencies and statuses for the selected rooms. Capacity is reconstructed from current inventory and active blocks. Free rooms are indicative, before provisional holds.";
            if(view is "daily" or "forecast"){
                var forecast=Table("forecast","Expected arrivals","Arrival","Reference","Source","Rooms","Guests","Currency","Booking value","Net received","Estimated remaining");
                foreach(var x in live.Where(x=>x.R.status==0&&Inside(x.Arrival,first,limit)).OrderBy(x=>x.Arrival))
                    forecast.Add(x.Arrival,x.Ref,x.Source,x.Rooms,x.R.GuestCount,x.Currency,x.Value,x.Bill.Received,x.Value.HasValue?Math.Max(0,x.Value.Value-x.Bill.Received):null);
                var expected=Table("expected","On-book room value by night","Date","Currency","Room lines","Quoted gross");
                foreach(var g in live.Where(x=>x.R.status is 0 or 1).SelectMany(x=>(x.Snapshot?.Nights??[]).Where(n=>SelectedNight(n)&&Inside(n.Date,first,limit)).Select(n=>(n.Date,x.Currency,n.Gross)))
                    .GroupBy(n=>(n.Date,n.Currency)).OrderBy(g=>g.Key.Date))
                    expected.Add(g.Key.Date,g.Key.Currency,g.Count(),g.Sum(n=>n.Gross));
                Caption+=" Forecasts use recorded nightly quotes for active bookings only. Legacy stays without nightly quotes are excluded from projected gross.";
            }
            if(view=="overview"){
                StayedNights=used;
                SellableNights=supply;
                foreach(var g in sales.GroupBy(x=>x.Currency)){
                    var amount=g.Sum(x=>x.R.TotalFinalAmount);
                    Tables["mix"].Add(g.Key,supply,amount,filter.Room!=null||filter.Type!=null?null:Divide(amount,supply));
                }
                var perf=Table("performance","Room KPIs · stayed nights","Currency","Recorded nights","Gross nightly rates","ADR","RevPAR","ALOS");
                foreach(var g in overlap.Where(x=>x.Sold).UnionBy(sales,x=>x.R.Id).GroupBy(x=>x.Currency)){
                    var prices=g.SelectMany(s=>s.Snapshot?.Nights??[]).Where(x=>SelectedNight(x)&&Period(x.Date)&&x.Date<=Today).ToList();
                    var completed=sales.Where(s=>s.Currency==g.Key).ToList();
                    var gross=prices.Sum(n=>n.Gross);
                    perf.Add(g.Key,prices.Count,gross,Divide(gross,prices.Count),prices.Count==0||filter.Room!=null||filter.Type!=null?null:Divide(gross,supply),
                        Divide(completed.Sum(x=>x.Nights),completed.Count));
                }
                if(filter.Room!=null||filter.Type!=null)Caption+=" Revenue per available room is hidden for room filters because invoices can cover multiple rooms.";
                Caption+=" ADR and RevPAR use gross nightly snapshots by currency. Average stay uses finalized visits.";
            }
        }
        if(view=="sources"){
            var fees=(await db.Database.SqlQuery<Commission>($"""
                SELECT StayId,TRY_CONVERT(decimal(18,2),JSON_VALUE(Document,'$.sale.Commission')) Fee FROM dbo.SalePrices
                WHERE TenantId={tenant} AND HotelId={hotel}
                """).Where(x=>ids.Contains(x.StayId)).ToListAsync(ct)).ToDictionary(x=>x.StayId,x=>x.Fee);
            foreach(var group in new[]{"Source","Partner"}){
                var tab=Table(group,group+" performance by arrival",group,"Currency","Live","Cancelled","Cancel %","Booking value","Recorded commission","Net booked","Avg. booking");
                foreach(var g in stays.Where(x=>Period(x.Arrival)).GroupBy(x=>(Label:group=="Source"?x.Source:x.Partner,x.Currency))){
                    var active=g.Where(x=>x.Live).ToList();
                    decimal? total=active.All(x=>x.Value.HasValue)?active.Sum(x=>x.Value):null;
                    decimal? fee=active.All(x=>fees.GetValueOrDefault(x.R.Id)!=null)?active.Sum(x=>fees[x.R.Id]):null;
                    tab.Add(g.Key.Label,g.Key.Currency,active.Count,g.Count()-active.Count,Percent(g.Count()-active.Count,g.Count()),total,fee,total-fee,total.HasValue?Divide(total.Value,active.Count):null);
                }
            }
            var booked=Table("channelSales","Finalized channel sales","Channel","Currency","Invoices","Room lines","Finalized sales","Stored commission","Estimated net");
            foreach(var g in sales.GroupBy(x=>(x.Source,x.Currency))){
                decimal? fee=g.All(s=>fees.GetValueOrDefault(s.R.Id)!=null)?g.Sum(s=>fees[s.R.Id]):null;
                var total=g.Sum(s=>s.R.TotalFinalAmount);
                booked.Add(g.Key.Source,g.Key.Currency,g.Count(),g.Sum(x=>Category(x,"3")),total,fee,total-fee);
            }
            var accounts=Table("partnerdues","Partner departures with balances","Partner","Reference","Currency","Guest due","On account");
            foreach(var x in open.Where(x=>x.R.ThirdPartyHandlerId!=null && Period(x.R.RealCheckOutDate)))
                accounts.Add(x.Partner,x.Ref,x.Currency,x.Bill.Due,x.Bill.OnAccount);
            Register("channel","Bookings by arrival",arrivals);
            Caption+=" Commission and net booked value are blank for groups missing a recorded fee.";
        }
        if(view is "stays" or "daily" or "sources"){
            var docs=await db.Database.SqlQuery<string>($"""
                SELECT Document AS [Value] FROM dbo.BookingRequests WHERE TenantId={tenant} AND HotelId={hotel}
                AND GuestHash IS NOT NULL AND Created>={min} AND Created<{max} AND JSON_VALUE(Document,'$.Submitted') IS NOT NULL
                """).ToListAsync(ct);
            var direct=docs.Select(s=>JsonSerializer.Deserialize<DirectRecord>(s)!).Where(x=>!x.Simulation && x.Submitted!=null &&
                Period(Local(x.Submitted.Value))&&x.Offers.Count>0&&Match(filter.Currency,x.Current.Stay.Currency)).ToList();
            var requests=Table("requests","Website submissions · all channels and rooms","State","Currency","Requests","Quoted value","Average response hours");
            foreach(var g in direct.GroupBy(x=>(x.State,x.Current.Stay.Currency))){
                var answered=g.Where(x=>x.Answered.HasValue).ToArray();
                requests.Add(g.Key.State,g.Key.Currency,g.Count(),g.Sum(x=>x.Current.Quote.Total),
                    Divide(answered.Sum(x=>(decimal)(x.Answered!.Value-x.Submitted!.Value).TotalHours),answered.Length));
            }
            Card("Conversion %",Percent(direct.Count(x=>x.StayId!=null),direct.Count),"requests","Converted online requests divided by submitted requests, excluding simulations");
        }
        if(view=="guests"){
            var countries=Table("countries","Country of residence","Country","Currency","Arrivals","Guests","Booked value","Average party spend on finalized stays");
            foreach(var g in arrivals.GroupBy(x=>(Country:GuestCountries.ReportingName(x.R.Country),x.Currency))){
                var done=g.Where(x=>x.R.status==3).ToArray();
                countries.Add(g.Key.Country,g.Key.Currency,g.Count(),g.Sum(x=>x.R.GuestCount),g.All(x=>x.Value.HasValue)?g.Sum(x=>x.Value):null,Divide(done.Sum(x=>x.R.TotalFinalAmount),done.Length));
            }
            var registrations=(await db.Database.SqlQuery<Registration>($"""
                SELECT ReservationId,GuestId,Slot FROM dbo.GuestRegistration WHERE TenantId={tenant} AND HotelId={hotel}
                """).Where(x=>ids.Contains(x.ReservationId)).ToListAsync(ct)).ToLookup(x=>x.ReservationId);
            var profileIds=registrations.SelectMany(x=>x).Select(x=>x.GuestId).Distinct().ToArray();
            var profiles=await db.Database.SqlQuery<GuestCard>($"""
                SELECT Id,FullName,Preferences FROM dbo.GuestCards WHERE TenantId={tenant} AND HotelId={hotel} AND MergedInto IS NULL
                """).Where(x=>profileIds.Contains(x.Id)).ToListAsync(ct);
            var profilesById=profiles.ToDictionary(x=>x.Id);
            var visits=Table("visits","Linked guest visits","Guest","Visits in period","Last arrival","Preferences","References");
            foreach(var g in arrivals.Where(x=>x.Sold).SelectMany(x=>registrations[x.R.Id].DistinctBy(y=>y.GuestId).Select(y=>(y.GuestId,Stay:x))).GroupBy(x=>x.GuestId).OrderByDescending(g=>g.Count()))
                visits.Add(profilesById.GetValueOrDefault(g.Key)?.FullName??"Unlinked",g.Count(),g.Max(x=>x.Stay.Arrival),
                    profilesById.GetValueOrDefault(g.Key)?.Preferences,string.Join(", ",g.Select(x=>x.Stay.Ref)));
            var spending=Table("spending","Finalized spend by lead guest","Guest","Currency","Finalized stays","Guests on bookings","Finalized total","Average per stay");
            foreach(var g in sales.GroupBy(x=>(Lead:registrations[x.R.Id].OrderBy(r=>r.Slot).FirstOrDefault()?.GuestId,x.Currency,
                Fallback:registrations.Contains(x.R.Id)?0:x.R.Id)).OrderByDescending(g=>g.Sum(x=>x.R.TotalFinalAmount))){
                var sum=g.Sum(x=>x.R.TotalFinalAmount);
                spending.Add(g.Key.Lead is Guid id?profilesById.GetValueOrDefault(id)?.FullName??g.First().R.CustomerName:g.First().R.CustomerName,
                    g.Key.Currency,g.Count(),g.Sum(x=>x.R.GuestCount),sum,Divide(sum,g.Count()));
            }
            var season=Table("season","Seasonal arrivals","Month","Country","Stays","Guests");
            foreach(var g in arrivals.GroupBy(x=>(Month:x.Arrival.ToString("yyyy-MM"),Country:GuestCountries.ReportingName(x.R.Country))).OrderBy(g=>g.Key.Month))
                season.Add(g.Key.Month,g.Key.Country,g.Count(),g.Sum(x=>x.R.GuestCount));
            Register("gueststays","Guest register by arrival",arrivals);
            Caption+=" Visits count verified guest links within this period. Country is the recorded booking field.";
        }
        if(view is "daily" or "operations"){
            var care=Table("care","Current housekeeping","Room","Type","Status");
            var latest=(await new Housekeeping(db).Current()).ToDictionary(x=>x.RoomId);
            foreach(var room in inventory.Where(x=>x.IsAvailable==1&&Selected(units[x.Id])))
                care.Add(room.RoomNo,TypeLabels[units[room.Id].Type],latest.GetValueOrDefault(room.Id)?.State??"Not recorded");
            if(view=="operations"){
                var tasks=Table("service","Room cleaning and inspections","Date","Room","State","Staff");
                var history=await db.Database.SqlQuery<CareEvent>($"""
                    SELECT RoomId,RecordedUtc,Actor,State FROM dbo.UnitCare
                    WHERE TenantId={tenant} AND HotelId={hotel} AND RecordedUtc>={min} AND RecordedUtc<{max}
                    """).ToListAsync(ct);
                foreach(var ev in history.Where(x=>Period(Local(x.RecordedUtc))&&units.ContainsKey(x.RoomId)&&Selected(units[x.RoomId])))
                    tasks.Add(Local(ev.RecordedUtc),units[ev.RoomId].Number,ev.State,ev.Actor);
                var activity=Table("activity","Stay changes","Date","Staff","Action","Reference");
                foreach(var s in stays)
                    foreach(var e in revisions[s.R.Id].Where(x=>Period(Local(x.RecordedUtc))))activity.Add(Local(e.RecordedUtc),e.Actor,e.Action,s.Ref);
                var staff=Table("staff","Reservation activity by staff","Staff","Action","Count");
                foreach(var g in activity.Rows.GroupBy(x=>(Actor:x[1],Action:x[2])))staff.Add(g.Key.Actor,g.Key.Action,g.Count());
                var maintenance=Table("maintenance","Inventory blocks overlapping period","Room","Start","End","Released");
                foreach(var b in await db.InventoryBlocks.Where(b=>b.Start<End&&b.End>Start).ToListAsync(ct))
                    maintenance.Add(b.RoomId,b.Start,b.End,b.ReleasedUtc);
            }
        }
        if(view=="operations" && db.Rights?.Owner==true){
            var logs=Table("auditlog","Staff submissions","Time","Staff","Area","Action","Reference","HTTP status");
            var fromUtc=Utc(Start);
            var untilUtc=Utc(End);
            var actions=await db.Database.SqlQuery<string>($"""
                SELECT Document AS [Value] FROM dbo.AuditEvents WHERE TenantId={tenant} AND HotelId={hotel}
                AND AtUtc>={fromUtc} AND AtUtc<{untilUtc} AND JSON_VALUE(Document,'$.verb')='POST' ORDER BY AtUtc DESC
                """).ToListAsync(ct);
            foreach(var json in actions){
                var e=JsonSerializer.Deserialize<ActivityLine>(json,JsonSerializerOptions.Web);
                if(e==null||e.Tenant!=tenant||e.Hotel!=hotel||e.Action!="response")continue;
                logs.Add(Local(e.Utc.UtcDateTime).ToString("yyyy-MM-dd HH:mm"),e.Actor,e.Area,e.Description,e.RecordId,e.Status);
            }
        }
        if(view is "profit" or "operations" or "revenue" or "daily" or "overview"){
            var members=await (from u in db.Users join m in db.Set<HotelMembership>() on u.Id equals m.UserId
                where m.TenantId==tenant&&m.HotelId==hotel
                select new{u.Id,u.Email,Display=db.UserClaims.Where(c=>c.UserId==u.Id && c.ClaimType=="keeper:display-name")
                    .OrderByDescending(c=>c.Id).Select(c=>c.ClaimValue).FirstOrDefault()}).ToListAsync(ct);
            foreach(var group in members.GroupBy(m=>StaffLabel(m.Display,m.Email),StringComparer.OrdinalIgnoreCase)){
                foreach(var member in group){
                    var label=group.Count()>1?StaffLabel(null,member.Email):group.Key;
                    StaffLabels[member.Id]=label;
                    if(!string.IsNullOrWhiteSpace(member.Email))StaffLabels[member.Email]=label;
                }
            }
            if(Options.TryGetValue("staff",out var actors))Options["staff"]=actors.OrderBy(StaffText).ToArray();
            foreach(var tab in Tables.Values){
                var col=Array.FindIndex(tab.Headers,h=>h is "Actor" or "Staff" or "Cashier");
                if(col>=0)foreach(var row in tab.Rows)
                    if(row[col] is string user)row[col]=StaffText(user);
            }
        }
        if(view=="daily")Caption="Yesterday’s sales, collections and releases. Today’s arrivals, departures and housekeeping. Seven nights on the books starting today. "+Caption;
    }
}

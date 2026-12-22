using System.Text.Json;
using Microsoft.EntityFrameworkCore;
namespace RazorPagesMovie.Data;

public sealed record ActivityLine(DateTimeOffset Utc, Guid? Tenant, Guid? Hotel, string? Actor,
    string? Role, string? Page, string? Verb, string? Handler, int? RecordId, string? Action,
    string? Resource, int? Status, string? Correlation,string? Title=null)
{
    public static string Words(string name)=>System.Text.RegularExpressions.Regex.Replace(name,"(?<=[a-z])(?=[A-Z])"," ");
    public string Area=>Page switch {
        "/Reserve/Index"=>"Reservations","/Reserve/Create"=>"Quick booking","/Reserve/Builder"=>"Multi-room booking",
        "/Reserve/Delete"=>"Cancellation or no-show","/Reserve/Edit"=>"Reservation editor","/Reserve/Care"=>"Housekeeping",
        "/Reserve/Agreements"=>"Trade agreements","/Reserve/Day"=>"Daily reconciliation","/Billing/Index"=>"Billing",
        "/Staff"=>"Users & access","/Homepage/Index"=>"Dashboard","/Calender/CalenderView"=>"Calendar",
        "/Finalized/Index"=>"Finalized reservations","/FoodData/Index"=>"Food","/BeverageData/Index"=>"Beverages",
        _=>Words((Page??"System").Trim('/').Replace("/Index","").Replace("/"," · "))
    };
    public string Description {
        get {
            if(Title is {Length:>0})return Title;
            var handler=Handler??(Action is "handler" or "handler.denied"?Resource:null)??"";
            var task=handler switch {
                "OnPostBillFinalizedAsync"=>"Finalize invoice","OnPostDeletedddAsync"=>"Void charge",
                "OnPostCheckInAsync"=>"Check in","OnPostCheckOutAsync"=>"Check out",
                "OnPostAsync" or "OnGetAsync" or "OnGet" or "OnPost" or ""=>Area,
                _=>Area+" · "+Words(handler.Replace("OnPost","").Replace("OnGet","").Replace("Async",""))
            };
            if(Action=="handler.denied" || Status is 401 or 403)return "Access denied · "+task;
            if(Action=="exception" || Status>=400)return "Request failed · "+task;
            if(Action?.StartsWith("pending.")==true)return "Proposed change · "+Words(Resource?.Split('/')[0]??"record");
            if(Action=="save.completed")return "Database save · "+Area;
            if(Action=="handler")return "Started · "+task;
            if(Verb=="POST")return "Submitted · "+task;
            return (Status is >=300 and <400?"Redirected · ":"Viewed · ")+task;
        }
    }
    public string Reference=>Action=="committed" && !string.IsNullOrEmpty(Resource)?Resource:
        RecordId>0?$"Record #{RecordId}":Correlation is {Length:>=8}?$"Request {Correlation[..8]}":"—";
}

public sealed class HotelActivity
{
    public TimeZoneInfo Zone {get; private set;}=TimeZoneInfo.Utc;
    public DateOnly Day {get; private set;}
    public string Search {get; private set;}="";
    public string Person {get; private set;}="";
    public string Kind {get; private set;}="";
    public string? Warning {get; private set;}
    public Queue<(int Line,ActivityLine Item)> Rows {get;}=new();
    public sealed record ReceiptRef(Guid RequestId,string Label);
    private readonly Dictionary<Guid,string> receipts=new();
    private static Guid? Entry(ActivityLine a) =>
        a.Action=="committed" && a.Resource?.Split("Entry ").LastOrDefault() is string tail &&
        Guid.TryParseExact(tail,"N",out var id) ? id : null;

    public string DisplayReference(ActivityLine a)
    {
        if(Entry(a) is not Guid id)return a.Reference;
        return a.Reference.Replace($"Entry {id:N}",receipts.GetValueOrDefault(id,$"Entry {id.ToString("N")[..8]}"));
    }

    // Resolve only the visible page. No additional lookups in the payment write path.
    public async Task ResolveReceipts(RazorPagesMovieContext db)
    {
        var ids=Rows.Select(r=>Entry(r.Item)).OfType<Guid>().Distinct().ToArray();
        if(ids.Length==0 || db.Rights?.Owner!=true)return;
        var list=JsonSerializer.Serialize(ids);
        var matches=await db.Database.SqlQuery<ReceiptRef>($"""
            SELECT RequestId, CONCAT('Receipt R',Id) AS Label FROM dbo.StayReceipts
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
              AND RequestId IN (SELECT [value] FROM OPENJSON({list}))
            UNION ALL
            SELECT RequestId, CONCAT('Journal J',Id) AS Label FROM dbo.FinancialJournal
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
              AND RequestId IN (SELECT [value] FROM OPENJSON({list}))
            """).ToListAsync();
        foreach(var match in matches)receipts[match.RequestId]=match.Label;
    }

    private static readonly JsonSerializerOptions Options=new(JsonSerializerDefaults.Web);

    public async Task Read(IHostEnvironment env,RazorPagesMovieContext db,HttpRequest request,HistoryPager pager)
    {
        if(db.Rights?.Owner!=true || db.ActiveTenantId is not Guid tenant || db.ActiveHotelId is not Guid hotel)
            throw new UnauthorizedAccessException();
        Zone=RazorPagesMovie.Services.HotelClock.Zone(db.HotelTimeZoneId);
        var query=request.Query;
        Day=DateOnly.TryParseExact(query["day"].ToString(),"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out var date)?date:DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,Zone));
        Search=query["find"].ToString().Trim();
        if(Search.Length>100)Search=Search[..100];
        Kind=query["kind"].ToString();
        Person=query["person"].ToString();
        var matches=new List<(int Line,ActivityLine Item)>();
        if(Day.Year is <2 or >9998){Warning="Select a valid date.";return;}
        int line=0;
        var start=Day.ToDateTime(TimeOnly.MinValue);
        var first=start.Subtract(Zone.GetUtcOffset(start)).Date;
        var end=start.AddDays(1).AddTicks(-1);
        var last=end.Subtract(Zone.GetUtcOffset(end)).Date;
        for(var utcDay=first;utcDay<=last;utcDay=utcDay.AddDays(1))
        {
            await foreach(var json in Events(env,db,tenant,hotel,utcDay,request.HttpContext.RequestAborted))
            {
                line++;
                ActivityLine? a;
                try { a=JsonSerializer.Deserialize<ActivityLine>(json,Options); }
                catch(JsonException){Warning="Some log records could not be read.";continue;}
                if(a==null || a.Utc.UtcDateTime>pager.Snapshot || a.Tenant!=tenant || a.Hotel!=hotel || (Person!="" && a.Actor!=Person))continue;
                if(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(a.Utc,Zone).DateTime)!=Day)continue;
                bool match=Kind switch {
                    "confirmed"=>a.Action=="committed",
                    "changes"=>a.Action?.StartsWith("pending.")==true || a.Action=="save.completed",
                    "issues"=>a.Status>=400 || a.Action is "handler.denied" or "exception",
                    "writes"=>a.Action=="response" && a.Verb=="POST",
                    "all"=>true,
                    _=>a.Action is "committed" or "guest.mail" or "response" or "exception" or "handler.denied"
                };
                if(!match || !$"{a.Description} {a.Reference} {a.Role} {a.Page} {a.Handler} {a.RecordId} {a.Action} {a.Resource} {a.Correlation} {a.Actor}".Contains(Search,StringComparison.OrdinalIgnoreCase))continue;
                matches.Add((line,a));
            }
        }
        pager.SetTotal(matches.Count);
        foreach(var row in matches.OrderByDescending(x=>x.Item.Utc).ThenByDescending(x=>x.Line)
            .Skip(pager.Offset).Take(pager.Size)) Rows.Enqueue(row);
    }

    private async IAsyncEnumerable<string> Events(IHostEnvironment env,RazorPagesMovieContext db,
        Guid tenant,Guid hotel,DateTime day,[System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        // Preserve access to the old daily files and any records written during SQL outages.
        var file=Path.Combine(env.ContentRootPath,"App_Data","audit",day.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)+".jsonl");
        using var legacy=Legacy(file).GetEnumerator();
        while(true)
        {
            try { if(!legacy.MoveNext())break; }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                Warning="Some local audit records could not be read.";
                break;
            }
            yield return legacy.Current;
        }
        var until=day.AddDays(1);
        var rows=db.Database.SqlQuery<string>($"""
            SELECT Document AS [Value] FROM dbo.AuditEvents
            WHERE TenantId={tenant} AND HotelId={hotel} AND AtUtc>={day} AND AtUtc<{until}
            ORDER BY AtUtc,Id
            """);
        await foreach(var row in rows.AsAsyncEnumerable().WithCancellation(token))yield return row;
    }

    private static IEnumerable<string> Legacy(string file)
    {
        if(!File.Exists(file))yield break;
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        using var reader=new StreamReader(stream);
        while(reader.ReadLine() is {} json)yield return json;
    }
}

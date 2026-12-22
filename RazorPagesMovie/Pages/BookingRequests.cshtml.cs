using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using System.Text.Json;
using Keeper.Direct;
using System.Data;

namespace RazorPagesMovie.Pages;

public sealed record BookingPolicyForm(DirectPolicy Policy);

public sealed partial class BookingRequestsModel(RazorPagesMovieContext db,DirectDesk desk):PageModel
{
    public string PreviewHtml(DirectEvent e)
    {
        if(!ShowSimulator || Journey?.Simulation!=true || !e.ActionName.StartsWith("Preview · "))return "";
        var parts=e.Detail.Split('\n',4);
        if(parts.Length!=4)return "";
        return HotelEmail.Render(new RazorPagesMovie.Pages.Billing.IndexModel.Letter(
            "direct",parts[1].Replace("Subject: ",""),HotelName,parts[3],parts[0].Replace("To: ","")),
            0,db.Staff?.State.Mail.Signature);
    }
    public bool CanSimulate => Can("review") && Can("policy") && LocalSimulator.Allowed(HttpContext);
    public bool BookingEmailEnabled=>HttpContext.RequestServices.GetRequiredService<MailQueue>().CustomerEnabled(db.Staff?.State.Mail);
    public bool Customer { get; private set; }
    public sealed record GuestInput(Selection? Stay,Visitor? Guest,int Version=0);
    public async Task<IActionResult> OnPostCustomerAsync(string op,[FromBody] GuestInput? input)
    {
        if(!CanSimulate)return NotFound();
        Response.Headers.CacheControl="no-store";
        var key=Request.Headers["Idempotency-Key"].ToString();
        if(input==null || !Contract.ValidKey(key) || op is not ("availability/search" or "quotes" or
            "booking-requests" or "booking-requests/retrieve" or "booking-requests/accept"))return BadRequest();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await desk.Lock();
            var digest=DirectRecord.Hash($"customer:{db.ActiveTenantId}:{db.ActiveHotelId}:{db.Actor}:{key}");
            var result=await desk.Public(new Command(op,digest,input.Stay,input.Guest,input.Version),simulation:true,customer:true);
            await tx.CommitAsync();
            return new JsonResult(result.Data,Contract.Json){StatusCode=result.Status};
        }
        catch(PricingUnavailable){return StatusCode(409);}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){return StatusCode(409);}
    }
    public bool ShowSimulator {get;private set;}
    public DirectRecord? Journey {get;private set;}
    public string HotelName {get;private set;}="";
    public DateOnly FirstDate {get;private set;}
    public Dictionary<string,string> Choices {get;private set;}=new();
    const string SessionName="Keeper.LocalJourney";
    string SessionKey()
    {
        if(!Request.Cookies.TryGetValue(SessionName,out var secret) || !Contract.ValidKey(secret))
        {
            secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            Response.Cookies.Append(SessionName,secret,new CookieOptions{HttpOnly=true,Secure=Request.IsHttps,
                SameSite=SameSiteMode.Strict,Path="/BookingRequests",MaxAge=TimeSpan.FromHours(8)});
        }
        return DirectRecord.Hash($"{db.ActiveTenantId}:{db.ActiveHotelId}:{db.Actor}:{secret}");
    }

    async Task<DirectRecord?> LocalRecord(string key)
    {
        var doc=await db.Database.SqlQuery<string>($"""
            SELECT Document AS [Value] FROM dbo.BookingRequests
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND SecretHash={key}
            """).SingleOrDefaultAsync();
        var record=doc==null?null:JsonSerializer.Deserialize<DirectRecord>(doc);
        return record?.Simulation==true?record:null;
    }

    async Task<IActionResult> SimulatorPage()
    {
        if(!CanSimulate)return NotFound();
        Response.Headers.CacheControl="no-store";
        ShowSimulator=true;
        HotelName=await desk.Name();
        FirstDate=DateOnly.FromDateTime(ReservationBookingGuard.HotelToday(db)).AddDays(Math.Max(1,Policy.NoticeDays));
        Journey=await LocalRecord(SessionKey());
        if(Journey!=null)History=await desk.Events(Journey.Ref);
        else if(Policy.Enabled)
        {
            var result=await desk.Public(new("availability/search",SessionKey()),simulation:true);
            foreach(var t in JsonSerializer.SerializeToElement(result.Data).GetProperty("types").EnumerateArray())
                Choices[t.GetProperty("Code").GetString()!]=t.GetProperty("name").GetString()!;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSimulateAsync(string step,string? reference,int version,DateOnly? arrival,
        DateOnly? departure,string? room,int adults,int quantity,string? ages,string? notes)
    {
        if(!CanSimulate)return NotFound();
        if(step=="reset")
        {
            Response.Cookies.Delete(SessionName,new CookieOptions{Path="/BookingRequests"});
            return RedirectToPage(new{simulator=true});
        }
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await desk.Lock();
            var key=SessionKey();
            var current=await LocalRecord(key);
            var policy=await desk.Policy();
            if(!policy.Enabled || policy.VerifyEmail)throw new PricingUnavailable("Enable direct requests and turn off email verification in the local test policy.");
            Command command;
            if(step=="quote" && current==null && arrival.HasValue && departure.HasValue && room!=null &&
                quantity>=1 && quantity<=policy.Rooms && ages?.Length is not >40)
            {
                var children=(ages??"").Split(',',StringSplitOptions.RemoveEmptyEntries)
                    .Select(x=>int.TryParse(x,out var n)?n:-1).ToArray();
                var rooms=Enumerable.Repeat(new RoomChoice(room,adults,children),quantity).ToArray();
                command=new("quotes",key,new Selection(arrival.Value,departure.Value,policy.Currency,rooms));
            }
            else if(current!=null && current.Ref==reference && current.Version==version)
            {
                command=step switch {
                    "hold"=>new("holds",key),
                    "submit"=>new("booking-requests",key,Guest:new Visitor("Test Guest "+current.Ref[..6],
                        $"test-{current.Ref}@example.invalid","0000000000",notes??"")),
                    "accept"=>new("booking-requests/accept",key,Version:version),
                    _=>throw new PricingUnavailable("Unknown simulator action.")
                };
            }
            else throw new PricingUnavailable("Check your dates or refresh to see the latest offer.");
            var result=await desk.Public(command,simulation:true);
            if(result.Status!=200)throw new PricingUnavailable("Request unavailable. Check the hotel policy and try again.");
            await tx.CommitAsync();
        }
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)||ex is DbUpdateConcurrencyException)
        {Notice="Availability changed. Refresh your request.";}
        return RedirectToPage(new{simulator=true});
    }

    [BindProperty] public DirectPolicy Policy {get;set;}=new();
    public List<DirectRecord> All {get;private set;}=[];
    public List<DirectRecord> Results {get;private set;}=[];
    public List<DirectEvent> History {get;private set;}=[];
    public DirectRecord? Selected {get;private set;}
    public string Availability {get;private set;}="";
    [TempData] public string? Notice {get;set;}
    public bool Owner=>db.Rights?.Owner==true;
    public bool Can(string action)=>db.Rights?.Has("direct."+action)==true;
    public string[] Types {get;private set;}=[];
    public int PageNumber {get;private set;}
    public async Task<IActionResult> OnGetAsync(string? reference,string? status,string? search,DateTime? from,DateTime? to,int index=1,bool simulator=false,bool customer=false)
    {
        if(!Can("review"))return Forbid();
        Policy=await desk.Policy();
        if(customer)
        {
            if(!CanSimulate)return NotFound();
            Response.Headers.CacheControl="no-store";
            Customer=true;
            return Page();
        }
        if(simulator)return await SimulatorPage();
        from??=DateTime.UtcNow.Date.AddDays(-30);
        to??=DateTime.UtcNow.Date;
        if(to<from || to>new DateTime(9998,12,31) || (to-from).Value.TotalDays>366)return BadRequest();
        var until=to.Value.Date.AddDays(1);
        var rows=await db.Database.SqlQuery<string>($"""
            SELECT Document AS [Value] FROM dbo.BookingRequests WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND GuestHash IS NOT NULL AND JSON_VALUE(Document,'$.Submitted') IS NOT NULL
            AND Created>={from} AND Created<{until} ORDER BY Created DESC,Ref
            """).ToListAsync();
        All=rows.Select(x=>JsonSerializer.Deserialize<DirectRecord>(x)!).ToList();
        var now=DateTime.UtcNow;
        Results=All.Where(r=>(string.IsNullOrWhiteSpace(status)||r.State==status ||
            status=="Attention" && (r.State is "PendingApproval" or "AwaitingAdvancePayment") && r.Deadline>now ||
            status=="Due" && r.Active() && r.Deadline>now && r.Deadline<=now.AddHours(2)) &&
            $"{r.Ref} {r.Guest?.Name} {r.Guest?.Email}".Contains(search?.Trim()??"",StringComparison.OrdinalIgnoreCase)).ToList();
        if(status is "Attention" or "Due" or "PendingApproval" or "AwaitingAdvancePayment")
            Results=Results.OrderBy(r=>r.Deadline).ToList();
        PageNumber=Math.Clamp(index,1,Math.Max(1,(Results.Count+19)/20));
        if(reference!=null)
        {
            Selected=await desk.Find(reference);
            if(Selected?.Submitted==null)return NotFound();
            History=await desk.Events(reference);
            if(Selected.Active()){
                Types=await db.AccommodationTypes.Where(t=>!t.Retired).Select(t=>t.Code).ToArrayAsync();
                try{
                    var latest=await desk.Price(Selected.Current.Stay,Policy,Selected.Hold);
                    Availability=latest.Conditions()==Selected.Current.Conditions()?"Available now · checked again at confirmation":
                        $"Terms changed · {latest.Stay.Currency} {latest.Quote.Total:N2}. Send a revised offer.";
                }catch(PricingUnavailable){Availability="Unavailable under current rules. Offer different dates or rooms, or decline.";}
            }
        }
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(string operation,string? reference,int version,string? reason,
        DateOnly? arrival,DateOnly? departure,string[] types,decimal? amount,string? method,string? evidence,
        DateTime? day,decimal rate=0)
    {
        if(!Can("review"))return Forbid();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await desk.Lock();
            if(operation=="policy"){
                if(!ModelState.IsValid)throw new PricingUnavailable("Review the policy fields.");
                await desk.Configure(Policy);
                Notice="Booking policy saved.";
            }
            else
            {
                if(reference==null)return BadRequest();
                Selection? proposed=null;
                if(operation=="revise"){
                    var r=await desk.Find(reference);
                    if(r==null || arrival==null || departure==null || types.Length!=r.Current.Stay.Rooms.Length)return BadRequest();
                    proposed=r.Current.Stay with {Arrival=arrival.Value,Departure=departure.Value,
                        Rooms=r.Current.Stay.Rooms.Select((x,i)=>x with{Type=types[i]}).ToArray()};
                }
                var paid=operation=="verify"?new BookingPayment(amount??0,method??"",evidence,day,false,rate):null;
                await desk.Act(reference,version,operation,reason,proposed,paid);
                Notice="Request updated. Check the timeline for delivery status.";
            }
            await tx.CommitAsync();
        }
        catch(UnauthorizedAccessException){return Forbid();}
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(FinanceError){Notice="Payment could not be verified. Check the shift, business date, amount and rate. No booking was confirmed.";}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex) || ex is DbUpdateConcurrencyException)
        {Notice="Inventory or request changed. Review before trying again.";}
        if(operation=="policy" && db.Rights?.Owner==true){
            TempData["BookingPolicyNotice"]=Notice;
            Notice=null;
            return RedirectToPage("/PropertySettings",new {tab="online"});
        }
        return RedirectToPage(new {reference});
    }
}

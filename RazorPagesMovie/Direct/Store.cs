using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using System.Text.Json;
using Keeper.Direct;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using static RazorPagesMovie.Services.DirectRecord;

namespace RazorPagesMovie.Services;

public record DirectEvent(DateTime AtUtc,string Actor,string ActionName,string Detail,string? Delivery);
public record DirectMail(string Title,string To,string Text,string Ref);
public sealed partial class DirectDesk(RazorPagesMovieContext db,MailQueue mail)
{
    Guid T=>db.ActiveTenantId??throw new UnauthorizedAccessException();
    Guid H=>db.ActiveHotelId??throw new UnauthorizedAccessException();
    internal static string Json(object x)=>JsonSerializer.Serialize(x);
    public async Task Lock()
    {
        if(db.Database.CurrentTransaction?.GetDbTransaction().IsolationLevel!=IsolationLevel.Serializable)
            throw new InvalidOperationException("Serializable scope required");
        var resource="desk-"+T+"-"+H;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @rc int;
            EXEC @rc=sys.sp_getapplock @Resource={resource},@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=4000;
            IF @rc<0 THROW 51000,'Inventory busy',1;
            """);
    }
    public async Task<DirectPolicy> Policy()
    {
        var doc=await db.Database.SqlQuery<string>($"SELECT Document AS [Value] FROM dbo.DirectPolicies WHERE TenantId={T} AND HotelId={H}").SingleOrDefaultAsync();
        return doc==null?new():JsonSerializer.Deserialize<DirectPolicy>(doc)!;
    }
    public async Task Configure(DirectPolicy policy)
    {
        Allow("policy");
        policy.Validate();
        var json=Json(policy);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.DirectPolicies SET Document={json} WHERE TenantId={T} AND HotelId={H};
            IF @@ROWCOUNT=0 INSERT dbo.DirectPolicies(TenantId,HotelId,Document) VALUES({T},{H},{json});
            """);
        await db.Staff!.Audit("Direct booking policy",policy.Mode,policy.Enabled?"Enabled for configured site":"Disabled");
    }
    public async Task<string> Name()=>await db.Set<Hotel>().Where(h=>h.TenantId==T&&h.Id==H).Select(h=>h.Name).SingleAsync();
    public async Task<DirectRecord?> Find(string reference)
    {
        var json=await db.Database.SqlQuery<string>($"SELECT Document AS [Value] FROM dbo.BookingRequests WHERE TenantId={T} AND HotelId={H} AND Ref={reference}").SingleOrDefaultAsync();
        return json==null?null:JsonSerializer.Deserialize<DirectRecord>(json);
    }
    public async Task<List<DirectEvent>> Events(string reference)
    {
        Allow("review");
        return await db.Database.SqlQuery<DirectEvent>($"""
            SELECT e.AtUtc,e.Actor,e.ActionName,e.Detail,m.State AS Delivery FROM dbo.DirectEvents e
            LEFT JOIN dbo.EmailDeliveries m ON m.JobId=e.MailId AND m.HotelId=e.HotelId AND m.TenantId=e.TenantId
            WHERE e.TenantId={T} AND e.HotelId={H} AND e.Ref={reference} ORDER BY e.Id DESC
            """).ToListAsync();
    }
    async Task Save(DirectRecord r,string? key=null)
    {
        var previous=r.Version++;
        var data=Json(r);
        string? guest=r.Guest==null?null:Hash(r.Guest.Email.ToUpperInvariant());
        if(key!=null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.BookingRequests(TenantId,HotelId,Ref,SecretHash,Created,Deadline,Status,Revision,Document)
                VALUES({T},{H},{r.Ref},{key},SYSUTCDATETIME(),{r.Deadline},{r.State},{r.Version},{data})
                """);
        else if(await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.BookingRequests SET Document={data},Deadline={r.Deadline},Status={r.State},Stay={r.StayId},
            Revision={r.Version},GuestHash={guest} WHERE TenantId={T} AND HotelId={H} AND Ref={r.Ref} AND Revision={previous}
            """)!=1)throw new DbUpdateConcurrencyException();
    }
    async Task Log(DirectRecord r,string action,string detail="",Guid? mailId=null)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.DirectEvents(TenantId,HotelId,Ref,Actor,ActionName,Detail,MailId)
            VALUES({T},{H},{r.Ref},{db.Actor},{action},{detail},{mailId})
            """);
        ActivityCommit.Add(db,action,"Request "+r.Ref);
    }
    async Task Send(DirectRecord r,string action,string text="",bool manual=false,string? recipient=null)
    {
        var p=await Policy();
        var to=recipient??r.Guest!.Email;
        if(!r.Simulation && (!mail.Live || db.Staff?.State.Mail.Enabled!=true || !manual && !p.Automatic))
        {
            await Log(r,action+" · email disabled");
            return;
        }
        var hotel=await Name();
        var o=r.Current;
        var summary=$"{r.Ref} · {o.Stay.Arrival:yyyy-MM-dd} – {o.Stay.Departure:yyyy-MM-dd}\n{string.Join(", ",o.Quote.Lines.Select(l=>l.Name))}\nTotal: {o.Stay.Currency} {o.Quote.Total:N2}";
        var body=$"Dear {((recipient==null)?r.Guest!.Name:"reservations team")},\n\n{action}\n{text}\n{summary}\nStatus: {r.Label()}\n";
        if(r.State=="AwaitingAdvancePayment")body+=$"Required: {o.Stay.Currency} {r.Due:N2} by {r.Deadline:u}\n";
        if(r.State=="Offered")body+=$"Offer {r.Version} · respond before {r.Deadline:u}\n{o.Policy.Cancellation}\n";
        body+=$"\n{o.Policy.Instructions}\nKind regards,\n{hotel}\n{p.Contact}";
        if(r.Simulation && r.CustomerMail && mail.CustomerEnabled(db.Staff?.State.Mail))
        {
            if(recipient!=null)body+=$"\n\nGuest: {r.Guest!.Name}\nEmail: {r.Guest.Email}\nPhone: {r.Guest.Phone}";
            var delivery=await mail.EnqueueDirect(db,new(action+" – "+hotel,to,body,r.Ref),r.Version,customer:true);
            await Log(r,action,action=="Message from reservations"?text:"",delivery);
            return;
        }
        if(r.Simulation)
        {
            await Log(r,"Preview · "+action,$"To: {to}\nSubject: {action} – {hotel}\n\n{body}");
            return;
        }
        var id=await mail.EnqueueDirect(db,new(action+" – "+hotel,to,body,r.Ref),r.Version);
        await Log(r,action,action=="Message from reservations"?text:"",id);
    }
    public async Task<Offer> Price(Selection s,DirectPolicy p,Guid? hold=null)
    {
        p.Check(s,DateOnly.FromDateTime(ReservationBookingGuard.HotelToday(db)));
        var types=await db.AccommodationTypes.Where(t=>!t.Retired).ToDictionaryAsync(t=>t.Code,t=>t.Id);
        var adults=s.Rooms.Sum(x=>x.Adults);
        int a=1,c=adults+1;
        var lines=s.Rooms.Select(x=>{
            var slots=Enumerable.Range(a,x.Adults).Concat(Enumerable.Range(c,x.Children.Length)).ToArray();
            a+=x.Adults;c+=x.Children.Length;
            return new DeskLine(types.GetValueOrDefault(x.Type),null,null,slots);
        }).ToArray();
        var req=new DeskRequest(s.Arrival.ToDateTime(default),s.Departure.ToDateTime(default),adults,
            s.Rooms.SelectMany(x=>x.Children).ToArray(),0,s.Currency,lines,Sale:new SaleInput("HOTELWEBSITE"));
        var q=await new SourcePricing(db).Apply((await DeskSearch.Load(db,req,hold)).Build(lines));
        if(q.Total<=0 || q.Lines.Any(l=>l.Exceptions.Length!=0) ||
          await ReservationBookingGuard.HasConflictAsync(db,q.Lines.Select(l=>l.Physical).ToList(),req.Arrival,req.Departure,claimed:hold))
            throw new PricingUnavailable("No matching availability. Offer different rooms or dates, or decline.");
        return new(s,q,p,DateTime.UtcNow,DateTime.UtcNow.AddMinutes(15));
    }
    async Task<Offer> Refresh(DirectRecord r,DirectPolicy p)
    {
        var next=await Price(r.Current.Stay,p,r.Hold);
        if(next.Conditions()!=r.Current.Conditions())throw new PricingUnavailable("Terms or rates changed. Send a revised offer for guest acceptance.");
        return next;
    }
    async Task Release(DirectRecord r)
    {
        if(r.Hold is not Guid token)return;
        await db.Holds.Where(x=>x.Token==token && x.ReleasedUtc==null).ExecuteUpdateAsync(u=>u.SetProperty(h=>h.ReleasedUtc,DateTime.UtcNow));
        r.Hold=null;
    }
    async Task Block(DirectRecord r,Offer offer,DateTime until)
    {
        await Release(r);
        var count=await db.Holds.CountAsync(x=>x.Actor=="direct-hold"&&x.ReleasedUtc==null&&x.ExpiresUtc>DateTime.UtcNow);
        if(count+offer.Quote.Lines.Length>offer.Policy.HoldLimit)throw new PricingUnavailable("Temporary hold limit reached.");
        r.Hold=Guid.NewGuid();
        foreach(var line in offer.Quote.Lines)
            db.Holds.Add(new InventoryHold{RoomId=line.Physical,Actor="direct-hold",Token=r.Hold.Value,
                Start=offer.Quote.Request.Arrival,End=offer.Quote.Request.Departure,ExpiresUtc=until});
        await db.SaveChangesAsync();
    }
}

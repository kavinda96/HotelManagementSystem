using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public record Contact([property:Required,StringLength(100)]string Name,[property:Required,StringLength(20)]string Document,
    [property:Required,StringLength(200)]string Address,[property:Required,StringLength(100)]string Country,
    [property:Required,Phone,StringLength(40)]string Mobile,[property:EmailAddress,StringLength(254)]string? Email);
public record Ticket(Guid Id,DateTime ExpiresUtc,DeskQuote Quote);
public record Decision(Guid QuoteId,Guid LineId,string RuleCode,string OriginalRule,string RequestedValue,
    string DecisionName,string Actor,string Reason,DateTime RecordedUtc,DateTime BusinessDate,
    int PolicyVersion,DateTime ExpiresUtc,string Stage,string TypeName,string LineTotal,string Currency,
    string Arrival,string Departure,int Beds,int Cots,int Ceiling,bool SeparateApprover);
public record BookingPayment(decimal Amount,string Method,string? Reference,DateTime? Day,bool StartShift=false,decimal Rate=0);
public record Receipt(string State,DateTime ExpiresUtc,int? ReservationId=null);

public sealed class DeskBooking(RazorPagesMovieContext db)
{
    private record Row(string Actor,string Document,string State,DateTime ExpiresUtc,Guid? HoldToken,int? ReservationId,string? CommandHash);
    private static PricingUnavailable Changed()=>new("Quote expired or changed. Review the party and prices and quote again.");

    public async Task<Ticket> Quote(DeskRequest request)
    {
        var (t,h)=DeskPolicy.Scope(db);
        request=request with {Sale=request.Sale??new SaleInput()};
        var quote=await new SourcePricing(db).Apply((await DeskSearch.Load(db,request)).Build(request.Lines));
        var id=Guid.NewGuid();
        var expires=DateTime.UtcNow.AddMinutes(15);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.DeskQuotes(TenantId,HotelId,Id,Actor,ExpiresUtc,Document,State)
            VALUES({t},{h},{id},{db.Actor},{expires},{JsonSerializer.Serialize(quote)},'Quoted')
            """);
        return new(id,expires,quote);
    }

    // Take the same property lock before inventory reads in competing confirmation paths.
    // SQL Server releases it on commit or rollback, including validation failures.
    internal static async Task LockInventory(RazorPagesMovieContext db)
    {
        var (t,h)=DeskPolicy.Scope(db);
        var resource="desk-"+t+"-"+h;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result=sys.sp_getapplock @Resource={resource},@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=5000;
            IF @result<0 THROW 51000,'Inventory busy',1;
            """);
    }

    internal static async Task Expire(RazorPagesMovieContext db)
    {
        var (t,h)=DeskPolicy.Scope(db);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.DeskQuotes SET State='Expired' WHERE TenantId={t} AND HotelId={h}
              AND State IN ('Quoted','Held') AND ExpiresUtc<=SYSUTCDATETIME();
            DELETE c FROM dbo.DeskClaims c INNER JOIN dbo.DeskQuotes q ON q.Id=c.QuoteId AND q.TenantId=c.TenantId
              AND q.HotelId=c.HotelId WHERE c.TenantId={t} AND c.HotelId={h} AND q.State IN ('Released','Expired');
            """);
    }

    private async Task<Row> Read(Guid id,bool manager=false)
    {
        var (t,h)=DeskPolicy.Scope(db);
        var row=await db.Database.SqlQuery<Row>($"""
            SELECT Actor,Document,State,ExpiresUtc,HoldToken,ReservationId,CommandHash
            FROM dbo.DeskQuotes WITH(UPDLOCK) WHERE TenantId={t} AND HotelId={h} AND Id={id}
            """).SingleOrDefaultAsync();
        if (row==null || (manager ? !db.CanManageProperty : row.Actor!=db.Actor)) throw Changed();
        return row;
    }

    public async Task<Decision[]> Audit(Guid? id=null)
    {
        var (t,h)=DeskPolicy.Scope(db);
        var manager=db.CanManageProperty;
        return await db.Database.SqlQuery<Decision>($"""
            SELECT d.QuoteId,d.LineId,d.RuleCode,d.OriginalRule,d.RequestedValue,d.Decision AS DecisionName,
                d.Actor,d.Reason,d.RecordedUtc,d.BusinessDate,d.PolicyVersion,q.ExpiresUtc,
                CASE WHEN q.State='Quoted' AND q.ExpiresUtc<=SYSUTCDATETIME() THEN 'Expired' ELSE q.State END AS Stage,
                item.TypeName,item.LineTotal,JSON_VALUE(q.Document,'$.Request.Currency') AS Currency,
                JSON_VALUE(q.Document,'$.Request.Arrival') AS Arrival,JSON_VALUE(q.Document,'$.Request.Departure') AS Departure,
                item.Beds,item.Cots,item.Ceiling,item.SeparateApprover FROM dbo.DeskDecisions d JOIN dbo.DeskQuotes q
                ON q.TenantId=d.TenantId AND q.HotelId=d.HotelId AND q.Id=d.QuoteId
                CROSS APPLY OPENJSON(q.Document,'$.Lines') WITH(LineId uniqueidentifier, TypeName nvarchar(400) '$.Name',
                    LineTotal nvarchar(64) '$.Total', Beds int '$.Input.Beds', Cots int '$.Input.Cots', Ceiling int, SeparateApprover bit) item
                WHERE item.LineId=d.LineId AND d.TenantId={t} AND d.HotelId={h} AND ({manager}=1 OR q.Actor={db.Actor})
            """).Where(d=>id==null || d.QuoteId==id).OrderByDescending(d=>d.RecordedUtc).Take(id==null?200:1500).ToArrayAsync();
    }

    public async Task Decide(Guid id,Guid line,string rule,string decision,string reason)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if (decision is not ("Requested" or "Approved" or "Rejected") ||
            string.IsNullOrWhiteSpace(reason) || reason.Length>400) throw new PricingUnavailable("Enter a decision and reason (1–400 characters).");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var row=await Read(id,decision!="Requested");
        var q=JsonSerializer.Deserialize<DeskQuote>(row.Document)!;
        var offer=q.Lines.SingleOrDefault(l=>l.LineId==line)??throw Changed();
        var issue=offer.Exceptions.SingleOrDefault(e=>e.Rule==rule)??throw Changed();
        if (decision!="Requested" && (offer.SeparateApprover || db.Rights!=null) && row.Actor==db.Actor)
            throw new PricingUnavailable("A different authorised manager must review this request.");
        if (decision=="Approved")
        {
            var reviewed=await new SourcePricing(db).Apply((await DeskSearch.Load(db,q.Request)).Build(q.Request.Lines,q.Lines));
            if (JsonSerializer.Serialize(reviewed)!=JsonSerializer.Serialize(q)) throw Changed();
        }
        var previous=(await Audit(id)).Where(d=>d.LineId==line && d.RuleCode==rule).ToArray();
        if (row.State!="Quoted" || row.ExpiresUtc<=DateTime.UtcNow || q.Request.CommercialOnly ||
            (decision=="Requested" ? previous.Length!=0 : previous.Length!=1 || previous[0].DecisionName!="Requested"))
            throw Changed();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.DeskDecisions(TenantId,HotelId,QuoteId,LineId,RuleCode,PolicyVersion,Decision,OriginalRule,
              RequestedValue,Reason,Actor,BusinessDate)
            VALUES({t},{h},{id},{line},{rule},{offer.Version},{decision},{issue.Original},{issue.Requested},
              {reason},{db.Actor},{ReservationBookingGuard.HotelToday(db)})
            """);
        await tx.CommitAsync();
    }

    private async Task Verify(Guid id,DeskQuote q,Guid? token)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if (q.Request.CommercialOnly) throw new PricingUnavailable("Obtain an availability-backed quote first.");
        var check=await new SourcePricing(db).Apply((await DeskSearch.Load(db,q.Request,token)).Build(q.Request.Lines,q.Lines));
        if (JsonSerializer.Serialize(check)!=JsonSerializer.Serialize(q)) throw Changed();
        if (await ReservationBookingGuard.HasConflictAsync(db,q.Lines.Select(l=>l.Physical).ToList(),
            q.Request.Arrival,q.Request.Departure,claimed:token)) throw Changed();
        if (!q.Lines.Any(l=>l.Exceptions.Length>0)) return;
        var approvals=(await Audit(id)).Where(d=>d.DecisionName=="Approved").ToArray();
        var users=await db.Set<HotelMembership>().Where(m=>m.TenantId==t && m.HotelId==h && m.IsActive &&
            (db.Rights!=null || db.UserClaims.Any(c=>c.UserId==m.UserId && c.ClaimType=="hotel:manage" && c.ClaimValue==h.ToString("D"))))
            .Select(m=>m.UserId).ToListAsync();
        if(db.Staff is { } staff)
            foreach(var user in users.ToArray())
                if(!await staff.Authorized(user,"occupancy"))users.Remove(user);
        foreach(var line in q.Lines)
        foreach(var rule in line.Exceptions)
            if (!approvals.Any(a=>a.LineId==line.LineId && a.RuleCode==rule.Rule && users.Contains(a.Actor)))
                throw new PricingUnavailable("Each exception needs current manager approval. Review the decision history.");
    }

    internal async Task HoldRooms(Guid id,Guid token,DateTime expiry,DeskQuote q,string document)
    {
        var (t,h)=DeskPolicy.Scope(db);
        var r=q.Request;
        var rooms=q.Lines.Select(l=>l.Physical);
        foreach(var room in rooms)
                    db.Holds.Add(new InventoryHold {Token=token,Actor=db.Actor,RoomId=room,Start=r.Arrival,End=r.Departure,ExpiresUtc=expiry});
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.DeskClaims(TenantId,HotelId,RoomId,ServiceDate,QuoteId,LineId,Exact)
                    SELECT {t},{h},l.Physical,n.[Date],{id},l.LineId,CASE WHEN l.Room IS NULL THEN 0 ELSE 1 END
                    FROM OPENJSON({document},'$.Lines') WITH(Physical int,LineId uniqueidentifier,Room int '$.Input.Room',Nights nvarchar(max) AS JSON) l
                    CROSS APPLY OPENJSON(l.Nights) WITH([Date] date) n
                    """);
    }

    public async Task<Guid> Block(string label,DateTime start,DateTime end,DateTime cutoffUtc,
        string currency,int adults,int[] units)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(!db.CanManageProperty) throw new UnauthorizedAccessException();
        if(start<=ReservationBookingGuard.HotelToday(db) || end<=start || (end-start).Days>366 || string.IsNullOrWhiteSpace(label) || label.Length>100 || units.Length is <2 or >100 ||
            units.Distinct().Count()!=units.Length || adults is <1 or >100 ||
            cutoffUtc<=DateTime.UtcNow || cutoffUtc>TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(start,DateTimeKind.Unspecified),TimeZoneInfo.FindSystemTimeZoneById(db.HotelTimeZoneId!)))
            throw new PricingUnavailable("Select two or more rooms and a future hotel cutoff by the start of arrival day.");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await Expire(db);
        if(await ReservationBookingGuard.HasConflictAsync(db,units.ToList(),start,end)) throw Changed();
        var mapped=await db.AccommodationUnits.Where(x=>units.Contains(x.RoomId) && !x.Retired)
            .ToDictionaryAsync(x=>x.RoomId,x=>x.TypeId);
        var block=Guid.NewGuid();
        var request=new DeskRequest(start,end,adults,[],0,currency,[]);
        var search=await DeskSearch.Load(db,request);
        foreach(var room in units.Order())
        {
            if(!mapped.TryGetValue(room,out var type)) throw Changed();
            DeskLine line=new(type,room,null,Enumerable.Range(1,adults).ToArray());
            var q=search.Build([line]);

            if(q.Lines.Any(x=>x.Exceptions.Length>0)) throw new PricingUnavailable("Group rooms must meet occupancy rules.");
            var id=Guid.NewGuid();
            var token=Guid.NewGuid();
            var document=JsonSerializer.Serialize(q);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.DeskQuotes(TenantId,HotelId,Id,Actor,ExpiresUtc,Document,State,HoldToken)
                VALUES({t},{h},{id},{db.Actor},{cutoffUtc},{document},'Held',{token});
                INSERT dbo.GroupPicks(TenantId,HotelId,QuoteId,BlockId,Label,CutoffUtc)
                VALUES({t},{h},{id},{block},{label.Trim()},{cutoffUtc});
                """);
            await HoldRooms(id,token,cutoffUtc,q,document);
        }
        await tx.CommitAsync();
        return block;
    }

    public async Task<Receipt> Execute(Guid id,string action,Contact? contact=null,TentativeInput? tentative=null,DateTime? extendTo=null,BookingPayment? advance=null)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if (action is not ("hold" or "release" or "confirm" or "tentative" or "extend")) throw Changed();
        if (action=="tentative" && (tentative==null || string.IsNullOrWhiteSpace(tentative.Guest) ||
            tentative.Guest.Length>100 || string.IsNullOrWhiteSpace(tentative.ContactInfo) ||
            tentative.ContactInfo.Length>180 || string.IsNullOrWhiteSpace(tentative.Reason) || tentative.Reason.Length>250))
            throw new PricingUnavailable("Enter guest name, phone or email and a reason for the tentative booking.");
        if (action=="confirm" && (contact==null || !Validator.TryValidateObject(contact,new ValidationContext(contact),null,true)))
            throw new PricingUnavailable("Review the contact name, identity document, address, country, phone and email.");
        if(advance!=null)
        {
            if(action!="confirm" || !(db.Rights?.Money("Deposit")??StaffPolicy.Billing(db.Access,"OnGetAsync")))
                throw new UnauthorizedAccessException();
            if(advance.Amount<=0 || advance.Amount!=decimal.Round(advance.Amount,2) ||
               advance.Method is not ("Cash" or "Card" or "Bank") || advance.Reference?.Length>120)
                throw new FinanceError("Check the advance amount, payment method and reference.");
        }
        var payload=advance==null?JsonSerializer.SerializeToUtf8Bytes(new {id,contact})
            :JsonSerializer.SerializeToUtf8Bytes(new {id,contact,advance,db.Actor});
        var hash=Convert.ToHexString(SHA256.HashData(payload));
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await LockInventory(db);
        await Expire(db);
        var row=await Read(id);
        var expiry=DateTime.SpecifyKind(row.ExpiresUtc,DateTimeKind.Utc);
        if ((action=="confirm" && row.State=="Confirmed" && row.CommandHash==hash) ||
            (action=="hold" && row.State=="Held") || (action=="release" && row.State=="Released"))
            return new(row.State,expiry,row.ReservationId);
        if (row.State!=(action is "hold" or "tentative"?"Quoted":"Held") || expiry<=DateTime.UtcNow) throw Changed();
        var q=JsonSerializer.Deserialize<DeskQuote>(row.Document)!;
        var r=q.Request;
        var rooms=q.Lines.Select(l=>l.Physical).ToList();
        var token=row.HoldToken??Guid.NewGuid();
        var pending=new TentativeStays(db);
        var prior=action is "hold" or "tentative" ? null : await pending.Mine().SingleOrDefaultAsync(x=>x.QuoteId==id);
        int? booking=null;
        if (action=="release")
        {
            if (!await new RoomHolds(db).Release(token)) throw Changed();
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.DeskClaims WHERE TenantId={t} AND HotelId={h} AND QuoteId={id}");
        }
        else
        {
            await Verify(id,q,row.HoldToken);
            if (action=="extend")
            {
                if (prior==null || !extendTo.HasValue) throw Changed();
                var next=await pending.Deadline(extendTo.Value,r.Arrival,prior.RecordedUtc);
                if (next<=expiry) throw new PricingUnavailable("Choose a later expiry.");
                if (await new RoomHolds(db).Claim(token,rooms,r.Arrival,r.Departure)==null) throw Changed();
                var updated=await db.Holds.Where(x=>x.Token==token && x.Actor==db.Actor && x.ReleasedUtc==null &&
                    x.ExpiresUtc==expiry && x.ReservationId==null).ExecuteUpdateAsync(set=>set.SetProperty(x=>x.ExpiresUtc,next));
                if (updated!=rooms.Count) throw Changed();
                expiry=next;
            }
            else if (action is "hold" or "tentative")
            {
                expiry=action=="hold" ? DateTime.UtcNow.AddMinutes(await new HoldDesk(db).Minutes()) :
                    await pending.Deadline(tentative!.Deadline,r.Arrival,DateTime.UtcNow);
                await HoldRooms(id,token,expiry,q,row.Document);
                if(action=="hold") await new HoldDesk(db).Track("Builder",id,[token],expiry);
            }
            else
            {
                var pricing=new SourcePricing(db);
                if(q.Pricing!=null && !await pricing.Permit(q.Pricing,new {id,hash}))
                {
                    await tx.CommitAsync();
                    throw new PricingUnavailable("Independent discount approval requested. Confirm again after approval while the hold remains active.");
                }
                var holds=await new RoomHolds(db).Claim(token,rooms,r.Arrival,r.Departure)??throw Changed();
                var user=await db.ApplicationUsers.SingleAsync(u=>u.Id==db.Actor);
                var stay=new Reservations {CustomerName=contact!.Name,NIN=contact.Document,Address=contact.Address,
                    IsThirdPartyBooking=r.Source.HasValue && r.Sale?.GuestPays!=true,ThirdPartyHandlerId=r.Source,BookingReference=r.Source!=null?r.Reference:q.Pricing?.Reference,
                    Country=contact.Country,Mobile=contact.Mobile,Email=contact.Email,GuestCount=r.Party().Length,
                    CheckInDate=r.Arrival,ExpectedCheckOutDate=r.Departure,SelectedCurrency=r.Currency,
                    SelectedRooms=string.Join(",",rooms),SelectedRoomsNos=string.Join(", ",q.Lines.Select(l=>
                        l.Input.Room.HasValue?l.Number:l.Number+" (provisional)")),MasterbillId=0,UserId=user.SecondaryUserId.ToString()};
                var nights=q.Lines.SelectMany(l=>l.Nights.Select(n=>n with {Allocation=new(id,l.LineId,l.Party,l.Version,
                    l.Input.Room.HasValue,l.Input.Beds,l.Input.Cots,r.Access)})).ToList();
                await SaleWriter.Save(db,stay,rooms,holds,null,nights);
                if(q.Pricing!=null)await pricing.Record(stay.Id,"Builder",q.Pricing,nights);
                if(advance!=null)
                {
                    if(advance.Amount>q.Total) throw new FinanceError("Advance exceeds the confirmed quote.");
                    await new FinancialDesk(db).BookingAdvance(stay,new MoneyRequest {
                        RequestId=id,HotelId=h,TenantId=t,Kind="Deposit",Tender=advance.Method,
                        Currency=r.Currency,Amount=advance.Amount,ExpectedDay=advance.Day,
                        StartShift=advance.StartShift,Rate=advance.Rate,
                        Memo=$"Booking #{stay.Id} · {advance.Reference?.Trim()}".TrimEnd(' ','·')
                    });
                }
                booking=stay.Id;
            }
        }
        string state=action is "hold" or "tentative" or "extend"?"Held":action=="release"?"Released":"Confirmed";
        if (await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.DeskQuotes SET State={state},ExpiresUtc={expiry},HoldToken={token},ReservationId={booking},
                CommandHash={(booking.HasValue?hash:null)}
            WHERE TenantId={t} AND HotelId={h} AND Id={id} AND State={row.State} AND ExpiresUtc>SYSUTCDATETIME()
            """)!=1) throw Changed();
        if (action=="tentative") await pending.Record(id,"Tentative",expiry,tentative);
        else if (prior!=null) await pending.Record(id,action=="extend"?"Extend":state,expiry);
        await tx.CommitAsync();
        return new(state,expiry,booking);
    }
}

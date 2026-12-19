using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed class MixedOrder(RazorPagesMovieContext db)
{
    public record Choice(int Room,Guid? Product,int Adults,Guid? Plan=null,string? Ages=null,
        DateTime? Arrival=null,DateTime? Departure=null);
    public record Part(Choice Choice,Guid Token,string Name,int[] Rooms,string[] Numbers,List<Night> Nights);
    public record Contract(DateTime Start,DateTime End,string Currency,List<Part> Parts);
    public record Order(Guid Id,string Contract,DateTime ExpiresUtc,bool Released,string? Receipt,string? CommandHash);
    static PricingUnavailable Invalid()=>new("Check party sizes, dates and availability. Review expired or changed prices before retrying.");
    public Task<Order?> Read(Guid id)
    {
        var (t,h)=DeskPolicy.Scope(db);
        return db.Database.SqlQuery<Order>($"""
            SELECT Id,Contract,ExpiresUtc,Released,Receipt,CommandHash FROM dbo.MixedOrders
            WHERE TenantId={t} AND HotelId={h} AND Actor={db.Actor} AND Id={id}
            """).SingleOrDefaultAsync();
    }

    async Task<Part> Price(Choice choice,Guid token,DateTime start,DateTime end,string currency)
    {
        start=choice.Arrival??start;
        end=choice.Departure??end;
        if(start.Date!=start || end.Date!=end || start<ReservationBookingGuard.HotelToday(db) ||
            end<=start || (end-start).Days>366 || choice.Product.HasValue && choice.Plan!=null ||
            !string.IsNullOrWhiteSpace(choice.Ages) && choice.Plan==null) throw Invalid();
        if(choice.Adults is <1 or >10 || (choice.Room>0)==choice.Product.HasValue) throw Invalid();
        var ids=choice.Product.HasValue ? await (from link in db.ProductUnits
            join u in db.AccommodationUnits on link.UnitId equals u.Id
            where link.ProductId==choice.Product.Value orderby u.RoomId select u.RoomId).ToListAsync() : [choice.Room];
        var product=choice.Product.HasValue?await new LinkedInventory(db).Resolve(choice.Product.Value,ids):null;
        if(ids.Count==0 || ids.Count>100 || ids.Distinct().Count()!=ids.Count ||
            choice.Product.HasValue && product==null || product?.BedId!=null && choice.Adults!=1 ||
            await db.AccommodationUnits.CountAsync(u=>ids.Contains(u.RoomId) && !u.Retired)!=ids.Count ||
            await ReservationBookingGuard.HasConflictAsync(db,ids,start,end,claimed:token,bed:product?.BedId)) throw Invalid();
        PlanQuote? plan=null;
        if(choice.Plan is Guid planId)
        {
            var guests=choice.Adults+(string.IsNullOrWhiteSpace(choice.Ages)?0:choice.Ages.Split(',').Length);
            plan=await new PlanPricing(db).Resolve(planId.ToString(),guests,choice.Ages,start,end,explain:true);
            if(plan==null || plan.Adults!=choice.Adults || !plan.Eligible.Contains(choice.Room)) throw Invalid();
        }
        await new DeskPolicy(db).Quick(ids,choice.Adults+(plan?.Ages.Length??0),plan?.Contract,product);
        var nights=await new StayBook(db).Quote(0,ids,start,end,currency,product);
        if(plan!=null) nights=plan.Apply(nights,currency);
        var numbers=await db.Room.Where(r=>ids.Contains(r.Id)).OrderBy(r=>r.Id).Select(r=>r.RoomNo??"").ToArrayAsync();
        return new(choice,token,product?.Name??"Private room",ids.ToArray(),numbers,nights);
    }
    public async Task<Guid> Hold(DateTime start,DateTime end,string currency,List<Choice> choices)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(start.Date!=start || end.Date!=end || start<ReservationBookingGuard.HotelToday(db) ||
            end<=start || (end-start).Days>366 || choices.Count is <2 or >10 || currency is not ("USD" or "LKR")) throw Invalid();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var id=Guid.NewGuid();
        var expiry=DateTime.UtcNow.AddMinutes(await new HoldDesk(db).Minutes());
        var contract=new Contract(start,end,currency,[]);
        foreach(var choice in choices.OrderBy(x=>x.Room).ThenBy(x=>x.Product))
        {
            var token=Guid.NewGuid();
            var part=await Price(choice,token,start,end,currency);
            contract.Parts.Add(part);
            foreach(var room in part.Rooms)
                db.Holds.Add(new InventoryHold {Token=token,Actor=db.Actor,RoomId=room,Start=choice.Arrival??start,End=choice.Departure??end,ExpiresUtc=expiry});
            if(choice.Product.HasValue) db.LinkedClaims.Add(new LinkedClaim {ProductId=choice.Product.Value,HoldToken=token});
            // Make earlier selections visible to the same transaction's shared-resource guard.
            await db.SaveChangesAsync();
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.MixedOrders(TenantId,HotelId,Id,Actor,Contract,ExpiresUtc)
            VALUES({t},{h},{id},{db.Actor},{JsonSerializer.Serialize(contract)},{expiry})
            """);
        await new HoldDesk(db).Track("Mixed",id,contract.Parts.Select(x=>x.Token),expiry);
        await tx.CommitAsync();
        return id;
    }

    public async Task<string> Complete(Guid id,Contact? lead)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(lead!=null && !Validator.TryValidateObject(lead,new ValidationContext(lead),null,true)) throw Invalid();
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{id,lead})));
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var row=await Read(id)??throw Invalid();
        if(row.Receipt!=null && row.CommandHash==hash) return row.Receipt;
        if(row.Released || row.Receipt!=null || row.ExpiresUtc<=DateTime.UtcNow) throw Invalid();
        var sale=JsonSerializer.Deserialize<Contract>(row.Contract)??throw Invalid();

        var actor=await db.ApplicationUsers.SingleAsync(x=>x.Id==db.Actor);
        var holds=new RoomHolds(db);
        List<int> bookings=[];
        foreach(var part in sale.Parts)
        {
            if(lead==null)
            {
                if(!await holds.Release(part.Token)) throw Invalid();
                continue;
            }
            var current=await Price(part.Choice,part.Token,sale.Start,sale.End,sale.Currency);
            if(JsonSerializer.Serialize(current)!=JsonSerializer.Serialize(part)) throw Invalid();
            var ids=part.Rooms.ToList();
            var reserved=await holds.Claim(part.Token,ids,part.Choice.Arrival??sale.Start,part.Choice.Departure??sale.End,part.Choice.Product)??throw Invalid();
            var product=part.Choice.Product is Guid key ? await new LinkedInventory(db).Resolve(key,ids):null;
            var stay=new Reservations {CustomerName=lead.Name,NIN=lead.Document,Address=lead.Address,
                Country=lead.Country,Mobile=lead.Mobile,Email=lead.Email,GuestCount=part.Choice.Adults+(part.Nights.First().Plan?.Ages.Length??0),
                CheckInDate=part.Choice.Arrival??sale.Start,ExpectedCheckOutDate=part.Choice.Departure??sale.End,SelectedCurrency=sale.Currency,
                SelectedRooms=string.Join(",",ids),SelectedRoomsNos=string.Join(", ",part.Numbers),
                MasterbillId=0,UserId=actor.SecondaryUserId.ToString()};
            await SaleWriter.Save(db,stay,ids,reserved,product,part.Nights);
            bookings.Add(stay.Id);
        }
        var receipt=lead==null?"Released":string.Join(", ",bookings);
        if(await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.MixedOrders SET Receipt={receipt},CommandHash={hash},Released={lead==null}
            WHERE TenantId={t} AND HotelId={h} AND Id={id} AND Actor={db.Actor} AND Receipt IS NULL
                AND ExpiresUtc>SYSUTCDATETIME()
            """)!=1) throw Invalid();
        await tx.CommitAsync();
        return receipt;
    }
}
using System.Data;
using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public sealed class StayAmendment(RazorPagesMovieContext db)
{
    public record Preview(DateTime Previous,DateTime Departure,string Currency,decimal Before,
        List<Night> Nights,string Stamp);
    static PricingUnavailable Changed()=>new("Review the latest booking, dates, room capacity and prices. Only direct Standard desk stays are eligible.");

    public async Task<Preview> Review(int id,long revision,DateTime departure,string? accepted=null)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(!db.CanManageProperty) throw new UnauthorizedAccessException();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var stay=await db.Reservations.SingleOrDefaultAsync(x=>x.Id==id && x.validity==1 && !x.IsThirdPartyBooking &&
            x.DiscountRate==0 && (x.status==ReservationLifecycle.Booked || x.status==ReservationLifecycle.CheckedIn));
        var last=await db.Revisions.Where(x=>x.ReservationId==id).OrderByDescending(x=>x.Id).FirstOrDefaultAsync();
        if(stay==null || last?.Id!=revision || departure.Date!=departure || departure<=stay.CheckInDate ||
            departure==stay.ExpectedCheckOutDate || departure<ReservationBookingGuard.HotelToday(db) ||
            (departure-stay.CheckInDate).Days>366 || await new LinkedInventory(db).ProductFor(id)!=null) throw Changed();
        var sale=JsonSerializer.Deserialize<StaySnapshot>(last.Snapshot);
        if(sale?.Nights==null || sale.Currency==null || sale.Currency!=stay.SelectedCurrency ||
            sale.Departure!=stay.ExpectedCheckOutDate || sale.Arrival!=stay.CheckInDate ||
            sale.Nights.Count==0 || sale.Nights.Any(n=>n.Allocation==null || n.Plan!=null)) throw Changed();
        var assignments=await db.RoomReservationcs.Where(x=>x.ResevationId==id && x.Status==1).ToListAsync();
        var original=sale.Nights.DistinctBy(n=>n.RoomId).OrderBy(n=>n.RoomId).ToArray();
        if(!original.Select(x=>x.RoomId).SequenceEqual(assignments.Select(x=>x.RoomId).Order()) ||
            assignments.Any(x=>x.CheckInDate!=sale.Arrival || x.CheckOutDate!=sale.Departure)) throw Changed();
        var nights=sale.Nights.Where(n=>n.Date<departure).ToList();
        if(departure>sale.Departure)
        {
            var ids=original.Select(n=>n.RoomId).ToList();
            if(await ReservationBookingGuard.HasConflictAsync(db,ids,sale.Departure,departure,id)) throw Changed();
            var types=await db.AccommodationUnits.Where(u=>ids.Contains(u.RoomId)).ToDictionaryAsync(x=>x.RoomId,x=>x.TypeId);
            var party=original.SelectMany(n=>n.Allocation!.Guests).OrderBy(x=>x.Slot).ToArray();
            var lines=original.Select(n=>new DeskLine(types.GetValueOrDefault(n.RoomId),n.RoomId,null,
                n.Allocation!.Guests.Select(x=>x.Slot).ToArray(),n.Allocation.Beds,n.Allocation.Cots)).ToArray();
            var request=new DeskRequest(sale.Departure,departure,party.Count(x=>x.Kind=="Adult"),
                party.Where(x=>x.Kind=="Child").Select(x=>x.AgeYears??-1).ToArray(),party.Count(x=>x.Kind=="Infant"),
                sale.Currency,lines,Access:original[0].Allocation!.Access);
            if(!party.SequenceEqual(request.Party())) throw Changed();
            var quote=(await DeskSearch.Load(db,request)).Build(lines);
            foreach(var line in quote.Lines)
            {
                var prior=original.Single(x=>x.RoomId==line.Physical);
                if(line.Exceptions.Length!=0 || line.Nights.Any(n=>n.TypeKey!=prior.TypeKey) ||
                    prior.Allocation!.PolicyVersion!=line.Version) throw Changed();
                nights.AddRange(line.Nights.Select(n=>n with {Allocation=prior.Allocation}));
            }
        }
        var stamp=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {t,h,id,revision,departure,nights})));
        var preview=new Preview(sale.Departure,departure,sale.Currency,sale.Nights.Sum(x=>x.Gross),nights,stamp);
        if(accepted!=null)
        {
            if(accepted!=stamp) throw Changed();
            await DeskBooking.Expire(db);
            foreach(var item in assignments)
            {
                var allocation=original.Single(n=>n.RoomId==item.RoomId).Allocation!;
                var changed=departure>sale.Departure ?
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT dbo.DeskClaims(TenantId,HotelId,RoomId,ServiceDate,QuoteId,LineId,Exact)
                        SELECT {t},{h},{item.RoomId},d.ServiceDate,{allocation.QuoteId},{allocation.LineId},{allocation.Exact}
                        FROM OPENJSON({JsonSerializer.Serialize(nights.Where(n=>n.RoomId==item.RoomId && n.Date>=sale.Departure))})
                        WITH(ServiceDate date '$.Date') d
                        """) :
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        DELETE dbo.DeskClaims WHERE TenantId={t} AND HotelId={h} AND QuoteId={allocation.QuoteId}
                         AND LineId={allocation.LineId} AND RoomId={item.RoomId} AND ServiceDate>={departure}
                        """);
                if(changed!=Math.Abs((departure-sale.Departure).Days)) throw Changed();
                item.CheckOutDate=departure;
            }
            stay.ExpectedCheckOutDate=departure;
            await new StayBook(db).SaveRecord(stay,"ChangeDeparture",nights);
        }
        await tx.CommitAsync();
        return preview;
    }
}
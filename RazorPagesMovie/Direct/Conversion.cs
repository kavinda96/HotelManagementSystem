using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
namespace RazorPagesMovie.Services;

public sealed partial class DirectDesk
{
    async Task ConvertStay(DirectRecord r,Offer current,BookingPayment? payment)
    {
        Require(db.Database.CurrentTransaction!=null && r.StayId==null && r.Deadline>DateTime.UtcNow);
        db.DirectConversion=true;
        var q=current.Quote;
        var input=q.Request;
        var id=Guid.NewGuid();
        var visitor=r.Guest!;
        var rooms=q.Lines.Select(l=>l.Physical).ToList();
        await Release(r);
        await DeskBooking.Expire(db);
        var doc=Json(q);
        var token=Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.DeskQuotes(TenantId,HotelId,Id,Actor,ExpiresUtc,Document,State,HoldToken)
            VALUES({T},{H},{id},{db.Actor},{r.Deadline},{doc},'Held',{token})
            """);
        await new DeskBooking(db).HoldRooms(id,token,r.Deadline,q,doc);
        var holds=await db.Holds.Where(x=>x.Token==token).ToListAsync();
        Require(holds.Count==rooms.Count);
        var user=await db.ApplicationUsers.Where(x=>x.Id==db.Actor).Select(x=>x.SecondaryUserId.ToString()).FirstOrDefaultAsync();
        var stay=new Reservations {
            CustomerName=visitor.Name,Mobile=visitor.Phone,Email=visitor.Email,BookingReference=r.Ref,
            NIN="Pending",Country="Pending",Address="Pending",UserId=user??"0",
            GuestCount=input.Party().Length,CheckInDate=input.Arrival,ExpectedCheckOutDate=input.Departure,
            SelectedCurrency=input.Currency,SelectedRooms=string.Join(",",rooms),
            SelectedRoomsNos=string.Join(", ",q.Lines.Select(l=>l.Number+" (provisional)"))
        };
        var nights=q.Lines.SelectMany(l=>l.Nights.Select(n=>n with {
            Allocation=new(id,l.LineId,l.Party,l.Version,false,l.Input.Beds,l.Input.Cots,input.Access)})).ToList();
        await SaleWriter.Save(db,stay,rooms,holds,null,nights);
        if(q.Pricing!=null)await new SourcePricing(db).Record(stay.Id,"Website",q.Pricing,nights);
        if(payment!=null)
        {
            await new FinancialDesk(db).BookingAdvance(stay,new MoneyRequest{
                TenantId=T,HotelId=H,RequestId=id,Kind="Deposit",Amount=payment.Amount,
                Currency=input.Currency,Tender=payment.Method,Memo=payment.Reference,ExpectedDay=payment.Day,
                StartShift=payment.StartShift,Rate=payment.Rate});
            r.Received=payment.Amount;
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.DeskQuotes SET State='Confirmed',ReservationId={stay.Id},CommandHash={DirectRecord.Hash(r.Ref)}
            WHERE TenantId={T} AND HotelId={H} AND Id={id}
            """);
        r.StayId=stay.Id;r.State="Confirmed";r.Due=0;r.Answered??=DateTime.UtcNow;
    }
}

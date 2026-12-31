using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

internal static class SaleWriter
{
    internal static async Task Save(RazorPagesMovieContext db,Reservations reservation,List<int> roomIds,
        List<InventoryHold> holds,InventoryProduct? product,List<Night> quote)
    {
        if (db.Database.CurrentTransaction==null) throw new InvalidOperationException();
        var split=quote.Any(n=>n.Split);
        if(split && (!SplitStay.Valid(quote,reservation.CheckInDate,reservation.ExpectedCheckOutDate) ||
            !quote.Select(n=>n.RoomId).Distinct().SequenceEqual(roomIds))) throw new PricingUnavailable("Invalid split stay.");
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();

        if (holds.Any(h => h.ExpiresUtc <= DateTime.UtcNow))
            throw new PricingUnavailable("Hold expired. Check availability again.");
        foreach (var hold in holds)
        {
            hold.ReservationId = reservation.Id;
            hold.ReleasedUtc = DateTime.UtcNow;
        }
        foreach (var roomId in roomIds)
        {
            db.RoomReservationcs.Add(new RoomReservationcs
            {
                ResevationId = reservation.Id,
                RoomId = roomId,
                roomPrice = quote.First(n => n.RoomId == roomId).Gross,
                CheckInDate = split ? quote.Where(n=>n.RoomId==roomId).Min(n=>n.Date) : reservation.CheckInDate,
                CheckOutDate = split ? quote.Where(n=>n.RoomId==roomId).Max(n=>n.Date).AddDays(1) : reservation.ExpectedCheckOutDate,
                Status = 1
            });
        }
        if (product != null)
            db.LinkedClaims.Add(new LinkedClaim { ProductId = product.Id, ReservationId = reservation.Id });
        await new StayBook(db).SaveRecord(reservation, split?"SplitCreate":"Create", quote);
    }
}

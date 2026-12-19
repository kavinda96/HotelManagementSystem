using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

public sealed class ReportsModel(RazorPagesMovieContext db):ReportPeriod
{
    public int Arrivals, Departures, Guests, Occupied, Capacity;
    public List<(DateTime Date,int Rooms)> Outlook {get;}=[];
    public record Sales(string Currency,int Count,decimal Room,decimal Food,decimal Drinks,decimal Extras,decimal Total);
    public List<Sales> Totals {get;}=[];
    public async Task<IActionResult> OnGetAsync(DateTime? from,DateTime? to,CancellationToken token)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty || db.ActiveHotelId==null || db.ActiveTenantId==null) return Forbid();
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

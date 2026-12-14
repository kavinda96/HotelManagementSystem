using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public record Night(int RoomId, DateTime Date, decimal Gross, decimal TaxPercent,
    decimal IncludedTax, int? SeasonId, decimal? LkrPerUsd, int? ExchangeRateId, string? SoldType = null, SoldPlan? Plan = null, decimal Supplement = 0);
public record StaySnapshot(DateTime Arrival, DateTime Departure, string? Currency, int Guests,
    bool Agency, int? Handler, decimal Discount, int Status, int Validity, decimal Final,
    List<Night> Nights);

public sealed class StayBook(RazorPagesMovieContext db)
{
    public static Night Price(int roomId, DateTime date, decimal standard, string currency,
        Season? season, ExchangeRate? fx)
    {
        var gross = season == null ? standard : currency == "USD" ? season.USD : season.LKR;
        var tax = season?.IncludedTaxPercent ?? 0m;
        return new Night(roomId, date, gross, tax,
            decimal.Round(gross * tax / (100m + tax), 2, MidpointRounding.AwayFromZero),
            season?.Id, fx?.ExchangeRateAmount, fx?.Id);
    }

    public async Task<List<Night>> Quote(int id, Dictionary<int, decimal> standard,
        DateTime start, DateTime end, string currency, InventoryProduct? product = null)
    {
        if (end <= start || (end - start).Days > 366 || standard.Count > 100)
            throw new ArgumentOutOfRangeException(nameof(end));
        if (id != 0) product = await new LinkedInventory(db).ProductFor(id);
        var last = id == 0 ? null : await db.Revisions.Where(r => r.ReservationId == id)
            .OrderByDescending(r => r.Id).Select(r => r.Snapshot).FirstOrDefaultAsync();
        var prior = last == null ? null : JsonSerializer.Deserialize<StaySnapshot>(last);
        var locked = prior?.Currency == currency ? prior.Nights.ToDictionary(n => (n.RoomId, n.Date)) : null;
        // Pre-migration contracts have only one locked rate. Never infer historical
        // FX or apply a newly configured season retroactively to those booked nights.
        if (id != 0 && last == null)
        {
            locked = new();
            var legacy = await db.RoomReservationcs.AsNoTracking()
                .Where(a => a.ResevationId == id && a.Status == 1 && a.roomPrice > 0).ToListAsync();
            foreach (var row in legacy.Where(a => standard.ContainsKey(a.RoomId)))
            for (var date = start.Date; date < end.Date; date = date.AddDays(1))
                if (date >= row.CheckInDate.Date && date < row.CheckOutDate.Date)
                    locked[(row.RoomId, date)] = Price(row.RoomId, date, row.roomPrice, currency, null, null);
        }
        var ids = standard.Keys.ToList();
        var rules = await db.Seasons.AsNoTracking().Where(s => !s.Retired && ids.Contains(s.RoomId)
            && s.Start < end && s.End > start).ToListAsync();
        var labels = await RoomTypeNames.Load(db);
        var tokens = await db.Room.AsNoTracking().Where(r => ids.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.RoomType);
        var byRoom = rules.ToLookup(s => s.RoomId);
        var fx = await db.ExchangeRate.AsNoTracking().Where(r => r.ExchangeRateName == "USD" &&
            r.ExchangeRateAmount > 0).OrderByDescending(r => r.CreatedDate).ThenByDescending(r => r.Id).FirstOrDefaultAsync();
        var nights = new List<Night>();
        foreach (var (room, rate) in standard.OrderBy(p => p.Key))
        for (var date = start.Date; date < end.Date; date = date.AddDays(1))
        {
            if (locked != null && locked.TryGetValue((room, date), out var previous))
                nights.Add(previous);
            else
                nights.Add(Price(room, date, rate, currency,
                    product?.BedId != null ? null : byRoom[room].SingleOrDefault(s => s.Start <= date && date < s.End), fx) with
                    { SoldType = product?.Name ?? RoomTypeNames.Display(labels, tokens.GetValueOrDefault(room)) });
        }
        return nights;
    }

    public async Task<List<Night>> ForStay(Reservations stay, List<RoomReservationcs> rooms,
        DateTime? arrival = null, DateTime? departure = null)
    {
        var rates = rooms.ToDictionary(r => r.RoomId, r => r.roomPrice);
        var missing = rates.Where(r => r.Value == 0).Select(r => r.Key).ToList();
        if (missing.Count > 0)
            foreach (var room in await db.Room.Where(r => missing.Contains(r.Id)).ToListAsync())
                rates[room.Id] = stay.SelectedCurrency == "USD" ? room.PriceUSD : room.Price;
        return await Quote(stay.Id, rates, arrival ?? stay.CheckInDate.Date,
            departure ?? stay.ExpectedCheckOutDate.Date, stay.SelectedCurrency ?? "LKR");
    }

    public void Record(Reservations stay, string action, List<Night> nights)
    {
        var fields = db.Entry(stay).Properties.Where(p => p.IsModified ||
            !Equals(p.OriginalValue, p.CurrentValue)).Select(p => p.Metadata.Name);
        var data = new StaySnapshot(stay.CheckInDate, stay.ExpectedCheckOutDate, stay.SelectedCurrency,
            stay.GuestCount, stay.IsThirdPartyBooking, stay.ThirdPartyHandlerId, stay.DiscountRate,
            stay.status, stay.validity, stay.TotalFinalAmount, nights);
        db.Revisions.Add(new StayRevision { Actor = db.Actor, RecordedUtc = DateTime.UtcNow,
            ReservationId = stay.Id, Action = action, Fields = string.Join(", ", fields),
            Snapshot = JsonSerializer.Serialize(data) });
    }

    public async Task RecordCurrent(Reservations stay, string action)
    {
        var rooms = await db.RoomReservationcs.Where(r => r.ResevationId == stay.Id && r.Status == 1).ToListAsync();
        Record(stay, action, await ForStay(stay, rooms));
    }

    public static Dictionary<int, decimal> Totals(List<Night> nights) =>
        nights.GroupBy(n => n.RoomId).ToDictionary(g => g.Key, g => g.Sum(n => n.Gross));
}

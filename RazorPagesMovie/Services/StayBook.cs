using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public record Allocation(Guid QuoteId,Guid LineId,PartySlot[] Guests,int PolicyVersion,bool Exact,int Beds,int Cots,string Access);
public record Night(int RoomId, DateTime Date, decimal Gross, decimal TaxPercent,
    decimal IncludedTax, int? SeasonId, decimal? LkrPerUsd, int? ExchangeRateId, string? SoldType = null, SoldPlan? Plan = null, decimal Supplement = 0,
    string? TypeKey = null, Guid? Tariff = null, int? TariffVersion = null, string? Source = null, Allocation? Allocation = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Payer { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Split {get;init;}
}
public record StaySnapshot(DateTime Arrival, DateTime Departure, string? Currency, int Guests,
    bool Agency, int? Handler, decimal Discount, int Status, int Validity, decimal Final,
    List<Night> Nights, Dictionary<int,string?>? RoomNumbers = null)
{
    public DepartureDecision? DepartureChange { get; init; }
}

public sealed class StayBook(RazorPagesMovieContext db)
{
    public async Task<List<Night>> Quote(int id, IReadOnlyCollection<int> ids,
        DateTime start, DateTime end, string currency, InventoryProduct? product = null,
        Dictionary<int,int>? replacements = null, decimal? unlistedTax=null)
    {
        if (end <= start || (end - start).Days > 366 || ids.Count > 100)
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
            foreach (var row in legacy.Where(a => ids.Contains(a.RoomId)))
            for (var date = start.Date; date < end.Date; date = date.AddDays(1))
                if (date >= row.CheckInDate.Date && date < row.CheckOutDate.Date)
                    locked[(row.RoomId, date)] = new Night(row.RoomId,date,row.roomPrice,0,0,null,null,null);
        }
        var tariffs = await new TypePricing(db).Current();
        var calendars = tariffs.ToDictionary(p => p.Key, p => RateCalendar.Read(p.Value));
        var labels = await RoomTypeNames.Load(db);
        var tokens = await db.Room.AsNoTracking().Where(r => ids.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.RoomType);
        if (tokens.Count != ids.Count) throw new PricingUnavailable("Unknown room for this property.");
        // Pair displaced assignments with replacements once per type. Retained IDs always win.
        if (locked != null && prior != null && product == null)
        {
            var oldIds = prior.Nights.Select(n => n.RoomId).Distinct().Order().ToList();
            var oldTypes = await db.Room.AsNoTracking().Where(r => oldIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.RoomType);
            var displaced = prior.Nights.GroupBy(n => n.RoomId).Where(group => !ids.Contains(group.Key))
                .OrderBy(group => group.Key).ToList();
            foreach (var target in ids.Order().Where(i => !oldIds.Contains(i)))
            {
                var source = displaced.FirstOrDefault(group => (group.First().TypeKey ?? oldTypes.GetValueOrDefault(group.Key)) == tokens[target]);
                if (source == null || string.IsNullOrWhiteSpace(tokens[target])) continue;
                displaced.Remove(source);
                replacements?.Add(source.Key, target);
                foreach (var night in source)
                    locked[(target,night.Date)] = night with { RoomId = target };
            }
        }
        var fx = await db.ExchangeRate.AsNoTracking().Where(r => r.ExchangeRateName == "USD" &&
            r.ExchangeRateAmount > 0).OrderByDescending(r => r.CreatedDate).ThenByDescending(r => r.Id).FirstOrDefaultAsync();
        var nights = new List<Night>();
        foreach (var room in ids.Order())
        for (var date = start.Date; date < end.Date; date = date.AddDays(1))
        {
            if (locked != null && locked.TryGetValue((room, date), out var previous))
                nights.Add(previous);
            else
            {
                var key = tokens[room] ?? "";
                if (!tariffs.TryGetValue(key, out var rate))
                {
                    if(id!=0 || product!=null || unlistedTax==null || string.IsNullOrEmpty(key))
                        throw new PricingUnavailable("Missing accommodation-type pricing. Publish rates before selling.");
                    nights.Add(new Night(room,date,0,unlistedTax.Value,0,null,fx?.ExchangeRateAmount,fx?.Id,
                        RoomTypeNames.Display(labels,key),TypeKey:key,Source:"Unlisted"));
                    continue;
                }
                var calendar = calendars[key];
                var night = TypePricing.Resolve(rate, calendar, date, currency);
                if (product?.BedId != null)
                {
                    var bed = calendar.Bed.Get(currency);
                    if (bed <= 0) throw new PricingUnavailable("Publish a bed price for the accommodation type.");
                    night = night with { Gross = bed, Source = "Bed", TaxPercent = calendar.Tax,
                        IncludedTax = TypePricing.IncludedTax(bed,calendar.Tax) };
                }
                nights.Add(night with { RoomId = room, LkrPerUsd = fx?.ExchangeRateAmount,
                    ExchangeRateId = fx?.Id, SoldType = product?.Name ?? RoomTypeNames.Display(labels,key) });
            }
        }
        return nights;
    }

    public async Task<List<Night>> ForStay(Reservations stay, List<RoomReservationcs> rooms,
        DateTime? arrival = null, DateTime? departure = null)
    {
        if (db.RequiresPropertyScope && await SplitStay.Exists(db,stay.Id))
        {
            if(arrival.HasValue || departure.HasValue) throw new PricingUnavailable("Use Change departure for split stays.");
            return await SplitStay.Locked(db,stay,rooms);
        }
        if (rooms.Any(r => r.roomPrice <= 0) && !await db.Revisions.AnyAsync(r => r.ReservationId == stay.Id))
            throw new PricingUnavailable("Reconcile missing historical room charges before changing this stay.");
        return await Quote(stay.Id, rooms.Select(r => r.RoomId).ToList(), arrival ?? stay.CheckInDate.Date,
            departure ?? stay.ExpectedCheckOutDate.Date, stay.SelectedCurrency ?? "LKR");
    }

    public async Task SaveRecord(Reservations stay, string action, List<Night> nights, IReadOnlyDictionary<int,int>? replacements = null, DepartureDecision? decision=null)
    {
        var fields = db.Entry(stay).Properties.Where(p => p.IsModified ||
            !Equals(p.OriginalValue, p.CurrentValue)).Select(p => p.Metadata.Name);
        // Capture operational labels per revision, including after a same-type move.
        var ids = nights.Select(n => n.RoomId).Distinct().ToArray();
        var numbers = await db.Room.AsNoTracking().Where(r => ids.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => (string?)r.RoomNo);
        var data = new StaySnapshot(stay.CheckInDate, stay.ExpectedCheckOutDate, stay.SelectedCurrency,
            stay.GuestCount, stay.IsThirdPartyBooking, stay.ThirdPartyHandlerId, stay.DiscountRate,
            stay.status, stay.validity, stay.TotalFinalAmount, nights, numbers){DepartureChange=decision};
        var revision = new StayRevision { Actor = db.Actor, RecordedUtc = DateTime.UtcNow,
            ReservationId = stay.Id, Action = action, Fields = string.Join(", ", fields),
            Snapshot = JsonSerializer.Serialize(data) };
        db.Revisions.Add(revision);
        await db.SaveChangesAsync();
        await new CommercialHistory(db).Append(revision, replacements);
        if(action is "SplitCreate" or "Create" or "NoShow" or "ChangeDeparture" or "CancelLine" or "Cancel" or "Reassign" or "InHouseUpgrade" or "InHouseTransfer" or "Edit" or "Move" or "CheckOut" or "Change departure" or "SeparateLine")
            await SourcePricing.Notify(db,$"{action} · reservation #{stay.Id}");
    }

    public async Task RecordCurrent(Reservations stay, string action)
    {
        var rooms = await db.RoomReservationcs.Where(r => r.ResevationId == stay.Id && r.Status == 1).ToListAsync();
        await SaveRecord(stay, action, await ForStay(stay, rooms));
    }

    public static Dictionary<int, decimal> Totals(List<Night> nights) =>
        nights.GroupBy(n => n.RoomId).ToDictionary(g => g.Key, g => g.Sum(n => n.Gross));
}

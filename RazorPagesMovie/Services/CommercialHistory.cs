using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.Json;

namespace RazorPagesMovie.Services;

// One accepted commercial line can consume several physical rooms. A room number
// never becomes the commercial identity. Night detail remains in the source revision.
public sealed record LineCharge(DateTime ServiceDate, decimal Gross, decimal IncludedTax, decimal Supplement);
public sealed record AcceptedLine(Guid LineId, string? TypeKey, Guid? ProductId, Guid? PlanId,
    int? PlanVersion, DateTime Arrival, DateTime Departure, int[] Rooms, LineCharge[] Nights,int[]? Slots=null);
public sealed record PartySlot(int Slot, string Kind, int? AgeYears);
public sealed record CommercialRecord(AcceptedLine[] Lines, PartySlot[] Party)
{
    public static CommercialRecord FromDesk(StaySnapshot stay, Guid? product,
        IReadOnlyDictionary<int,Guid> previous)
    {
        if (stay.Guests < 1 || stay.Nights.Count == 0 || stay.Departure.Date <= stay.Arrival.Date)
            throw new PricingUnavailable("Review the stay and guest count.");
        var split=stay.Nights.Any(n=>n.Split);
        if(split && (product.HasValue || !SplitStay.Valid(stay.Nights,stay.Arrival,stay.Departure)))
            throw new PricingUnavailable("Invalid split inventory.");
        var lines = new List<AcceptedLine>();
        foreach (var group in stay.Nights.GroupBy(n => product.HasValue ? 0 : n.RoomId))
        {
            var rooms = group.Select(n => n.RoomId).Distinct().Order().ToArray();
            var keys = rooms.Where(previous.ContainsKey).Select(room => previous[room]).Distinct().ToArray();
            if (keys.Length > 1) throw new PricingUnavailable("Review the previous accommodation lines.");
            var allocation=group.First().Allocation;
            var id = allocation?.LineId ?? (keys.Length == 0 ? Guid.NewGuid() : keys.Single());
            if (group.Any(n=>n.Allocation?.LineId!=allocation?.LineId) || allocation!=null && keys.Any(k=>k!=id))
                throw new PricingUnavailable("Check the accepted accommodation identity.");
            var plan = group.First().Plan;
            var amounts = group.GroupBy(n => n.Date.Date).OrderBy(g => g.Key).Select(day =>
            {
                if (day.Key < stay.Arrival.Date || day.Key >= stay.Departure.Date ||
                    day.Count() != rooms.Length || day.Select(n => n.RoomId).Distinct().Count() != rooms.Length)
                    throw new PricingUnavailable("Check the booked dates for every unit.");
                return new LineCharge(day.Key,day.Sum(n => n.Gross),day.Sum(n => n.IncludedTax),day.Sum(n => n.Supplement));
            }).ToArray();
            if (!split && amounts.Length != (stay.Departure.Date - stay.Arrival.Date).Days ||
                group.Any(n => n.Plan?.Id != plan?.Id || n.Plan?.Version != plan?.Version))
                throw new PricingUnavailable("Review missing nights or inconsistent plan versions.");
            lines.Add(new(id,product.HasValue ? null : group.First().TypeKey,product,plan?.Id,plan?.Version,
                split?amounts.First().ServiceDate:stay.Arrival.Date,split?amounts.Last().ServiceDate.AddDays(1):stay.Departure.Date,
                rooms,amounts,split?Enumerable.Range(1,stay.Guests).ToArray():allocation?.Guests.Select(p=>p.Slot).ToArray()));
        }
        if (lines.Select(l => l.LineId).Distinct().Count() != lines.Count)
            throw new PricingUnavailable("Conflicting commercial line assignments.");
        if(split) return new(lines.ToArray(),Enumerable.Range(1,stay.Guests).Select(i=>new PartySlot(i,"Adult",null)).ToArray());
        if (lines.Any(l=>l.Slots!=null))
        {
            if (lines.Any(l=>l.Slots==null)) throw new PricingUnavailable("Incomplete guest allocation.");
            var assigned=stay.Nights.GroupBy(n=>n.RoomId).SelectMany(g=>g.First().Allocation!.Guests).OrderBy(p=>p.Slot).ToArray();
            OccupancyRules.ValidateParty(assigned,stay.Guests);
            return new(lines.ToArray(),assigned);
        }
        var terms = stay.Nights[0].Plan;
        if (terms != null && (lines.Count != 1 || terms.Adults + terms.Ages.Length != stay.Guests))
            throw new PricingUnavailable("Review guest allocation against the accepted plan.");
        // GuestCount alone proves neither age nor distribution across units.
        var party = Enumerable.Range(1,stay.Guests).Select(i => terms == null
            ? new PartySlot(i,"Unknown",null)
            : i <= terms.Adults ? new PartySlot(i,"Adult",null)
            : new PartySlot(i,"Child",terms.Ages[i-terms.Adults-1])).ToArray();
        return new(lines.ToArray(),party);
    }
}

internal sealed class CommercialHistory(RazorPagesMovieContext db)
{
    private sealed record Prior(int RoomId, Guid LineId);

    // Called only from the existing authorised and serializable booking commands.
    // No commercial import is inferred from a legacy cancellation, edit or checkout.
    internal async Task Append(StayRevision revision, IReadOnlyDictionary<int,int>? replacements)
    {
        if (!db.RequiresPropertyScope) return;
        if (db.ActiveTenantId is not Guid tenant || db.ActiveHotelId is not Guid hotel ||
            db.Database.CurrentTransaction == null || string.IsNullOrEmpty(db.Actor) ||
            revision.Actor != db.Actor || (db.Access & (StaffAccess.Manager | StaffAccess.Desk | StaffAccess.Cashier)) == 0)
            throw new UnauthorizedAccessException();
        var booking = revision.ReservationId;
        var version = revision.Id;
        if (revision.Action is "Create" or "SplitCreate")
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.CommercialBookings(TenantId,HotelId,ReservationId,Origin)
                    VALUES({tenant},{hotel},{booking},'Desk')
                """);
        }
        else if (!await db.Database.SqlQuery<int>($"""
            SELECT ReservationId AS [Value] FROM dbo.CommercialBookings
            WHERE TenantId={tenant} AND HotelId={hotel} AND ReservationId={booking} AND Origin='Desk'
            """).AnyAsync()) return;

        var previous = await db.Database.SqlQuery<Prior>($"""
            SELECT RoomId,LineId FROM dbo.ReservationLineAssignments
            WHERE TenantId={tenant} AND HotelId={hotel} AND ReservationId={booking}
              AND RevisionId=(SELECT MAX(RevisionId) FROM dbo.CommercialVersions
                WHERE TenantId={tenant} AND HotelId={hotel} AND ReservationId={booking})
            """).ToDictionaryAsync(p => p.RoomId,p => p.LineId);
        // Use the exact pairing chosen by StayBook for displaced nights.
        if (replacements != null)
            foreach (var (source,target) in replacements)
            {
                if (!previous.TryGetValue(source,out var line) || !previous.TryAdd(target,line))
                    throw new PricingUnavailable("Commercial assignments changed. Reload the stay before moving.");
            }
        var pid = await db.LinkedClaims.Where(c => c.ReservationId == booking)
            .Select(c => (Guid?)c.ProductId).SingleOrDefaultAsync();
        var snapshot = JsonSerializer.Deserialize<StaySnapshot>(revision.Snapshot)!;
        var record = CommercialRecord.FromDesk(snapshot,pid,previous);
        var payload = JsonSerializer.Serialize(record);
        if (snapshot.Validity!=1 || snapshot.Status>=2)
        {
            // Separately managed lines can share the original quote.
            foreach(var allocation in snapshot.Nights.Select(n=>n.Allocation).OfType<Allocation>().DistinctBy(a=>a.LineId))
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE dbo.DeskClaims WHERE TenantId={tenant} AND HotelId={hotel}
                        AND QuoteId={allocation.QuoteId} AND LineId={allocation.LineId}
                    """);
        }
        // Validated split stays have exactly one line per date. Every slot follows the move.
        var wholeParty = record.Lines.Length == 1 || snapshot.Nights.Any(n => n.Split);
        var evidence = record.Lines[0].Slots!=null ? "Allocated" : record.Lines.Length == 1 ? "SingleLine" : "Unknown";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @tenant uniqueidentifier={tenant}, @hotel uniqueidentifier={hotel},
                @booking int={booking}, @revision bigint={version}, @data nvarchar(max)={payload};
            INSERT dbo.CommercialVersions(TenantId,HotelId,ReservationId,RevisionId,PartySize,Currency,AllocationEvidence)
            VALUES(@tenant,@hotel,@booking,@revision,{snapshot.Guests},{snapshot.Currency},{evidence});

            INSERT dbo.ReservationLines(TenantId,HotelId,ReservationId,LineId)
            SELECT @tenant,@hotel,@booking,j.LineId FROM OPENJSON(@data,'$.Lines') WITH(LineId uniqueidentifier) j
            WHERE NOT EXISTS(SELECT 1 FROM dbo.ReservationLines l WHERE l.TenantId=@tenant AND l.HotelId=@hotel
                AND l.ReservationId=@booking AND l.LineId=j.LineId);

            INSERT dbo.ReservationLineVersions(TenantId,HotelId,ReservationId,RevisionId,LineId,
                Arrival,Departure,BookedTypeId,BookedTypeKey,ProductId,PlanId,PlanVersion)
            SELECT @tenant,@hotel,@booking,@revision,j.LineId,j.Arrival,j.Departure,t.Id,j.TypeKey,j.ProductId,j.PlanId,j.PlanVersion
            FROM OPENJSON(@data,'$.Lines') WITH(LineId uniqueidentifier,Arrival date,Departure date,
                TypeKey nvarchar(450),ProductId uniqueidentifier,PlanId uniqueidentifier,PlanVersion int) j
            LEFT JOIN dbo.AccommodationTypes t ON t.TenantId=@tenant AND t.HotelId=@hotel AND t.LegacyKey=j.TypeKey;

            INSERT dbo.ReservationLineAssignments(TenantId,HotelId,ReservationId,RevisionId,LineId,RoomId)
            SELECT @tenant,@hotel,@booking,@revision,j.LineId,r.[value]
            FROM OPENJSON(@data,'$.Lines') WITH(LineId uniqueidentifier, Rooms nvarchar(max) AS JSON) j
            CROSS APPLY OPENJSON(j.Rooms) r;

            INSERT dbo.ReservationLineNights(TenantId,HotelId,ReservationId,RevisionId,LineId,ServiceDate,Gross,IncludedTax,Supplement)
            SELECT @tenant,@hotel,@booking,@revision,j.LineId,n.ServiceDate,n.Gross,n.IncludedTax,n.Supplement
            FROM OPENJSON(@data,'$.Lines') WITH(LineId uniqueidentifier, Nights nvarchar(max) AS JSON) j
            CROSS APPLY OPENJSON(j.Nights) WITH(ServiceDate date,Gross decimal(19,2),
                IncludedTax decimal(19,2),Supplement decimal(19,2)) n;

            INSERT dbo.ReservationPartySlots(TenantId,HotelId,ReservationId,RevisionId,Slot,Kind,AgeYears)
            SELECT @tenant,@hotel,@booking,@revision,Slot,Kind,AgeYears
            FROM OPENJSON(@data,'$.Party') WITH(Slot int,Kind varchar(10),AgeYears int);

            IF {wholeParty}=1
                INSERT dbo.ReservationGuestNights(TenantId,HotelId,ReservationId,RevisionId,LineId,ServiceDate,Slot)
                SELECT n.TenantId,n.HotelId,n.ReservationId,n.RevisionId,n.LineId,n.ServiceDate,p.Slot
                FROM dbo.ReservationLineNights n JOIN dbo.ReservationPartySlots p ON p.TenantId=n.TenantId
                    AND p.HotelId=n.HotelId AND p.ReservationId=n.ReservationId AND p.RevisionId=n.RevisionId
                WHERE n.TenantId=@tenant AND n.HotelId=@hotel AND n.ReservationId=@booking AND n.RevisionId=@revision;
            ELSE
                INSERT dbo.ReservationGuestNights(TenantId,HotelId,ReservationId,RevisionId,LineId,ServiceDate,Slot)
                SELECT @tenant,@hotel,@booking,@revision,j.LineId,n.ServiceDate,s.[value]
                FROM OPENJSON(@data,'$.Lines') WITH(LineId uniqueidentifier,Slots nvarchar(max) AS JSON,Nights nvarchar(max) AS JSON) j
                CROSS APPLY OPENJSON(j.Slots) s CROSS APPLY OPENJSON(j.Nights) WITH(ServiceDate date) n;
            """);
    }
}

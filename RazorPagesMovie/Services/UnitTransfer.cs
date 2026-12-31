using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed class UnitTransfer(RazorPagesMovieContext db)
{
    private async Task UpdateNumbers(Reservations stay,List<Night> nights)
    {
        var units=nights.DistinctBy(n=>n.RoomId).ToArray();
        var ids=units.Select(n=>n.RoomId).ToList();
        var numbers=await db.Room.Where(r=>ids.Contains(r.Id)).ToDictionaryAsync(r=>r.Id,r=>r.RoomNo);
        stay.SelectedRooms=string.Join(",",ids);
        stay.SelectedRoomsNos=string.Join(", ",units.Select(n=>numbers[n.RoomId]+(n.Allocation is {Exact:false}?" (provisional)":"")));
    }

    public int? SeparatedReservation { get; private set; }

    public async Task<string?> ReleaseLine(int id,int source,long revision,decimal reviewedGross,bool separate=false)
    {
        var (tenant,hotel)=DeskPolicy.Scope(db);
        if(!db.CanManageProperty) throw new UnauthorizedAccessException();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var stay=await db.Reservations.SingleOrDefaultAsync(x=>x.Id==id && x.validity==1 &&
                x.status==ReservationLifecycle.Booked);
            var last=await db.Revisions.Where(x=>x.ReservationId==id).OrderByDescending(x=>x.Id).FirstOrDefaultAsync();
            if(stay==null || stay.IsThirdPartyBooking || stay.DiscountRate!=0 || last?.Id!=revision ||
                stay.CheckInDate.Date<ReservationBookingGuard.HotelToday(db) ||
                await db.BillingTransactions.AnyAsync(b=>b.InvoiceNo==id && b.tranStatus==1) ||
                await new LinkedInventory(db).ProductFor(id)!=null)
                return "Check booking state, billing and terms. Only open direct stays are eligible.";
            var snapshot=System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(last.Snapshot);
            if(await SplitStay.Exists(db,id)) throw new PricingUnavailable("Both segments belong to one stay.");
            var rooms=await db.RoomReservationcs.Where(a=>a.ResevationId==id && a.Status==1).ToListAsync();
            var selected=rooms.SingleOrDefault(x=>x.RoomId==source);
            if(snapshot?.Nights==null || rooms.Count<2 || selected==null || snapshot.Currency!=stay.SelectedCurrency ||
                snapshot.Arrival!=stay.CheckInDate || snapshot.Departure!=stay.ExpectedCheckOutDate ||
                snapshot.Guests!=stay.GuestCount || snapshot.Nights.Any(n=>n.Allocation==null || n.Plan!=null) ||
                !rooms.Select(x=>x.RoomId).Order().SequenceEqual(snapshot.Nights.Select(n=>n.RoomId).Distinct().Order()))
                return "Only multi-room Standard bookings with guest allocations can be reduced.";
            var released=snapshot.Nights.Where(n=>n.RoomId==source).ToList();
            var line=released[0].Allocation!;
            if(released.Sum(n=>n.Gross)!=reviewedGross || released.Count!=(stay.ExpectedCheckOutDate-stay.CheckInDate).Days ||
                released.Any(n=>n.Allocation!.LineId!=line.LineId)) return "Review the latest price and dates.";
            var kept=snapshot.Nights.Where(n=>n.RoomId!=source).ToList();
            var slots=kept.DistinctBy(n=>n.RoomId).SelectMany(n=>n.Allocation!.Guests).Select(x=>x.Slot).Order().ToArray();
            var numbering=slots.Select((old,i)=>(old,i)).ToDictionary(x=>x.old,x=>x.i+1);
            var registered=await new GuestDirectory(db).Registrations().Where(x=>x.ReservationId==id).ToListAsync();
            if(registered.Any(x=>numbering.GetValueOrDefault(x.Slot)!=x.Slot))
                return "Review registrations before removing or renumbering a registered guest.";
            kept=kept.Select(n=>n with {Allocation=n.Allocation! with {
                Guests=n.Allocation.Guests.Select(x=>x with {Slot=numbering[x.Slot]}).ToArray()}}).ToList();
            if(separate)
            {
                if(await db.Database.SqlQuery<int>($"""
                    SELECT COUNT(*) AS [Value] FROM dbo.DeskClaims WHERE TenantId={tenant} AND HotelId={hotel}
                        AND RoomId={source} AND QuoteId={line.QuoteId} AND LineId={line.LineId}
                    """).SingleAsync()!=released.Count) return "Inventory changed. Review the stay.";
            }
            else if(await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE dbo.DeskClaims WHERE TenantId={tenant} AND HotelId={hotel} AND RoomId={source}
                    AND QuoteId={line.QuoteId} AND LineId={line.LineId}
                """)!=released.Count) return "Inventory changed. Review the stay.";
            selected.Status=2;
            stay.GuestCount=slots.Length;
            await UpdateNumbers(stay,kept);
            Reservations? child=null;
            if(separate)
            {
                var number=await db.Room.Where(r=>r.Id==source).Select(r=>r.RoomNo).SingleAsync();
                var guests=line.Guests.OrderBy(g=>g.Slot).Select((g,i)=>g with {Slot=i+1}).ToArray();
                var actor=await db.ApplicationUsers.SingleAsync(x=>x.Id==db.Actor);
                child=new Reservations {
                    CustomerName=stay.CustomerName,NIN=stay.NIN,Address=stay.Address,Country=stay.Country,
                    Mobile=stay.Mobile,Email=stay.Email,GuestCount=guests.Length,SelectedCurrency=stay.SelectedCurrency,
                    CheckInDate=stay.CheckInDate,ExpectedCheckOutDate=stay.ExpectedCheckOutDate,
                    SelectedRooms=source.ToString(),SelectedRoomsNos=number+(line.Exact?"":" (provisional)"),
                    MasterbillId=0,UserId=actor.SecondaryUserId.ToString()
                };
                var accepted=released.Select(n=>n with {Allocation=line with {Guests=guests}}).ToList();
                await SaleWriter.Save(db,child,[source],[],null,accepted);
            }
            await new StayBook(db).SaveRecord(stay,separate?"SeparateLine":"CancelLine",kept);
            await tx.CommitAsync();
            SeparatedReservation=child?.Id;
            return null;
        }
        catch(PricingUnavailable ex) {return ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)) {return "Booking changed. Refresh before retrying.";}
    }

    // Prefer back-to-back stays so the current room remains free for longer continuous bookings.
    private async Task<int?> Compact(Reservations stay,int source)
    {
        var from=await db.AccommodationUnits.SingleOrDefaultAsync(u=>u.RoomId==source && !u.Retired);
        if(from==null) return null;
        var start=stay.CheckInDate;
        var end=stay.ExpectedCheckOutDate;
        var inventory=AccommodationCatalogue.Sellable(db,start,end);
        var taken=ReservationBookingGuard.OverlappingRooms(db,start,end);
        var held=new RoomHolds(db).Active(start,end);
        var options=await db.AccommodationUnits.Where(x=>x.TypeId==from.TypeId && !x.Retired &&
            x.Adults==from.Adults && x.Children==from.Children && x.Layout==from.Layout &&
            x.Accessibility==from.Accessibility && x.RoomId!=source && inventory.Any(r=>r.Id==x.RoomId) &&
            !taken.Any(a=>a.RoomId==x.RoomId) && !held.Any(a=>a.RoomId==x.RoomId))
            .OrderBy(x=>x.Number).Select(x=>x.RoomId).ToListAsync();
        var adjacent=await ReservationBookingGuard.OverlappingRooms(db,start.AddDays(-1),end.AddDays(1),stay.Id)
            .Where(x=>x.CheckOutDate==start || x.CheckInDate==end)
            .Select(x=>new {x.RoomId,Previous=x.CheckOutDate==start}).Distinct().ToListAsync();
        int Score(int id)=>adjacent.Count(x=>x.RoomId==id);
        return options.Where(id=>Score(id)>Score(source)).OrderByDescending(Score).Cast<int?>().FirstOrDefault();
    }

    public async Task<string?> Move(int id, int source, int target, long revision, bool confirm=false,bool optimize=false,bool transfer=false,bool upgrade=false)
    {
        if (!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access, "/Reserve/Edit") || string.IsNullOrEmpty(db.Actor))
            throw new UnauthorizedAccessException();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var stay = await db.Reservations.SingleOrDefaultAsync(r => r.Id == id &&
                r.validity == 1 && r.status == (transfer ? ReservationLifecycle.CheckedIn : ReservationLifecycle.Booked));
            var today=ReservationBookingGuard.HotelToday(db);
            if(upgrade && !transfer || transfer && (!db.CanManageProperty || optimize || confirm ||
                stay==null || today<stay.CheckInDate || today>=stay.ExpectedCheckOutDate))
                return "Only a manager can transfer an active in-house stay.";
            if (stay == null || confirm != (source == target) || await new LinkedInventory(db).ProductFor(id) != null ||
                await db.Revisions.Where(v => v.ReservationId == id).MaxAsync(v => (long?)v.Id) != revision)
                return "Booking changed or unavailable. Reload before moving.";
            if(await SplitStay.Exists(db,id)) return "Use the scheduled room change in billing.";
            var assignments = await db.RoomReservationcs.Where(r => r.ResevationId == id && r.Status == 1).ToListAsync();
            var old = assignments.SingleOrDefault(r => r.RoomId == source);
            if(optimize)
            {
                if(!db.CanManageProperty || confirm || old==null || stay.CheckInDate.Date<ReservationBookingGuard.HotelToday(db))
                    return "Review the provisional booking.";
                var candidate=await Compact(stay,source);
                if(!candidate.HasValue) return "No better continuous placement found. Room remains unchanged.";
                target=candidate.Value;
            }
            if (old == null) return "The original room is no longer assigned to this stay.";
            if (!confirm && assignments.Any(r => r.RoomId == target))
                return "This room is already assigned to the reservation.";
            if (
                await ReservationBookingGuard.HasConflictAsync(db,[target],transfer?today:stay.CheckInDate,stay.ExpectedCheckOutDate,id))
                return "Target is unavailable.";
            var room = await db.Room.SingleOrDefaultAsync(r => r.Id == target && r.IsAvailable == 1);
            var from = await db.AccommodationUnits.SingleOrDefaultAsync(u => u.RoomId == source);
            var to = await db.AccommodationUnits.SingleOrDefaultAsync(u => u.RoomId == target && !u.Retired);
            if (room == null || from == null || to == null || (from.TypeId != to.TypeId) != upgrade)
                return "Choose a mapped unit of the same type.";
            var type = await db.AccommodationTypes.SingleAsync(t => t.Id == to.TypeId);
            if(transfer && (type.Retired || old.CheckInDate>today || old.CheckOutDate!=stay.ExpectedCheckOutDate ||
                await ReservationBookingGuard.OccupiedRooms(db).AnyAsync(x=>x.RoomId==target) ||
                !await new Housekeeping(db).Ready([target]))) return "Choose an inspected, vacant destination.";
            var book = new StayBook(db);
            var nights = await book.ForStay(stay,assignments);
            var first = nights.First(n => n.RoomId == source);
            if(optimize && first.Allocation is not {Exact:false}) return "Only provisional rooms can be optimized.";
            if (confirm)
            {
                if (first.Allocation is not {Exact:false} selected || first.TypeKey!=type.LegacyKey)
                    return "Only a provisional room can be confirmed.";
                await new DeskPolicy(db).CheckArrival(stay,ids:assignments.Select(x=>x.RoomId).ToList());
                var (tenantId,hotelId)=DeskPolicy.Scope(db);
                var locked=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.DeskClaims SET Exact=1 WHERE TenantId={tenantId} AND HotelId={hotelId}
                      AND QuoteId={selected.QuoteId} AND LineId={selected.LineId} AND RoomId={source} AND Exact=0
                    """);
                if (locked!=(stay.ExpectedCheckOutDate-stay.CheckInDate).Days) return "Inventory changed. Review the allocation.";
                var updatedNights=nights.Select(n=>n.RoomId==source ? n with {Allocation=selected with {Exact=true}} : n).ToList();
                await UpdateNumbers(stay,updatedNights);
                await book.SaveRecord(stay,"ConfirmAssignment",updatedNights);
                await tx.CommitAsync();
                return null;
            }
            if(transfer)
            {
                var original=await db.AccommodationTypes.SingleAsync(t=>t.Id==from.TypeId);
                if((to.Adults??type.Adults)<(from.Adults??original.Adults) ||
                    (to.Children??type.Children)<(from.Children??original.Children))
                    return "The destination has less capacity.";
                if(first.Allocation is {} line)
                {
                    var policy=(await new DeskPolicy(db).Read()).GetValueOrDefault(type.Id)??OccupancyRules.Default(type);
                    if(policy.Check(line.Guests,line.Beds,line.Cots,to.Adults??type.Adults,to.Children??type.Children)!=null ||
                        line.Access.Length>0 && !(to.Accessibility??type.Accessibility??"").Split(',',StringSplitOptions.TrimEntries)
                            .Contains(line.Access,StringComparer.OrdinalIgnoreCase))
                        return "Review guest capacity and accessibility requirements.";
                    var (t,h)=DeskPolicy.Scope(db);
                    await DeskBooking.Expire(db);
                    var count=await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE dbo.DeskClaims SET RoomId={target},Exact=1
                        WHERE TenantId={t} AND HotelId={h} AND QuoteId={line.QuoteId} AND LineId={line.LineId}
                        AND RoomId={source} AND ServiceDate>={today} AND ServiceDate<{stay.ExpectedCheckOutDate}
                        """);
                    if(count!=(stay.ExpectedCheckOutDate-today).Days) return "Review remaining claims.";
                }
                else
                {
                    if(assignments.Count!=1) return "Review the guest allocation before transfer.";
                    await new DeskPolicy(db).Quick([target],stay.GuestCount,first.Plan,null);
                }
                await new Housekeeping(db).Vacate(source);
            }
            else if (first.Allocation is {} a)
            {
                if (a.Exact) return "This room assignment is locked.";
                if (type.Retired || first.TypeKey!=type.LegacyKey) return "Choose a mapped unit of the same type.";
                if (
                    a.Access.Length>0 && !(to.Accessibility??type.Accessibility??"").Split(',',StringSplitOptions.TrimEntries).Contains(a.Access,StringComparer.OrdinalIgnoreCase))
                    return "The destination does not meet the booked accessibility requirements.";
                var rule=(await new DeskPolicy(db).Read()).GetValueOrDefault(type.Id)??OccupancyRules.Default(type);
                if ((to.Adults??type.Adults)<(from.Adults??type.Adults)) return "The destination has less capacity.";
                if (rule.Version!=a.PolicyVersion)
                    return "Capacity or policy changed. Review the accepted allocation.";
                rule.Check(a.Guests,a.Beds,a.Cots,to.Adults??type.Adults,to.Children??type.Children);
                var (tenant,hotel)=DeskPolicy.Scope(db);
                await DeskBooking.Expire(db);
                var updated=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.DeskClaims SET RoomId={target} WHERE TenantId={tenant} AND HotelId={hotel}
                    AND QuoteId={a.QuoteId} AND LineId={a.LineId} AND RoomId={source} AND Exact=0
                    """);
                if (updated!=(stay.ExpectedCheckOutDate-stay.CheckInDate).Days) return "Review inventory claims.";
            }
            else if (first.Plan is { } plan && (plan.Adults > (to.Adults ?? type.Adults) || plan.Ages.Length > (to.Children ?? type.Children)))
                return "Destination capacity is insufficient.";
            if (first.Plan == null && ((to.Adults ?? type.Adults) < (from.Adults ?? type.Adults) ||
                (to.Children ?? type.Children) < (from.Children ?? type.Children)))
                return "Choose a destination with equivalent or greater capacity.";
            old.Status = 2;
            db.RoomReservationcs.Add(new RoomReservationcs { RoomId = target, ResevationId = id, Status = 1,
                CheckInDate = transfer?today:old.CheckInDate, CheckOutDate = old.CheckOutDate, roomPrice = old.roomPrice });
            if(transfer && old.CheckInDate<today) old.CheckOutDate=today;
            // The commercial line keeps its original sold terms. Physical dates live on the assignments.
            var moved=nights.Select(n => n.RoomId == source ? n with { RoomId = target,
                Allocation=transfer && n.Allocation!=null ? n.Allocation with {Exact=true} : n.Allocation } : n).ToList();
            await UpdateNumbers(stay,moved);
            await book.SaveRecord(stay,transfer?(upgrade?"InHouseUpgrade":"InHouseTransfer"):optimize?"OptimizeAssignment":"Reassign",moved,new Dictionary<int,int> { [source] = target });
            await tx.CommitAsync();
            return null;
        }
        catch (PricingUnavailable ex) { return ex.Message; }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex)) { return "Availability changed. Reload before retrying."; }
    }
}
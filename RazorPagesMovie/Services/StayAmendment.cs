using System.Data;
using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public sealed class StayAmendment(RazorPagesMovieContext db)
{
    public record Preview(DateTime Previous,DateTime Departure,string Currency,decimal Before,
        List<Night> Nights,string Stamp,DepartureDecision Decision,decimal GuestBefore,decimal GuestAfter,
        List<Night> Removed,string[] Cancellation);
    static PricingUnavailable Changed()=>new("Review the latest booking, dates, room capacity and prices. Reload the reservation and check the terms.");

    public async Task<Preview> Review(int id,long revision,DateTime departure,string? accepted=null,
        string payer="Guest",string? reason=null,bool reviewed=false,string? direction=null,
        string? priceMode=null,decimal? agreedTotal=null)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(!db.CanManageProperty || !db.CanVisit("/Reserve/Amend")) throw new UnauthorizedAccessException();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var stay=await db.Reservations.SingleOrDefaultAsync(x=>x.Id==id && x.validity==1 &&
            x.DiscountRate==0 && (x.status==ReservationLifecycle.Booked || x.status==ReservationLifecycle.CheckedIn));
        var last=await db.Revisions.Where(x=>x.ReservationId==id).OrderByDescending(x=>x.Id).FirstOrDefaultAsync();
        if(stay==null || last?.Id!=revision || departure.Date!=departure || departure<=stay.CheckInDate ||
            departure==stay.ExpectedCheckOutDate || departure<ReservationBookingGuard.HotelToday(db) ||
            (departure-stay.CheckInDate).Days>366 || await new LinkedInventory(db).ProductFor(id)!=null) throw Changed();
        var sale=JsonSerializer.Deserialize<StaySnapshot>(last.Snapshot);
        if(sale?.Nights==null || sale.Currency==null || sale.Currency!=stay.SelectedCurrency ||
            sale.Departure!=stay.ExpectedCheckOutDate || sale.Arrival!=stay.CheckInDate ||
            sale.Nights.Count==0 || sale.Agency!=stay.IsThirdPartyBooking || sale.Handler!=stay.ThirdPartyHandlerId) throw Changed();
        var channel=(await DepartureSource.Load(db,[id])).GetValueOrDefault(id)??throw Changed();
        var pricing=new SourcePricing(db);
        var extend=departure>sale.Departure;
        if(direction!=null && direction!=(extend?"Extend":"Shorten"))
            throw new PricingUnavailable("Choose a date matching the selected action.");
        if(!extend) payer="Shorten";
        if(channel.Partner && !pricing.Allowed("price.contract"))
            throw new PricingUnavailable("Partner pricing permission required.");
        if(extend && (payer is not ("Guest" or "Partner" or "Free") || payer=="Partner" && !channel.Partner ||
            payer=="Free" && !pricing.Allowed("price.free")))
            throw new PricingUnavailable("Check the payer and complimentary pricing permission.");
        reason=reason?.Trim()??"";
        if(reason.Length>200 || (channel.Partner || payer=="Free") && reason.Length<3)
            throw new PricingUnavailable("Enter a partner confirmation reference or approval reason (3–200 characters).");
        if(accepted!=null && (channel.Partner || payer=="Free" || !extend && sale.Nights.Any(n=>n.Plan!=null || n.Payer=="Free")) && !reviewed)
            throw new PricingUnavailable("Confirm the booking terms before saving.");
        var priceExtension=extend && payer!="Free";
        if(priceExtension && !channel.Partner) priceMode??="Published";
        if(!priceExtension && (priceMode!=null || agreedTotal!=null)) throw Changed();
        var decision=new DepartureDecision(channel.Label,payer,reason,sale.Departure,reviewed,priceMode,agreedTotal);
        var assignments=await db.RoomReservationcs.Where(x=>x.ResevationId==id && x.Status==1).ToListAsync();
        var original=sale.Nights.DistinctBy(n=>n.RoomId).OrderBy(n=>n.RoomId).ToArray();
        var split=sale.Nights.Any(n=>n.Split);
        if(split){
            if(!SplitStay.Matches(sale.Nights,assignments,sale.Arrival,sale.Departure)) throw Changed();
            var finalRoom=assignments.MaxBy(x=>x.CheckInDate)!;
            if(departure<=finalRoom.CheckInDate) throw new PricingUnavailable("Keep at least one night after the room change.");
            original=original.Where(n=>n.RoomId==finalRoom.RoomId).ToArray();
        }
        if(!split && sale.Nights.GroupBy(n=>n.RoomId).Any(g=>g.Select(n=>n.Date).Distinct().Count()!=(sale.Departure-sale.Arrival).Days ||
            g.Count()!=(sale.Departure-sale.Arrival).Days || g.Any(n=>n.Date<sale.Arrival || n.Date>=sale.Departure))) throw Changed();
        if(!split && (!original.Select(x=>x.RoomId).SequenceEqual(assignments.Select(x=>x.RoomId).Order()) ||
            assignments.Any(x=>x.CheckInDate!=sale.Arrival || x.CheckOutDate!=sale.Departure))) throw Changed();
        if(sale.Nights.Any(n=>n.Allocation==null) && sale.Nights.Any(n=>n.Allocation!=null)) throw Changed();
        if(sale.Nights.Any(n=>n.Plan!=null)){
            foreach(var plan in original.Where(n=>n.Plan!=null).Select(n=>n.Plan!).DistinctBy(p=>p.Id)){
                var active=await new PlanPricing(db).Latest().SingleOrDefaultAsync(x=>x.Id==plan.Id);
                if(active==null || active.Version!=plan.Version || (departure-sale.Arrival).Days<active.Terms.Minimum || (departure-sale.Arrival).Days>active.Terms.Maximum ||
                    active.Terms.NoDeparture && departure>=active.Terms.From && departure<active.Terms.Until)
                    throw new PricingUnavailable("Check the booked plan version and minimum stay.");
                if(extend && payer=="Guest" && priceMode!="Agreed" && active.Terms.PartnerOnly)
                    throw new PricingUnavailable("Use a separate guest booking for a partner-only plan.");
            }
        }
        var nights=sale.Nights.Where(n=>n.Date<departure).ToList();
        if(departure>sale.Departure)
        {
            var ids=original.Select(n=>n.RoomId).ToList();
            if(await ReservationBookingGuard.HasConflictAsync(db,ids,sale.Departure,departure,id)) throw Changed();
            var adjustment=0m;
            if(payer!="Free" && (payer=="Partner" || !channel.Partner)){
                var rules=await pricing.Rules();
                var rule=stay.ThirdPartyHandlerId is int partner ? rules.FirstOrDefault(x=>x.PartnerId==partner)
                    : rules.FirstOrDefault(x=>x.Code==channel.Key && x.PartnerId==null);
                if(rule?.Active==false || rule==null && stay.ThirdPartyHandlerId==null) throw Changed();
                if(channel.AgreementId==null) adjustment=rule?.Adjustment??0;
            }
            if(original[0].Allocation==null){
                if(channel.AgreementId!=null || original.Length!=1) throw new PricingUnavailable("Review the legacy agreement or room allocation before extending.");
                var previous=original[0];
                await new DeskPolicy(db).Quick(ids,sale.Guests,previous.Plan,null);
                var added=await new StayBook(db).Quote(id,ids,sale.Departure,departure,sale.Currency);
                if(previous.Plan is {} plan){
                    var offer=await new PlanPricing(db).Resolve(plan.Id.ToString(),sale.Guests,string.Join(",",plan.Ages),
                        sale.Departure,departure,explain:true);
                    if(offer==null || offer.Plan.Version!=plan.Version || !offer.Eligible.Contains(previous.RoomId)) throw Changed();
                    added=offer.Apply(added,sale.Currency);
                }
                nights.AddRange(added.Select(n=>DepartureTerms.Assign(n,payer,adjustment) with {Split=split}));
            }else{
                var types=await db.AccommodationUnits.Where(u=>ids.Contains(u.RoomId)).ToDictionaryAsync(x=>x.RoomId,x=>x.TypeId);
                var party=original.SelectMany(n=>n.Allocation!.Guests).OrderBy(x=>x.Slot).ToArray();
                var lines=original.Select(n=>new DeskLine(types.GetValueOrDefault(n.RoomId),n.RoomId,n.Plan?.Id,
                    n.Allocation!.Guests.Select(x=>x.Slot).ToArray(),n.Allocation.Beds,n.Allocation.Cots)).ToArray();
                var request=new DeskRequest(sale.Departure,departure,party.Count(x=>x.Kind=="Adult"),
                    party.Where(x=>x.Kind=="Child").Select(x=>x.AgeYears??-1).ToArray(),party.Count(x=>x.Kind=="Infant"),
                    sale.Currency,lines,Access:original[0].Allocation!.Access,
                    Source:stay.ThirdPartyHandlerId,Reference:stay.ThirdPartyHandlerId.HasValue?stay.BookingReference??"":"",
                    Plan:channel.AgreementId.HasValue?original[0].Plan?.Id:null,AgreementId:channel.AgreementId);
                if(!party.SequenceEqual(request.Party())) throw Changed();
                var quote=(await DeskSearch.Load(db,request)).Build(lines);
                foreach(var line in quote.Lines)
                {
                    var prior=original.Single(x=>x.RoomId==line.Physical);
                    if(line.Exceptions.Length!=0 || line.Nights.Any(n=>n.TypeKey!=prior.TypeKey || n.Plan?.Version!=prior.Plan?.Version) ||
                        prior.Allocation!.PolicyVersion!=line.Version) throw Changed();
                    nights.AddRange(line.Nights.Select(n=>DepartureTerms.Assign(n with {Allocation=prior.Allocation},payer,adjustment)));
                }
            }
        }
        if(priceExtension)
            DepartureTerms.PriceExtension(nights,sale.Departure,payer,priceMode,agreedTotal,pricing.Allowed);
        var stamp=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {t,h,id,revision,departure,nights,channel,payer,reason,priceMode,agreedTotal,db.Actor})));
        var preview=new Preview(sale.Departure,departure,sale.Currency,sale.Nights.Sum(x=>x.Gross),nights,stamp,decision,
            sale.Nights.Where(n=>DepartureTerms.Guest(n,sale.Agency)).Sum(n=>n.Gross),
            nights.Where(n=>DepartureTerms.Guest(n,sale.Agency)).Sum(n=>n.Gross),
            sale.Nights.Where(n=>n.Date>=departure).ToList(),
            original.Select(n=>n.Plan?.Cancellation??"").Where(x=>x.Length>0).Distinct().ToArray());
        if(accepted!=null)
        {
            if(accepted!=stamp) throw Changed();
            await DeskBooking.Expire(db);
            foreach(var item in assignments)
            {
                if(split && item.RoomId!=original[0].RoomId) continue;
                var allocation=original.Single(n=>n.RoomId==item.RoomId).Allocation;
                if(allocation==null){item.CheckOutDate=departure;continue;}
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
            await new StayBook(db).SaveRecord(stay,"ChangeDeparture",nights,decision:decision);
            if(channel.Partner){
                var message=$"Review departure #{id} · {departure:yyyy-MM-dd} · {payer}";
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.ChannelUpdates(TenantId,HotelId,Label,EventName)
                    VALUES({t},{h},{channel.Label[..Math.Min(80,channel.Label.Length)]},{message})
                    """);
            }
        }
        await tx.CommitAsync();
        return preview;
    }
}
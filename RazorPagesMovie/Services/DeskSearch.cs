using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Diagnostics;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public record DeskLine(Guid Type,int? Room,Guid? Plan,int[] Slots,int Beds=0,int Cots=0);
public record DeskRequest(DateTime Arrival,DateTime Departure,int Adults,int[] Ages,int Infants,
    string Currency,DeskLine[] Lines,int Quantity=0,Guid? Preferred=null,Guid? Plan=null,
    string Rank="Price",string Access="",string Preference="",bool CommercialOnly=false,bool ComparePlans=false,string Meal="",
    int? Source=null,string Reference="",int? PreferredRoom=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] Guid? AgreementId=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] SaleInput? Sale=null)
{
    public PartySlot[] Party()
    {
        if (Departure<=Arrival || Arrival!=Arrival.Date || Departure!=Departure.Date ||
            (Departure-Arrival).Days>366 || Currency is not ("USD" or "LKR") ||
            Ages==null || Ages.Any(a=>a is <0 or >17) || Adults is <1 or >100 || Infants is <0 or >100 ||
            Adults+Infants+Ages.Length>100 || Quantity<0 || Quantity>Adults || Lines==null || Lines.Length>Adults ||
            Reference==null || Reference.Length>80 || !Source.HasValue && Reference.Length>0 ||
            Meal==null || Meal.Length>100 || Access?.Length>120 || Preference?.Length>120 || Access==null || Preference==null ||
            Lines.Any(l=>l==null || l.Slots==null || l.Slots.Length>100))
            throw new PricingUnavailable("Check stay dates (1–366 nights), currency, party (1–100), ages and room count. Each room needs an adult.");
        return Enumerable.Range(1,Adults+Ages.Length+Infants).Select(i=>i<=Adults ? new PartySlot(i,"Adult",null)
            : i<=Adults+Ages.Length ? new PartySlot(i,"Child",Ages[i-Adults-1]) : new PartySlot(i,"Infant",null)).ToArray();
    }
}
public record DeskUnit(int Id,string Number,int Adults,int Children,string Accessibility,string Layout,string Zone="");
public record DeskType(Guid Id,string Name,OccupancyRules Rules,TypeRate Rate,DeskUnit[] Units);
public record DeskOffer(Guid LineId,DeskLine Input,string Name,int Physical,string Number,
    int Version,PartySlot[] Party,Night[] Nights,ExceptionRule[] Exceptions,string[] Warnings,int Ceiling,bool SeparateApprover,string Zone)
{
    public decimal Total => Nights.Sum(n=>n.Gross);
}
public record DeskQuote(DeskRequest Request,DeskOffer[] Lines)
{
    public decimal Total=>Lines.Sum(l=>l.Total);
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Agreement? Terms {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SaleReview? Pricing {get;init;}
}
public record Options(DeskQuote[] Choices,bool Incomplete,string? Next=null);

public sealed class DeskSearch(DeskRequest request,DeskType[] types,RatePlan[] plans,DateTime today)
{
    private Agreement? agreement;
    private decimal? fxRate;
    private int? fxId;
    private readonly PartySlot[] party=request.Party();
    private readonly Dictionary<Guid,DeskType> catalogue=types.ToDictionary(t=>t.Id);
    private readonly Dictionary<Guid,PlanTerms> terms=plans.ToDictionary(p=>p.Id,p=>p.Terms);
    private readonly Dictionary<Guid,Night[]> basis=[];
    public static async Task<DeskSearch> Load(RazorPagesMovieContext db,DeskRequest input,Guid? claimed=null)
    {
        DeskPolicy.Scope(db);
        input.Party();
        var today=ReservationBookingGuard.HotelToday(db);
        if (input.Arrival<today) throw new PricingUnavailable("Arrival precedes the property business date.");
        if(input.Source.HasValue && (!await db.ThirdPartyHandlers.AnyAsync(x=>x.Id==input.Source) ||
            (await new SourcePricing(db).Rules()).Any(x=>x.PartnerId==input.Source && !x.Active)))
            throw new PricingUnavailable("Choose a booking source at the current property.");
        var rates=await new TypePricing(db).Current();
        var rules=await new DeskPolicy(db).Read();
        var names=await RoomTypeNames.Load(db);
        var rooms=AccommodationCatalogue.Sellable(db,input.Arrival,input.Departure);
        if (!input.CommercialOnly)
        {
            var holds=new RoomHolds(db).Active(input.Arrival,input.Departure);
            if (claimed.HasValue) holds=holds.Where(h=>h.Token!=claimed.Value);
            var taken=ReservationBookingGuard.OverlappingRooms(db,input.Arrival,input.Departure);
            rooms=rooms.Where(r=>!holds.Any(h=>h.RoomId==r.Id) && !taken.Any(a=>a.RoomId==r.Id));
        }
        var inventory=await (from u in db.AccommodationUnits.AsNoTracking()
            join r in rooms on u.RoomId equals r.Id
            join t in db.AccommodationTypes on u.TypeId equals t.Id
            where !u.Retired && !t.Retired && t.LegacyKey==r.RoomType
            orderby r.Id
            select new { u.TypeId, Unit=new DeskUnit(r.Id,u.Number,u.Adults??t.Adults,u.Children??t.Children,
                u.Accessibility??t.Accessibility??"",u.Layout??t.Layout??"") }).ToListAsync();
        var zones=new Dictionary<int,string>();
        if(input.Rank=="Nearby")
        {
            var records=await db.UnitRecords.AsNoTracking().Where(x=>!db.UnitRecords.Any(y=>y.Code==x.Code && y.Version>x.Version))
                .Select(x=>new{x.Code,x.Rules}).ToListAsync();
            foreach(var rec in records)
            {
                if(!int.TryParse(rec.Code,out int key)) continue;
                using var data=JsonDocument.Parse(rec.Rules);
                string Part(string name)=>data.RootElement.TryGetProperty(name,out var v)?v.GetString()?.Trim()??"":"";
                var floor=Part("Floor");
                if(floor.Length>0) zones[key]=string.Join(" / ",Part("Building"),Part("Wing"),floor);
            }
        }
        var grouped=inventory.ToLookup(u=>u.TypeId,u=>u.Unit with {Zone=zones.GetValueOrDefault(u.Unit.Id,"")});
        var all=await db.AccommodationTypes.AsNoTracking().Where(t=>!t.Retired &&
            (t.ActiveFrom==null || t.ActiveFrom<=input.Arrival) && (t.ActiveUntil==null || t.ActiveUntil>=input.Departure))
            .OrderBy(t=>t.Code).ToListAsync();
        if(input.Sale?.Method=="Negotiated" && input.Plan==null && !input.ComparePlans &&
            await new SourcePricing(db).ManualTax() is decimal tax)
            foreach(var type in all.Where(x=>!rates.ContainsKey(x.LegacyKey)))
                rates[type.LegacyKey]=new TypeRate{Id=Guid.Empty,Version=0,Code=type.LegacyKey,Rules=JsonSerializer.Serialize(new RateCalendar{Tax=tax})};
        var types=all.Where(t=>rates.ContainsKey(t.LegacyKey)).Select(t=>new DeskType(t.Id,
            RoomTypeNames.Display(names,t.LegacyKey),rules.GetValueOrDefault(t.Id)??OccupancyRules.Default(t),
            rates[t.LegacyKey],grouped[t.Id].ToArray())).ToArray();
        var plans=await new PlanPricing(db).Latest().Where(p=>!p.Closed).ToArrayAsync();
        var fx=await db.ExchangeRate.AsNoTracking().Where(x=>x.ExchangeRateName=="USD" && x.ExchangeRateAmount>0)
            .OrderByDescending(x=>x.CreatedDate).ThenByDescending(x=>x.Id).FirstOrDefaultAsync();
        Agreement? contract=null;
        if(input.AgreementId.HasValue)
        {
            contract=await new TradeTerms(db).Current().SingleOrDefaultAsync(x=>x.Id==input.AgreementId.Value);
            if(db.Rights?.Has("price.contract")==false || contract==null || input.Source!=contract.HandlerId || input.Arrival<contract.Starts ||
                input.Departure>contract.Ends || input.Plan!=contract.PlanId || input.ComparePlans ||
                !plans.Any(p=>p.Id==contract.PlanId) || string.IsNullOrWhiteSpace(input.Reference))
                throw new PricingUnavailable("Review agreement, source, reference, stay dates and published plan.");
        }
        plans=plans.Where(p=>!p.Terms.PartnerOnly || contract?.PlanId==p.Id).ToArray();
        if(input.Plan.HasValue && !plans.Any(p=>p.Id==input.Plan.Value) ||
            input.Lines.Any(l=>l.Plan.HasValue && !plans.Any(p=>p.Id==l.Plan.Value)))
            throw new PricingUnavailable("Choose an eligible published plan and matching agreement.");
        return new(input,types,plans,today){agreement=contract,fxRate=fx?.ExchangeRateAmount,fxId=fx?.Id};
    }

    private DeskOffer Price(DeskLine line,DeskType type,DeskUnit unit,Guid id)
    {
        if(agreement!=null && line.Plan!=agreement.PlanId) throw new PricingUnavailable("Use the agreed plan for every room.");
        var occupants=line.Slots.Select(s=>party[s-1]).ToArray();
        var rules=type.Rules;
        var issues=new List<ExceptionRule>();
        if (rules.Check(occupants,line.Beds,line.Cots,unit.Adults,unit.Children) is {} issue) issues.Add(issue);
        if (request.Access.Length>0 && !unit.Accessibility.Split(',',StringSplitOptions.TrimEntries)
            .Contains(request.Access,StringComparer.OrdinalIgnoreCase))
            throw new PricingUnavailable("Required accessibility feature unavailable.");
        if (!basis.TryGetValue(type.Id,out var nights))
        {
            if(type.Rate.Id==Guid.Empty && (line.Plan!=null || line.Beds!=0 || line.Cots!=0))
                throw new PricingUnavailable("Use standard rooms without extras for unpublished rates.");
            var calendar=RateCalendar.Read(type.Rate);
            nights=basis[type.Id]=Enumerable.Range(0,(request.Departure-request.Arrival).Days)
                .Select(d=>type.Rate.Id==Guid.Empty ? new Night(0,request.Arrival.AddDays(d),0,calendar.Tax,0,null,null,null,TypeKey:type.Rate.Code,Source:"Unlisted")
                    :TypePricing.Resolve(type.Rate,calendar,request.Arrival.AddDays(d),request.Currency)).ToArray();
        }
        if (line.Plan is Guid key)
        {
            if (!terms.TryGetValue(key,out var plan) || !plan.Types.Contains(line.Type))
                throw new PricingUnavailable("Plan changed or ineligible for this type.");
            var ages=occupants.Where(p=>p.Kind=="Child").Select(p=>p.AgeYears!.Value).ToArray();
            var lead=(request.Arrival-today).Days;
            void Restrict(bool failed,bool allowed,string rule,string expected,string actual)
            {
                if (!failed) return;
                if (!allowed) throw new PricingUnavailable(rule+" requires "+expected+".");
                issues.Add(new(rule,expected,actual));
            }
            Restrict(nights.Length<plan.Minimum || nights.Length>plan.Maximum,rules.StayApproval,"Length",
                $"{plan.Minimum}–{plan.Maximum} nights",nights.Length.ToString());
            Restrict(lead<plan.Lead || lead>plan.Advance,rules.StayApproval,"Lead",
                $"{plan.Lead}–{plan.Advance} days",lead.ToString());
            Restrict(plan.StopSell && request.Arrival<plan.Until && request.Departure>plan.From,rules.SalesApproval,
                "StopSell","No sales in this window","Sell these nights");
            Restrict(plan.NoArrival && request.Arrival>=plan.From && request.Arrival<plan.Until,rules.SalesApproval,
                "Arrival","No arrivals",request.Arrival.ToString("yyyy-MM-dd"));
            Restrict(plan.NoDeparture && request.Departure>=plan.From && request.Departure<plan.Until,rules.SalesApproval,
                "Departure","No departures",request.Departure.ToString("yyyy-MM-dd"));
            var quote=new PlanQuote(plans.Single(p=>p.Id==key),occupants.Count(p=>p.Kind=="Adult"),ages,[]);
            nights=quote.Apply(nights.ToList(),request.Currency).ToArray();
        }
        var extras=line.Beds*rules.Extra.Get(request.Currency)+line.Cots*rules.Cot.Get(request.Currency);
        var priced=nights.Select(n=>n with {RoomId=unit.Id,LkrPerUsd=fxRate,ExchangeRateId=fxId,SoldType=type.Name,Gross=n.Gross+extras,
            Supplement=n.Supplement+extras,IncludedTax=TypePricing.IncludedTax(n.Gross+extras,n.TaxPercent)}).ToArray();
        string[] warnings=request.Preference.Length>0 && !unit.Layout.Contains(request.Preference,StringComparison.OrdinalIgnoreCase)
            ? ["Preferred bed layout unavailable"] : [];
        return new(id,line,type.Name,unit.Id,unit.Number,rules.Version,occupants,priced,issues.ToArray(),warnings,rules.Physical,rules.SeparateApprover,unit.Zone);
    }

    public DeskQuote Build(DeskLine[] lines,DeskOffer[]? protectedLines=null,Func<bool>? stop=null)
    {
        if (lines.Length==0 || lines.Any(l=>l.Slots.Length==0) || lines.SelectMany(x=>x.Slots).Any(s=>s<1 || s>party.Length))
            throw new PricingUnavailable("Add rooms and select guests from the party.");
        OccupancyRules.ValidateParty(lines.SelectMany(l=>l.Slots.Select(s=>party[s-1])).ToArray(),party.Length);
        var order=Enumerable.Range(0,lines.Length).OrderByDescending(i=>lines[i].Room.HasValue).ToArray();
        var placed=new DeskOffer[lines.Length];
        var used=new HashSet<int>();
        string failure="No continuous room available for the full stay. Change rooms or dates.";
        int attempts=0;
        bool Place(int pos)
        {
            if (pos==order.Length) return true;
            int i=order[pos];
            var line=lines[i];
            if (!catalogue.TryGetValue(line.Type,out var type))
                throw new PricingUnavailable("Missing published pricing or inactive accommodation type.");
            var fixedRoom=protectedLines?[i].Physical??line.Room;
            var preferredZones=order.Take(pos).Select(k=>placed[k].Zone).Where(z=>z.Length>0).ToHashSet();
            foreach (var unit in type.Units.OrderByDescending(u=>u.Id==request.PreferredRoom)
                .ThenByDescending(u=>preferredZones.Contains(u.Zone))
                .ThenByDescending(u=>u.Layout.Contains(request.Preference,StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(u=>u.Zone.Length>0))
            {
                if (++attempts>20000 || stop?.Invoke()==true) throw new SearchLimit();
                if ((fixedRoom.HasValue && fixedRoom!=unit.Id) || used.Contains(unit.Id)) continue;
                try { placed[i]=Price(line,type,unit,protectedLines?[i].LineId??Guid.NewGuid()); }
                catch (PricingUnavailable e) { failure=e.Message; continue; }
                used.Add(unit.Id);
                if (Place(pos+1)) return true;
                used.Remove(unit.Id);
            }
            return false;
        }
        if (!Place(0)) throw new PricingUnavailable(failure);
        return new(request with {Lines=lines},placed){Terms=agreement};
    }

    public sealed class SearchLimit : Exception { }
    public Options Recommend(int milliseconds=2500,int limit=10000,bool distribute=false,string? cursor=null)
    {
        var timer=Stopwatch.StartNew();
        // Page only completed searches. Never resume from a stale inventory view.
        string Stamp(int position)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new {position,request,today,fxId,fxRate,agreement,
                Types=types.Select(t=>new {t.Id,t.Name,Tariff=t.Rate.Id,t.Units,t.Rules.Version}),
                Plans=plans.Select(p=>p.Id).Order()})));
        var offsetPage=0;
        if(cursor!=null)
        {
            var parts=cursor.Split('.',2);
            if(parts.Length!=2 || !int.TryParse(parts[0],out offsetPage) || offsetPage is not (10 or 20) ||
                parts[1]!=Stamp(offsetPage)) throw new PricingUnavailable("Availability or prices changed. Compare options again.");
        }
        int keep=offsetPage+10;
        bool more=false;
        if (distribute && request.Lines.Length==0) throw new PricingUnavailable("Select rooms before distributing guests.");
        int nodes=0;
        bool Stop()=>nodes>=limit || timer.ElapsedMilliseconds>=milliseconds;
        var found=new Dictionary<string,DeskQuote>();
        IOrderedEnumerable<KeyValuePair<string,DeskQuote>> Ordered()=>found.OrderBy(x=>request.PreferredRoom.HasValue &&
            !x.Value.Lines.Any(l=>l.Physical==request.PreferredRoom)).ThenBy(x=>request.Rank switch
        {
            "Fewest"=>x.Value.Lines.Length,
            "Mixed"=>-x.Value.Lines.Select(l=>l.Input.Type).Distinct().Count(),
            "Property"=>x.Value.Lines.Sum(l=>catalogue[l.Input.Type].Rules.Priority),
            "Nearby"=>x.Value.Lines.Any(l=>l.Zone.Length==0)?101:x.Value.Lines.Select(l=>l.Zone).Distinct().Count(),
            "Family"=>x.Value.Lines.Count(l=>l.Party.Any(p=>p.Kind!="Adult")),
            "Same"=>x.Value.Lines.Select(l=>l.Input.Type).Distinct().Count(),
            "Fit"=>x.Value.Lines.Sum(l=>catalogue[l.Input.Type].Rules.Normal-l.Party.Length),
            "Preference"=>x.Value.Lines.Sum(l=>l.Warnings.Length),
            _=>0
        }).ThenBy(x=>x.Value.Total).ThenBy(x=>x.Key,StringComparer.Ordinal);
        var candidates=types.Where(t=>t.Units.Length>0 && (distribute || !request.Preferred.HasValue || t.Id==request.Preferred))
            .OrderBy(t=>t.Name,StringComparer.Ordinal).ToArray();
        var stack=new List<DeskLine>();
        var counts=new Dictionary<Guid,int>();
        var seen=new HashSet<string>();
        var adults=party.Where(p=>p.Kind=="Adult").ToArray();
        var kids=party.Where(p=>p.Kind!="Adult").OrderBy(p=>p.Kind).ThenBy(p=>p.AgeYears).ToArray();
        var incomplete=false;
        string Key(DeskLine l)=>l.Type+"-"+l.Plan+"-"+l.Room+"-"+string.Join(".",l.Slots.Select(s=>party[s-1].Kind+party[s-1].AgeYears).Order());
        // Plan eligibility is constant across branches of this recommendation.
        var planOptions = new Dictionary<Guid, Guid?[]>();
        Guid?[] Choices(DeskType type)
        {
            if (planOptions.TryGetValue(type.Id, out var cached)) return cached;
            return planOptions[type.Id] = request.ComparePlans || request.Meal.Length>0 ?
                    plans.Where(p=>terms[p.Id].Types.Contains(type.Id) && terms[p.Id].Meals.Contains(request.Meal,StringComparison.OrdinalIgnoreCase))
                        .OrderBy(p=>p.Code,StringComparer.Ordinal).Select(p=>(Guid?)p.Id)
                        .Concat(request.Meal.Length>0?Array.Empty<Guid?>():new Guid?[]{null}).ToArray() : [request.Plan];
        }
        void Visit(int first,int offset,int remaining,PartySlot[] children)
        {
            if (++nodes>=limit || Stop()) throw new SearchLimit();
            if (remaining==0)
            {
                if (children.Length>0 || distribute && stack.Count!=request.Lines.Length || request.Quantity>0 && stack.Count!=request.Quantity) return;
                var signature=string.Join("|",stack.Select(Key).Order());
                if (!seen.Add(signature)) return;
                try
                {
                    var q=Build(stack.ToArray(),null,Stop);
                    if (q.Lines.All(l=>l.Exceptions.Length==0)) {
                        found[signature]=q;
                        if(found.Count>keep) {more=true;found.Remove(Ordered().Last().Key);}
                    }
                }
                catch(PricingUnavailable) { }
                return;
            }
            if (request.Quantity>0 && stack.Count>=request.Quantity || distribute && stack.Count>=request.Lines.Length) return;
            var template=distribute?request.Lines[stack.Count]:null;
            for (int t=first;t<candidates.Length;t++)
            {
                var type=candidates[t];
                if(template!=null && template.Type!=type.Id) continue;
                Guid?[] choices = template != null ? [template.Plan] : Choices(type);
                var count=counts.GetValueOrDefault(type.Id);
                if (count>=type.Units.Length) continue;
                counts[type.Id]=count+1;
                for (int a=Math.Min(remaining,type.Rules.Normal);a>=type.Rules.Supervision;a--)
                {
                    var selected=new List<PartySlot>();
                    void Distribute(int start)
                    {
                        if (++nodes>=limit || Stop()) throw new SearchLimit();
                        if (remaining>a || selected.Count==children.Length)
                        {
                            var slots=adults.Skip(offset).Take(a).Concat(selected).Select(p=>p.Slot).ToArray();
                            foreach(var plan in choices)
                            {
                                stack.Add(new(type.Id,template?.Room,plan,slots,template?.Beds??0,
                                    template?.Cots??(type.Rules.ShareBed?0:selected.Count(p=>p.Kind=="Infant"))));
                                Visit(distribute?0:t,offset+a,remaining-a,selected.Count == 0 ? children : children.Except(selected).ToArray());
                                stack.RemoveAt(stack.Count-1);
                            }
                        }
                        if (a+selected.Count>=type.Rules.Normal) return;
                        for(int k=start;k<children.Length;k++)
                        {
                            if (k>start && children[k].Kind==children[k-1].Kind && children[k].AgeYears==children[k-1].AgeYears) continue;
                            selected.Add(children[k]);
                            Distribute(k+1);
                            selected.RemoveAt(selected.Count-1);
                        }
                    }
                    Distribute(0);
                }
                counts[type.Id]=count;
            }
        }
        try { Visit(0,0,adults.Length,kids); } catch(SearchLimit) { incomplete=true; }
        if(incomplete && offsetPage>0) throw new PricingUnavailable("Search timed out. Narrow the dates or select rooms manually.");
        var next=more && !incomplete && keep<30 ? keep+"."+Stamp(keep) : null;
        return new(Ordered().Skip(offsetPage).Take(10).Select(x=>x.Value).ToArray(),incomplete || more && keep==30,next);
    }
}

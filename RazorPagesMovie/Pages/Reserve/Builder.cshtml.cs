using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Services;
using RazorPagesMovie.Models;
using RazorPagesMovie.Data;
using System.Text.Json;

namespace RazorPagesMovie.Pages.Reserve;

[Microsoft.AspNetCore.Authorization.Authorize]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class BuilderModel(RazorPagesMovieContext db):PageModel
{
    public FinancialDesk? Payments {get;private set;}
    public string DataJson {get;private set;}="{}";
    public string? Recovery {get;private set;}
    public async Task OnGetAsync(Guid? resume=null)
    {
        DeskPolicy.Scope(db);
        if(db.Rights?.Money("Deposit")!=false && new FinancialDesk(db).CanTakePayments())
        {
            Payments=new FinancialDesk(db);
            await Payments.Read(invoiceStay:0);
        }
        if(resume.HasValue){
            var desk=new HoldDesk(db);
            var json=await desk.Quote(resume.Value);
            var card=(await desk.Cards()).SingleOrDefault(x=>x.Entry.Id==resume);
            Recovery=json==null || card==null ? "{}" : JsonSerializer.Serialize(new {
                id=card.Entry.LinkId, quote=JsonSerializer.Deserialize<DeskQuote>(json),
                expiresUtc=DateTime.SpecifyKind(card.Entry.ExpiresUtc,DateTimeKind.Utc)
            },new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        var names=await RoomTypeNames.Load(db);
        var types=await db.AccommodationTypes.Where(t=>!t.Retired).OrderBy(t=>t.Code).ToListAsync();
        var plans=await new PlanPricing(db).Latest().Where(p=>!p.Closed).ToListAsync();
        var hidden=(await new SourcePricing(db).Rules()).Where(x=>!x.Active && x.PartnerId.HasValue).Select(x=>x.PartnerId!.Value).ToArray();
        var agreements=await new TradeTerms(db).Current().ToListAsync();
        agreements.RemoveAll(a=>hidden.Contains(a.HandlerId) || db.Rights?.Has("price.contract")==false || !plans.Any(p=>p.Id==a.PlanId) || a.Ends<=ReservationBookingGuard.HotelToday(db));
        DataJson=JsonSerializer.Serialize(new {
            types=types.Select(t=>new {id=t.Id,name=RoomTypeNames.Display(names,t.LegacyKey),adults=t.Adults,children=t.Children}),
            units=await db.AccommodationUnits.Where(u=>!u.Retired).OrderBy(u=>u.Number)
                .Select(u=>new {type=u.TypeId,id=u.RoomId,name=u.Number}).ToArrayAsync(),
            plans=plans.Where(p=>!p.Terms.PartnerOnly || agreements.Any(a=>a.PlanId==p.Id)).Select(p=>new {restricted=p.Terms.PartnerOnly,id=p.Id,name=p.Code+" · "+p.Terms.Name,types=p.Terms.Types}),
            sources=await db.ThirdPartyHandlers.AsNoTracking().Where(x=>!hidden.Contains(x.Id)).OrderBy(h=>h.CompanyName)
                .Select(h=>new{id=h.Id,name=h.CompanyName}).ToArrayAsync(),
            agreements=agreements.Select(a=>new{id=a.Id,name=a.Code,source=a.HandlerId,plan=a.PlanId,start=a.Starts,end=a.Ends}),
            manager=db.CanManageProperty
        });
    }
    public record Command(DeskRequest? Request,Guid Id,Contact? Contact,Guid Line,string? Rule,string? Decision,string? Reason,string? Cursor=null,TentativeInput? Tentative=null,BookingPayment? Advance=null);
    public async Task<IActionResult> OnPostAsync(string operation,string payload)
    {
        var desk=new DeskBooking(db);
        try
        {
            if(string.IsNullOrEmpty(payload) || payload.Length>64000) throw new JsonException();
            var c=JsonSerializer.Deserialize<Command>(payload,new JsonSerializerOptions(JsonSerializerDefaults.Web){
                UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow})??throw new JsonException();
            if(c.Advance!=null && operation!="confirm") throw new JsonException();
            if(operation=="linked")
            {
                var request=c.Request??throw new JsonException();
                DeskPolicy.Scope(db);
                request.Party();
                if(request.Arrival<ReservationBookingGuard.HotelToday(db) || request.CommercialOnly ||
                    request.Plan.HasValue || request.Source.HasValue || request.Meal.Length>0 ||
                    request.Preferred.HasValue || request.Access.Length>0 || request.Quantity>1 ||
                    request.Ages.Length>0 || request.Infants>0 || request.Adults>10)
                    throw new PricingUnavailable("Separate linked offers require direct, adult-only, availability-backed standard pricing with no type or access filter.");
                var (_,offers)=await new ReservationService(db).Preview(request.Arrival,request.Departure);
                var suggestions=new List<object>();
                foreach(var offer in offers.OrderBy(o=>request.Currency=="USD"?o.USD:o.LKR))
                {
                    if(offer.Product.BedId.HasValue && request.Adults!=1) continue;
                    try {await new DeskPolicy(db).Quick(offer.Rooms.ToList(),request.Adults,null,offer.Product);}
                    catch(FinanceError e){return BadRequest(new {error=e.Message});}
        catch(PricingUnavailable){continue;}
                    suggestions.Add(new {offer.Product.Id,offer.Product.Name,offer.Description,
                        total=request.Currency=="USD"?offer.USD:offer.LKR});
                    if(suggestions.Count==10) break;
                }
                return new JsonResult(suggestions);
            }
            if(operation=="decide")
            {
                await desk.Decide(c.Id,c.Line,c.Rule??"",c.Decision??"",c.Reason??"");
                return new JsonResult(new {saved=true});
            }
            var config=HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            var budget=Math.Clamp(config.GetValue("DeskSearch:Milliseconds",2500),100,3000);
            var limit=Math.Clamp(config.GetValue("DeskSearch:Nodes",10000),100,50000);
            if(operation=="quote")
            {
                var ticket=await desk.Quote(c.Request??throw new JsonException());
                var window=ExpiryWindow.For(DateTime.UtcNow,ticket.Quote.Request.Arrival,db.HotelTimeZoneId,
                    await new TentativeStays(db).Limit());
                return new JsonResult(new {ticket.Id,ticket.ExpiresUtc,ticket.Quote,window});
            }
            if(operation is "recommend" or "distribute")
            {
                var input=c.Request??throw new JsonException();
                var options=(await DeskSearch.Load(db,input)).Recommend(budget,limit,distribute:operation=="distribute",cursor:c.Cursor);
                var service=new SourcePricing(db);
                if(input.Sale!=null && input.Sale.Method=="Standard" && input.Source==null &&
                    (input.Sale.Channel!="DIRECT" || (await service.Rules()).Any(x=>x.Code=="DIRECT" && x.Adjustment!=0)))
                {
                    for(int i=0;i<options.Choices.Length;i++)options.Choices[i]=await service.Apply(options.Choices[i]);
                }
                return new JsonResult(options);
            }
            if (operation == "confirm" && c.Contact is { } contact)
            {
                var errors = new List<ValidationResult>();
                if (!Validator.TryValidateObject(contact, new ValidationContext(contact), errors, true))
                    return BadRequest(new { error = errors[0].ErrorMessage, field = errors[0].MemberNames.FirstOrDefault() });
            }
            object result=operation switch {
                "history" => await desk.Audit(c.Id==Guid.Empty?null:c.Id),
                "tentative" => await desk.Execute(c.Id,operation,tentative:c.Tentative),
                _ => await desk.Execute(c.Id,operation,c.Contact,advance:c.Advance)
            };
            return new JsonResult(result);
        }
        catch(FinanceError e){return BadRequest(new {error=e.Message});}
        catch(UnauthorizedAccessException){return Forbid();}
        catch(PricingUnavailable e){return BadRequest(new {error=e.Message});}
        catch(JsonException){return BadRequest(new {error="Check dates, ages and room selections."});}
        catch(DeskSearch.SearchLimit){return BadRequest(new {error="Search limit reached. Specify rooms or narrow your selection."});}
        catch(Exception e) when(ReservationBookingGuard.IsConcurrencyConflict(e) ||
            e is Microsoft.Data.SqlClient.SqlException {Number:2601 or 2627 or 51000})
        {return ConflictResultMessage();}
    }
    private IActionResult ConflictResultMessage()=>new JsonResult(new {error="Inventory or approval changed. Refresh and retry."}){StatusCode=409};
}
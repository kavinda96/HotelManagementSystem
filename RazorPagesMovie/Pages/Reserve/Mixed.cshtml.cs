using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using System.Text.Json;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class MixedModel(RazorPagesMovieContext db):PageModel
{
    bool Allowed=>db.RequiresPropertyScope && StaffPolicy.Allows(db.Access,"/Reserve/Mixed");
    public MixedOrder.Order? Order {get;set;}
    public MixedOrder.Contract? Sale {get;set;}
    public List<(string Key,string Name)> Options {get;}=[];
    public List<(Guid Id,string Name)> Plans {get;}=[];
    [TempData] public string? Notice {get;set;}
    public async Task<IActionResult> OnGetAsync(Guid? id)
    {
        if(!Allowed) return Forbid();
        if(id.HasValue)
        {
            Order=await new MixedOrder(db).Read(id.Value);
            if(Order==null) return NotFound();
            Sale=JsonSerializer.Deserialize<MixedOrder.Contract>(Order.Contract);
        }
        else
        {
            foreach(var plan in await new PlanPricing(db).Latest().Where(p=>!p.Closed).OrderBy(p=>p.Code).ToListAsync())
                if(!plan.Terms.PartnerOnly && plan.Terms.Types.Length>0)
                    Plans.Add((plan.Id,$"{plan.Terms.Name} · {plan.Code} v{plan.Version}"));
            foreach(var u in await db.AccommodationUnits.Where(x=>!x.Retired).OrderBy(x=>x.Number).ToListAsync())
                Options.Add((u.RoomId.ToString(),"Room "+u.Number));
            foreach(var offer in await db.InventoryProducts.Where(x=>!x.Retired).OrderBy(x=>x.Name).ToListAsync())
                Options.Add((offer.Id.ToString(),(offer.BedId.HasValue?"Bed ":"Group ")+offer.Name));
        }
        return Page();
    }
    public async Task<IActionResult> OnPostHoldAsync(DateTime start,DateTime end,string currency,string[] selected)
    {
        if(!Allowed) return Forbid();
        if(!ModelState.IsValid) return BadRequest();
        List<MixedOrder.Choice> choices=[];
        foreach(var key in selected)
        {
            if(!int.TryParse(Request.Form["adults-"+key],out var count)) return BadRequest();
            var plan=Request.Form["plan-"+key].ToString();
            var ages=Request.Form["ages-"+key].ToString().Trim();
            var first=Request.Form["arrival-"+key].ToString();
            var last=Request.Form["departure-"+key].ToString();
            if(!ReservationBookingGuard.TryReadDates(first==""?start.ToString("yyyy-MM-dd"):first,
                last==""?end.ToString("yyyy-MM-dd"):last,out var arrival,out var departure) ||
                ages.Length>40 || plan!="" && !Guid.TryParse(plan,out _)) return BadRequest();
            Guid? rate=plan==""?null:Guid.Parse(plan);
            if(int.TryParse(key,out var room)) choices.Add(new(room,null,count,rate,ages,arrival,departure));
            else if(Guid.TryParse(key,out var product)) choices.Add(new(0,product,count,rate,ages,arrival,departure));
            else return BadRequest();
        }
        try
        {
            var id=await new MixedOrder(db).Hold(start,end,currency,choices);
            return RedirectToPage(new{id});
        }
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){Notice="Inventory changed. Check again.";}
        return RedirectToPage();
    }
    public async Task<IActionResult> OnPostCompleteAsync(Guid id,bool release,bool verified,string? guest,string? document,
        string? address,string? country,string? phone)
    {
        if(!Allowed) return Forbid();
        if(!verified || !ModelState.IsValid) return BadRequest();
        try
        {
            await new MixedOrder(db).Complete(id,release?null:new Contact(guest??"",document??"",address??"",country??"",phone??"",null));
        }
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){Notice="Inventory changed. Review again.";}
        return RedirectToPage(new{id});
    }
}
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class OccasionsModel(RazorPagesMovieContext db) : PageModel
{
    public record Target(string Key,string Name,TypeRate Rate,RateCalendar Calendar);
    public record Sample(string Name, Money Base, Money Adjusted,int Exceptions);
    public List<Target> Types {get;}=[];
    public List<Sample> Preview {get;}=[];
    public List<string> Missing {get;}=[];
    public string? Stamp {get;private set;}
    [TempData] public string? Notice {get;set;}
    [BindProperty] public string? Title {get;set;}
    [BindProperty] public DateTime? Start {get;set;}
    [BindProperty] public DateTime? End {get;set;}
    [BindProperty] public decimal? Percent {get;set;}
    [BindProperty] public decimal? USD {get;set;}
    [BindProperty] public decimal? LKR {get;set;}
    [BindProperty] public string[] Selected {get;set;}=[];
    [BindProperty] public bool All {get;set;}

    private async Task Load()
    {
        var names=await RoomTypeNames.Load(db);
        var rates=await new TypePricing(db).Current();
        var retired=await db.AccommodationTypes.Where(t=>t.Retired).Select(t=>t.LegacyKey).ToListAsync();
        foreach(var (key,name) in names.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            if(retired.Contains(key)) continue;
            if(rates.TryGetValue(key,out var r)) Types.Add(new(key,name,r,RateCalendar.Read(r)));
            else Missing.Add(name);
        }
    }
    public async Task<IActionResult> OnGetAsync()
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        await Load();
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(string? stamp,Guid? retire)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await Load();
            IActionResult Error(string message)
            {
                ModelState.AddModelError("",message);
                return Page();
            }
            if(!ModelState.IsValid) return Error("Check your dates and amounts.");
            var targets=Types.Where(t=>retire.HasValue ? t.Calendar.Occasions.Any(o=>o.Id==retire) :
                All || Selected.Contains(t.Key)).ToArray();
            if(targets.Length==0 || (!retire.HasValue && !All && targets.Length!=Selected.Length))
                return Error("Select at least one currently priced type.");
            var rule=new Occasion(Guid.NewGuid(),Title?.Trim()??"",Start??default,End??default,Percent??0,USD??0,LKR??0);
            var pending=new List<TypeRate>();
            foreach(var t in targets)
            {
                var calendar=RateCalendar.Read(t.Rate);
                if(retire.HasValue)
                {
                    var original=calendar.Occasions.Single(o=>o.Id==retire);
                    calendar.Occasions.Remove(original);
                    calendar.Decision="Retired occasion "+original.Name;
                }
                else
                {
                    if(!rule.Valid(calendar.Base)) return Error($"Check the name, dates and adjustment for {t.Name}. Use one method and keep both prices positive.");
                    calendar.Occasions.Add(rule);
                    calendar.Decision="Seasonal occasion "+rule.Name;
                    if(!calendar.Valid()) return Error($"Overlapping seasons or duplicate single dates for {t.Name}. Review existing overrides.");
                    int exceptions=(rule.End-rule.Start).Days==1 ? 0 :
                        calendar.Windows.Count(w=>(w.End-w.Start).Days==1 && w.Start>=rule.Start && w.Start<rule.End)+
                        calendar.Occasions.Count(o=>(o.End-o.Start).Days==1 && o.Start>=rule.Start && o.Start<rule.End);
                    Preview.Add(new(t.Name,calendar.Base,rule.Apply(calendar.Base),exceptions));
                }
                pending.Add(RateCalendar.Publish(t.Key,t.Rate.Version+1,calendar,db.Actor));
            }
            if(!retire.HasValue)
            {
                Stamp=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
                    Rule=rule with {Id=Guid.Empty}, Rates=targets.Select(t=>t.Rate.Id)
                })));
                if(stamp==null) return Page();
                if(stamp!=Stamp) return Error("Inputs or prices changed. Review the updated preview before publishing.");
            }
            db.TypeRates.AddRange(pending);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            Notice=(retire.HasValue?"Retired":"Published")+$" occasion for {targets.Length} type(s).";
            return RedirectToPage();
        }
        catch(Exception e) when(ReservationBookingGuard.IsConcurrencyConflict(e) ||
            e.InnerException is Microsoft.Data.SqlClient.SqlException {Number:2601 or 2627})
        { return StatusCode(409,"Calendar changed. Reload and preview again."); }
    }
}
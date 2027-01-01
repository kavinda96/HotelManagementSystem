using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class GuestsModel(RazorPagesMovieContext db):PageModel
{
    GuestDirectory Directory=>new(db);
    public bool Manager=>db.CanManageProperty;
    bool Allowed=>db.RequiresPropertyScope && StaffPolicy.Allows(db.Access,"/Reserve/Guests");
    public GuestDirectory.Card Profile {get;set;}=new();
    public List<GuestDirectory.Card> Results {get;set;}=[];
    public record Visit(int Id,int Slot,DateTime Arrival,DateTime Departure,int Status,bool Active);
    public List<Visit> History {get;set;}=[];
    [TempData] public string? Notice {get;set;}
    public async Task<IActionResult> OnGetAsync(Guid? id)
    {
        if(!Allowed) return Forbid();
        if(id.HasValue)
        {
            var card=await Directory.Find(id.Value);
            if(card==null) return NotFound();
            Profile=card;
            Results=await Directory.Matches(card);
            History=await (from link in Directory.Registrations()
                join stay in db.Reservations on link.ReservationId equals stay.Id
                where link.GuestId==card.Id orderby stay.CheckInDate descending
                select new Visit(stay.Id,link.Slot,stay.CheckInDate,stay.ExpectedCheckOutDate,stay.status,stay.validity==1))
                .ToListAsync();
        }
        return Page();
    }
    public async Task<IActionResult> OnPostSearchAsync(string? term, bool quick = false)
    {
        if(!Allowed) return Forbid();
        if (quick)
        {
            var q = term?.Trim() ?? "";
            if (q.Length is < 1 or > 100 || (q.Length == 1 && !char.IsDigit(q[0])))
                return BadRequest();

            var guests = (await Directory.Search(q)).Take(5)
                .Select(g => new { id = g.Id, label = g.FullName }).ToArray();
            var stays = new List<object>();
            if (db.CanVisit("/Reserve/Index") && db.CanVisit("/Reserve/Details"))
            {
                int.TryParse(q.TrimStart('#'), out var number);
                var matches = await db.Reservations.AsNoTracking()
                    .Where(r => r.validity == 1 && (r.Id == number ||
                        r.CustomerName.Contains(q) || (r.BookingReference != null && r.BookingReference.Contains(q)) ||
                        (q.Length >= 3 && r.Mobile.Contains(q)) ||
                        db.RoomReservationcs.Any(a => a.ResevationId == r.Id && a.Status == 1 &&
                            db.Room.Any(u => u.Id == a.RoomId && u.RoomNo == q))))
                    .OrderByDescending(r => r.Id == number)
                    .ThenByDescending(r => r.BookingReference == q)
                    .ThenByDescending(r => r.CheckInDate).ThenByDescending(r => r.Id)
                    .Select(r => new { r.Id, r.CustomerName, r.CheckInDate, r.SelectedRoomsNos })
                    .Take(6).ToListAsync(HttpContext.RequestAborted);
                foreach (var r in matches)
                {
                    var rooms = string.IsNullOrWhiteSpace(r.SelectedRoomsNos) ? "" : $" · Room {r.SelectedRoomsNos}";
                    stays.Add(new { id = r.Id, label = $"#{r.Id} · {r.CustomerName} · {r.CheckInDate:dd MMM yyyy}{rooms}" });
                }
            }
            return new JsonResult(new { guests, stays, canBill = db.CanVisit("/Billing/Index") });
        }
        Results=await Directory.Search(term??"");
        if(Results.Count==0) ModelState.AddModelError("","No matches. Enter at least two characters or create a profile.");
        return Page();
    }
    public async Task<IActionResult> OnPostSaveAsync(Guid id,int version,string? fullName,string? contact,
        string? preferences,bool consent,bool reviewed)
    {
        if(!Allowed) return Forbid();
        if(!ModelState.IsValid) return BadRequest();
        Profile=new(){Id=id,Revision=version,FullName=fullName??"",Contact=contact??"",
            Preferences=preferences??"",ContactConsent=consent};
        try
        {
            var saved=await Directory.Save(Profile,reviewed);
            if(saved.HasValue) return RedirectToPage(new{id=saved.Value});
            Results=await Directory.Matches(Profile);
            ModelState.AddModelError("",Results.Count>0?"Review possible duplicates before saving.":"Check name, contact and consent or reload this profile.");
            return Page();
        }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex))
        { Notice="Profile changed. Review again."; return RedirectToPage(); }
    }
    public async Task<IActionResult> OnPostLinkAsync(Guid id,int version,int stay,int slot,bool remove,bool confirmed)
    {
        if(!Allowed || remove && !Manager) return Forbid();
        if(!confirmed || !ModelState.IsValid) return BadRequest();
        try
        {
            Notice=await Directory.Register(id,version,stay,slot,remove)
                ? "Registration updated." : "Check the current profile, open reservation and guest position.";
        }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)) { Notice="Registration changed. Review again."; }
        return RedirectToPage(new{id});
    }
    public async Task<IActionResult> OnPostMergeAsync(Guid id,int version,Guid target,int targetVersion,bool confirmed)
    {
        if(!Allowed || !Manager) return Forbid();
        if(!confirmed || !ModelState.IsValid) return BadRequest();
        try
        {
            if(await Directory.Merge(id,version,target,targetVersion))
            {
                Notice="Profiles merged. Confirm contact consent again.";
                return RedirectToPage(new{id=target});
            }
        }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)) { }
        Notice="Review the latest profiles. Guests sharing one stay cannot be merged.";
        return RedirectToPage();
    }
}
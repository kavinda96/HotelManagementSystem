using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public sealed class DayModel(RazorPagesMovieContext db):PageModel
{
    [BindProperty(SupportsGet=true)] public DateTime? BusinessDate {get;set;}
    [TempData] public string? Notice {get;set;}
    public List<DayReview.Row> Rows {get;private set;}=[];
    public async Task<IActionResult> OnGetAsync()
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        BusinessDate??=ReservationBookingGuard.HotelToday(db);
        if(!ModelState.IsValid || BusinessDate.Value.Date==DateTime.MaxValue.Date) return BadRequest();
        Rows=await new DayReview(db).Read(BusinessDate.Value);
        return Page();
    }
    public async Task<IActionResult> OnPostNoShowAsync(int id,long revision,bool confirmed)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        if(!ModelState.IsValid || !confirmed) return BadRequest();
        Notice=await new DayReview(db).NoShow(id,revision) ?? $"Recorded no-show for #{id}. All rooms released.";
        return RedirectToPage(new {BusinessDate=BusinessDate?.ToString("yyyy-MM-dd")});
    }
}

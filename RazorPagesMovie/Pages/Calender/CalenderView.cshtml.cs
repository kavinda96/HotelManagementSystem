using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Calender;

[Authorize]
public class CalendarViewModel(RazorPagesMovieContext context, IConfiguration? settings = null) : PageModel
{
    public RoomPlan Plan { get; } = new(context);
    public List<Models.Room> Rooms => Plan.Rooms;
    public List<RoomPlan.ReservationDetails> ReservationLookup => Plan.ReservationLookup;

    public async Task<IActionResult> OnGetAsync(DateTime? startDate, DateTime? endDate)
    {
        if (!ModelState.IsValid) return BadRequest("Select valid calendar dates.");
        var weekly = settings != null && OrchidRoutes.Enabled(settings, context, "/Calender/CalenderView");
        var error = await Plan.LoadAsync(startDate, endDate, weekly ? 7 : 14);
        if (error != null) return BadRequest(error);
        return Page();
    }
}

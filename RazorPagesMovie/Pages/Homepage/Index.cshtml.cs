using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Pages.Homepage;

[Authorize]
public class IndexModel(RazorPagesMovieContext context) : PageModel
{
    public string HotelTimeZoneId => context.HotelTimeZoneId;

    // StaffAuthorization explicitly allows this named GET handler for the dashboard.
    public Task OnGetAsync() => Task.CompletedTask;
}

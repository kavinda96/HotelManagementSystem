using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[Authorize, ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public abstract class ReportPeriod : PageModel
{
    public DateTime Today {get;private set;}
    public DateTime From {get;private set;}
    public DateTime To {get;private set;}
    protected bool SetDates(RazorPagesMovieContext db,DateTime? from,DateTime? to)
    {
        Today=ReservationBookingGuard.HotelToday(db);
        From=from?.Date??Today;
        To=to?.Date??From;
        return ModelState.IsValid && From.Year>=1900 && To.Year<9999 && (To-From).Days is >=0 and <366;
    }
}

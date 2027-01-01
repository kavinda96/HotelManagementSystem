using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using RazorPagesMovie.Data;
using RazorPagesMovie.Pages.Shared;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public class IndexModel : ReservationGridModel
{
    public IndexModel(RazorPagesMovieContext context, PaginationService paginationService, ReservationService reservationService)
        : base(context, paginationService) { drawerDb = context; }

    public override bool FinalizedOnly => false;

    public async Task<IActionResult> OnGetDrawerAsync(int id, Guid hotel)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (!drawerDb.RequiresPropertyScope || drawerDb.ActiveHotelId != hotel ||
            !drawerDb.CanVisit("/Reserve/Index")) return Forbid();
        if (id <= 0) return NotFound();
        DrawerId = id;
        await OnGetAsync(null, null);
        var stay = Reservations.SingleOrDefault();
        if (stay == null) return NotFound();
        return Partial("_StayDrawer", await StayDrawer.Load(drawerDb, stay));
    }

    private readonly RazorPagesMovieContext drawerDb;
}

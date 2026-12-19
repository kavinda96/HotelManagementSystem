using Microsoft.AspNetCore.Authorization;
using RazorPagesMovie.Data;
using RazorPagesMovie.Pages.Shared;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Finalized;

[Authorize]
public class IndexModel : ReservationGridModel
{
    public IndexModel(RazorPagesMovieContext context, PaginationService paginationService, ReservationService reservationService)
        : base(context, paginationService) { }

    public override bool FinalizedOnly => true;
}

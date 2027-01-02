using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public class DetailsModel(RazorPagesMovieContext context) : PageModel
{
    // Keep saved reservation links working after retiring the standalone view.
    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id is not > 0 || !await context.Reservations.AnyAsync(r => r.Id == id))
            return NotFound();

        return RedirectToPage("/Reserve/Index", new { q = id, openStay = id });
    }
}

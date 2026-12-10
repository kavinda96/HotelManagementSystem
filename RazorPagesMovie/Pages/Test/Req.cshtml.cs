using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace RazorPagesMovie.Pages.Test;

[Authorize]
public class ReqModel : PageModel
{
    public IActionResult OnGet(int id) => RedirectToPage("/Reserve/Edit", new { id });
}

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace RazorPagesMovie.Pages.Accommodation;
public sealed class LegacyModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Catalogue");
}

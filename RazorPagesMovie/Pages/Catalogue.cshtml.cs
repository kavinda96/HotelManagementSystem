using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class CatalogueModel(AccommodationCatalogue catalogue) : PageModel
{
    public CatalogueView Inventory { get; private set; } = null!;
    public bool Writable => catalogue.Writable;
    [TempData] public string? Message { get; set; }
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }

    public async Task OnGetAsync() => Inventory = await catalogue.Read();

    public async Task<IActionResult> OnPostAsync(CatalogueCommand command)
    {
        if (!Writable) return Forbid();
        Message = ModelState.IsValid ? await catalogue.Apply(command) : "Check the entered values and refresh the preview.";
        return RedirectToPage();
    }
}

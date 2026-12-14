using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Accommodation;

[Authorize]
public class CreateModel(AccommodationCatalogue catalogue) : PageModel
{
    [BindProperty] public Room Room { get; set; } = default!;
    [BindProperty] public Guid RequestId { get; set; }

    public void OnGet() => RequestId = Guid.NewGuid();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        try
        {
            var error = await catalogue.CreateRooms(Room, RequestId);
            if (error == null) return RedirectToPage("./Units", new { RoomType = Room.RoomType });
            ModelState.AddModelError("", error);
            return Page();
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }
}

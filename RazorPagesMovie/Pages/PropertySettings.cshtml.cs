using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class PropertySettingsModel(RazorPagesMovieContext database) : PageModel
{
    private static readonly string[] Keys = ["HOTELNAME", "PHONE", "EMAIL", "ADDRESS1", "ADDRESS2"];
    public List<SysPara> Settings { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (!database.CanManageProperty) return Forbid();
        Settings = await database.SysPara.AsNoTracking().Where(row => Keys.Contains(row.Key))
            .OrderBy(row => row.Key).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, string value)
    {
        if (!database.CanManageProperty) return Forbid();
        var setting = await database.SysPara.SingleOrDefaultAsync(row => row.Id == id && Keys.Contains(row.Key));
        if (setting == null) return NotFound();
        if (string.IsNullOrWhiteSpace(value) || value.Length > 200 || value.Any(char.IsControl))
            return BadRequest("Enter a value of up to 200 characters.");
        setting.Value = value.Trim();
        await database.SaveChangesAsync();
        return RedirectToPage();
    }
}

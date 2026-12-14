using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages.Accommodation;

public sealed class FacilitiesModel(RazorPagesMovieContext db) : PageModel
{
    public List<string> Names { get; set; } = [];
    public async Task OnGetAsync() => Names = await db.SysPara.Where(x => x.Key.StartsWith("AMENITY:"))
        .OrderBy(x => x.Value).Select(x => x.Value).ToListAsync();
    public async Task<IActionResult> OnPostAsync(string? name)
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 80 || name.Any(char.IsControl)) return BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (!await db.SysPara.AnyAsync(x => x.Key.StartsWith("AMENITY:") && x.Value == name))
        {
            db.SysPara.Add(new SysPara { Key = "AMENITY:" + Guid.NewGuid().ToString("N"), Value = name });
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return RedirectToPage();
    }
}
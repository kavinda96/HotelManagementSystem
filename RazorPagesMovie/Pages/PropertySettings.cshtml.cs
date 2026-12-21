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

    [TempData] public string? PolicyNotice {get;set;}
    public async Task<IActionResult> OnPostAsync(int id, string? value, GuestTerms? terms=null, Guid? property=null, long? revision=null)
    {
        if (!database.CanManageProperty) return Forbid();
        if(id==-1)
        {
            if(database.Staff is not {} staff || database.Rights?.Owner!=true || property!=database.ActiveHotelId)return Forbid();
            if(!ModelState.IsValid || terms==null || terms.FreeDays is <0 or >365 ||
                terms.Cancellation is <0 or >100 || terms.NoShow is <0 or >100 ||
                new[]{terms.Cancellation,terms.NoShow,terms.FixedLkr,terms.FixedUsd}.Any(n=>n<0 || n>99999999 || decimal.Round(n,2)!=n) ||
                new[]{terms.Welcome,terms.Reminder,terms.Departure,terms.Footer}.Any(t=>t?.Length>400))
                return BadRequest("Check policy amounts, dates and message length.");
            await using var tx=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await staff.Load(true);
            if(!await staff.Owner(database.Actor) || !await staff.Member(database.Actor))return Forbid();
            if(revision!=staff.Version)return StatusCode(409,"Settings changed. Refresh and review.");
            staff.State.Terms=terms;
            await staff.Save("Guest terms updated",property.ToString()!,"Cancellation and guest communication settings",false);
            await tx.CommitAsync();
            PolicyNotice="Guest settings saved.";
            return RedirectToPage();
        }
        var setting = await database.SysPara.SingleOrDefaultAsync(row => row.Id == id && Keys.Contains(row.Key));
        if (setting == null) return NotFound();
        if (string.IsNullOrWhiteSpace(value) || value.Length > 200 || value.Any(char.IsControl))
            return BadRequest("Enter a value of up to 200 characters.");
        setting.Value = value.Trim();
        await database.SaveChangesAsync();
        return RedirectToPage();
    }
}

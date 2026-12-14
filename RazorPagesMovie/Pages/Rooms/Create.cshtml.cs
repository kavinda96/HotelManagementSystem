using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages.Rooms
{
    [Authorize]
    public class CreateModel : PageModel
    {
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;

        public CreateModel(RazorPagesMovie.Data.RazorPagesMovieContext context)
        {
            _context = context;
        }

        public IActionResult OnGet()
        {
            return Page();
        }

        [BindProperty]
        public Room Room { get; set; } = default!;

        // To protect from overposting attacks, see https://aka.ms/RazorPagesCRUD
        public async Task<IActionResult> OnPostAsync()
        {
            if (Room.Id != 0) return BadRequest();
            var numbers = (Room.RoomNo ?? "").Split(',', StringSplitOptions.TrimEntries);
            if (numbers.Length > 100 || numbers.Any(n => n.Length is 0 or > 32 || n.Any(char.IsControl)) ||
                numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != numbers.Length)
                ModelState.AddModelError("Room.RoomNo", "Enter up to 100 distinct room numbers, each 1–32 characters.");
            if (
                Room.Price <= 0 || Room.PriceUSD <= 0 || Room.BedsCount is null or <= 0 ||
                Room.IsAvailable is not (0 or 1))
                ModelState.AddModelError("", "Select a room type and availability, and enter positive rates and beds.");
            if (!ModelState.IsValid) return Page();

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if (!(await RoomTypeNames.Load(_context)).ContainsKey(Room.RoomType ?? ""))
            {
                ModelState.AddModelError("Room.RoomType", "Choose a room type from this property.");
                return Page();
            }
            if (_context.RequiresPropertyScope && await _context.AccommodationTypes.AnyAsync(t => t.LegacyKey == Room.RoomType && t.Retired))
                return BadRequest("Choose an active accommodation type.");
            var existing = await _context.Room.Select(r => r.RoomNo).ToListAsync();
            if (existing.Any(n => n != null && numbers.Contains(n.Trim(), StringComparer.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError("Room.RoomNo", "A room number already exists at this property. No rooms were added.");
                return Page();
            }
            foreach (var number in numbers)
                _context.Room.Add(new Room
                {
                    RoomNo = number, RoomType = Room.RoomType, BedsCount = Room.BedsCount,
                    Price = Room.Price, PriceUSD = Room.PriceUSD, IsAvailable = Room.IsAvailable
                });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return RedirectToPage("./Index", new { RoomType = Room.RoomType });
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages.Rooms
{
    [Authorize]
    public class DeleteModel : PageModel
    {
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;

        public DeleteModel(RazorPagesMovie.Data.RazorPagesMovieContext context)
        {
            _context = context;
        }

        [BindProperty]
        public Room Room { get; set; } = default!;

        public async Task<IActionResult> OnGetAsync(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var room = await _context.Room.FirstOrDefaultAsync(m => m.Id == id);

            if (room == null)
            {
                return NotFound();
            }
            else
            {
                Room = room;
            }
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var room = await _context.Room.SingleOrDefaultAsync(row => row.Id == id);
            if (room == null)
                return NotFound();
            if (await _context.RoomReservationcs.AnyAsync(assignment => assignment.RoomId == id) ||
                await _context.Holds.AnyAsync(h => h.RoomId == id) ||
                await _context.Seasons.AnyAsync(s => s.RoomId == id))
                return BadRequest("This room has inventory history. Mark it unavailable instead.");

            if (_context.RequiresPropertyScope && (await _context.AccommodationUnits.AnyAsync(u => u.RoomId == id) ||
                await _context.InventoryBlocks.AnyAsync(b => b.RoomId == id)))
                return BadRequest("Retire mapped rooms in Accommodation.");
            _context.Room.Remove(room);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
            return RedirectToPage("./Index");
        }
    }
}

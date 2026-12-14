using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages.Rooms
{
    [Authorize]
    public class EditModel : PageModel
    {
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;

        public EditModel(RazorPagesMovie.Data.RazorPagesMovieContext context)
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

            var room =  await _context.Room.FirstOrDefaultAsync(m => m.Id == id);
            if (room == null)
            {
                return NotFound();
            }
            Room = room;
            return Page();
        }

        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see https://aka.ms/RazorPagesCRUD.
        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
            {
                return Page();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var current = await _context.Room.SingleOrDefaultAsync(row => row.Id == Room.Id);
            if (current == null)
                return NotFound();
            if (current.RoomType != Room.RoomType &&
                !(await RoomTypeNames.Load(_context)).ContainsKey(Room.RoomType ?? ""))
            {
                ModelState.AddModelError("Room.RoomType", "Choose a room type from this property.");
                return Page();
            }
            if (_context.RequiresPropertyScope)
            {
                var unit = await _context.AccommodationUnits.SingleOrDefaultAsync(u => u.RoomId == Room.Id);
                var structural = current.RoomNo != Room.RoomNo || current.RoomType != Room.RoomType ||
                    current.BedsCount != Room.BedsCount;
                if (unit != null && (unit.Retired || structural))
                    return BadRequest("Mapped room identities are protected. Use Accommodation for overrides.");
                if (await _context.AccommodationTypes.AnyAsync(t => t.LegacyKey == Room.RoomType && t.Retired))
                    return BadRequest("Choose an active type.");
                if ((structural || Room.IsAvailable == 0) &&
                    await Services.AccommodationCatalogue.HasCommitments(_context, Room.Id))
                    return BadRequest("Reassign active stays and release holds before changing room inventory.");
                if (current.RoomNo != Room.RoomNo && (string.IsNullOrWhiteSpace(Room.RoomNo) ||
                    Room.RoomNo.Contains(',') || await _context.Room.AnyAsync(r => r.Id != Room.Id && r.RoomNo == Room.RoomNo.Trim())))
                    return BadRequest("Choose a unique room number.");
            }
            _context.Entry(current).CurrentValues.SetValues(Room);

            try
            {
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!RoomExists(Room.Id))
                {
                    return NotFound();
                }
                else
                {
                    throw;
                }
            }

            return RedirectToPage("./Index");
        }

        private bool RoomExists(int id)
        {
            return _context.Room.Any(e => e.Id == id);
        }
    }
}

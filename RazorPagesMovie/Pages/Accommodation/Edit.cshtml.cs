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

namespace RazorPagesMovie.Pages.Accommodation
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

        [BindProperty] public UnitInfo Info { get; set; } = new();
        [BindProperty] public int Revision { get; set; }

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
            var record = await _context.UnitRecords.Where(v => v.Code == room.Id.ToString()).OrderByDescending(v => v.Version).FirstOrDefaultAsync();
            if (record != null)
            {
                Info = System.Text.Json.JsonSerializer.Deserialize<UnitInfo>(record.Rules)!;
                Revision = record.Version;
            }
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
                if (unit != null)
                {
                    if (unit.Retired || current.BedsCount != Room.BedsCount)
                        return BadRequest("Retired inventory and mapped bed identities are protected.");
                    if (structural && (await _context.ProductUnits.AnyAsync(m => m.UnitId == unit.Id &&
                        _context.InventoryProducts.Any(p => p.Id == m.ProductId && !p.Retired)) ||
                        await _context.InventoryBlocks.AnyAsync(b => b.RoomId == current.Id && b.ReleasedUtc == null)))
                        return BadRequest("Release blocks and close linked offers before changing physical identity.");
                    if (Room.RoomType != current.RoomType)
                    {
                        var target = await _context.AccommodationTypes.SingleOrDefaultAsync(t => t.LegacyKey == Room.RoomType && !t.Retired);
                        if (target == null) return BadRequest("Map the target type first.");
                        unit.TypeId = target.Id;
                    }
                    unit.Number = Room.RoomNo?.Trim() ?? "";
                }
                if (await _context.AccommodationTypes.AnyAsync(t => t.LegacyKey == Room.RoomType && t.Retired))
                    return BadRequest("Choose an active type.");
                if ((structural || Room.IsAvailable == 0) &&
                    await Services.AccommodationCatalogue.HasCommitments(_context, Room.Id))
                    return BadRequest("Reassign active stays and release holds before changing room inventory.");
                if (current.RoomNo != Room.RoomNo && (string.IsNullOrWhiteSpace(Room.RoomNo) ||
                    Room.RoomNo.Contains(',') || await _context.Room.AnyAsync(r => r.Id != Room.Id && r.RoomNo == Room.RoomNo.Trim())))
                    return BadRequest("Choose a unique room number.");
            }
            if (!_context.CanManageProperty || !_context.RequiresPropertyScope) return Forbid();
            if (Room.IsAvailable is not (0 or 1) || Room.BedsCount is null or < 1 or > 100 ||
                string.IsNullOrWhiteSpace(Room.RoomNo) || Room.RoomNo.Trim().Length > 32 ||
                Room.RoomNo.Any(char.IsControl) || string.IsNullOrWhiteSpace(Room.RoomType)) return BadRequest();
            var key = current.Id.ToString();
            var latest = await _context.UnitRecords.Where(v => v.Code == key).MaxAsync(v => (int?)v.Version) ?? 0;
            if (Revision != latest) return ConflictResult();
            current.RoomNo = Room.RoomNo.Trim();
            current.RoomType = Room.RoomType;
            current.IsAvailable = Room.IsAvailable;
            current.BedsCount = Room.BedsCount;
            _context.UnitRecords.Add(new UnitRecord { Code = key, Version = latest+1, Actor = _context.Actor,
                Rules = System.Text.Json.JsonSerializer.Serialize(Info) });

            IActionResult ConflictResult() => StatusCode(409, "Unit changed. Reload before saving.");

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

            return RedirectToPage("./Units");
        }

        public sealed class UnitInfo
        {
            [System.ComponentModel.DataAnnotations.MaxLength(80)] public string? Building { get; set; }
            [System.ComponentModel.DataAnnotations.MaxLength(40)] public string? Floor { get; set; }
            [System.ComponentModel.DataAnnotations.MaxLength(80)] public string? Wing { get; set; }
            [System.ComponentModel.DataAnnotations.MaxLength(60)] public string? Housekeeping { get; set; }
            [System.ComponentModel.DataAnnotations.MaxLength(1000)] public string? Notes { get; set; }
        }

        private bool RoomExists(int id)
        {
            return _context.Room.Any(e => e.Id == id);
        }
    }
}

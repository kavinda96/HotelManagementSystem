using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace RazorPagesMovie.Pages.Calender
{
    [Authorize]
    public class CalendarViewModel : PageModel
    {
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;

        public CalendarViewModel(RazorPagesMovie.Data.RazorPagesMovieContext context)
        {
            _context = context;
        }

        [BindProperty]
        public List<Room> Rooms { get; set; }
        public List<RazorPagesMovie.Models.InventoryHold> Holds { get; set; } = [];
        public List<InventoryBlock> Blocks { get; set; } = [];
        public Dictionary<int,string> Products { get; set; } = [];
        public List<RoomReservationcs> Reservations { get; set; }
        public List<DateTime> DateRange { get; set; }

        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }

        // Lookup to hold reservation data
        public List<ReservationDetails> ReservationLookup { get; set; }

        public class ReservationDetails
        {
            public int RoomId { get; set; }
            public DateTime CheckInDate { get; set; }
            public DateTime CheckOutDate { get; set; }
            public int ReservationId { get; set; }
            public bool IsThirdPartyBooking { get; set; }
            public int? ThirdPartyHandlerId { get; set; } // Nullable since normal bookings won't have a handler
        }

        public async Task<IActionResult> OnGetAsync(DateTime? startDate, DateTime? endDate)
        {
            StartDate = startDate?.Date ?? ReservationBookingGuard.HotelToday();
            if (!ModelState.IsValid || StartDate > DateTime.MaxValue.Date.AddDays(-29))
                return BadRequest("Select valid calendar dates.");
            EndDate = endDate?.Date ?? StartDate.AddDays(29);
            if (EndDate < StartDate || (EndDate - StartDate).Days > 92 || EndDate == DateTime.MaxValue.Date)
                return BadRequest("Select a calendar range of up to 93 days.");

            DateRange = Enumerable.Range(0, (EndDate - StartDate).Days + 1)
                .Select(i => StartDate.AddDays(i)).ToList();

            Holds = await new RoomHolds(_context).Active(StartDate, EndDate.AddDays(1)).ToListAsync();
            Rooms = await _context.Room.ToListAsync();

            var scoped = _context.RequiresPropertyScope;

            // Fetch reservations that overlap with the selected date range and join with Reservations table
            ReservationLookup = await _context.RoomReservationcs
            .Where(rr => rr.CheckInDate < EndDate.AddDays(1)
                         && rr.CheckOutDate >= StartDate.AddDays(1)
                         && rr.Status == 1)
            .Join(
                _context.Reservations, // Joining with Reservations table
                rr => rr.ResevationId,
                r => r.Id,
                (rr, r) => new { rr, r } // Temporary anonymous object to apply further filters
            )
            .Where(joined => joined.r.validity == 1 && (!scoped ||
                _context.Room.Any(room => room.Id == joined.rr.RoomId))) // Filtering on Validity = 1
            .Select(joined => new ReservationDetails
            {
                RoomId = joined.rr.RoomId,
                CheckInDate = joined.rr.CheckInDate,
                CheckOutDate = joined.r.status >= ReservationLifecycle.CheckedOut &&
                    joined.r.RealCheckOutDate.Date >= joined.rr.CheckInDate.Date &&
                    joined.r.RealCheckOutDate.Date < joined.rr.CheckOutDate.Date
                    ? joined.r.RealCheckOutDate : joined.rr.CheckOutDate,
                ReservationId = joined.rr.ResevationId,
                IsThirdPartyBooking = joined.r.IsThirdPartyBooking,
                ThirdPartyHandlerId = joined.r.ThirdPartyHandlerId // Fetching handler ID
            })
            .ToListAsync();

            if (scoped)
            {
                Blocks = await new LinkedInventory(_context).Blocks(StartDate, EndDate.AddDays(1)).ToListAsync();
                var ids = ReservationLookup.Select(a => a.ReservationId).Distinct().ToList();
                Products = await (from c in _context.LinkedClaims join p in _context.InventoryProducts on c.ProductId equals p.Id
                    where c.ReservationId.HasValue && ids.Contains(c.ReservationId.Value)
                    select new { Stay = c.ReservationId!.Value, p.Name }).ToDictionaryAsync(r => r.Stay, r => r.Name);
            }
            return Page();
        }
    }
}

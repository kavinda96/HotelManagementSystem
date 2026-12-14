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
//using RazorPagesMovie.Migrations;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve
{
    [Authorize]
    public class EditModel : PageModel
    {
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;
        private readonly ReservationService _reservationService;


        public EditModel(RazorPagesMovie.Data.RazorPagesMovieContext context, ReservationService reservationService)
        {
            _context = context;
            _reservationService = reservationService;
        }

        [BindProperty]
        public Reservations Reservations { get; set; } = default!;

        public IList<Room> Rooms { get; set; } = new List<Room>();

        public IList<ThirdPartyHandlers> ThirdPartyHandlers { get; set; } = new List<ThirdPartyHandlers>();

        public async Task<IActionResult> OnGetAsync(int? id)
        {
            //if (id == null)
            //{
            //    return NotFound();
            //}
            //try
            //{
            //    Rooms = await _context.Room.Where(r => r.IsAvailable == 1).ToListAsync();
            //}
            //catch (Exception ex)
            //{
            //    // Log the exception and handle as necessary
            //    ModelState.AddModelError(string.Empty, "Unable to load rooms.");
            //}

            ThirdPartyHandlers = await _context.ThirdPartyHandlers.ToListAsync();

            var reservations =  await _context.Reservations.FirstOrDefaultAsync(m => m.Id == id);
            if (reservations == null || reservations.validity != 1 || reservations.status != ReservationLifecycle.Booked)
            {
                return NotFound();
            }
            if (await new PlanPricing(_context).Locked(reservations.Id)) return BadRequest("Rebook to change a contracted rate plan.");
            if (await new LinkedInventory(_context).ProductFor(reservations.Id) != null)
                return BadRequest("Linked stays keep their original allocation. Use Billing for departure changes.");
            Reservations = reservations;



            return Page();
        }

        
        public async Task<IActionResult> OnPostAsync()
        {
            ThirdPartyHandlers = await _context.ThirdPartyHandlers.ToListAsync();
            var validDates = ReservationBookingGuard.TryReadDates(Request.Form["checkInDate"].ToString(),
                Request.Form["checkOutDate"].ToString(), out var checkIn, out var checkOut);
            var validRooms = ReservationBookingGuard.TryReadRoomIds(Request.Form["SelectedRoomIds"].ToString(), out var roomIds);
            if (validDates && (checkOut - checkIn).Days > 366)
                ModelState.AddModelError(string.Empty, "Select a stay of up to 366 nights.");
            if (!validDates)
                ModelState.AddModelError(string.Empty, "Check-out must be after check-in. Select valid dates.");
            if (!validRooms || roomIds.Count > 100)
                ModelState.AddModelError(string.Empty, "Select one or more valid, distinct rooms.");
            if (validDates)
            {
                Reservations.CheckInDate = checkIn;
                Reservations.ExpectedCheckOutDate = checkOut;
            }
            if (!ModelState.IsValid)
                return Page();

            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var existing = await _context.Reservations.SingleOrDefaultAsync(row => row.Id == Reservations.Id);
                if (existing == null || existing.validity != 1 || existing.status != ReservationLifecycle.Booked)
                    return NotFound();

                if (await new PlanPricing(_context).Locked(existing.Id)) return BadRequest("Rebook to change a contracted rate plan.");
                if (await new LinkedInventory(_context).ProductFor(existing.Id) != null)
                    return BadRequest("Linked stays keep their original allocation.");
                var rooms = await _context.Room.Where(r => r.IsAvailable == 1 && roomIds.Contains(r.Id)).ToListAsync();
                if (_context.RequiresPropertyScope && Reservations.ThirdPartyHandlerId is int handlerId &&
                    !await _context.ThirdPartyHandlers.AnyAsync(handler => handler.Id == handlerId))
                {
                    ModelState.AddModelError(string.Empty, "Select a third-party handler from the active property.");
                    return Page();
                }

                if (rooms.Count != roomIds.Count ||
                    await ReservationBookingGuard.HasConflictAsync(_context, roomIds, checkIn, checkOut, existing.Id))
                {
                    ModelState.AddModelError(string.Empty, "One or more selected rooms are no longer available. Refresh availability and select again.");
                    return Page();
                }

                var oldRooms = await _context.RoomReservationcs
                    .Where(r => r.ResevationId == existing.Id && r.Status == 1).ToListAsync();
                if (existing.SelectedCurrency != Reservations.SelectedCurrency)
                {
                    ModelState.AddModelError(string.Empty, "Keep the original booking currency to preserve its charges.");
                    return Page();
                }
                var rates = rooms.ToDictionary(r => r.Id, r => StayPricing.Rate(r, Reservations.SelectedCurrency,
                    oldRooms.FirstOrDefault(row => row.RoomId == r.Id)?.roomPrice ?? 0m));
                if (rates.Values.Any(rate => rate <= 0))
                {
                    ModelState.AddModelError(string.Empty, "Select USD or LKR with a positive nightly rate for every room.");
                    return Page();
                }
                var book = new StayBook(_context);
                var quote = await book.Quote(existing.Id, rates, checkIn, checkOut, Reservations.SelectedCurrency!);
                if (!StayPricing.Matches(Request.Form, Reservations.SelectedCurrency, StayBook.Totals(quote)))
                {
                    ModelState.AddModelError(string.Empty, "Rates changed. Check availability again and review the updated quote.");
                    return Page();
                }


                // Preserve billing, status and audit fields from the database.
                existing.CustomerName = Reservations.CustomerName;
                existing.NIN = Reservations.NIN;
                existing.Address = Reservations.Address;
                existing.Country = Reservations.Country;
                existing.Mobile = Reservations.Mobile;
                existing.Email = Reservations.Email;
                existing.GuestCount = Reservations.GuestCount;
                existing.IsThirdPartyBooking = Reservations.IsThirdPartyBooking;
                existing.ThirdPartyHandlerId = Reservations.ThirdPartyHandlerId;
                existing.BookingReference = Reservations.BookingReference;
                existing.SelectedCurrency = Reservations.SelectedCurrency;
                existing.CheckInDate = checkIn;
                existing.ExpectedCheckOutDate = checkOut;
                existing.SelectedRooms = string.Join(",", roomIds);
                existing.SelectedRoomsNos = string.Join(",", rooms.Select(r => r.RoomNo));

                foreach (var room in oldRooms)
                    room.Status = 2;

                foreach (var roomId in roomIds)
                {
                    _context.RoomReservationcs.Add(new RoomReservationcs
                    {
                        ResevationId = existing.Id,
                        RoomId = roomId,
                        roomPrice = rates[roomId],
                        CheckInDate = checkIn,
                        CheckOutDate = checkOut,
                        Status = 1
                    });
                }

                book.Record(existing, "Edit", quote);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return RedirectToPage("./Index");
            }
            catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex))
            {
                ModelState.AddModelError(string.Empty, "Another request changed room availability. Please try again.");
                return Page();
            }
        }

        public async Task<IActionResult> OnGetAvailableRoomsAsync(string checkInDate, string checkOutDate, string[] selectedRoomIds, int reservationId)
        {
            if (_context.RequiresPropertyScope &&
                !await _context.Reservations.AnyAsync(row => row.Id == reservationId && row.validity == 1 &&
                    row.status == ReservationLifecycle.Booked))
                return NotFound();

            if (ReservationBookingGuard.TryReadDates(checkInDate, checkOutDate, out var parsedCheckInDate, out var parsedCheckOutDate))
            {
                // Initialize the availableRooms list
                var availableRooms = await _reservationService.GetAvailableRoomsEdit(parsedCheckInDate, parsedCheckOutDate, reservationId) ?? new List<Room>();

                var selected = await _context.RoomReservationcs.AsNoTracking()
                    .Where(r => r.ResevationId == reservationId && r.Status == 1).ToListAsync();
                var currency = await _context.Reservations.Where(r => r.Id == reservationId)
                    .Select(r => r.SelectedCurrency).SingleOrDefaultAsync();
                foreach (var room in availableRooms)
                {
                    var previous = selected.FirstOrDefault(r => r.RoomId == room.Id);
                    room.IsSelected = previous != null;
                    if (previous?.roomPrice > 0)
                    {
                        if (currency == "USD") room.PriceUSD = previous.roomPrice;
                        else room.Price = previous.roomPrice;
                    }
                }

                // Check if any rooms are available to return
                if (availableRooms == null || !availableRooms.Any())
                {
                    return Content("<div class='alert alert-warning'>No rooms available for the selected dates.</div>", "text/html");
                }

                if ((parsedCheckOutDate - parsedCheckInDate).Days > 366)
                    return Content("Select a stay of up to 366 nights.");
                var book = new StayBook(_context);
                foreach (var batch in availableRooms.Chunk(100))
                {
                    var usd = StayBook.Totals(await book.Quote(reservationId, batch.ToDictionary(r => r.Id, r => r.PriceUSD),
                        parsedCheckInDate, parsedCheckOutDate, "USD"));
                    var lkr = StayBook.Totals(await book.Quote(reservationId, batch.ToDictionary(r => r.Id, r => r.Price),
                        parsedCheckInDate, parsedCheckOutDate, "LKR"));
                    foreach (var room in batch)
                    {
                        room.PriceUSD = usd[room.Id];
                        room.Price = lkr[room.Id];
                    }
                }
                return Partial("_AvailableRoomsPartial", availableRooms);
            }
            else
            {
                return Content("<div class='alert alert-danger'>Invalid date format.</div>", "text/html");
            }
        }





        private bool ReservationsExists(int id)
        {
            return _context.Reservations.Any(e => e.Id == id);
        }
    }
}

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
            Reservations = reservations;



            return Page();
        }

        
        public async Task<IActionResult> OnPostAsync()
        {
            ThirdPartyHandlers = await _context.ThirdPartyHandlers.ToListAsync();
            var validDates = ReservationBookingGuard.TryReadDates(Request.Form["checkInDate"].ToString(),
                Request.Form["checkOutDate"].ToString(), out var checkIn, out var checkOut);
            var validRooms = ReservationBookingGuard.TryReadRoomIds(Request.Form["SelectedRoomIds"].ToString(), out var roomIds);
            if (!validDates)
                ModelState.AddModelError(string.Empty, "Check-out must be after check-in. Select valid dates.");
            if (!validRooms)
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

                var oldRooms = await _context.RoomReservationcs
                    .Where(r => r.ResevationId == existing.Id && r.Status == 1).ToListAsync();
                foreach (var room in oldRooms)
                    room.Status = 2;

                foreach (var roomId in roomIds)
                {
                    _context.RoomReservationcs.Add(new RoomReservationcs
                    {
                        ResevationId = existing.Id,
                        RoomId = roomId,
                        CheckInDate = checkIn,
                        CheckOutDate = checkOut,
                        Status = 1
                    });
                }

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

                // Get rooms that are currently selected (from the reservation)
                var selectedRoomIdsFromDb = await _context.RoomReservationcs
                 .Where(r => r.ResevationId == reservationId && r.Status == 1) // Add status active =1
                 .Select(r => r.RoomId)
                 .ToListAsync() ?? new List<int>();


                // Fetch the actual Room objects based on the Room IDs
                var selectedRoomsFromDb = await _context.Room
                    .Where(room => selectedRoomIdsFromDb.Contains(room.Id))
                    .ToListAsync() ?? new List<Room>();

               


                foreach (var room in selectedRoomsFromDb)
                {
                   
                        room.IsSelected = true;  // Mark room as selected
                    
                }



                // Check if any rooms are available to return
                if (availableRooms == null || !availableRooms.Any())
                {
                    return Content("<div class='alert alert-warning'>No rooms available for the selected dates.</div>", "text/html");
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

using Azure.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Microsoft.EntityFrameworkCore;

namespace RazorPagesMovie.Pages.Reserve
{
    [Authorize]
    public class CreateModel : PageModel
    {
        private readonly RazorPagesMovieContext _context;
        private readonly ReservationService _reservationService;
        private readonly UserManager<ApplicationUser> _userManager;

        public CreateModel(RazorPagesMovieContext context,
                           ReservationService reservationService,
                           UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _reservationService = reservationService;
            _userManager = userManager;
        }

        public int InvoiceNumber { get; set; }
        [BindProperty]
        public Reservations Reservations { get; set; } = new Reservations();

        public IList<ThirdPartyHandlers> ThirdPartyHandlers { get; set; } = new List<ThirdPartyHandlers>();

        public IList<Room> Rooms { get; set; } = new List<Room>();

        public async Task<IActionResult> OnGetAsync()
        {
            ThirdPartyHandlers = await _context.ThirdPartyHandlers.ToListAsync();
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

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var rooms = await _context.Room.Where(r => r.IsAvailable == 1 && roomIds.Contains(r.Id)).ToListAsync();
                if (_context.RequiresPropertyScope && Reservations.ThirdPartyHandlerId is int handlerId &&
                    !await _context.ThirdPartyHandlers.AnyAsync(handler => handler.Id == handlerId))
                {
                    ModelState.AddModelError(string.Empty, "Select a third-party handler from the active property.");
                    return Page();
                }

                if (rooms.Count != roomIds.Count ||
                    await ReservationBookingGuard.HasConflictAsync(_context, roomIds, checkIn, checkOut))
                {
                    ModelState.AddModelError(string.Empty, "One or more selected rooms are no longer available. Refresh availability and select again.");
                    return Page();
                }

                // Construct a new entity rather than accepting server-controlled fields from the form.
                var rates = rooms.ToDictionary(r => r.Id, r => StayPricing.Rate(r, Reservations.SelectedCurrency));
                if (rates.Values.Any(rate => rate <= 0))
                {
                    ModelState.AddModelError(string.Empty, "Select USD or LKR with a positive nightly rate for every room.");
                    return Page();
                }
                if (!StayPricing.Matches(Request.Form, Reservations.SelectedCurrency, rates))
                {
                    ModelState.AddModelError(string.Empty, "Rates changed. Check availability again and review the updated quote.");
                    return Page();
                }


                var reservation = new Reservations
                {
                    CustomerName = Reservations.CustomerName,
                    NIN = Reservations.NIN,
                    Address = Reservations.Address,
                    Country = Reservations.Country,
                    Mobile = Reservations.Mobile,
                    Email = Reservations.Email,
                    GuestCount = Reservations.GuestCount,
                    CheckInDate = checkIn,
                    ExpectedCheckOutDate = checkOut,
                    IsThirdPartyBooking = Reservations.IsThirdPartyBooking,
                    ThirdPartyHandlerId = Reservations.ThirdPartyHandlerId,
                    BookingReference = Reservations.BookingReference,
                    SelectedCurrency = Reservations.SelectedCurrency,
                    SelectedRooms = string.Join(",", roomIds),
                    SelectedRoomsNos = string.Join(",", rooms.Select(r => r.RoomNo)),
                    MasterbillId = 0,
                    status = 0,
                    UserId = user.SecondaryUserId.ToString()
                };
                _context.Reservations.Add(reservation);
                await _context.SaveChangesAsync();

                foreach (var roomId in roomIds)
                {
                    _context.RoomReservationcs.Add(new RoomReservationcs
                    {
                        ResevationId = reservation.Id,
                        RoomId = roomId,
                        roomPrice = rates[roomId],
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

        public async Task<IActionResult> OnGetAvailableRoomsAsync(string checkInDate, string checkOutDate)
        {
            if (ReservationBookingGuard.TryReadDates(checkInDate, checkOutDate, out var parsedCheckInDate, out var parsedCheckOutDate))
            {
                var availableRooms = await _reservationService.GetAvailableRooms(parsedCheckInDate, parsedCheckOutDate);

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


        public Task<List<Room>> GetAvailableRooms(DateTime checkInDate, DateTime checkOutDate)
        {
            return _reservationService.GetAvailableRooms(checkInDate, checkOutDate);
        }
    }
}

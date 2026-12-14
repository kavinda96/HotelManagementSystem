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

        private bool Selection(out List<int> ids, out Guid? offer)
        {
            offer = null;
            string? key = Request.Form["linkedOffer"];
            if (string.IsNullOrEmpty(key))
                return ReservationBookingGuard.TryReadRoomIds(Request.Form["SelectedRoomIds"].ToString(), out ids);
            ids = [];
            if (!Guid.TryParse(key, out var product) || Request.Form.ContainsKey("SelectedRoomIds"))
                return false;
            offer = product;
            return ReservationBookingGuard.TryReadRoomIds(Request.Form[$"members-{product}"].ToString(), out ids);
        }

        public async Task<IActionResult> OnPostHoldAsync(string checkInDate, string checkOutDate)
        {
            if (!ReservationBookingGuard.TryReadDates(checkInDate, checkOutDate, out var start, out var end) ||
                !Selection(out var ids, out var offer))
                return BadRequest();
            var token = await new RoomHolds(_context).Acquire(ids, start, end, offer);
            return token == null ? StatusCode(409) : new JsonResult(new { token });
        }

        public async Task<IActionResult> OnPostReleaseAsync(Guid token) =>
            await new RoomHolds(_context).Release(token) ? new OkResult() : NotFound();

        public async Task<IActionResult> OnPostAsync()
        {
            ThirdPartyHandlers = await _context.ThirdPartyHandlers.ToListAsync();
            var validDates = ReservationBookingGuard.TryReadDates(Request.Form["checkInDate"].ToString(),
                Request.Form["checkOutDate"].ToString(), out var checkIn, out var checkOut);
            var validRooms = Selection(out var roomIds, out var offer);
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

                var product = offer.HasValue ? await new LinkedInventory(_context).Resolve(offer.Value, roomIds) : null;
                if (offer.HasValue && product == null || product?.BedId != null && Reservations.GuestCount != 1)
                {
                    ModelState.AddModelError("", "Refresh the offer. Each individual bed is for one guest.");
                    return Page();
                }
                Guid? claimed = null;
                List<InventoryHold> holds = [];
                if (!string.IsNullOrWhiteSpace(Request.Form["holdToken"]))
                {
                    if (!Guid.TryParse(Request.Form["holdToken"], out var token) ||
                        await new RoomHolds(_context).Claim(token, roomIds, checkIn, checkOut, offer) is not { } owned)
                    {
                        ModelState.AddModelError(string.Empty, "Hold expired or selection changed. Check availability again.");
                        return Page();
                    }
                    claimed = token;
                    holds = owned;
                }
                if (rooms.Count != roomIds.Count ||
                    await ReservationBookingGuard.HasConflictAsync(_context, roomIds, checkIn, checkOut, claimed: claimed, bed: product?.BedId))
                {
                    ModelState.AddModelError(string.Empty, "One or more selected rooms are no longer available. Refresh availability and select again.");
                    return Page();
                }

                // Construct a new entity rather than accepting server-controlled fields from the form.
                var rates = rooms.ToDictionary(r => r.Id, r => StayPricing.Rate(r, Reservations.SelectedCurrency));
                if (product?.BedId != null)
                    rates[roomIds.Single()] = Reservations.SelectedCurrency switch
                    {
                        "USD" => product.USD!.Value, "LKR" => product.LKR!.Value, _ => 0m
                    };
                if (rates.Values.Any(rate => rate <= 0))
                {
                    ModelState.AddModelError(string.Empty, "Select USD or LKR with a positive nightly rate for every room.");
                    return Page();
                }
                var book = new StayBook(_context);
                var quote = await book.Quote(0, rates, checkIn, checkOut, Reservations.SelectedCurrency!, product);
                if (product == null ? !StayPricing.Matches(Request.Form, Reservations.SelectedCurrency, StayBook.Totals(quote))
                    : !decimal.TryParse(Request.Form[$"offer-{Reservations.SelectedCurrency}-{product.Id}"].ToString(),
                        System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture,
                        out var shown) || shown != quote.Sum(n => n.Gross))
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
                    SelectedRoomsNos = (product == null ? "" : product.Name + " · ") + string.Join(",", rooms.Select(r => r.RoomNo)),
                    MasterbillId = 0,
                    status = 0,
                    UserId = user.SecondaryUserId.ToString()
                };
                _context.Reservations.Add(reservation);
                await _context.SaveChangesAsync();

                if (holds.Any(h => h.ExpiresUtc <= DateTime.UtcNow))
                {
                    ModelState.AddModelError(string.Empty, "Hold expired. Check availability again.");
                    return Page();
                }
                foreach (var hold in holds)
                {
                    hold.ReservationId = reservation.Id;
                    hold.ReleasedUtc = DateTime.UtcNow;
                }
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
                if (product != null)
                    _context.LinkedClaims.Add(new LinkedClaim { ProductId = product.Id, ReservationId = reservation.Id });
                book.Record(reservation, "Create", quote);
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

                availableRooms ??= [];

                if ((parsedCheckOutDate - parsedCheckInDate).Days > 366)
                    return Content("Select a stay of up to 366 nights.");
                var book = new StayBook(_context);
                foreach (var batch in availableRooms.Chunk(100))
                {
                    var usd = StayBook.Totals(await book.Quote(0, batch.ToDictionary(r => r.Id, r => r.PriceUSD),
                        parsedCheckInDate, parsedCheckOutDate, "USD"));
                    var lkr = StayBook.Totals(await book.Quote(0, batch.ToDictionary(r => r.Id, r => r.Price),
                        parsedCheckInDate, parsedCheckOutDate, "LKR"));
                    foreach (var room in batch)
                    {
                        room.PriceUSD = usd[room.Id];
                        room.Price = lkr[room.Id];
                    }
                }
                ViewData["LinkedOffers"] = await new LinkedInventory(_context).Offers(parsedCheckInDate, parsedCheckOutDate, availableRooms);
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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Availability
{
    [Authorize]
    public class IndexModel : PageModel
    {
        private readonly ReservationService _reservationService;

        public IndexModel( ReservationService reservationService)
        {
          
            _reservationService = reservationService;
        }
        public List<RoomRoute>? Suggestions {get;private set;}
        public async Task<IActionResult> OnGetCombinationsAsync([FromServices] RazorPagesMovieContext db,
            string? from, string? until, string? transfer, int adults, int minimum, string? layout, string? amenity)
        {
            if (!SmartAllocation.Enabled(db)) return Forbid();
            Response.Headers.CacheControl="private, no-store";
            DateTime? move=null;
            if (!string.IsNullOrEmpty(transfer))
            {
                if (!DateTime.TryParseExact(transfer,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,out var day)) return BadRequest();
                move=day;
            }
            if (!ModelState.IsValid || !ReservationBookingGuard.TryReadDates(from??"",until??"",out var start,out var end)
                || start<ReservationBookingGuard.HotelToday(db) || (end-start).Days>366 || adults is <1 or >20
                || minimum is <1 or >30 || layout?.Length>120 || amenity?.Length>100
                || move<=start || move>=end)
            {
                ModelState.AddModelError("", "Check dates and guest count.");
                return Page();
            }
            Suggestions=await SmartAllocation.Find(db,start,end,adults,minimum,move,layout?.Trim()??"",amenity?.Trim()??"");
            return Page();
        }

        public async Task<IActionResult> OnGetAvailableRoomsAsync(string checkInDate, string checkOutDate, string? planId = null, int party = 1, string? ages = null)
        {
            if (ReservationBookingGuard.TryReadDates(checkInDate, checkOutDate, out var parsedCheckInDate, out var parsedCheckOutDate))
            {
                if ((parsedCheckOutDate - parsedCheckInDate).Days > 366)
                    return Content("Select a stay of up to 366 nights.");
                var stamps = new Dictionary<string,string>();
                PlanQuote? plan = null;
                if (!string.IsNullOrEmpty(planId))
                {
                    plan = await _reservationService.Plans.Resolve(planId, party, ages, parsedCheckInDate, parsedCheckOutDate);
                    if (plan == null) return Content("Plan unavailable. Check the latest version, stay restrictions and guest ages.");
                }
                List<RazorPagesMovie.Models.Room> availableRooms;
                List<LinkedOffer> offers;
                try
                {
                    (availableRooms, offers) = await _reservationService.Preview(parsedCheckInDate, parsedCheckOutDate, plan, stamps);
                }
                catch (PricingUnavailable error) { return Content(error.Message, "text/plain"); }

                if (availableRooms.Count == 0 && offers.Count == 0 && !stamps.ContainsKey("unconfigured"))
                {
                    return Content("<div class='alert alert-warning'>No rooms available. Check type pricing, capacity and the selected dates.</div>", "text/html");
                }

                // Group rooms by room type
                var roomsByType = availableRooms.GroupBy(r => r.RoomType ?? "Unspecified")
                                                .ToDictionary(g => g.Key, g => g.ToList());

                var result = Partial("_availabilityPartial", roomsByType);
                result.ViewData!["LinkedOffers"] = offers;
                result.ViewData["Plan"] = plan;
                result.ViewData["Stamps"] = stamps;
                return result;
            }
            else
            {
                return Content("<div class='alert alert-danger'>Invalid date format.</div>", "text/html");
            }
        }

    }
}

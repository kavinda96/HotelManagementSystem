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
        public async Task<IActionResult> OnGetAvailableRoomsAsync(string checkInDate, string checkOutDate)
        {
            if (ReservationBookingGuard.TryReadDates(checkInDate, checkOutDate, out var parsedCheckInDate, out var parsedCheckOutDate))
            {
                if ((parsedCheckOutDate - parsedCheckInDate).Days > 366)
                    return Content("Select a stay of up to 366 nights.");
                var (availableRooms, offers) = await _reservationService.Preview(parsedCheckInDate, parsedCheckOutDate);

                if (availableRooms.Count == 0 && offers.Count == 0)
                {
                    return Content("<div class='alert alert-warning'>No rooms available for the selected dates.</div>", "text/html");
                }

                // Group rooms by room type
                var roomsByType = availableRooms.GroupBy(r => r.RoomType ?? "Unspecified")
                                                .ToDictionary(g => g.Key, g => g.ToList());

                var result = Partial("_availabilityPartial", roomsByType);
                result.ViewData!["LinkedOffers"] = offers;
                return result;
            }
            else
            {
                return Content("<div class='alert alert-danger'>Invalid date format.</div>", "text/html");
            }
        }

    }
}

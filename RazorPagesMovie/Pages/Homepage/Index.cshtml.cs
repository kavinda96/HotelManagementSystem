using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Homepage;

[Authorize]
public class IndexModel(RazorPagesMovieContext context, IConfiguration settings) : PageModel
{
    public string HotelTimeZoneId => context.HotelTimeZoneId;
    public RoomPlan? Plan { get; private set; }
    public record Stay(int Id, string? Guest, string? Rooms);
    public record Queue(string Label, string Filter, int Count, List<Stay> Stays);
    public record Condition(string? Number, string State);
    public record MessageDue(int Id,string? Guest,bool Arrival);
    public List<MessageDue> Messages {get;private set;}=[];
    public List<Queue> Queues { get; } = [];
    public List<Condition> Conditions { get; } = [];

    public async Task<IActionResult> OnGetAsync(DateTime? startDate = null, DateTime? endDate = null)
    {
        // Financial dashboard access alone does not grant desk data.
        if (!OrchidRoutes.Enabled(settings, context, "/Homepage/Index") ||
            !OrchidRoutes.Enabled(settings, context, "/Calender/CalenderView"))
            return Page();

        if (!ModelState.IsValid) return BadRequest("Select valid calendar dates.");
        Plan = new RoomPlan(context);
        var error = await Plan.LoadAsync(startDate, endDate, 7);
        if (error != null) return BadRequest(error);

        if (context.CanVisit("/Reserve/Index"))
        {
            var today = Plan.Today;
            var valid = context.Reservations.AsNoTracking().Where(r => r.validity == 1);
            if(context.CanVisit("/Billing/Index") && (context.Rights?.Has("guest.view")??context.CanManageProperty)){
                var tomorrow=today.AddDays(1);
                var after=tomorrow.AddDays(1);
                Messages=await valid.Where(r=>
                    (r.status==ReservationLifecycle.Booked && r.CheckInDate>=tomorrow && r.CheckInDate<after) ||
                    ((r.status==ReservationLifecycle.CheckedOut || r.status==ReservationLifecycle.Finalized)
                        && r.RealCheckOutDate>=today && r.RealCheckOutDate<tomorrow))
                    .OrderBy(r=>r.Id).Take(51)
                    .Select(r=>new MessageDue(r.Id,r.CustomerName,r.status==ReservationLifecycle.Booked)).ToListAsync();
            }
            var inside = valid.Where(r => r.status == ReservationLifecycle.CheckedIn);
            await AddQueue("Arrivals", "arrivals", valid.Where(r =>
                r.status == ReservationLifecycle.Booked && r.CheckInDate.Date == today));
            await AddQueue("Departures", "departures", inside.Where(r => r.ExpectedCheckOutDate.Date == today));
            await AddQueue("In house", "inHouse", inside);
        }
        if (context.CanVisit("/Reserve/Care"))
        {
            var care = (await new Housekeeping(context).Current(true)).ToLookup(x => x.RoomId);
            var occupied = (await ReservationBookingGuard.OccupiedRooms(context)
                .Select(x => x.RoomId).Distinct().ToListAsync()).ToHashSet();
            foreach (var room in Plan.Rooms.Where(x => x.IsAvailable == 1))
            {
                if(context.Rights?.Profile.Rooms is {} assigned && !assigned.Contains(room.Id))continue;
                var state = occupied.Contains(room.Id) ? "Occupied" :
                    Housekeeping.RoomStatus(care[room.Id], room.Id).State;
                Conditions.Add(new(room.RoomNo, state));
            }
        }
        return Page();
    }

    private async Task AddQueue(string label, string filter, IQueryable<Models.Reservations> query)
    {
        var count = await query.CountAsync();
        var stays = await query.OrderBy(r => r.Id).Take(5)
            .Select(r => new Stay(r.Id, r.CustomerName, r.SelectedRoomsNos)).ToListAsync();
        Queues.Add(new(label, filter, count, stays));
    }
}

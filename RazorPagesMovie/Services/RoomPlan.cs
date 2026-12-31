using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace RazorPagesMovie.Services
{
    public sealed class RoomPlan
    {
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;

        public RoomPlan(RazorPagesMovie.Data.RazorPagesMovieContext context)
        {
            _context = context;
        }

        public DateTime Today { get; private set; }
        public Dictionary<string,string> Names { get; } = new();
        public HashSet<Guid> Tentative { get; } = new();
        public Dictionary<Guid,string> Groups { get; } = new();
        public Dictionary<Guid,string> HeldProducts { get; } = new();
        public string Category(Room room) => Names.GetValueOrDefault(room.RoomType ?? "", "Unclassified");
        public record GroupHold(Guid Token,string Label);

        public List<Room> Rooms { get; set; } = [];
        public List<RazorPagesMovie.Models.InventoryHold> Holds { get; set; } = [];
        public List<InventoryBlock> Blocks { get; set; } = [];
        public Dictionary<int,string> Products { get; set; } = [];
        public List<RoomReservationcs> Reservations { get; set; } = [];
        public List<DateTime> DateRange { get; set; } = [];

        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }

        // Lookup to hold reservation data
        public List<ReservationDetails> ReservationLookup { get; set; } = [];

        public class ReservationDetails
        {
            public int RoomId { get; set; }
            public DateTime CheckInDate { get; set; }
            public DateTime CheckOutDate { get; set; }
            public int ReservationId { get; set; }
            public DateTime Arrival { get; set; }
            public DateTime Departure { get; set; }
            public bool Split { get; set; }
            public string? Guest { get; set; }
            public int? State { get; set; }
            public string? Numbers { get; set; }
            public string? Assignments { get; set; }
            public bool Provisional
            {
                get
                {
                    var labels = (Numbers ?? "").Split(',', StringSplitOptions.TrimEntries);
                    var ids = (Assignments ?? "").Split(',', StringSplitOptions.TrimEntries);
                    var index = Array.IndexOf(ids, RoomId.ToString());
                    return index >= 0 && index < labels.Length && labels[index].EndsWith("(provisional)");
                }
            }
            public bool IsThirdPartyBooking { get; set; }
            public int? ThirdPartyHandlerId { get; set; } // Nullable since normal bookings won't have a handler
        }

        public async Task<string?> LoadAsync(DateTime? startDate, DateTime? endDate, int days)
        {
            Today = ReservationBookingGuard.HotelToday(_context);
            StartDate = startDate?.Date ?? Today;
            if (StartDate > DateTime.MaxValue.Date.AddDays(-29))
                return "Select valid calendar dates.";
            EndDate = endDate?.Date ?? StartDate.AddDays(days - 1);
            if (EndDate < StartDate || (EndDate - StartDate).Days > 92 || EndDate == DateTime.MaxValue.Date)
                return "Select a calendar range of up to 93 days.";

            DateRange = Enumerable.Range(0, (EndDate - StartDate).Days + 1)
                .Select(i => StartDate.AddDays(i)).ToList();

            // Include the departure half of a hold ending on the first visible day.
            var previous = StartDate == DateTime.MinValue ? StartDate : StartDate.AddDays(-1);
            Holds = await new RoomHolds(_context).Active(previous, EndDate.AddDays(1)).ToListAsync();
            Rooms = await _context.Room.AsNoTracking().OrderBy(r => r.RoomNo).ToListAsync();
            foreach (var pair in await RoomTypeNames.Load(_context))
                Names[pair.Key] = pair.Value;

            var scoped = _context.RequiresPropertyScope;

            // Fetch reservations that overlap with the selected date range and join with Reservations table
            ReservationLookup = await _context.RoomReservationcs
            .Where(rr => rr.CheckInDate < EndDate.AddDays(1)
                         && rr.CheckOutDate >= StartDate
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
                Guest = joined.r.CustomerName,
                State = joined.r.status,
                Numbers = joined.r.SelectedRoomsNos,
                Assignments = joined.r.SelectedRooms,
                Arrival = joined.r.CheckInDate,
                Departure = joined.r.ExpectedCheckOutDate,
                Split = _context.Revisions.Any(v=>v.ReservationId==joined.r.Id && v.Action=="SplitCreate"),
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
                if (Holds.Count > 0)
                {
                    var tokens = Holds.Select(h => h.Token).Distinct().ToArray();
                    var linked = await (from c in _context.LinkedClaims join p in _context.InventoryProducts on c.ProductId equals p.Id
                        where c.HoldToken.HasValue && tokens.Contains(c.HoldToken.Value)
                        select new { Token = c.HoldToken!.Value, p.Name }).ToListAsync();
                    foreach (var item in linked) HeldProducts[item.Token] = item.Name;
                    var groups = await _context.Database.SqlQuery<GroupHold>($"""
                        SELECT q.HoldToken AS Token, b.Label FROM dbo.GroupPicks b
                        JOIN dbo.DeskQuotes q ON q.HotelId=b.HotelId AND q.TenantId=b.TenantId AND q.Id=b.QuoteId
                        WHERE b.HotelId={_context.ActiveHotelId} AND b.TenantId={_context.ActiveTenantId}
                        AND q.State='Held' AND q.HoldToken IS NOT NULL AND q.ExpiresUtc>SYSUTCDATETIME()
                        """).ToListAsync();
                    Tentative.UnionWith(await _context.Database.SqlQuery<Guid>($"""
                        SELECT q.HoldToken AS Value FROM dbo.DeskQuotes q JOIN dbo.TentativeEvents e
                        ON e.TenantId=q.TenantId AND e.HotelId=q.HotelId AND e.QuoteId=q.Id
                        WHERE q.TenantId={_context.ActiveTenantId} AND q.HotelId={_context.ActiveHotelId}
                          AND e.ActionName='Tentative' AND q.State='Held' AND q.HoldToken IS NOT NULL
                          AND q.ExpiresUtc>SYSUTCDATETIME()
                        """).ToListAsync());
                    foreach (var group in groups) Groups[group.Token] = group.Label;
                }
                Blocks = await new LinkedInventory(_context).Blocks(StartDate, EndDate.AddDays(1)).ToListAsync();
                var ids = ReservationLookup.Select(a => a.ReservationId).Distinct().ToList();
                Products = await (from c in _context.LinkedClaims join p in _context.InventoryProducts on c.ProductId equals p.Id
                    where c.ReservationId.HasValue && ids.Contains(c.ReservationId.Value)
                    select new { Stay = c.ReservationId!.Value, p.Name }).ToDictionaryAsync(r => r.Stay, r => r.Name);
            }
            return null;
        }
    }
}

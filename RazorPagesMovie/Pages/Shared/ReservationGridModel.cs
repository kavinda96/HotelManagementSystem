using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Shared
{
    [Authorize]
    public abstract class ReservationGridModel : PageModel
    {
        private readonly RazorPagesMovieContext _context;
        protected int? DrawerId { get; set; }
        private readonly PaginationService _paginationService;
        public Dictionary<int,string> PaymentMethods { get; } = new();
        public sealed class MethodRow
        {
            public int StayId {get;set;}
            public string Tender {get;set;}="";
        }
        public abstract bool FinalizedOnly { get; }

        protected ReservationGridModel(RazorPagesMovieContext context, PaginationService paginationService)
        {
            _context = context;
            _paginationService = paginationService;
        }

        public IList<ReservationViewModel> Reservations { get; set; } = default!;
        public int PageSize { get; set; } = 10; // Number of records per page
        public int CurrentPage { get; set; } = 1; // Current page number
        public int TotalPages { get; set; } // Total number of pages
        public int TotalRecords { get; set; } // Total number of records
        public string PageTitle { get; set; } = "All Reservations";

        [BindProperty(SupportsGet = true)]
        public DateTime? StartDate { get; set; }

        [BindProperty(SupportsGet = true)]
        public DateTime? EndDate { get; set; }

        public async Task OnGetAsync(DateTime? startDate, DateTime? endDate, int pageIndex = 1, bool showUpcoming = false, bool showFinalized = false, bool showTPB = false, bool showActive = false, string? customerName = null, string? roomNo = null, string? bookingRef = null, bool arrivals=false, bool departures=false, bool inHouse=false, int pageSize=10, string? q=null, string? sort=null, int? state=null)
        {
            // The finance route always restricts its query, regardless of incoming filters.
            if (FinalizedOnly)
            {
                showFinalized = true;
                showUpcoming = showTPB = showActive = arrivals = departures = inHouse = false;
                state = null;
            }
            PageSize = pageSize is 25 or 50 ? pageSize : 10;
            CurrentPage = pageIndex = Math.Clamp(pageIndex, 1, int.MaxValue / PageSize);
            StartDate = startDate;
            EndDate = endDate;

            var query = _context.Reservations.Where(r => r.validity == 1);
            if (DrawerId is int selectedId)
            {
                // Released stays are only accessible to staff allowed to review cancellations.
                var releases = _context.CanVisit("/Reserve/Delete");
                query = _context.Reservations.Where(r => r.Id == selectedId &&
                    (r.validity == 1 || (releases && r.validity == 2)));
            }

            // Apply filters for upcoming or finalized reservations
            if (showUpcoming)
            {
                var today = ReservationBookingGuard.HotelToday(_context);
                query = query.Where(r => r.status == ReservationLifecycle.Booked && r.CheckInDate >= today);
                PageTitle = "Upcoming Reservations";
            }

            if (showFinalized)
            {
                query = query.Where(r => r.status == 3); // Finalized: status equals 3
                PageTitle = "Finalized Reservations";
            }

            if (showTPB)
            {
                query = query.Where(r => r.IsThirdPartyBooking == true);
                PageTitle = "Third Party Reservations";
            }

            if (showActive)
            {
                query = query.Where(r => r.status == 1 || r.status == 2);
                PageTitle = "Active Reservations";
            }

            var businessDay=ReservationBookingGuard.HotelToday(_context);
            if(arrivals)
            {
                PageTitle="Today's arrivals";
                query=query.Where(r=>r.status==ReservationLifecycle.Booked && r.CheckInDate.Date==businessDay);
            }
            else if(departures)
            {
                PageTitle="Today's departures";
                query=query.Where(r=>r.status==ReservationLifecycle.CheckedIn && r.ExpectedCheckOutDate.Date==businessDay);
            }
            else if(inHouse)
            {
                PageTitle="In-house guests";
                query=query.Where(r=>r.status==ReservationLifecycle.CheckedIn);
            }
            // Apply date range filter
            if (startDate.HasValue)
            {
                query = query.Where(r => r.CheckInDate >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                query = query.Where(r => r.CheckInDate <= endDate.Value);
            }

            // Apply customer name filter
            if (!string.IsNullOrEmpty(customerName))
            {
                query = query.Where(r => r.CustomerName.Contains(customerName));
            }

            // Apply room number filter
            if (!string.IsNullOrEmpty(roomNo))
            {
                query = query.Where(r => (r.SelectedRoomsNos != null && r.SelectedRoomsNos.Contains(roomNo)) ||
                    _context.RoomReservationcs.Any(a=>a.ResevationId==r.Id && a.Status==1 &&
                        _context.Room.Any(u=>u.Id==a.RoomId && u.RoomNo==roomNo)));
            }

            // Apply booking reference filter
            if (!string.IsNullOrEmpty(bookingRef))
            {
                query = query.Where(r => (r.BookingReference != null && r.BookingReference.Contains(bookingRef)));
            }

            if (state is >= 0 and <= 3)
                query = query.Where(r => r.status == state.Value);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                int.TryParse(term.TrimStart('#'), out var number);
                query = query.Where(r => r.Id == number || r.CustomerName.Contains(term) ||
                    r.Mobile.Contains(term) || (r.BookingReference != null && r.BookingReference.Contains(term)) ||
                    (r.SelectedRoomsNos != null && r.SelectedRoomsNos.Contains(term)) ||
                    _context.RoomReservationcs.Any(a => a.ResevationId == r.Id && a.Status == 1 &&
                        _context.Room.Any(u => u.Id == a.RoomId && u.RoomNo == term)));
            }

            query = (sort switch
            {
                "guest" => query.OrderBy(r => r.CustomerName),
                "-guest" => query.OrderByDescending(r => r.CustomerName),
                "arrival" => query.OrderBy(r => r.CheckInDate),
                "-arrival" => query.OrderByDescending(r => r.CheckInDate),
                "status" => query.OrderBy(r => r.status),
                "-status" => query.OrderByDescending(r => r.status),
                "created" => query.OrderBy(r => r.CreatedDate),
                _ => query.OrderByDescending(r => r.CreatedDate)
            }).ThenByDescending(r => r.Id);

            // Fetch paginated reservations using the pagination service, projecting to the ViewModel
            var paginatedResult = await _paginationService.GetPaginatedListAsync(query
                .Select(r => new ReservationViewModel
                {
                    Id = r.Id,
                    CustomerName = r.CustomerName,
                    NIN = r.NIN,
                    Address = r.Address,
                    Country = r.Country,
                    Mobile = r.Mobile,
                    CheckInDate = r.CheckInDate,
                    ExpectedCheckOutDate = r.ExpectedCheckOutDate,
                    GuestCount = r.GuestCount,
                    RealCheckOutDate = r.RealCheckOutDate,
                    SelectedRooms = r.SelectedRooms,
                    SelectedRoomsNos = r.SelectedRoomsNos,
                    MasterbillId = r.MasterbillId,
                    Status = r.status,
                    DiscountRate = r.DiscountRate,
                    IsThirdPartyBooking = r.IsThirdPartyBooking,
                    CreatedDate = r.CreatedDate,
                    DiscountedPrice = r.DiscountedPrice,
                    TotalAmount = r.TotalAmount,
                    TotalFinalAmount = r.TotalFinalAmount,
                    ThirdPartyHandlerId = r.ThirdPartyHandlerId,
                    BookingReference = r.BookingReference,
                    SelectedCurrency = r.SelectedCurrency,
                    Email = r.Email,
                    Validity = r.validity,
                    UserId = r.UserId,
                    ThirdPartyHandlerName = r.IsThirdPartyBooking
                        ? _context.ThirdPartyHandlers
                            .Where(h => h.Id == r.ThirdPartyHandlerId)
                            .Select(h => h.CompanyName)
                            .FirstOrDefault()
                        : "N/A" // Or any default value for non-third party bookings
                }), pageIndex, PageSize);

            Reservations = paginatedResult.Items;
            await ReservationAmounts.LoadAsync(_context, Reservations);
            if (_context.RequiresPropertyScope && Reservations.Count > 0)
            {
                var ids = Reservations.Select(r => r.Id).ToList();
                if(FinalizedOnly && _context.CanVisit("/Billing") && StaffPolicy.Billing(_context.Access,"OnGetAsync"))
                {
                    var pageIds=System.Text.Json.JsonSerializer.Serialize(ids);
                    var methods=await _context.Database.SqlQuery<MethodRow>($"""
                        SELECT StayId,Tender FROM dbo.StayReceipts
                        WHERE TenantId={_context.ActiveTenantId} AND HotelId={_context.ActiveHotelId}
                          AND StayId IN (SELECT value FROM OPENJSON({pageIds})) AND Amount>0
                        UNION
                        SELECT j.StayId,p.Account AS Tender FROM dbo.FinancialJournal j
                        CROSS APPLY OPENJSON(j.Entries) WITH (Account nvarchar(50) '$.Account', Amount decimal(19,2) '$.Amount') p
                        WHERE j.TenantId={_context.ActiveTenantId} AND j.HotelId={_context.ActiveHotelId}
                          AND j.StayId IN (SELECT value FROM OPENJSON({pageIds}))
                          AND p.Account IN ('Cash','Bank','Card') AND p.Amount>0
                        """).ToListAsync();
                    foreach(var group in methods.GroupBy(x=>x.StayId))
                        PaymentMethods[group.Key]=string.Join(" + ",group.Select(x=>PaymentStatement.Method(x.Tender)).OrderBy(x=>x));
                }
                var linked = await _context.LinkedClaims.Where(c => c.ReservationId.HasValue && ids.Contains(c.ReservationId.Value))
                    .Select(c => c.ReservationId!.Value).ToListAsync();
                var provisionalIds=Reservations.Where(r=>r.SelectedRoomsNos?.Contains("(provisional)")==true)
                    .Select(r=>r.Id).ToArray();
                var numbers=await (from a in _context.RoomReservationcs join room in _context.Room on a.RoomId equals room.Id
                    where provisionalIds.Contains(a.ResevationId) && a.Status==1
                    select new {a.ResevationId,a.RoomId,room.RoomNo}).ToListAsync();
                foreach (var stay in Reservations)
                {
                    stay.Linked=linked.Contains(stay.Id);
                    if (!provisionalIds.Contains(stay.Id)) continue;
                    var values=stay.SelectedRoomsNos!.Split(',',StringSplitOptions.TrimEntries);
                    var rooms=(stay.SelectedRooms??"").Split(',');
                    if (values.Length!=rooms.Length) continue;
                    for (int i=0;i<rooms.Length;i++)
                        if(values[i].EndsWith("(provisional)") && int.TryParse(rooms[i],out var roomId) &&
                            numbers.FirstOrDefault(n=>n.ResevationId==stay.Id && n.RoomId==roomId)?.RoomNo is string number)
                            values[i]=number+" (provisional)";
                    stay.SelectedRoomsNos=string.Join(", ",values);
                }
            }
            TotalPages = paginatedResult.TotalPages;
            TotalRecords = paginatedResult.TotalRecords;
        }


        public async Task<IActionResult> OnGetThirdPartyHandlerNameAsync(int handlerId)
        {
            var handlerName = await _context.ThirdPartyHandlers
                                            .Where(h => h.Id == handlerId)
                                            .Select(h => h.CompanyName)
                                            .FirstOrDefaultAsync();
            if (handlerName == null)
            {
                return NotFound();
            }
            return new JsonResult(handlerName);
        }
    }
}

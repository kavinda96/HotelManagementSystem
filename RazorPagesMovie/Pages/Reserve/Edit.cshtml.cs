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

        public async Task<IActionResult> OnGetMoveAsync(int id, int? fromRoom=null, int? destination=null, long? expected=null)
        {
            var stay = await _context.Reservations.SingleOrDefaultAsync(s => s.Id == id && s.validity == 1 && (s.status == ReservationLifecycle.Booked || s.status==ReservationLifecycle.CheckedIn && _context.CanManageProperty));
            if (stay == null || !_context.RequiresPropertyScope || await new LinkedInventory(_context).ProductFor(id) != null)
                return NotFound();
            var revision = await _context.Revisions.Where(v => v.ReservationId == id).MaxAsync(v => (long?)v.Id);
            if (revision == null) return BadRequest("Review the historical booking contract first.");
            if (!ModelState.IsValid || (expected.HasValue && expected != revision))
                return MoveConflict(id,"Booking changed. Refresh the calendar before moving.");

            var assigned = await _context.RoomReservationcs.Where(a => a.ResevationId == id && a.Status == 1).Select(a => a.RoomId).ToListAsync();
            var units = await _context.AccommodationUnits.Where(u => !u.Retired).ToListAsync();
            var transfer=stay.status==ReservationLifecycle.CheckedIn;
            if(transfer)
            {
                if(stay.ExpectedCheckOutDate<=ReservationBookingGuard.HotelToday(_context))
                    return BadRequest("Review the overdue departure before transferring this guest.");

            }
            var available = await _reservationService.GetAvailableRooms(transfer?ReservationBookingGuard.HotelToday(_context):stay.CheckInDate,stay.ExpectedCheckOutDate);
            if(transfer)
            {
                var inspections=await new Housekeeping(_context).Current(true);
                var occupied=await ReservationBookingGuard.OccupiedRooms(_context).Select(a=>a.RoomId).ToListAsync();
                units.RemoveAll(u=>!assigned.Contains(u.RoomId) && (occupied.Contains(u.RoomId) ||
                    Housekeeping.RoomStatus(inspections,u.RoomId).State!="Inspected"));
            }
            var json=await _context.Revisions.Where(v=>v.ReservationId==id && v.Id==revision.Value).Select(v=>v.Snapshot).SingleAsync();
            var accepted=System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(json)!;
            var locks=accepted.Nights
                .Where(n=>n.Allocation!=null).DistinctBy(n=>n.RoomId).ToDictionary(n=>n.RoomId,n=>n.Allocation!.Exact);
            var types=await _context.AccommodationTypes.Where(t=>!t.Retired)
                .ToDictionaryAsync(t=>t.Id,t=>new MoveType(t.Code,t.Adults,t.Children));
            return Partial("_Move", new MoveOptions(id,revision.Value,units.Where(u => assigned.Contains(u.RoomId)).ToList(),
                units.Where(u => available.Any(r => r.Id == u.RoomId)).ToList(),locks,
                _context.CanManageProperty && !stay.IsThirdPartyBooking && stay.DiscountRate==0 && assigned.Count>1 &&
                accepted.Nights.All(n=>n.Plan==null && n.Allocation!=null) ? accepted : null,transfer,fromRoom,destination,types,stay.CheckInDate,stay.ExpectedCheckOutDate,accepted.Currency));
        }
        public record MoveType(string Code,int Adults,int Children);
        public record MoveOptions(int Booking, long Revision, List<AccommodationUnit> Sources, List<AccommodationUnit> Targets,Dictionary<int,bool> Locks, StaySnapshot? Removable,bool Transfer=false,
            int? FromRoom=null, int? Destination=null, Dictionary<Guid,MoveType>? TransferTypes=null,
            DateTime Arrival=default, DateTime Departure=default, string? Currency=null);

        public async Task<IActionResult> OnPostReleaseLineAsync(int id,int source,long revision,decimal gross,bool confirmed,bool separate=false)
        {
            if(!_context.RequiresPropertyScope || !_context.CanManageProperty) return Forbid();
            if(!confirmed || id<=0 || source<=0 || revision<=0 || gross<=0) return BadRequest();
            var service=new UnitTransfer(_context);
            var error=await service.ReleaseLine(id,source,revision,gross,separate);
            if(error==null && service.SeparatedReservation is int child)
            {
                var version=await _context.Revisions.Where(x=>x.ReservationId==child).MaxAsync(x=>x.Id);
                return RedirectToPage("./Amend",new {id=child,revision=version});
            }
            if(error!=null) return StatusCode(409,error);
            return RedirectToPage("./Index");
        }

        public async Task<IActionResult> OnPostOptimizeAsync(int id,int source,long revision)
        {
            if(!_context.RequiresPropertyScope || !_context.CanManageProperty) return Forbid();
            var error=await new UnitTransfer(_context).Move(id,source,0,revision,optimize:true);
            if(error!=null) TempData["ReservationError"]=error;
            return RedirectToPage("./Index");
        }

        public record MoveFailure(int Booking, string Reason);

        private IActionResult MoveConflict(int id, string reason)
        {
            if (!KeeperScreen.IsDocument(Request)) return StatusCode(409, reason);
            var result = Partial("_MoveConflict", new MoveFailure(id, reason));
            result.StatusCode = StatusCodes.Status409Conflict;
            return result;
        }

        public async Task<IActionResult> OnPostMoveAsync(int id,int source,int target,long revision,bool confirm=false,bool transfer=false,bool upgrade=false,bool consent=false)
        {
            if(id<=0 || source<=0 || target<=0 || revision<=0)
                return MoveConflict(id,"Incomplete room selection. Open the latest room list and select again.");
            if(transfer && (!consent || !_context.CanManageProperty)) return BadRequest("Manager and guest confirmation required.");
            var error = await new UnitTransfer(_context).Move(id, source, target, revision,confirm,transfer:transfer,upgrade:upgrade);
            if (error != null) return MoveConflict(id,error);
            return RedirectToPage("./Index");
        }

        public bool Rescheduling {get;private set;}
        public long DateRevision {get;private set;}
        public DateTime Today=>ReservationBookingGuard.HotelToday(_context);
        public async Task<IActionResult> OnGetAsync(int? id,bool reschedule=false)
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
            if(reschedule && _context.RequiresPropertyScope){
                if(_context.Rights?.Has("edit")==false)return Forbid();
                Rescheduling=true;
                Reservations=reservations;
                DateRevision=await _context.Revisions.Where(x=>x.ReservationId==reservations.Id)
                    .MaxAsync(x=>(long?)x.Id)??0;
                return Page();
            }
            if (await new PlanPricing(_context).Locked(reservations.Id)) return await OnGetMoveAsync(reservations.Id);
            if (await new LinkedInventory(_context).ProductFor(reservations.Id) != null)
                return BadRequest("Linked stays keep their original allocation. Use Billing for departure changes.");
            Reservations = reservations;



            return Page();
        }

        
        private async Task<IActionResult> ChangeDates(int id,long revision,string arrival)
        {
            if(!_context.RequiresPropertyScope || !_context.CanVisit("/Reserve/Edit")) return Forbid();
            await using var tx=await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var stay=await _context.Reservations.SingleOrDefaultAsync(x=>x.Id==id && x.validity==1 && x.status==ReservationLifecycle.Booked);
            if(stay==null || stay.CheckInDate.Date>=Today) return NotFound();
            Reservations=stay;
            Rescheduling=true;
            DateRevision=revision;
            ModelState.Clear();
            try{
                var latest=await _context.Revisions.Where(x=>x.ReservationId==id).OrderByDescending(x=>x.Id).FirstOrDefaultAsync();
                if((latest?.Id??0)!=revision) throw new PricingUnavailable("Reservation changed. Reopen it before rescheduling.");
                if(await SplitStay.Exists(_context,id)) throw new PricingUnavailable("Rescheduling would change both split segments.");
                var length=(stay.ExpectedCheckOutDate.Date-stay.CheckInDate.Date).Days;
                if(!DateTime.TryParseExact(arrival,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,out var start) || start<Today || start>DateTime.MaxValue.AddDays(-367) || length is <1 or >366)
                    throw new PricingUnavailable("Choose today or a future arrival for a valid stay.");
                var end=start.AddDays(length);
                var assignments=await _context.RoomReservationcs.Where(x=>x.ResevationId==id && x.Status==1).ToListAsync();
                var ids=assignments.Select(x=>x.RoomId).ToList();
                if(ids.Count==0 || await ReservationBookingGuard.HasConflictAsync(_context,ids,start,end,id))
                    throw new PricingUnavailable("The assigned rooms are unavailable. Choose another date.");
                var policy=new DeskPolicy(_context);
                await policy.CheckArrival(stay,ids);
                var book=new StayBook(_context);
                var nights=latest==null ? await book.ForStay(stay,assignments) :
                    System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(latest.Snapshot)!.Nights;
                if(nights.Count!=ids.Count*length || ids.Any(room=>nights.Count(n=>n.RoomId==room)!=length) ||
                   nights.Any(n=>n.Date<stay.CheckInDate.Date || n.Date>=stay.ExpectedCheckOutDate.Date))
                    throw new PricingUnavailable("Review the original room allocation before moving dates.");
                foreach(var plan in nights.Where(n=>n.Plan!=null).Select(n=>n.Plan!).DistinctBy(x=>x.Id)){
                    var current=await new PlanPricing(_context).Latest().SingleOrDefaultAsync(x=>x.Id==plan.Id && !x.Closed);
                    if(current==null || current.Terms.PartnerOnly)
                        throw new PricingUnavailable("Review this restricted rate with a manager before rebooking.");
                    if(current.Terms.Rejection(start,end,Today) is string reason) throw new PricingUnavailable(reason);
                }
                var offset=(start-stay.CheckInDate.Date).Days;
                stay.CheckInDate=start;
                stay.ExpectedCheckOutDate=end;
                foreach(var row in assignments){row.CheckInDate=start;row.CheckOutDate=end;}
                await book.SaveRecord(stay,"Edit",nights.Select(n=>n with {Date=n.Date.AddDays(offset)}).ToList());
                await tx.CommitAsync();
                return RedirectToPage("./Index");
            }
            catch(PricingUnavailable ex){ModelState.AddModelError("",ex.Message);return Page();}
            catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){
                ModelState.AddModelError("","Availability changed. Reopen the reservation.");return Page();
            }
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if(Request.Form.ContainsKey("rescheduleId")){
                if(!int.TryParse(Request.Form["rescheduleId"],out var stayId) ||
                    !long.TryParse(Request.Form["dateRevision"],out var revision)) return BadRequest();
                return await ChangeDates(stayId,revision,Request.Form["arrival"].ToString());
            }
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
                if (Reservations.SelectedCurrency is not ("USD" or "LKR"))
                    return BadRequest("Choose USD or LKR.");
                var book = new StayBook(_context);
                var replacements = new Dictionary<int,int>();
                var quote = await book.Quote(existing.Id, roomIds, checkIn, checkOut, Reservations.SelectedCurrency!,
                    replacements: replacements);
                await new DeskPolicy(_context).Quick(roomIds.ToList(),Reservations.GuestCount,null,await new LinkedInventory(_context).ProductFor(existing.Id));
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
                if((await SourcePricing.Labels(_context,[existing.Id])).Count!=0 &&
                    (existing.IsThirdPartyBooking!=Reservations.IsThirdPartyBooking ||
                    existing.ThirdPartyHandlerId!=Reservations.ThirdPartyHandlerId ||
                    (existing.BookingReference??"")!=(Reservations.BookingReference??"")))
                    throw new PricingUnavailable("This stay has an accepted source and reference. Keep these details unchanged.");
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
                        roomPrice = quote.First(n => n.RoomId == roomId).Gross,
                        CheckInDate = checkIn,
                        CheckOutDate = checkOut,
                        Status = 1
                    });
                }

                await book.SaveRecord(existing, "Edit", quote, replacements);
                await transaction.CommitAsync();
                return RedirectToPage("./Index");
            }
            catch (PricingUnavailable error)
            {
                ModelState.AddModelError("", error.Message);
                return Page();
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
                var configured = await new TypePricing(_context).Current();
                availableRooms.RemoveAll(r => !configured.ContainsKey(r.RoomType ?? ""));
                foreach (var room in availableRooms)
                    room.IsSelected = selected.Any(r => r.RoomId == room.Id);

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
                    var usd = StayBook.Totals(await book.Quote(reservationId, batch.Select(r => r.Id).ToList(),
                        parsedCheckInDate, parsedCheckOutDate, "USD"));
                    var lkr = StayBook.Totals(await book.Quote(reservationId, batch.Select(r => r.Id).ToList(),
                        parsedCheckInDate, parsedCheckOutDate, "LKR"));
                    foreach (var room in batch)
                    {
                        room.QuotedUsd = usd[room.Id];
                        room.QuotedLkr = lkr[room.Id];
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

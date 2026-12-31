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
    public partial class CreateModel : PageModel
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

        public SplitSelection? Split {get;private set;}
        public string? ResumeJson {get;private set;}
        public async Task<IActionResult> OnGetAsync(Guid? resume=null)
        {
            ThirdPartyHandlers = await _context.ThirdPartyHandlers.ToListAsync();
            if(_context.RequiresPropertyScope){
                var sources=await new SourcePricing(_context).Rules();
                ThirdPartyHandlers=ThirdPartyHandlers.Where(p=>!sources.Any(s=>s.PartnerId==p.Id && !s.Active)).ToList();
            }
            if(Request.Query.ContainsKey("splitMove"))
            {
                var q=Request.Query;
                if(resume.HasValue || !SmartAllocation.Enabled(_context) ||
                    !ReservationBookingGuard.TryReadDates(q["from"].ToString(),q["until"].ToString(),out var from,out var until) ||
                    !ReservationBookingGuard.TryReadDates(q["from"].ToString(),q["splitMove"].ToString(),out _,out var move) ||
                    !ReservationBookingGuard.TryReadRoomIds(q["units"].ToString(),out var ids) ||
                    !int.TryParse(q["adults"],out var adults)) return BadRequest();
                try { Split=await SplitStay.Review(_context,ids,from,move,until,adults); }
                catch(PricingUnavailable e){return BadRequest(e.Message);}
                Reservations.CheckInDate=from;
                Reservations.ExpectedCheckOutDate=until;
                Reservations.GuestCount=adults;
                Response.Headers.CacheControl="no-store";
                return Page();
            }
            if(resume.HasValue)
            {
                var desk=new HoldDesk(_context);
                var snapshot=await desk.Selection(resume.Value);
                var card=(await desk.Cards()).SingleOrDefault(x=>x.Entry.Id==resume);
                if(snapshot==null || card==null) return NotFound();
                Response.Headers.CacheControl="no-store";
                Reservations.CheckInDate = card.Start;
                Reservations.ExpectedCheckOutDate = card.End;
                ResumeJson=System.Text.Json.JsonSerializer.Serialize(new { snapshot,card.Rooms,
                    Token=card.Entry.LinkId,Expires=DateTime.SpecifyKind(card.Entry.ExpiresUtc,DateTimeKind.Utc),
                    Arrival=card.Start.ToString("yyyy-MM-dd"),Departure=card.End.ToString("yyyy-MM-dd") });
            }
            else
            {
                var today = ReservationBookingGuard.HotelToday(_context);
                Reservations.CheckInDate = today;
                Reservations.ExpectedCheckOutDate = today.AddDays(1);
            }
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
            if (Request.Form.ContainsKey("splitMove") || !ReservationBookingGuard.TryReadDates(checkInDate, checkOutDate, out var start, out var end) ||
                !Selection(out var ids, out var offer))
                return BadRequest();
            var keys=new HashSet<string>{"Reservations.GuestCount","Reservations.SelectedCurrency","planId","ages"};
            foreach(var id in ids)
            {
                keys.Add($"version-{id}");
                foreach(var currency in new[]{"USD","LKR"})
                {
                    keys.Add($"preview-{currency}-{id}");
                    keys.Add($"stamp-{currency}-{id}");
                }
            }
            if(offer.HasValue)
            {
                keys.Add($"version-{offer}");
                keys.Add($"offer-USD-{offer}");
                keys.Add($"offer-LKR-{offer}");
            }
            var fields=Request.Form.Where(x=>keys.Contains(x.Key)).ToDictionary(x=>x.Key,x=>x.Value.ToString());
            if(fields.Values.Any(x=>x.Length>1024)) return BadRequest();
            var token = await new RoomHolds(_context).Acquire(ids, start, end, offer,new QuickSelection(ids.ToArray(),offer,fields));
            return token == null ? StatusCode(409) : new JsonResult(new { token, expires=DateTime.SpecifyKind(await _context.Holds.Where(x=>x.Token==token).Select(x=>x.ExpiresUtc).FirstAsync(),DateTimeKind.Utc) });
        }

        public async Task<IActionResult> OnPostReleaseAsync(Guid token) =>
            await new RoomHolds(_context).Release(token) ? new OkResult() : NotFound();

        [BindProperty] public bool TakeAdvance {get;set;}
        [BindProperty] public string? PaymentReference {get;set;}
        [BindProperty] public decimal PaymentRate {get;set;}
        [BindProperty] public DateTime? PaymentDay {get;set;}
        [BindProperty] public bool StartShift {get;set;}
        [BindProperty] public decimal? Received { get; set; }
        [BindProperty] public string? Method { get; set; }
        [BindProperty] public Guid ReceiptId { get; set; }
        [BindProperty] public Guid? ReceiptHotel { get; set; }
        [BindProperty] public Guid? ReceiptTenant { get; set; }

        public async Task<IActionResult> OnPostAsync()
        {
            var result = await Submit(false);
            if (Request.Headers["X-Keeper-Booking"] != "inline") return result;

            // Respond only after the normal save path has committed or rolled back.
            if (result is RedirectToPageResult)
                return new JsonResult(new { redirect = Url.Page("./Index") });

            if (result is PageResult)
            {
                var errors = ModelState.SelectMany(entry => entry.Value!.Errors.Select(error => new
                {
                    field = entry.Key,
                    message = string.IsNullOrWhiteSpace(error.ErrorMessage)
                        ? "Check the value entered for " + entry.Key + "."
                        : error.ErrorMessage
                })).ToArray();
                return new JsonResult(new { errors }) { StatusCode = 422 };
            }
            return result;
        }
        public async Task<IActionResult> OnPostPriceAsync()
        {
            if(!_context.RequiresPropertyScope)return Forbid();
            ModelState.Clear();
            var result=await Submit(true);
            return result is JsonResult ? result : new JsonResult(new {error=ModelState.Values
                .SelectMany(x=>x.Errors).FirstOrDefault()?.ErrorMessage??"Refresh availability and check your selection."});
        }

        private async Task<IActionResult> Submit(bool preview)
        {
            ThirdPartyHandlers = await _context.ThirdPartyHandlers.ToListAsync();
            if(_context.RequiresPropertyScope){
                var sources=await new SourcePricing(_context).Rules();
                ThirdPartyHandlers=ThirdPartyHandlers.Where(p=>!sources.Any(s=>s.PartnerId==p.Id && !s.Active)).ToList();
            }
            if (!preview && (TakeAdvance && (Received is null or <=0 || PaymentReference?.Length>120)
                || Received < 0 || ModelState[nameof(Received)]?.Errors.Count > 0))
                ModelState.AddModelError("", "Check the advance amount.");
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
            var isSplit=Request.Form.ContainsKey("splitMove");
            if(isSplit)
            {
                if(!validDates || !validRooms || roomIds.Count!=2 || offer.HasValue ||
                    !ReservationBookingGuard.TryReadDates(Request.Form["checkInDate"].ToString(),Request.Form["splitMove"].ToString(),out _,out var move)
                    || new[]{"ages","contractId","holdToken"}.Any(k=>!string.IsNullOrEmpty(Request.Form[k])))
                    return BadRequest("Check the split dates. Do not combine a split with child ages, an agreement or a hold.");
                Split=new(roomIds[0],roomIds[1],move,Request.Form["splitDescription"].ToString());
                if(!preview && Request.Form["guestAccepted"]!="yes") ModelState.AddModelError("","Confirm guest acceptance of the room change.");
            }
            if (!ModelState.IsValid)
                return Page();

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                if (isSplit && !preview)
                {
                    if (!SmartAllocation.Enabled(_context)) return Forbid();
                    try { await DeskBooking.LockInventory(_context); }
                    catch (Microsoft.Data.SqlClient.SqlException error) when (error.Number == 51000)
                    {
                        throw new PricingUnavailable("Inventory is busy. Refresh availability before confirming.");
                    }
                }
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
                if(Split is {} requested){
                    Split=await SplitStay.Review(_context,roomIds,checkIn,requested.Move,checkOut,Reservations.GuestCount);
                    if(Split.Description!=requested.Description) throw new PricingUnavailable("Room details changed. Search again.");
                }
                if (rooms.Count != roomIds.Count || !isSplit &&
                    await ReservationBookingGuard.HasConflictAsync(_context, roomIds, checkIn, checkOut, claimed: claimed, bed: product?.BedId))
                {
                    ModelState.AddModelError(string.Empty, "One or more selected rooms are no longer available. Refresh availability and select again.");
                    return Page();
                }

                // Construct a new entity rather than accepting server-controlled fields from the form.
                if (Reservations.SelectedCurrency is not ("USD" or "LKR"))
                    return BadRequest("Choose USD or LKR.");
                var book = new StayBook(_context);
                var manualTax=Request.Form["priceMethod"]=="Negotiated" && string.IsNullOrEmpty(Request.Form["planId"]) && string.IsNullOrEmpty(Request.Form["contractId"])
                    ? await new SourcePricing(_context).ManualTax():null;
                var planId = Request.Form["planId"].ToString();
                List<Night> quote;
                Dictionary<int,Allocation>? allocations=null;
                if(Split is {} route)
                {
                    quote=await book.Quote(0,[route.First],checkIn,route.Move,Reservations.SelectedCurrency!);
                    quote.AddRange(await book.Quote(0,[route.Second],route.Move,checkOut,Reservations.SelectedCurrency!));
                    if(planId.Length>0)
                    {
                        var splitPlan=await _reservationService.Plans.Resolve(planId, Reservations.GuestCount,null,checkIn,checkOut,explain:true);
                        if(splitPlan==null || !roomIds.All(splitPlan.Eligible.Contains))
                            throw new PricingUnavailable("Choose a rate plan that applies to both rooms.");
                        quote=splitPlan.Apply(quote,Reservations.SelectedCurrency!);
                    }
                    quote=quote.Select(n=>n with {Split=true}).ToList();
                }
                else
                {
                quote = await book.Quote(0, roomIds, checkIn, checkOut, Reservations.SelectedCurrency!, product,unlistedTax:manualTax);
                if (planId.Length > 0)
                {
                    var plan = await _reservationService.Plans.Resolve(planId, Reservations.GuestCount,
                        Request.Form["ages"], checkIn, checkOut);
                    if (plan == null || product != null || rooms.Count != 1 || !plan.Eligible.Contains(rooms[0].Id))
                    {
                        ModelState.AddModelError("", "Plan changed or unavailable. Select the latest plan and check availability again for one eligible room.");
                        return Page();
                    }
                    quote = plan.Apply(quote, Reservations.SelectedCurrency!);
                    if (Request.Form[$"stamp-{Reservations.SelectedCurrency}-{rooms[0].Id}"].ToString() != PlanQuote.Stamp(quote))
                    {
                        ModelState.AddModelError("", "Plan quote changed. Check availability and confirm again.");
                        return Page();
                    }
                }
                else if (Request.Form.Keys.Any(k => k.StartsWith("stamp-")))
                {
                    ModelState.AddModelError("", "Select a plan and check availability again.");
                    return Page();
                }
                int[]? counts=null;
                if (_context.RequiresPropertyScope && product==null && roomIds.Count>1)
                {
                    if (!string.IsNullOrWhiteSpace(Request.Form["ages"]))
                        throw new PricingUnavailable("Use Multi Booking to assign children to individual rooms.");
                    counts=roomIds.Select(id=>int.TryParse(Request.Form[$"roomGuests-{id}"].ToString(),out var n)?n:0).ToArray();
                }
                allocations=await new DeskPolicy(_context).Quick(roomIds.ToList(),Reservations.GuestCount,quote.First().Plan,product,counts);
                if(allocations!=null)
                    quote=quote.Select(n=>n with {Allocation=allocations[n.RoomId]}).ToList();
                var versionsMatch = product == null
                    ? quote.GroupBy(n => n.RoomId).All(group => Request.Form[$"version-{group.Key}"].ToString() == TypePricing.VersionStamp(group))
                    : Request.Form[$"version-{product.Id}"].ToString() == TypePricing.VersionStamp(quote);
                if (!versionsMatch)
                {
                    ModelState.AddModelError("", "Type pricing changed. Refresh availability and review the nightly rates.");
                    return Page();
                }
                if (product == null ? !StayPricing.Matches(Request.Form, Reservations.SelectedCurrency, StayBook.Totals(quote))
                    : !decimal.TryParse(Request.Form[$"offer-{Reservations.SelectedCurrency}-{product.Id}"].ToString(),
                        System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture,
                        out var shown) || shown != quote.Sum(n => n.Gross))
                {
                    ModelState.AddModelError(string.Empty, "Rates changed. Check availability again and review the updated quote.");
                    return Page();
                }


                }
                SaleReview? sale=null;
                var pricing=new SourcePricing(_context);
                if(_context.RequiresPropertyScope)
                {
                    var f=Request.Form;
                    if(Reservations.IsThirdPartyBooking!=Reservations.ThirdPartyHandlerId.HasValue)
                        throw new PricingUnavailable("Choose a partner or clear third-party booking.");
                    Agreement? agreement=null;
                    if(!string.IsNullOrEmpty(f["contractId"]))
                    {
                        if(!Guid.TryParse(f["contractId"],out var key) || _context.Rights?.Has("price.contract")==false ||
                           string.IsNullOrWhiteSpace(Reservations.BookingReference) || product!=null || planId.Length!=0 || rooms.Count!=1)
                            throw new PricingUnavailable("Choose standard availability for one room, a partner and a reference before applying an agreement.");
                        agreement=await new TradeTerms(_context).Current().SingleOrDefaultAsync(a=>a.Id==key);
                        if(agreement==null || agreement.HandlerId!=Reservations.ThirdPartyHandlerId || agreement.Starts>checkIn || agreement.Ends<checkOut)
                            throw new PricingUnavailable("Check agreement dates and partner.");
                        var contract=await _reservationService.Plans.Resolve(agreement.PlanId.ToString(),Reservations.GuestCount,
                            f["ages"],checkIn,checkOut,explain:true,agreement:agreement);
                        if(contract==null || !contract.Eligible.Contains(rooms[0].Id))throw new PricingUnavailable("Room is outside this agreement.");
                        quote=contract.Apply(quote,Reservations.SelectedCurrency!);
                        await new DeskPolicy(_context).Quick(roomIds.ToList(),Reservations.GuestCount,quote.First().Plan,product);
                    }
                    var input=new SaleInput(f["channel"].FirstOrDefault()??"DIRECT",f["priceMethod"].FirstOrDefault()??"Standard",
                        f["priceMode"].FirstOrDefault()??"Total",f["priceValues"].ToString(),f["priceReason"].ToString(),
                        f["external"].ToString(),f["verified"]=="true",f["guestPays"]=="true");
                    if(!isSplit) quote=quote.OrderBy(n=>n.RoomId).ThenBy(n=>n.Date).ToList();
                    sale=await pricing.Review(input,Reservations.ThirdPartyHandlerId,Reservations.BookingReference,agreement,
                        Reservations.SelectedCurrency!,quote.GroupBy(n=>n.RoomId).Select(x=>x.ToArray()).ToArray());
                    quote=quote.Select((n,i)=>SourcePricing.Reprice(n,sale.Final[i])).ToList();
                    var stamp=StaffStore.Digest(System.Text.Json.JsonSerializer.Serialize(new {sale,price=PlanQuote.Stamp(quote),allocation=allocations?.OrderBy(x=>x.Key).Select(x=>new {x.Key,x.Value.Guests,x.Value.PolicyVersion})}));
                    if(isSplit) stamp=StaffStore.Digest($"{stamp}|{Split!.Description}|{Reservations.GuestCount}|{_context.ActiveHotelId}");
                    if(preview)return new JsonResult(new {stamp,original=sale.Original.Sum(),basis=sale.Basis.Sum(),total=sale.Final.Sum(),
                        lines=quote.Select(n=>new {room=rooms.First(r=>r.Id==n.RoomId).RoomNo,date=n.Date.ToString("yyyy-MM-dd"),n.Gross})});
                    if((isSplit || agreement!=null || input.Method!="Standard" || sale.Adjustment!=0 || input.Channel!="DIRECT") && f["saleStamp"]!=stamp)
                        throw new PricingUnavailable("Preview the current accommodation price before confirming.");
                    if(!await pricing.Permit(sale,new {stamp,Reservations.NIN}))
                    {
                        await transaction.CommitAsync();
                        throw new PricingUnavailable("Discount sent for independent approval. Submit the same selection again after approval.");
                    }
                }
                if(preview)return BadRequest();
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
                    IsThirdPartyBooking = Reservations.IsThirdPartyBooking && sale?.Input.GuestPays!=true,
                    ThirdPartyHandlerId = Reservations.ThirdPartyHandlerId,
                    BookingReference = Reservations.IsThirdPartyBooking?Reservations.BookingReference:sale?.Reference,
                    SelectedCurrency = Reservations.SelectedCurrency,
                    SelectedRooms = string.Join(",", roomIds),
                    SelectedRoomsNos = Split!=null ? string.Join(" → ",roomIds.Select(id=>rooms.Single(r=>r.Id==id).RoomNo)) : (product == null ? "" : product.Name + " · ") + string.Join(",", rooms.Select(r => r.RoomNo)),
                    MasterbillId = 0,
                    status = 0,
                    UserId = user.SecondaryUserId.ToString()
                };
                await SaleWriter.Save(_context,reservation,roomIds.ToList(),holds.ToList(),product,quote);
                if(sale!=null)await pricing.Record(reservation.Id,"Quick",sale,quote);
                if (Received > 0)
                {
                    if(Received>quote.Sum(n=>n.Gross) || PaymentReference?.Length>120)
                        throw new FinanceError("Check the advance against the booking total and shorten the reference to 120 characters.");
                    await new FinancialDesk(_context).BookingAdvance(reservation, new MoneyRequest {
                        Kind="Deposit", Currency=reservation.SelectedCurrency!, Amount=Received.Value,
                        Tender=Method??"", RequestId=ReceiptId, HotelId=ReceiptHotel, TenantId=ReceiptTenant,
                        ExpectedDay=PaymentDay, StartShift=StartShift, Rate=PaymentRate,
                        Memo=$"Quick booking · reservation #{reservation.Id} · {PaymentReference?.Trim()}".TrimEnd(' ','·')
                    });
                }
                await transaction.CommitAsync();
                return RedirectToPage("./Index");
            }
            catch (Exception error) when (error is PricingUnavailable or FinanceError)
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

        public async Task<IActionResult> OnGetAvailableRoomsAsync(string checkInDate, string checkOutDate, string? planId = null, int party = 1, string? ages = null,bool manual=false)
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
                    (availableRooms, offers) = await _reservationService.Preview(parsedCheckInDate, parsedCheckOutDate, plan, stamps,manual);
                }
                catch (PricingUnavailable error) { return Content(error.Message, "text/plain"); }
                var result = Partial("_AvailableRoomsPartial", availableRooms);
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


        public Task<List<Room>> GetAvailableRooms(DateTime checkInDate, DateTime checkOutDate)
        {
            return _reservationService.GetAvailableRooms(checkInDate, checkOutDate);
        }
    }
}

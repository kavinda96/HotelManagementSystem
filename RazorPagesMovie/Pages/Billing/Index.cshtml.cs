using RazorPagesMovie.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using System.Collections.Generic;
using System.Linq;

namespace RazorPagesMovie.Pages.Billing
{
    [Authorize]
    public partial class IndexModel : PageModel
    {
        private readonly ReservationService _reservationService;
        private readonly BillingTransactionService _billingTransactionService;
        private readonly RazorPagesMovie.Data.RazorPagesMovieContext _context;
        private readonly ILogger<IndexModel> _logger;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly EmailService _emailService;
        private readonly IHotelInfoService _hotelInfoService;




        public IndexModel(RazorPagesMovie.Data.RazorPagesMovieContext context, ReservationService reservationService, BillingTransactionService billingTransactionService, ILogger<IndexModel> logger, UserManager<ApplicationUser> userManager, EmailService emailService, IHotelInfoService hotelInfoService)
        {
            _context = context;
            _reservationService = reservationService;
            _billingTransactionService = billingTransactionService;
            _logger = logger;
            _userManager = userManager;
            _emailService = emailService;
            _hotelInfoService = hotelInfoService;
        }


        [BindProperty]
        public Reservations Reservation { get; set; } = null!;
        public List<Bill> BillingTransactions { get; set; } = [];

        public IList<Food> FoodItems { get; set; } = new List<Food>();

        //public List<Bill> BillingTransactions { get; set; }

        [BindProperty]
        public Bill NewTransaction { get; set; } = null!;

        public decimal? TotalAmount { get; set; }
        public string? SelectedBillingCategory { get; set; }




        public record HistoryRow(StayRevision Entry, StaySnapshot Stay);
        public List<HistoryRow> HistoryRows { get; } = [];
        public Dictionary<int,string?> LegacyNumbers { get; private set; } = new();

        public string RoomNumber(StaySnapshot stay, int roomId)
        {
            var number = (stay.RoomNumbers ?? LegacyNumbers).GetValueOrDefault(roomId);
            return string.IsNullOrWhiteSpace(number) ? "Unavailable" : number;
        }

        public List<StayRevision> History { get; set; } = [];
        public DateTime HotelTime { get; private set; }
        public int ExtraNights { get; private set; }
        public decimal ExtraRoomCharge { get; private set; }
        public bool CanViewGuestProfiles { get; private set; }
        public List<GuestDirectory.RegisteredGuest> RegisteredGuests { get; private set; } = [];
        public PaymentStatement? Payments {get;private set;}
        public decimal? BookingValue { get; private set; }
        public decimal? GuestEstimate => DepartureTerms.GuestEstimate(HistoryRows.FirstOrDefault()?.Stay,
            Reservation.IsThirdPartyBooking ? null : BookingValue);
        public List<Bill> PostedLines { get; private set; } = [];
        public decimal PostedTotal => PostedLines.Sum(t => t.ItemPrice * t.ItemQty) ?? 0m;
        public decimal FolioTotal => Reservation.status == ReservationLifecycle.Finalized
            ? Reservation.TotalFinalAmount : PostedTotal;

        public bool Manager => _context.CanManageProperty;

        public List<FinancialDesk.Balance>? Balances {get;private set;}
        public int? NextBalance {get;private set;}
        public StayReceipt? SingleReceipt {get;private set;}
        public string? ReceiptNumber {get;private set;}

        public bool VoidsDraftCharge { get; private set; }
        public string? VoidReview { get; private set; }

        public async Task<IActionResult> OnPostVoidTestAsync(int id, string? review, string? reason, string? confirmation, bool acknowledged)
        {
            if (!TestStayVoid.Owner(_context)) return Forbid();
            if (!await TestStayVoid.Apply(_context, id, review, reason, confirmation, acknowledged))
                TempData["VoidError"] = true;
            return RedirectToPage("./Index", new { id });
        }

        public async Task<IActionResult> OnGetAsync(int? id, bool balances=false, int before=int.MaxValue, string? payment=null,string? document=null)
        {
            if(balances)
            {
                var desk=new FinancialDesk(_context);
                if(!desk.CanTakePayments() || !StaffPolicy.Billing(_context.Access,"OnGetAsync")) return Forbid();
                Balances=await desk.Outstanding(before);
                NextBalance=desk.NextBalance;
                return Page();
            }
            if (_context.RequiresPropertyScope && !id.HasValue)
                return NotFound();

            if (id.HasValue)
            {
                // Retrieve the reservation
                var reservation = _reservationService.GetReservationById(id.Value);

                if (reservation == null)
                {
                    _logger.LogError($"Reservation with ID {id} not found.");
                    return NotFound($"Reservation with ID {id} not found.");
                }

                Reservation = reservation;
                if (Reservation.validity == TestStayVoid.Voided &&
                    (!TestStayVoid.Owner(_context) || document != null)) return NotFound();

                History = await _context.Revisions.AsNoTracking().Where(r => r.ReservationId == id)
                    .OrderByDescending(r => r.Id).ToListAsync();
                foreach (var entry in History)
                    HistoryRows.Add(new(entry, System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(entry.Snapshot)!));
                var oldRooms = HistoryRows.Where(x => x.Stay.RoomNumbers == null)
                    .SelectMany(x => x.Stay.Nights).Select(n => n.RoomId).Distinct().ToArray();
                if (oldRooms.Length > 0)
                    LegacyNumbers = await _context.Room.AsNoTracking().Where(r => oldRooms.Contains(r.Id))
                        .ToDictionaryAsync(r => r.Id, r => (string?)r.RoomNo);
                HotelTime = ReservationBookingGuard.HotelLocalTime(DateTime.UtcNow, _context.HotelTimeZoneId);
                if (Manager && Reservation.status == ReservationLifecycle.Booked && Reservation.validity == 1)
                {
                    var today = HotelTime.Date;
                    ExtraNights = (Reservation.CheckInDate.Date - today).Days;
                    if (ExtraNights > 0 && (Reservation.ExpectedCheckOutDate.Date - today).Days <= 366)
                    {
                        var rates = await _context.RoomReservationcs.Where(r => r.ResevationId == id && r.Status == 1)
                            .ToListAsync();
                        try
                        {
                            if (!await new PlanPricing(_context).Locked(Reservation.Id) && rates.Count > 0 && rates.All(rate => rate.roomPrice > 0))
                            ExtraRoomCharge = (await new StayBook(_context).ForStay(Reservation, rates,
                                today, Reservation.CheckInDate.Date)).Sum(n => n.Gross);
                        }
                        catch (PricingUnavailable error) { ModelState.AddModelError("", error.Message); }
                    }
                }

                var directory = new GuestDirectory(_context);
                CanViewGuestProfiles = _context.RequiresPropertyScope &&
                    RazorPagesMovie.Data.StaffPolicy.Allows(_context.Access, "/Reserve/Guests") &&
                    await directory.SupportsRegistration();
                if (CanViewGuestProfiles)
                    RegisteredGuests = await directory.ForReservation(Reservation.Id);

                var row = new ReservationViewModel
                {
                    Id = Reservation.Id, CheckInDate = Reservation.CheckInDate,
                    ExpectedCheckOutDate = Reservation.ExpectedCheckOutDate,
                    SelectedCurrency = Reservation.SelectedCurrency, SelectedRooms = Reservation.SelectedRooms
                };
                if (History.Count > 0)
                    BookingValue = ReservationAmounts.Accepted(row, History[0].Snapshot);
                else
                {
                    var saved = await _context.RoomReservationcs.AsNoTracking()
                        .Where(r => r.ResevationId == row.Id && r.Status == 1).ToArrayAsync();
                    BookingValue = ReservationAmounts.Legacy(row, saved);
                }
                var invoice_no = Reservation.Id;

                // Retrieve billing transactions for the reservation
                BillingTransactions = _billingTransactionService.GetBillingTransactionsByReservationId(invoice_no);
                PostedLines = BillingTransactions.Where(t => t.tranStatus == 1)
                    .OrderBy(t => t.createdDate).ThenBy(t => t.Id).ToList();
                if (_context.RequiresPropertyScope && StaffPolicy.Billing(_context.Access,"OnGetAsync"))
                {
                    var desk=new FinancialDesk(_context);
                    await desk.LoadPayments(Reservation.Id);
                    Payments=new PaymentStatement(desk, Reservation, FolioTotal);
                    if (TestStayVoid.Owner(_context) && TestStayVoid.CanRemove(Reservation))
                    {
                        VoidsDraftCharge = TestStayVoid.Charge(Reservation, BillingTransactions, desk) != null;
                        VoidReview = await TestStayVoid.Review(_context, Reservation, BillingTransactions, desk);
                    }
                }
                if(document!=null){
                    if(!CanDocument || payment!=null || Payments==null)return StatusCode(403);
                    Document=await Compose(document,Reservation,Payments);
                    if(Document==null)return NotFound();
                    return Page();
                }
                if(payment!=null)
                {
                    if(Payments==null) return NotFound();
                    SingleReceipt=Payments.Lines.Where(x=>x.Number==payment && x.Row.Tender is "Cash" or "Card" or "Bank")
                        .Select(x=>x.Row).SingleOrDefault();
                    if(SingleReceipt==null) return NotFound();
                    ReceiptNumber=payment;
                    return Page();
                }
                NewTransaction = new Bill { Id = id.Value };

                // Retrieve the ThirdPartyHandler name using the ThirdPartyHandlerId from the reservation
                var handler = _context.ThirdPartyHandlers
                    .FirstOrDefault(h => h.Id == Reservation.ThirdPartyHandlerId);

                if (handler != null)
                {
                    ViewData["ThirdPartyHandlerName"] = handler.CompanyName;  // Passing the handler name to the view
                }
                else
                {
                    ViewData["ThirdPartyHandlerName"] = "No Handler Assigned"; // In case the handler is not found
                }

                // Get the current user synchronously
                var currentUser = await _userManager.GetUserAsync(User); // Synchronously wait for the task to complete
                var secondaryUserId = currentUser?.SecondaryUserId;

                ViewData["SecondaryUserId"] = secondaryUserId;
                ViewData["resId"] = invoice_no;

                ViewData["resStatus"] = Reservation.status;


            }

            // Retrieve available food items
            FoodItems = _context.Food.Where(f => f.IsAvailable == 1).ToList();

            return Page();
        }


        [BindProperty] public ItemCollection Collection {get;set;}=new();
        public sealed class ItemCollection
        {
            public string? Method {get;set;}
            public Guid Token {get;set;}
            public Guid? Tenant {get;set;}
            public Guid? Hotel {get;set;}
            public long Version {get;set;}
            public string Currency {get;set;}="";
            public decimal Expected {get;set;}
            public DateTime? Day {get;set;}
            public bool StartShift {get;set;}
            public decimal Rate {get;set;}
        }

        private async Task<string?> SaveItem(Reservations stay,Bill line,bool existing=false)
        {
            if(!existing) _context.BillingTransactions.Add(line);
            if(string.IsNullOrEmpty(Collection.Method))
                return existing ? "Choose a payment method." : null;
            if(ModelState.Any(x=>x.Key.StartsWith("Collection.",StringComparison.OrdinalIgnoreCase) && x.Value?.Errors.Count>0))
                return "Check the payment details.";
            if(!existing) await _context.SaveChangesAsync();
            await new FinancialDesk(_context).CollectItem(stay,line,new MoneyRequest {
                TenantId=Collection.Tenant,HotelId=Collection.Hotel,RequestId=Collection.Token,
                Version=Collection.Version,Currency=Collection.Currency,Tender=Collection.Method,
                Amount=Collection.Expected,ExpectedDay=Collection.Day,Rate=Collection.Rate,StartShift=Collection.StartShift
            });
            return null;
        }

        public async Task<IActionResult> OnPostAsync(int foodId, int beverageId,int? collectLine=null)
        {
            var id = Reservation?.Id ?? 0;
            var error = await UpdateBillAsync(id, async reservation =>
            {
                if(collectLine.HasValue)
                {
                    var line=await _context.BillingTransactions.SingleOrDefaultAsync(x=>x.Id==collectLine && x.InvoiceNo==id);
                    return line==null ? "Charge unavailable." : await SaveItem(reservation,line,true);
                }
                var category = NewTransaction?.Category;
                if (category is not ("1" or "2") || NewTransaction?.ItemQty is not (>= 1 and <= 1000) ||
                    NewTransaction.Description?.Length > 1000)
                    return "Select a menu item and a valid quantity.";

                var type = category == "1" ? 1 : 2;
                var itemId = type == 1 ? foodId : beverageId;
                var item = await _context.Food.SingleOrDefaultAsync(food =>
                    food.Id == itemId && food.FoodType == type && food.IsAvailable == 1);
                if (item == null)
                    return "Select an available menu item from the search results.";

                return await SaveItem(reservation,new Bill
                {
                    InvoiceNo = id, Category = category, BillingItem = item.FoodName,
                    ItemPrice = reservation.SelectedCurrency == "USD" ? item.PriceUSD : item.Price,
                    ItemQty = NewTransaction.ItemQty, Description = NewTransaction.Description
                });
            });
            return BackToBill(id, error);
        }

        public async Task<IActionResult> OnPostAddAdditionalChargesAsync(string invoiceNo, string category,
            string item, decimal amount, int qty, string description)
        {
            if (!int.TryParse(invoiceNo, out var id) || category is not ("3" or "4" or "5") ||
                string.IsNullOrWhiteSpace(item) || item.Length > 200 || description?.Length > 1000 ||
                amount < 0 || amount > 100000000 || qty is < 1 or > 1000)
                return new JsonResult(new { success = false, error = "Enter a valid item, price and quantity." });

            var error = await UpdateBillAsync(id, reservation =>
            {
                return SaveItem(reservation,new Bill
                {
                    InvoiceNo = id, Category = category, BillingItem = item.Trim(),
                    ItemPrice = amount, ItemQty = qty, Description = description
                });

            });
            return new JsonResult(new { success = error == null, error });
        }

        public async Task<IActionResult> OnPostDeletedddAsync(int id)
        {
            var invoice = await _context.BillingTransactions.Where(bill => bill.Id == id)
                .Select(bill => bill.InvoiceNo).SingleOrDefaultAsync();
            if (invoice is not (> 0 and <= int.MaxValue))
                return NotFound();

            var reservationId = (int)invoice.Value;
            var error = await UpdateBillAsync(reservationId, async stay =>
            {
                var entry = await _context.BillingTransactions.SingleOrDefaultAsync(row => row.Id == id);
                if (entry == null || entry.InvoiceNo != reservationId || entry.tranStatus != 1 ||
                    (entry.Category == "3" && string.IsNullOrEmpty(entry.BillingItem)))
                    return "This transaction cannot be voided.";
                if(_context.RequiresPropertyScope)
                {
                    var desk=new FinancialDesk(_context);
                    await desk.LoadPayments(stay.Id);
                    if(new PaymentStatement(desk,stay,0m).ItemPaid(id)!=0)
                        return "Refund this item before removing the charge.";
                }
                if(_context.Staff is { } store && !await store.Permit("void",0,"",
                    $"Void charge #{id} · stay #{reservationId}",new {id,reservationId,entry.ItemQty,entry.ItemPrice}))
                    return "Review required";
                entry.tranStatus = 2;
                return null;
            });
            return BackToBill(reservationId, error);
        }

        public async Task<IActionResult> OnPostCheckOutAsync(int sid)
        {
            var error=await new ReservationLifecycle(_context).ApplyAsync(sid, ReservationAction.CheckOut);
            if(error!=null) return BackToBill(sid,error);
            return RedirectToPage("./Index", null, new { id=sid }, "invoice");
        }

        public async Task<IActionResult> OnPostSplitTransferAsync(int sid,long revision) =>
            BackToBill(sid,await SplitStay.Transfer(_context,sid,revision));

        public async Task<IActionResult> OnPostCheckInAsync(int sid) =>
            BackToBill(sid, await new ReservationLifecycle(_context).ApplyAsync(sid, ReservationAction.CheckIn));

        public async Task<IActionResult> OnPostEarlyCheckInAsync(int sid, int nights, decimal extra)
        {
            if (!Manager) return Forbid();
            return BackToBill(sid, await new ReservationLifecycle(_context)
                .ApplyAsync(sid, ReservationAction.EarlyCheckIn, nights, extra));
        }

        private IActionResult BackToBill(int id, string? error)
        {
            if (error != null)
                TempData["ReservationError"] = error;
            return RedirectToPage("./Index", new { id });
        }

        private async Task<string?> UpdateBillAsync(int id, Func<Reservations, Task<string?>> update)
        {
            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var reservation = await _context.Reservations.SingleOrDefaultAsync(row => row.Id == id);
                if (reservation == null || !ReservationLifecycle.CanChangeBill(reservation))
                    return "This reservation no longer allows billing changes.";
                var error = await update(reservation);
                if(error=="Review required")
                {
                    await transaction.CommitAsync();
                    return "Pending independent approval. Repeat the void after approval within 30 minutes.";
                }
                if (error != null)
                    return error;
                if (_context.Entry(reservation).Property(r => r.DiscountRate).OriginalValue != reservation.DiscountRate)
                {
                    if(_context.Staff is { } staff && !await staff.Permit("discount",reservation.DiscountRate,"%",
                        $"Stay #{id} · discount {reservation.DiscountRate}%",new { id,reservation.status,reservation.ExpectedCheckOutDate,
                        prior=_context.Entry(reservation).Property(r=>r.DiscountRate).OriginalValue }))
                    {
                        await transaction.CommitAsync();
                        _context.Entry(reservation).State=EntityState.Detached;
                        return "Pending independent approval. Repeat the discount after approval within 30 minutes.";
                    }
                    await new StayBook(_context).RecordCurrent(reservation, "Discount");
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return null;
            }
            catch (FinanceError ex) { return ex.Message; }
            catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex))
            {
                return "Another request changed the bill. Refresh and try again.";
            }
        }

        public async Task<IActionResult> OnPostEditCheckoutDateAsync(int sid)
        {
            if (!DateTime.TryParseExact(Request.Form["Reservation.ExpectedCheckOutDate"], "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None,
                out var checkout))
                return BackToBill(sid, "Select a valid checkout date.");

            return BackToBill(sid, await new ReservationLifecycle(_context).ChangeCheckoutAsync(sid, checkout));
        }

        public async Task<IActionResult> OnPostDiscountAsync(int sid)
        {
            var error = await UpdateBillAsync(sid, reservation =>
            {
                if (!ReservationLifecycle.CanChangeStay(reservation) || Reservation?.DiscountRate is not (>= 0 and <= 100) ||
                    (ModelState.TryGetValue("Reservation.DiscountRate", out var state) && state.Errors.Count > 0))
                    return Task.FromResult<string?>("Enter a discount between 0 and 100 before checkout.");
                reservation.DiscountRate = Reservation.DiscountRate;
                return Task.FromResult<string?>(null);
            });
            return BackToBill(sid, error);
        }

        public async Task<JsonResult> OnGetFoodItems(string term, string currency)
        {
            try
            {
                var isNumeric = int.TryParse(term, out int foodCode);

                // Fetch the food items based on term and currency
                var foodItems = await _context.Food
                    .Where(f => isNumeric
                        ? f.FoodCode == foodCode && f.IsAvailable == 1 && f.FoodType == 1
                        : f.FoodName != null && f.FoodName.Contains(term) && f.IsAvailable == 1 && f.FoodType == 1)
                    .Select(f => new
                    {
                        id = f.Id,
                        foodName = f.FoodName,
                        price = currency == "USD" ? f.PriceUSD : f.Price,  // Choose PriceUSD if currency is USD
                        foodCode = f.FoodCode
                    })
                    .ToListAsync();

                return new JsonResult(foodItems);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Menu search failed.");
                return new JsonResult(new { success = false, message = "Could not load menu items." });
            }
        }



        public async Task<JsonResult> OnGetBeverageItems(string term, string currency)
        {
            try
            {
                var isNumeric = int.TryParse(term, out int beveragecode);

                // Fetch the beverage items based on term and currency
                var beverageItems = await _context.Food
                    .Where(f => (isNumeric
                        ? f.FoodCode == beveragecode && f.IsAvailable == 1 && f.FoodType == 2
                        : f.FoodName != null && f.FoodName.Contains(term) && f.IsAvailable == 1 && f.FoodType == 2))
                   .Select(f => new
                   {
                       id = f.Id,
                       beverageName = f.FoodName,
                       price = currency == "USD" ? f.PriceUSD : f.Price,  // Choose PriceUSD if currency is USD
                       beverageCode = f.FoodCode
                   })
                   .ToListAsync();

                return new JsonResult(beverageItems);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Beverage search failed.");
                return new JsonResult(new { success = false, message = "Could not load menu items." });
            }
        }



        public async Task<IActionResult> OnPostBillFinalizedAsync(int ReservationId)
        {
            var error = await new ReservationLifecycle(_context).ApplyAsync(ReservationId, ReservationAction.Finalize);
            return new JsonResult(new { success = error == null, message = error ?? "Bill finalized." });
        }

        public async Task<IActionResult> OnPostSendEmailWithPDF(IFormFile pdf, int reservationId)
        {
            if (_context.RequiresPropertyScope)
                return StatusCode(StatusCodes.Status403Forbidden);

            try
            {
                // Retrieve reservation data
                var reservationToUpdate = await _context.Reservations.FindAsync(reservationId);
                if (reservationToUpdate == null || reservationToUpdate.validity != 1 ||
                    reservationToUpdate.status != ReservationLifecycle.Finalized)
                {
                    _logger.LogWarning("Reservation not found for ID: {ReservationId}", reservationId);
                    return new JsonResult(new { success = false, message = "Reservation not found." });
                }

                // Validate the PDF file
                if (pdf == null || pdf.Length is <= 0 or > 5_000_000 || pdf.ContentType != "application/pdf")
                {
                    _logger.LogWarning("Invalid or missing PDF file. ContentType: {ContentType}", pdf?.ContentType);
                    return new JsonResult(new { success = false, message = "Invalid PDF file." });
                }

                // Update reservation status and calculate final amount if necessary
               


                // Convert PDF IFormFile to byte array for email attachment
                byte[] pdfBytes;
                using (var memoryStream = new MemoryStream())
                {
                    await pdf.CopyToAsync(memoryStream);
                    pdfBytes = memoryStream.ToArray();
                }


                DateTime currentDateTime = ReservationBookingGuard.HotelLocalTime(DateTime.UtcNow, _context.HotelTimeZoneId);

                // Format the date-time as yyyymmddhhmm
                string formattedDateTime = currentDateTime.ToString("yyyyMMddHHmm");

                string subject = $"Your Bill has been Finalized : {formattedDateTime} - {reservationId}";



                // Define the email body content
                var toEmail = reservationToUpdate.Email;
                var hotelName = await _hotelInfoService.GetHotelNameAsync();
                var hotelContact = await _hotelInfoService.GetHotelContactAsync();
                var hotelAddress1 = await _hotelInfoService.GetHotelAddressline1Async();
                var hotelAddress2 = await _hotelInfoService.GetHotelAddressline2Async();
                var hotelEmail = await _hotelInfoService.GetHotelEmailAsync();
                var customerName = reservationToUpdate.CustomerName;
                var totalAmount = reservationToUpdate.TotalFinalAmount.ToString("N2");
                var currency = reservationToUpdate.SelectedCurrency;

                if (string.IsNullOrWhiteSpace(toEmail) || string.IsNullOrWhiteSpace(currency))
                    return new JsonResult(new { success = false, message = "Check the guest email and invoice currency." });
                var bodyEmail = GetBillFinalizationEmailBody(hotelName, hotelAddress1, hotelAddress2, hotelContact, hotelEmail, customerName, reservationId, currency, totalAmount);

                // Send email with the PDF attached
                try
                {
                    string attachmentFileName = $"invoice_{reservationId}.pdf";

                    // var toEmail = reservationToUpdate.Email;
                    await _emailService.SendEmailWithAttachmentAsync(
                        toEmail,
                        subject,
                        bodyEmail,
                        pdfBytes,
                       attachmentFileName
                    );

                    return new JsonResult(new { success = true, message = "Email sent successfully." });
                }
                catch (Exception)
                {
                    _logger.LogWarning("Error sending invoice email for reservation {ReservationId}.", reservationId);
                    return new JsonResult(new { success = false, message = "Error sending email." });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error handling the request.");
                return new JsonResult(new { success = false, message = "Server error." });
            }
        }





  private string GetBillFinalizationEmailBody(
    string hotelName,
    string hotelAddress1,
    string hotelAddress2,
    string hotelContact,
    string hotelEmail,
    string customerName,
    int reservationId,
    string currency,
    string totalAmount)
        {
            return $@"
<!DOCTYPE html>
<html lang='en'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <title>Bill Finalization</title>
    <style>
        body {{
            font-family: Arial, sans-serif;
            color: #333;
            background-color: #f7f7f7;
            padding: 20px;
        }}
        .container {{
            max-width: 600px;
            margin: 0 auto;
            background-color: #ffffff;
            border-radius: 8px;
            overflow: hidden;
            box-shadow: 0 0 10px rgba(0, 0, 0, 0.1);
        }}
        .header {{
            background-color: #004080;
            color: #ffffff;
            padding: 20px;
            text-align: center;
        }}
        .header h1 {{
            margin: 0;
            font-size: 24px;
        }}
        .content {{
            padding: 20px;
        }}
        .content h2 {{
            font-size: 20px;
            color: #004080;
        }}
        .content p {{
            line-height: 1.6;
            font-size: 16px;
        }}
        .footer {{
            background-color: #f1f1f1;
            padding: 10px;
            text-align: center;
            font-size: 12px;
            color: #666;
        }}
        .footer p {{
            margin: 5px 0;
        }}
    </style>
</head>
<body>
    <div class='container'>
        <div class='header'>
            <h1>{hotelName}</h1>
            <p>{hotelAddress1}, {hotelAddress2}</p>
            <p>Contact: {hotelContact} | Email: {hotelEmail}</p>
        </div>
        <div class='content'>
            <h2>Dear {customerName},</h2>
            <p>We are pleased to inform you that your bill for reservation #{reservationId} has been finalized.</p>
            <p><strong>Total Amount Due: {currency} {totalAmount:N2}</strong></p>
            <p>Thank you for choosing {hotelName}. We hope you had a pleasant stay and look forward to welcoming you back in the future.</p>
            <p>Should you have any questions, please do not hesitate to reach out to us.</p>
            <br>
            <p>Best Regards,</p>
            <p>The {hotelName} Team</p>
        </div>
        <div class='footer'>
            <p>&copy; {ReservationBookingGuard.HotelLocalTime(DateTime.UtcNow, _context.HotelTimeZoneId).Year} {hotelName}. All rights reserved.</p>
            <p>{hotelAddress1}, {hotelAddress2}</p>
        </div>
    </div>
</body>
</html>";
        }





        public async Task<IActionResult> OnPostAddNoteAsync(string Description, int ReservationId)
        {
          
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();
            if (string.IsNullOrWhiteSpace(Description) || Description.Length > 2000 ||
                !await _context.Reservations.AnyAsync(reservation => reservation.Id == ReservationId && reservation.validity == 1))
                return new JsonResult(new { success = false, message = "Enter a valid reservation note." });

            var note = new ReservationNotes
            {
                ReservationId = ReservationId,
                Description = Description,
                AddedUserId = user.SecondaryUserId,
                CreatedDate = DateTime.UtcNow
            };

            _context.ReservationNotes.Add(note);
            await _context.SaveChangesAsync();

            return new JsonResult(new { success = true });
        }

        


        public async Task<IActionResult> OnGetNotesAsync(int reservationId)
        {
            if (_context.RequiresPropertyScope && !await _context.Reservations.AnyAsync(row => row.Id == reservationId))
                return NotFound();

            try
            {
                var notes = await _context.ReservationNotes
                    .Where(n => n.ReservationId == reservationId)
                    .OrderByDescending(n => n.Id)
                    .ToListAsync();

             //   _logger.LogInformation($"*********************Found {notes.Count} notes for Reservation ID: {reservationId}");

                if (notes == null || !notes.Any())
                {
                   // _logger.LogWarning($"No notes found for Reservation ID: {reservationId}");
                    return Partial("_NotesListPartial", new List<RazorPagesMovie.Models.ReservationNotes>());
                }

                // Return the notes as a partial view
                return Partial("_NotesListPartial", notes);
            }
            catch (Exception ex)
            {
               _logger.LogWarning("Notes lookup failed ({Type}).", ex.GetType().Name);
                return Partial("_Error"); // Create a partial view for error handling
            }
        }


    }
}

public class UpdateCheckoutDateRequest
{
    public int reservationId { get; set; }
    public DateTime newCheckoutDate { get; set; }
}
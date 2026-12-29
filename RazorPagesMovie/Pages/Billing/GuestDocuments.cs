using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Billing;

public partial class IndexModel
{
    public sealed record Letter(string Kind,string Title,string Hotel,string Body,string Address)
    {
        public GuestPaper? Paper {get;init;}
        public string? Guest {get;init;}
        public DateTime Arrival {get;init;}
        public DateTime Departure {get;init;}
        public string[] Content {get;init;}=[];
        public string Stamp=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Kind+"|"+Address+"|"+Title+"|"+Body+Paper?.Html())));
    }
    public Letter? Document {get;private set;}
    public bool CanDocument=>_context.RequiresPropertyScope && (_context.Rights?.Has("guest.view")??_context.CanManageProperty);
    public bool CanDeliver=>_context.Staff?.State.Mail.Enabled==true && _emailService.GuestDelivery && HttpContext.RequestServices.GetRequiredService<IConfiguration>().GetValue<bool>("EmailSettings:Enabled")
        && System.Net.Mail.MailAddress.TryCreate(Document?.Address,out var address) && address.Address==Document!.Address;
    public bool MayTransfer=>_context.RequiresPropertyScope && (_context.Rights is {} r
        ? r.Has("approve") && r.Money("MoveDeposit") : _context.CanManageProperty);

    internal async Task<Letter?> Compose(string kind,Reservations stay,PaymentStatement bill)
    {
        var rules=_context.Staff?.State.Terms??new GuestTerms();
        var release=_context.Staff?.State.ReleaseQuotes.GetValueOrDefault(stay.Id);
        var title=kind switch {
            "invoice" when stay.validity==1 && stay.status==ReservationLifecycle.Finalized=>$"Invoice #{stay.CheckInDate:yyyyMMdd}-{stay.Id}",
            "confirmation" when stay.validity==1 && stay.status==0=>"Booking confirmation",
            "checkin" when stay.validity==1 && stay.status==ReservationLifecycle.CheckedIn=>"Check-in confirmation",
            "arrival" when stay.validity==1 && stay.status==0 && stay.CheckInDate.Date>=ReservationBookingGuard.HotelToday(_context)=>"Arrival reminder",
            "checkout" when stay.validity==1 && stay.status is 2 or 3=>"Checkout confirmation",
            "refund" when bill.Lines.Any(x=>x.Row.IsRefund)=>"Refund receipt",
            "receipt" when bill.Lines.Count>0=>"Payment receipt",
            "cancel" when stay.validity==2=>release?.Missed==true?"No-show statement":"Cancellation confirmation",
            _=>null
        };
        if(title==null)return null;
        var hotel=await _hotelInfoService.GetHotelNameAsync();
        var message=kind switch {
            "invoice"=>"Thank you for staying with us. Here is your finalized invoice.",
            "confirmation"=>rules.Welcome??"We’ve reserved your stay. Keep your reservation number handy for check-in. If your plans change, contact reception so we can help.",
            "checkin"=>"Your check-in is complete. Your planned departure is {departure}. If you need anything during your stay, please contact reception.",
            "arrival"=>rules.Reminder??"We look forward to welcoming you on {arrival}. Please bring a photo ID and let reception know if you expect to arrive late.",
            "checkout"=>rules.Departure??"Thank you for staying with us. We hope you enjoyed your visit and wish you a safe journey home.",
            "refund"=>"We’ve recorded your refund. Check the amount and payment method below. Your bank may take additional time to show the credit.",
            "receipt"=>"Thank you for your payment. Keep this receipt with your booking confirmation. Your payment history is shown below.",
            _=>release?.Missed==true?"We marked this reservation as a missed arrival. If this looks incorrect, please contact reception with your booking number.":"Your reservation has been cancelled. Any recorded refunds appear below. Please contact us if you’d like to arrange another stay."
        };
        string Expand(string text)=>text.Replace("{number}",stay.Id.ToString()).Replace("{arrival}",stay.CheckInDate.ToString("dd MMM yyyy"))
            .Replace("{departure}",stay.ExpectedCheckOutDate.ToString("dd MMM yyyy")).Replace("{guest}",stay.CustomerName);
        var lines=new List<string>{hotel,$"{title} · Reservation #{stay.Id}","",stay.CustomerName,
            $"Stay: {stay.CheckInDate:dd MMM yyyy} – {stay.ExpectedCheckOutDate:dd MMM yyyy}","",Expand(message)};
        GuestPaper? paper=null;
        if(kind is "invoice" or "receipt" or "refund" or "checkout"){
            var invoice=kind=="invoice";
            var guest=$"{stay.CustomerName}\n{stay.GuestCount} {(stay.GuestCount==1?"guest":"guests")}";
            if(invoice && stay.IsThirdPartyBooking){
                var partner=await _context.ThirdPartyHandlers.Where(x=>x.Id==stay.ThirdPartyHandlerId).Select(x=>x.CompanyName).FirstOrDefaultAsync();
                guest+=$"\n{partner} · {stay.BookingReference}";
            }
            var contact=$"{await _hotelInfoService.GetHotelAddressline1Async()} {await _hotelInfoService.GetHotelAddressline2Async()}\n{await _hotelInfoService.GetHotelContactAsync()}\n{await _hotelInfoService.GetHotelEmailAsync()}";
            paper=new GuestPaper(hotel,invoice?"Invoice":title,invoice?$"#{stay.CheckInDate:yyyyMMdd}-{stay.Id}":$"Reservation #{stay.Id}",
                contact,guest,$"{stay.CheckInDate:d MMM yyyy} – {stay.ExpectedCheckOutDate:d MMM yyyy}",
                $"Rooms · {stay.SelectedRoomsNos}",Expand(rules.Footer??"")){
                Currency=stay.SelectedCurrency??"",
                Closing=kind=="checkout"?Expand(message):"Thank you for staying with us."
            };
            foreach(var (number,row) in bill.Lines){
                var time=ReservationBookingGuard.HotelLocalTime(DateTime.SpecifyKind(row.RecordedUtc,DateTimeKind.Utc),_context.HotelTimeZoneId);
                var original=row.Original.HasValue && row.Kind is "Refund" or "RefundDeposit" or "Reverse"?$" for {number[0]}{row.Original}":"";
                paper.Payments.Add([time.ToString("dd MMM yyyy HH:mm"),$"{row.Label} · {number}{original}",PaymentStatement.Method(row.Tender),$"{row.Currency} {row.Amount:N2}"]);
            }
            paper.Totals.Add([$"Net paid · {stay.SelectedCurrency}",bill.Received.ToString("N2")]);
            if(bill.OnAccount>0)paper.Totals.Add(["On account",$"{stay.SelectedCurrency} {bill.OnAccount:N2}"]);
            if(stay.validity==1 && stay.status is 0 or 1 && bill.Received>0){
                var booking=new ReservationViewModel {
                    Id=stay.Id, CheckInDate=stay.CheckInDate, ExpectedCheckOutDate=stay.ExpectedCheckOutDate,
                    SelectedCurrency=stay.SelectedCurrency, SelectedRooms=stay.SelectedRooms
                };
                await ReservationAmounts.LoadAsync(_context,[booking]);
                var json=await _context.Revisions.AsNoTracking().Where(x=>x.ReservationId==stay.Id)
                    .OrderByDescending(x=>x.Id).Select(x=>x.Snapshot).FirstOrDefaultAsync();
                var snapshot=json==null?null:System.Text.Json.JsonSerializer.Deserialize<StaySnapshot>(json);
                if(DepartureTerms.GuestEstimate(snapshot,stay.IsThirdPartyBooking?null:booking.BookingValue) is decimal value){
                    var extras=_billingTransactionService.GetBillingTransactionsByReservationId(stay.Id)
                        .Where(x=>x.tranStatus==1).Sum(x=>x.ItemPrice*x.ItemQty)??0m;
                    var remaining=value+extras-bill.Received;
                    paper.Totals.Add(["Booking including posted extras",$"{stay.SelectedCurrency} {value+extras:N2}"]);
                    paper.Totals.Add([remaining<0?"Credit":remaining==0?"Paid in full for current booking":"Estimated remaining",
                        $"{stay.SelectedCurrency} {Math.Abs(remaining):N2}"]);
                }
            }
            if(bill.Final){
                bill=new PaymentStatement(bill.Desk,stay,stay.TotalFinalAmount);
                paper.Totals.Add([$"{(bill.Due<0?"Credit":"Balance due")} · {bill.Status}",$"{stay.SelectedCurrency} {Math.Abs(bill.Due):N2}"]);
            }
        }
        if(kind is "invoice" or "checkout"){
            var items=_billingTransactionService.GetBillingTransactionsByReservationId(stay.Id)
                .Where(x=>x.tranStatus==1 && x.ItemPrice.HasValue && x.ItemQty.HasValue)
                .OrderBy(x=>x.createdDate).ThenBy(x=>x.Id).ToList();
            var posted=items.Sum(x=>x.ItemPrice*x.ItemQty)??0m;
            if(bill.Final && posted!=stay.TotalFinalAmount)return null;
            paper=paper! with { Total=posted.ToString("N2") };
            if(bill.CheckedOut){
                bill=new PaymentStatement(bill.Desk,stay,posted);
                paper.Totals.Add([bill.Due<0?"Credit":"Balance due",$"{stay.SelectedCurrency} {Math.Abs(bill.Due):N2}"]);
            }
            lines.Add($"{await _hotelInfoService.GetHotelAddressline1Async()} {await _hotelInfoService.GetHotelAddressline2Async()}");
            lines.Add($"{await _hotelInfoService.GetHotelContactAsync()} · {await _hotelInfoService.GetHotelEmailAsync()}");
            lines.Add($"\nCharges ({stay.SelectedCurrency})");
            foreach(var item in items){
                var label=$"{item.BillingItem} {item.Description}".Trim();
                if(bill.ItemPaid(item.Id)>0)label+=$" · Item #{item.Id}";
                paper!.Charges.Add([label,$"{item.ItemQty}",$"{item.ItemPrice:N2}",$"{item.ItemPrice*item.ItemQty:N2}"]);
                lines.Add($"{item.BillingItem} {item.Description} · {item.ItemQty} × {item.ItemPrice:N2} = {item.ItemPrice*item.ItemQty:N2}".Trim());
            }
            lines.Add($"Total: {stay.SelectedCurrency} {posted:N2}");
        }
        if(kind is "refund" or "invoice" or "receipt" or "cancel" or "checkout"){
            lines.Add("");
            foreach(var (number,row) in bill.Lines)
                lines.Add($"{number} · {row.Label} · {PaymentStatement.Method(row.Tender)} · {row.Currency} {row.Amount:N2}");
            foreach(var group in bill.Lines.GroupBy(x=>x.Row.Currency))
                lines.Add($"Net paid: {group.Key} {group.Sum(x=>x.Row.Amount):N2}");
            if(kind is "invoice" or "checkout"){
                var balance=bill.Due;
                lines.Add($"{(balance<0?"Credit":"Balance due")}: {stay.SelectedCurrency} {Math.Abs(balance):N2}");
            }
            if(kind=="cancel" && release!=null)
                lines.Add($"Estimated refund remaining: {release.Currency} {release.Refundable(bill.Received):N2} (estimated fee {release.Fee:N2}). Only refunds listed above have been recorded.");
        }
        lines.Add("");
        lines.Add(Expand(rules.Footer??"Please contact reception with any questions."));
        return new(kind,title,hotel,string.Join("\n",lines),stay.Email?.Trim()??""){Paper=paper,Guest=stay.CustomerName,Arrival=stay.CheckInDate,Departure=stay.ExpectedCheckOutDate,Content=lines.Skip(6).ToArray()};
    }

    public async Task<IActionResult> OnPostReassignAsync(int id,int target,Guid property,long version,Guid token,long? source,decimal amount=0)
    {
        if(!MayTransfer || property!=_context.ActiveHotelId || token==Guid.Empty || !ModelState.IsValid || id==target)return StatusCode(403);
        try {
            var desk=new FinancialDesk(_context);
            await desk.LoadPayments(id);
            var stay=await _context.Reservations.AsNoTracking().SingleOrDefaultAsync(s=>s.Id==id && s.validity==2 && s.status==0);
            if(stay==null || stay.SelectedCurrency==null)return BadRequest();
            if(desk.Standalone){
                if(source==null)return BadRequest();
                await desk.ReassignReceipt(id,target,source.Value,version,token);
                TempData["SettlementNotice"]=$"Advance transferred to reservation #{target}.";
            }else{
                if(source!=null || amount<=0 || desk.NeedsRate(stay.SelectedCurrency))return BadRequest("Review the amount and daily rate.");
                TempData["SettlementNotice"]=await desk.Execute(new MoneyRequest{
                    Kind="MoveDeposit",StayId=id,ReplacementStayId=target,RequestId=token,Version=version,
                    HotelId=property,TenantId=_context.ActiveTenantId,Currency=stay.SelectedCurrency,
                    Amount=amount,ExpectedDay=desk.Day,Memo="Approved replacement booking"});
            }
        }catch(FinanceError ex){TempData["SettlementNotice"]=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){
            TempData["SettlementNotice"]="Transfer changed. Review both bookings before retrying.";
        }
        return RedirectToPage(new{id});
    }

    public async Task<IActionResult> OnPostGuestMailAsync(int id,Guid property,string document,string stamp,Guid requestId)
    {
        if(requestId==Guid.Empty || !CanDocument || property!=_context.ActiveHotelId || !ModelState.IsValid)return StatusCode(403);
        var stay=await _context.Reservations.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id);
        if(stay==null)return NotFound();
        var desk=new FinancialDesk(_context);
        await desk.LoadPayments(id);
        Document=await Compose(document,stay,new PaymentStatement(desk,stay,0));
        if(Document==null || Document.Stamp!=stamp || !CanDeliver)return StatusCode(409,"Refresh the preview and check the recipient and email settings.");
        var queue=HttpContext.RequestServices.GetRequiredService<MailQueue>();
        TempData["SettlementNotice"]=queue.TryAdd(_context,new MailJob(document,id,_context.Actor,Stamp:stamp),requestId.ToString("N"))
            ?"Email queued. See delivery history in Property settings.":"Email was not queued again. Check delivery history before retrying.";
        return RedirectToPage(new{id});
    }
}

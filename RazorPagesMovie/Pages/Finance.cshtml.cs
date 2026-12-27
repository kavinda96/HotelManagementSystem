using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[Authorize]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class FinanceModel(RazorPagesMovieContext db, IConfiguration configuration):PageModel
{
    public FinancialDesk Book {get;}=new(db);
    public bool CanOpen { get; private set; }
    private async Task<bool> AllowOpeningAsync() => Manager &&
        (configuration.GetValue<bool>("Finance:AllowOpening") ||
         (configuration.GetValue<bool>("Production:StaffEnabled") && configuration.GetValue<bool>("Production:AllowFinanceOpening")
          && db.Rights?.Owner==true && db.Database.GetDbConnection().DataSource.EndsWith(".database.windows.net,1433",StringComparison.OrdinalIgnoreCase)) ||
         (configuration.GetValue<bool>("Finance:BlueSkyLocal") &&
          await db.Set<Hotel>().AnyAsync(h=>h.TenantId==db.ActiveTenantId && h.Id==db.ActiveHotelId &&
              h.Code=="blue-sky" && h.TimeZoneId=="Asia/Colombo")));
    public DateTime HotelToday=>ReservationBookingGuard.HotelToday(db);
    public bool Manager=>db.CanManageProperty;
    public bool Can(string kind)=>db.Rights?.Money(kind)??(Manager || kind is "Float" or "Count" or "Expense" or "Apply" or "Transfer");
    public bool Reports=>Manager || db.Access.HasFlag(StaffAccess.Finance);
    public bool Cashier=>Manager || db.Access.HasFlag(StaffAccess.Cashier);
    [BindProperty] public MoneyRequest Entry {get;set;}=new();
    [TempData] public string? Notice {get;set;}
    public List<FinancialDesk.Debt> Debts {get;private set;}=[];
    public int? Stay {get;set;}
    public DateTime ReportDate {get;set;}
    public async Task<IActionResult> OnGetAsync(int? stay,DateTime? date)
    {
        if(!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Finance")) return Forbid();
        if(stay.HasValue && db.Rights is { } r && !r.Has("finance.read") && !r.Has("bill.view"))return Forbid();
        CanOpen=await AllowOpeningAsync();
        await Book.Read(invoiceStay:stay,report:date?.Date??ReservationBookingGuard.HotelToday(db));
        Stay=stay;
        ReportDate=date?.Date??Book.Day;
        if(Reports && Book.Base!="") Debts=await Book.Receivables(ReportDate);
        Entry=new(){TenantId=db.ActiveTenantId,HotelId=db.ActiveHotelId,Version=Book.Version,RequestId=Guid.NewGuid(),StayId=stay,Currency=Book.Base};
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(int? billingStay=null,bool autoClose=false,
        string? secondMethod=null, decimal? secondAmount=null, string? thirdMethod=null, decimal? thirdAmount=null,
        bool correction=false)
    {
        if(!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Finance")) return Forbid();
        if(autoClose)
        {
            if(!Can("Close") || billingStay.HasValue || Entry.Kind!="Close") return Forbid();
            if(!ModelState.IsValid || !Entry.ExpectedDay.HasValue || Entry.TenantId!=db.ActiveTenantId ||
                Entry.HotelId!=db.ActiveHotelId || Entry.RequestId==Guid.Empty) return BadRequest();

            // Reconstruct a close-only request. Never trust posted currency, counts or amounts.
            await Book.Read(report:Entry.ExpectedDay.Value);
            var today=ReservationBookingGuard.HotelToday(db);
            if(Book.Standalone || Book.Day>=today || Entry.ExpectedDay!=Book.Day || Entry.Version!=Book.Version)
                return new JsonResult(new {closed=false,message="Accounting changed. Refresh before posting."});
            var close=new MoneyRequest {
                TenantId=db.ActiveTenantId,HotelId=db.ActiveHotelId,Kind="Close",Currency=Book.Base,
                Version=Book.Version,ExpectedDay=Book.Day,RequestId=Entry.RequestId,
                Memo="Automatic night audit"
            };
            try
            {
                // Execute takes the property lock and rechecks version, date and every normal close rule.
                await Book.Execute(close,automaticClose:true);
                return new JsonResult(new {closed=true});
            }
            catch(FinanceError error){return new JsonResult(new {closed=false,message=error.Message});}
            catch(PricingUnavailable error){return new JsonResult(new {closed=false,message=error.Message});}
            catch(Exception error) when(ReservationBookingGuard.IsConcurrencyConflict(error))
            {return new JsonResult(new {closed=false,message="Another posting is in progress. Refresh to retry."});}
        }
        if(db.Rights?.Money(Entry.Kind)==false)return Forbid();
        if(!billingStay.HasValue && (Entry.Kind is "Pay" or "Deposit" or "Collect" or "Refund" ||
            Entry.Kind=="RefundDeposit" && Entry.Original.HasValue)) return BadRequest("Use Billing for this receipt.");
        if(billingStay.HasValue && (!Cashier || billingStay<=0 ||
            (Entry.Kind=="Float" ? Entry.StayId!=null || Entry.Amount!=0 :
            Entry.StayId!=billingStay || Entry.Kind is not ("Deposit" or "Pay" or "Refund" or "RefundDeposit" or "Collect"))))
            return Forbid();
        if(billingStay.HasValue && Entry.Kind is "Deposit" or "Pay" or "Collect")
            Entry.Memo=$"Billing #{billingStay} · {Entry.Memo?.Trim()}".TrimEnd(' ','·');
        if(Entry.Kind is "Open" or "Resume")
        {
            CanOpen=await AllowOpeningAsync();
            if(!CanOpen) return Forbid();
        }
        if(!ModelState.IsValid) return BadRequest("Check dates, amounts and required fields.");
        if(correction)
        {
            if(!billingStay.HasValue || Entry.Kind is not ("Refund" or "RefundDeposit") ||
                Entry.Original==null || string.IsNullOrWhiteSpace(Entry.Memo) || Entry.Memo.Length>180)
                return BadRequest("Select a receipt and enter a correction reason.");
            Entry.Memo=StayReceipt.Correction+Entry.Memo.Trim();
        }
        else if(Entry.Memo?.TrimStart().StartsWith(StayReceipt.Correction,StringComparison.Ordinal)==true)
            return BadRequest("Use the correction option.");
        var split=secondAmount.GetValueOrDefault()!=0 || thirdAmount.GetValueOrDefault()!=0;
        if(split && (!billingStay.HasValue || Entry.Kind is not ("Deposit" or "Pay") ||
            secondAmount is <0 or >999999999 || thirdAmount is <0 or >999999999 || Entry.Amount<=0))
            return BadRequest("Check split amounts.");
        try { Notice=split ? await Book.Split(Entry,secondMethod,secondAmount??0,thirdMethod,thirdAmount??0)
                           : await Book.Execute(Entry,allowOpening:CanOpen); }
        catch(FinanceError e){Notice=e.Message;}
        catch(PricingUnavailable e){Notice=e.Message;}
        catch(Exception e) when(ReservationBookingGuard.IsConcurrencyConflict(e))
        { Notice="Concurrent update. Review the journal before retrying."; }
        if(billingStay.HasValue)
        {
            TempData["SettlementNotice"]=Notice;
            Notice=null;
            return RedirectToPage("/Billing/Index",new {id=billingStay});
        }
        return RedirectToPage(new {stay=Entry.StayId});
    }
}

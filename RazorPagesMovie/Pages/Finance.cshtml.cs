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
         (configuration.GetValue<bool>("Finance:BlueSkyLocal") &&
          await db.Set<Hotel>().AnyAsync(h=>h.TenantId==db.ActiveTenantId && h.Id==db.ActiveHotelId &&
              h.Code=="blue-sky" && h.TimeZoneId=="Asia/Colombo")));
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
    public async Task<IActionResult> OnPostAsync(int? billingStay=null)
    {
        if(!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Finance")) return Forbid();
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
        try { Notice=await Book.Execute(Entry,allowOpening:CanOpen); }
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

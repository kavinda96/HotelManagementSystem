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
        CanOpen=await AllowOpeningAsync();
        await Book.Read(invoiceStay:stay,report:date?.Date??ReservationBookingGuard.HotelToday(db));
        Stay=stay;
        ReportDate=date?.Date??Book.Day;
        if(Reports && Book.Base!="") Debts=await Book.Receivables(ReportDate);
        Entry=new(){TenantId=db.ActiveTenantId,HotelId=db.ActiveHotelId,Version=Book.Version,RequestId=Guid.NewGuid(),StayId=stay,Currency=Book.Base};
        return Page();
    }
    public async Task<IActionResult> OnPostAsync()
    {
        if(!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Finance")) return Forbid();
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
        return RedirectToPage(new {stay=Entry.StayId});
    }
}

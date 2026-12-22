using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using static RazorPagesMovie.Data.StaffStore;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public class DeleteModel(RazorPagesMovieContext db):PageModel
{
    public Reservations Reservations {get;private set;}=null!;
    public List<Reservations> Rows {get;private set;}=[];
    public string? ViewName {get;private set;}
    public bool Manager=>db.Rights is {} rights ? rights.Has("cancel") && rights.Has("approve") : db.CanManageProperty;
    public ReleaseRequest? Pending {get;private set;}
    public bool Missed {get;private set;}
    public long Revision {get;private set;}
    public ReleaseQuote? Quote {get;private set;}
    public PaymentStatement? Payments {get;private set;}
    public DateTime Today=>ReservationBookingGuard.HotelToday(db);

    private async Task<long> Latest(int id)=>await db.Revisions.Where(x=>x.ReservationId==id)
        .Select(x=>(long?)x.Id).MaxAsync()??0;

    public async Task<IActionResult> OnGetAsync(int? id,string? view=null,bool missed=false,string? query=null,int offset=0)
    {
        if(view!=null)
        {
            if(!db.RequiresPropertyScope || offset<0 || view is not ("cancelled" or "missed" or "pending" or "late"))return BadRequest();
            ViewName=view;
            var stays=db.Reservations.AsNoTracking();
            var pending=db.Staff?.State.Releases.Keys.ToArray()??Array.Empty<int>();
            var today=Today;
            if(view=="pending") stays=stays.Where(s=>s.status==0 && s.validity==1 && pending.Contains(s.Id));
            else if(view=="late") stays=stays.Where(s=>s.status==0 && s.validity==1 && s.CheckInDate<today);
            else {
                var noShow=view=="missed";
                stays=stays.Where(s=>s.validity==2 && db.Revisions.Any(r=>r.ReservationId==s.Id && r.Action=="NoShow")==noShow);
            }
            if(!string.IsNullOrWhiteSpace(query))
                stays=stays.Where(s=>s.CustomerName.Contains(query) || s.Id.ToString()==query ||
                    (s.BookingReference!=null && s.BookingReference.Contains(query)));
            Rows=await stays.OrderByDescending(x=>x.Id).Skip(offset).Take(51).ToListAsync();
            ViewData["Offset"]=offset;
            return Page();
        }
        if(id==null)return NotFound();
        var stay=await db.Reservations.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id && x.validity==1 && x.status==0);
        if(stay==null)return NotFound();
        Reservations=stay;
        Pending=db.Staff?.State.Releases.GetValueOrDefault(stay.Id);
        Missed=Pending?.Missed??missed;
        if(!db.RequiresPropertyScope)return Page();
        Revision=await Latest(stay.Id);
        if(Manager && db.CanVisit("/Billing/Index")){
            var desk=new FinancialDesk(db);
            await desk.LoadPayments(stay.Id);
            Payments=new PaymentStatement(desk,stay,0);
            Quote=(db.Staff?.State.Terms??new GuestTerms()).Quote(Missed,stay.CheckInDate,Today,Payments.Received,stay.SelectedCurrency??"");
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id,string? reason=null,string? decision=null,
        Guid? key=null,long revision=0,bool missed=false,Guid? hotel=null,decimal? fee=null,decimal? paid=null)
    {
        if(id==null)return NotFound();
        if(!db.RequiresPropertyScope){
            var legacy=await new ReservationLifecycle(db).ApplyAsync(id.Value,ReservationAction.Cancel);
            if(legacy!=null)TempData["ReservationError"]=legacy;
            return RedirectToPage("./Index");
        }
        if(!ModelState.IsValid || hotel==null || hotel!=db.ActiveHotelId ||
           string.IsNullOrWhiteSpace(reason) || reason.Length>250 ||
           decision is not ("request" or "release" or "reject"))return BadRequest("Check property, reason and action.");
        if(!Manager && (decision!="request" || db.Staff==null))return StatusCode(403);
        var staff=db.Staff??new StaffStore(db);
        var stayId=id.Value;
        async Task Review()
        {
            await staff.Load(true);
            if(db.Staff!=null){
                var current=await staff.Resolve(db.Actor);
                Check(current!=null && current.Page("/Reserve/Delete") && await staff.Member(db.Actor));
                if(decision!="request")Check(current!.Has("cancel") && current.Has("approve"));
            }
            var stay=await db.Reservations.AsNoTracking().SingleAsync(x=>x.Id==stayId);
            var pending=staff.State.Releases.GetValueOrDefault(stayId);
            Check(pending?.Key==key,"Approval queue changed. Review the request again.");
            if(decision!="reject"){
                Check(stay.validity==1 && stay.status==0 && revision==await Latest(stayId),"Booking changed. Refresh before release.");
                Check(!missed || stay.CheckInDate<Today,"Only overdue bookings can be marked no-show.");
                Check(!await db.BillingTransactions.AnyAsync(b=>b.InvoiceNo==stayId && b.tranStatus==1),"Resolve posted charges first.");
            }
            if(decision=="request"){
                Check(pending==null && db.Staff!=null);
                staff.State.Releases[stayId]=new(Guid.NewGuid(),db.Actor,reason,missed,revision,stay.CheckInDate,
                    stay.ExpectedCheckOutDate,DateTime.UtcNow,staff.State.Epoch);
            }
            else if(pending!=null){
                Check(pending.Actor!=db.Actor,"Another manager must review this request.");
                if(decision!="reject")Check(pending.Missed==missed && pending.Revision==revision &&
                    pending.Arrival==stay.CheckInDate && pending.Departure==stay.ExpectedCheckOutDate &&
                    pending.Epoch==staff.State.Epoch,"Booking or policy changed. Decline and request again.");
                staff.State.Releases.Remove(stayId);
            }
            else Check(decision=="release");
            if(decision=="release" && db.Staff!=null && db.CanVisit("/Billing/Index")){
                var desk=new FinancialDesk(db);
                await desk.LoadPayments(stay.Id);
                var net=new PaymentStatement(desk,stay,0).Received;
                var quote=staff.State.Terms.Quote(missed,stay.CheckInDate,Today,net,stay.SelectedCurrency??"");
                Check(fee==quote.Fee && paid==net,"Payments or fee changed. Refresh and review.");
                staff.State.ReleaseQuotes[stay.Id]=quote;
            }
            var action=(missed?"No-show ":"Cancellation ")+decision;
            if(db.Staff!=null)await staff.Save(action,stayId.ToString(),reason,false);
            else await staff.Audit(action,stayId.ToString(),reason);
        }
        try {
            if(!await db.Reservations.AsNoTracking().AnyAsync(s=>s.Id==stayId))return NotFound();
            if(decision!="release"){
                await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                await Review();
                await tx.CommitAsync();
                TempData["ReservationError"]=decision=="request"?"Awaiting manager approval. Rooms remain reserved.":"Request declined.";
            }else{
                var error=missed ? await new DayReview(db).NoShow(stayId,revision,Review)
                    : await new ReservationLifecycle(db).ApplyAsync(stayId,ReservationAction.Cancel,review:Review);
                if(error!=null)TempData["ReservationError"]=error;
                else if(db.CanVisit("/Billing/Index")){
                    TempData["SettlementNotice"]="Rooms released. Review any advance before recording a refund.";
                    return RedirectToPage("/Billing/Index",new {id=stayId});
                }
                else TempData["ReservationError"]="Rooms released. No automatic refund was made.";
            }
        }
        catch(AccessConflict ex){TempData["ReservationError"]=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){TempData["ReservationError"]="Booking changed. Refresh and review.";}
        return RedirectToPage("./Index");
    }
}

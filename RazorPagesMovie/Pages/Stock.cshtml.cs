using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Services;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages;

[RequestSizeLimit(2500000)]
public sealed class StockModel(RazorPagesMovieContext db):PageModel
{
    public StockBook Book=new();
    public ExpenseBook Costs=new();
    public Dictionary<string,string> Users=[];
    public Guid Hotel=>db.ActiveHotelId!.Value;
    public DateTime Today=>ReservationBookingGuard.HotelToday(db).Date;
    public bool Can(string action)=>db.Rights is {} r&&StockBook.Allowed(r,action);
    public bool Finance=>db.Rights?.Has("finance.read")==true;
    [TempData]public string? Notice{get;set;}
    public string Product(Guid id)=>Book.Products.GetValueOrDefault(id)?.Input.Name??"—";
    public string Actor(string id)=>Users.GetValueOrDefault(id,"Staff");
    public string Unit(Guid id)=>Book.Products.GetValueOrDefault(id)?.Input.Unit??"";
    public string Ref(StockEntry e)=>e.Input.Action switch{
        "Order"=>"PO-"+e.Number,"Receive"=>"GRN-"+e.Number,_=>"ST-"+e.Number};
    public string Source(StockEntry e)=>Book.Lots.TryGetValue(e.Input.Target,out var lot)?Ref(lot):
        Book.Orders.TryGetValue(e.Input.Target,out var order)?Ref(order):"";
    public async Task<IActionResult> OnGetAsync(string? export){
        if(db.Rights?.Page("/Stock")!=true)return Forbid();
        Book=await new StockStore(db).Load();
        if(Can("Order"))Costs=await new ExpenseStore(db).Load();
        Users=await (from u in db.Users join m in db.Set<HotelMembership>() on u.Id equals m.UserId
            where m.TenantId==db.ActiveTenantId&&m.HotelId==db.ActiveHotelId select new{u.Id,u.Email}).ToDictionaryAsync(u=>u.Id,u=>u.Email);
        if(export==null)return Page();
        if(!Finance||!db.Rights.Has("reports"))return Forbid();
        var table=new ReportTable("Stock ledger","Day","Reference","Source","Activity","Item","Unit","Qty change","From","To","Currency","Value change","Actor","Note");
        foreach(var e in Book.History){
            var x=e.Input;
            bool transfer=x.Action=="Transfer";
            table.Add(e.Day,Ref(e),Source(e),x.Action,Product(e.Product),Unit(e.Product),e.Delta.ToString("0.###"),x.Location,transfer?x.Destination:null,e.Currency,e.Value,Actor(e.Actor),x.Note);
            if(transfer)table.Add(e.Day,Ref(e),Source(e),"Transfer in",Product(e.Product),Unit(e.Product),(-e.Delta).ToString("0.###"),null,x.Destination,e.Currency,-e.Value,Actor(e.Actor),x.Note);
        }
        return File(ReportFiles.Workbook(table),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","Stock-ledger.xlsx");
    }
    public bool Export=>Finance&&db.Rights?.Has("reports")==true;
    public async Task<IActionResult> OnPostAsync([FromForm] StockInput input,Guid property,Guid command,int revision,string? tab,[FromForm] DeliveryBill invoice,IFormFile? attachment){
        if(db.Rights?.Page("/Stock")!=true||Hotel!=property||!Can(input.Action))return Forbid();
        try{
            if(!ModelState.IsValid)throw new AccessConflict("Check the fields and quantities.");
            var store=new StockStore(db);
            await store.Save(command,revision,input,invoice,await ExpensesModel.ReceiptBytes(attachment));
            Notice=store.Confirmation??"Stock record saved.";
        }catch(AccessConflict ex){Notice=ex.Message;}
        return RedirectToPage(new{tab});
    }
}
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[RequestSizeLimit(2500000)]
public sealed class ExpensesModel(RazorPagesMovieContext db):PageModel
{
    public ExpenseBook Book=new();
    public Guid Hotel=>db.ActiveHotelId!.Value;
    public bool Owner=>db.Rights?.Owner==true;
    public bool Reviewer=>db.Rights?.Has("approve")==true;
    public DateTime Today=>ReservationBookingGuard.HotelToday(db).Date;
    public Dictionary<string,string> Users=[];
    [TempData]public string? Notice{get;set;}
    internal static async Task<byte[]?> ReceiptBytes(IFormFile? attachment){
            byte[]? data=null;
            if(attachment!=null){
                if(attachment.Length>2097152)throw new AccessConflict("Receipt exceeds 2 MB.");
                using var stream=new MemoryStream();
                await attachment.CopyToAsync(stream);
                data=stream.ToArray();
                if(Extension(data)==null)throw new AccessConflict("Attach a PDF, JPEG or PNG receipt.");
            }
            return data;
    }
    public StockBook? Stock;
    public bool Analytics=>db.Rights?.Has("reports")==true&&db.Rights.Has("guest.view");
    public bool Inventory=>db.Rights?.Page("/Stock")==true;
    static string? Extension(byte[] bytes){
        ReadOnlySpan<byte> data=bytes;
        if(data.StartsWith("%PDF-"u8))return ".pdf";
        if(data.StartsWith(new byte[]{255,216,255}))return ".jpg";
        if(data.StartsWith(new byte[]{137,80,78,71,13,10,26,10}))return ".png";
        return null;
    }
    public async Task<IActionResult> OnGetAsync(Guid? receipt){
        if(db.Rights?.Page("/Expenses")!=true)return Forbid();
        var store=new ExpenseStore(db);
        if(receipt.HasValue){
            var data=await store.File(receipt.Value);
            if(data==null)return NotFound();
            Response.Headers.CacheControl="private, no-store";
            Response.Headers.XContentTypeOptions="nosniff";
            return File(data,"application/octet-stream","receipt"+Extension(data));
        }
        Book=await store.Load();
        if(Inventory)Stock=await new StockStore(db).Load();
        Users=await (from u in db.Users join m in db.Set<HotelMembership>() on u.Id equals m.UserId
            where m.TenantId==db.ActiveTenantId && m.HotelId==db.ActiveHotelId
            select new{u.Id,u.Email}).ToDictionaryAsync(u=>u.Id,u=>u.Email);
        return Page();
    }
    public async Task<IActionResult> OnPostAsync([FromForm]CostInput input, Guid property,Guid command,int version,IFormFile? attachment,string? tab){
        if(db.Rights?.Page("/Expenses")!=true||property!=Hotel)return Forbid();
        try{
            if(!ModelState.IsValid)throw new AccessConflict("Check the required fields, dates and amounts.");
            var data=await ReceiptBytes(attachment);
            await new ExpenseStore(db).Save(command,version,input,data);
            Notice=input.Action switch{"Pay"=>"Payment recorded. The remaining balance has been updated.","Approve"=>"Bill approved.","Bill"=>"Expense recorded. Check the bill status for approval and payment.","Undo"=>"Payments reversed and petty cash updated.","Fund"=>"Petty cash updated.",_=>"Changes saved."};
        }catch(AccessConflict ex){Notice=ex.Message;}
        return RedirectToPage(new{tab});
    }
}

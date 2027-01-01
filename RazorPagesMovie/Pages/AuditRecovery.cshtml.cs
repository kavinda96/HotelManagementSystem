using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[Authorize]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AuditRecoveryModel(RazorPagesMovieContext db,WorkspaceText text):PageModel
{
    public const int Size=20;
    [BindProperty(SupportsGet=true)] public int Number {get;set;}=1;
    [BindProperty(SupportsGet=true)] public string? Search {get;set;}
    [BindProperty(SupportsGet=true)] public DateTime? From {get;set;}
    [BindProperty(SupportsGet=true)] public DateTime? Through {get;set;}
    [BindProperty(SupportsGet=true)] public bool VoidOnly {get;set;}
    public List<TestStayVoid.Entry> Rows {get;set;}=[];
    public Dictionary<int,Reservations> Stays {get;set;}=[];
    public Dictionary<int,long> Current {get;set;}=[];
    public int Total {get;set;}
    [TempData] public string? Notice {get;set;}
    public string Local(DateTime utc)=>ReservationBookingGuard.HotelLocalTime(DateTime.SpecifyKind(utc,DateTimeKind.Utc),db.HotelTimeZoneId).ToString("yyyy-MM-dd HH:mm");
    public static string State(TestStayVoid.Snapshot s)=>s.Validity==2?"Released":s.Status switch {
        0=>"Booked",1=>"In-house",2=>"Checked out",_=>"Finalized"
    };
    public async Task<IActionResult> OnGetAsync(bool excel=false)
    {
        if(!TestStayVoid.Owner(db)) return Forbid();
        if(!ModelState.IsValid || Number is <1 or >1000000 || From>Through ||
            From?.Year is <1900 or >9998 || Through?.Year is <1900 or >9998 || Search?.Length>100)
            return BadRequest(text["Check search and dates"]);
        var events=TestStayVoid.Events(db);
        DateTime Utc(DateTime d)=>TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(d.Date,DateTimeKind.Unspecified),
            TimeZoneInfo.FindSystemTimeZoneById(db.HotelTimeZoneId));
        if(From is {} start){var min=Utc(start);events=events.Where(e=>e.AtUtc>=min);}
        if(Through is {} end){var max=Utc(end.AddDays(1));events=events.Where(e=>e.AtUtc<max);}
        if(VoidOnly) events=events.Where(e=>e.EventName==TestStayVoid.Removed);
        if(!string.IsNullOrWhiteSpace(Search)){
            var key=Search.Trim().TrimStart('#');
            events=int.TryParse(key,out var n)
                ? events.Where(e=>e.Subject.StartsWith($"Stay #{n} "))
                : events.Where(e=>e.Actor.Contains(key)||e.Reason.Contains(key)||e.EventName.Contains(key)||
                    db.Reservations.Any(s=>s.CustomerName.Contains(key) && e.Subject.StartsWith("Stay #"+s.Id.ToString()+" ")));
        }
        Total=await events.CountAsync();
        if(excel && Total>5000) return BadRequest(text["Narrow the export to 5000 events"]);
        Rows=await events.OrderByDescending(e=>e.Id).Skip(excel?0:(Number-1)*Size).Take(excel?5000:Size).ToListAsync();
        var ids=Rows.Select(e=>e.Stay()).Where(n=>n>0).Distinct().ToArray();
        if(ids.Length>0) Stays=await db.Reservations.AsNoTracking().Where(s=>ids.Contains(s.Id)).ToDictionaryAsync(s=>s.Id);
        if(excel){
            var headers=new[]{"Event ID","Local time","Event","Stay","Actor","Reason","Status","Currency","Before","After","Net paid","Charge ID"};
            var table=new ReportTable("Audit",headers.Select(h=>text[h]).ToArray());
            foreach(var row in Rows){
                var s=row.Details();
                table.Add(row.Id,Local(row.AtUtc),text[row.EventName],row.Stay()==0?null:row.Stay(),row.Actor,row.Reason,
                    s==null?null:text[State(s)],s?.Currency,s?.Before,s?.After,s?.Paid,s?.Charge);
            }
            return File(ReportFiles.Workbook(table),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","keeper-audit.xlsx");
        }
        foreach(var stay in Stays.Values.Where(s=>s.validity==TestStayVoid.Voided))
            Current[stay.Id]=await TestStayVoid.Latest(db,stay.Id);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id,long entry,Guid hotel,string? reason,string? confirmation)
    {
        if(!TestStayVoid.Owner(db) || hotel!=db.ActiveHotelId) return Forbid();
        Notice=await TestStayVoid.Restore(db,id,entry,reason,confirmation)
            ? "Test reservation restored" : "Restore blocked. Check the latest audit entry.";
        return RedirectToPage();
    }
}

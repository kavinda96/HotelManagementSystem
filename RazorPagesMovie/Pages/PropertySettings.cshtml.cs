using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class PropertySettingsModel(RazorPagesMovieContext database) : PageModel
{
    private static readonly string[] Keys = ["HOTELNAME", "PHONE", "EMAIL", "ADDRESS1", "ADDRESS2"];
    public List<SysPara> Settings { get; private set; } = [];

    public List<MailJob> Deliveries {get;private set;}=[];
    public Dictionary<string,string> MailActors {get;private set;}=new();
    public HotelMail? MailDraft {get;private set;}
    public string? MailError {get;private set;}
    public bool CustomerOnly {get;private set;}
    public bool MailLive {get;private set;}
    public async Task<IActionResult> OnGetAsync()
    {
        if (!database.CanManageProperty) return Forbid();
        if(database.Rights?.Owner==true && (MailError!=null || Request.Query["tab"]=="email" || Request.Query["tab"]=="history")){
            try{
                var queue=HttpContext.RequestServices.GetRequiredService<MailQueue>();
                MailLive=queue.Live;
                CustomerOnly=queue.CustomerOnly;
                if(Request.Query["tab"]!="history")return Page();
                Deliveries=queue.History(database);
                var ids=Deliveries.Select(j=>j.Actor).Distinct().ToArray();
                MailActors=await (from u in database.Users
                    join m in database.Set<HotelMembership>() on u.Id equals m.UserId
                    where ids.Contains(u.Id) && m.TenantId==database.ActiveTenantId && m.HotelId==database.ActiveHotelId
                    select new{u.Id,u.Email}).ToDictionaryAsync(u=>u.Id,u=>u.Email??u.Id);
            }catch(Exception){ PolicyNotice="Mail history unavailable. Check delivery storage and protection keys."; }
        }
        Settings = await database.SysPara.AsNoTracking().Where(row => Keys.Contains(row.Key))
            .OrderBy(row => row.Key).ToListAsync();
        return Page();
    }

    [TempData] public string? PolicyNotice {get;set;}
    public async Task<IActionResult> OnPostAsync(int id, string? value, GuestTerms? terms=null, Guid? property=null, long? revision=null,string? mailAction=null,HotelMail? delivery=null,Guid? retry=null)
    {
        if (!database.CanManageProperty) return Forbid();
        if(id==-4){
            if(database.Staff is not {} controls || database.Rights?.Owner!=true ||
                property!=database.ActiveHotelId)return Forbid();
            if(value is not ("automatic" or "manual"))return BadRequest("Select a shift mode.");
            await using var transaction=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await controls.Load(true);
            if(!await controls.Owner(database.Actor) || !await controls.Member(database.Actor))return Forbid();
            if(revision!=controls.Version)return StatusCode(409,"Settings changed. Refresh and review.");
            controls.State.AutomaticShifts=value=="automatic";
            await controls.Save("Cashier shift mode changed",property.ToString()!,value,false);
            await transaction.CommitAsync();
            PolicyNotice="Shift settings saved.";
            return RedirectToPage();
        }
        if(id==-2){
            if(database.Staff is not {} store || database.Rights?.Owner!=true || property!=database.ActiveHotelId)return Forbid();
            var queue=HttpContext.RequestServices.GetRequiredService<MailQueue>();
            await using var transaction=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await store.Load(true);
            if(!await store.Owner(database.Actor) || !await store.Member(database.Actor))return Forbid();
            if(revision!=store.Version)return StatusCode(409,"Settings changed. Refresh and review.");
            if(mailAction=="save" && delivery!=null){
                var old=store.State.Mail;
                async Task<IActionResult> InvalidMail(string message){
                    await transaction.RollbackAsync();
                    await transaction.DisposeAsync();
                    delivery.Password="";
                    ModelState.Remove("delivery.Password");
                    MailDraft=delivery;
                    MailError=message;
                    return await OnGetAsync();
                }
                delivery.Host=delivery.Host?.Trim().ToLowerInvariant()??"";
                delivery.Sender=delivery.Sender?.Trim()??"";
                delivery.Automatic??=[];
                delivery.CustomerBookings &= delivery.Enabled;
                if(!delivery.Enabled && (delivery.Host=="" || delivery.Sender=="")){
                    old.Enabled=false;
                    old.CustomerBookings=false;
                }else{
                    if(!HotelMail.Allowed(HttpContext.RequestServices.GetRequiredService<IConfiguration>(),delivery.Host))
                        return await InvalidMail("SMTP server is missing or unapproved. For Gmail enter smtp.gmail.com.");
                    if(delivery.Port is not (587 or 2525) || ModelState["delivery.Port"]?.Errors.Count>0)
                        return await InvalidMail("Use STARTTLS port 587 for Gmail or 2525 for a supported provider.");
                    if(!HotelMail.Address(delivery.Sender))
                        return await InvalidMail("Enter the full sender email address for the SMTP account.");
                    if(delivery.Signature?.Length>400)
                        return await InvalidMail("Shorten the email signature to 400 characters or fewer.");
                    if(delivery.Automatic.Any(k=>string.IsNullOrEmpty(k) || !HotelMail.Choices.ContainsKey(k)) || ModelState["delivery.Enabled"]?.Errors.Count>0)
                        return await InvalidMail("Review the email switch and automatic delivery options.");
                    if(delivery.Host=="smtp.gmail.com" && delivery.Password!=null)
                        delivery.Password=string.Concat(delivery.Password.Where(c=>!char.IsWhiteSpace(c)));
                    if(string.IsNullOrWhiteSpace(delivery.Password)){
                        if(old.Host!=delivery.Host || old.Port!=delivery.Port || old.Sender!=delivery.Sender || string.IsNullOrEmpty(old.Password))
                            return await InvalidMail("Enter an app password for this SMTP account.");
                        delivery.Password=old.Password;
                    }else delivery.Password=queue.Secret(database,delivery).Protect(delivery.Password);
                    store.State.Mail=delivery;
                }
                await store.Save("Hotel email settings changed",property.ToString()!,"Email configuration",false);
                PolicyNotice="Email settings saved.";
            }else if(mailAction=="test" || mailAction=="retry" && retry.HasValue){
                var ok=mailAction=="test"?queue.TryAdd(database,new("test",0,database.Actor),Guid.NewGuid().ToString()):queue.Retry(database,retry!.Value);
                PolicyNotice=ok?"Queued. Refresh delivery history shortly.":"Not queued. Check email settings and delivery history.";
            }else return BadRequest();
            await transaction.CommitAsync();
            return RedirectToPage(new {tab=mailAction=="save"?"email":"history"});
        }
        if(id is -1 or -3)
        {
            if(database.Staff is not {} staff || database.Rights?.Owner!=true || property!=database.ActiveHotelId)return Forbid();
            if(!ModelState.IsValid || terms==null || terms.FreeDays is <0 or >365 ||
                terms.Cancellation is <0 or >100 || terms.NoShow is <0 or >100 ||
                new[]{terms.Cancellation,terms.NoShow,terms.FixedLkr,terms.FixedUsd}.Any(n=>n<0 || n>99999999 || decimal.Round(n,2)!=n) ||
                new[]{terms.Welcome,terms.Reminder,terms.Departure,terms.Footer}.Any(t=>t?.Length>400))
                return BadRequest("Check policy amounts, dates and message length.");
            await using var tx=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await staff.Load(true);
            if(!await staff.Owner(database.Actor) || !await staff.Member(database.Actor))return Forbid();
            if(revision!=staff.Version)return StatusCode(409,"Settings changed. Refresh and review.");
            var current = staff.State.Terms;
            staff.State.Terms = id == -1
                ? current with { Cancellation=terms.Cancellation, NoShow=terms.NoShow,
                    FixedLkr=terms.FixedLkr, FixedUsd=terms.FixedUsd, FreeDays=terms.FreeDays }
                : current with { Welcome=terms.Welcome, Reminder=terms.Reminder,
                    Departure=terms.Departure, Footer=terms.Footer };
            await staff.Save("Guest terms updated",property.ToString()!,id == -1 ? "Cancellation policy" : "Guest messages",false);
            await tx.CommitAsync();
            PolicyNotice = id == -1 ? "Cancellation policy saved." : "Guest settings saved.";
            return id == -1 ? RedirectToPage(new { tab="policies" }) : RedirectToPage();
        }
        var setting = await database.SysPara.SingleOrDefaultAsync(row => row.Id == id && Keys.Contains(row.Key));
        if (setting == null) return NotFound();
        if (string.IsNullOrWhiteSpace(value) || value.Length > 200 || value.Any(char.IsControl))
            return BadRequest("Enter a value of up to 200 characters.");
        setting.Value = value.Trim();
        await database.SaveChangesAsync();
        return RedirectToPage();
    }
}

using Keeper.Direct;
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
    public HotelSite? Website {get;private set;}
    public List<string> WebCodes {get;private set;}=[];
    async Task<HotelSite> LoadSite(StaffStore directory)
    {
        var hotel=await database.Set<Hotel>().SingleAsync(x=>x.TenantId==database.ActiveTenantId && x.Id==database.ActiveHotelId);
        WebCodes=await database.AccommodationTypes.Where(x=>!x.Retired).OrderBy(x=>x.Code).Select(x=>x.Code).Take(60).ToListAsync();
        var garden=hotel.Code.StartsWith("rita",StringComparison.OrdinalIgnoreCase) || hotel.Name.StartsWith("Rita",StringComparison.OrdinalIgnoreCase);
        return directory.State.WebsiteDraft??HotelSite.Starter(hotel.Name,garden);
    }
    public string? HostingTarget=>WebsiteDomain.Normalize(HttpContext.RequestServices.GetRequiredService<IConfiguration>()
        [$"WebsiteHosts:{database.ActiveTenantId}:{database.ActiveHotelId}"]);

    async Task<IActionResult> SaveDomain(StaffStore owner,long? revision,string operation)
    {
        IActionResult Back(string message){
            PolicyNotice=message;
            return RedirectToPage(new{tab="website",section="domain"});
        }
        if(revision!=owner.Version)return Back("Settings changed. Review the saved domain before trying again.");
        var before=owner.SiteDomain;
        WebsiteDomain? next=null;
        if(operation=="domain"){
            var host=WebsiteDomain.Normalize(Request.Form["hostname"].ToString());
            if(host==null)return Back("Enter a hostname such as www.example.com without a protocol, port or path.");
            if(host==before?.Host)return Back("This domain is already saved.");
            next=WebsiteDomain.Create(host);
        }else if(operation=="verify"){
            if(before==null)return Back("Save a domain first.");
            if(before.CheckedUtc>DateTime.UtcNow.AddSeconds(-30))return Back("Please wait 30 seconds before checking again.");
            try{next=await before.Check(HostingTarget,HttpContext.RequestAborted);}
            catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException or FormatException){
                return Back("DNS check unavailable. Previous check results are unchanged. Try again later.");
            }
        }
        await using var tx=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await owner.Load(true);
        if(!await owner.Owner(database.Actor)||!await owner.Member(database.Actor))return Forbid();
        if(revision!=owner.Version||owner.SiteDomain!=before)return Back("Settings changed. Review the saved domain before trying again.");
        owner.SiteDomain=next;
        await owner.Save("Website domain "+operation,database.ActiveHotelId.ToString()!,
            next?.Host??before?.Host??"Website domain",false);
        await tx.CommitAsync();
        return Back(operation switch{
            "domain"=>"Domain saved. Add the TXT record below.",
            "disconnect"=>"Domain removed from setup. Hosting and DNS are unchanged.",
            _=>next!.Verified?"Domain ownership verified.":"Matching TXT record not found. Check DNS and retry after propagation."
        });
    }

    async Task<IActionResult> SaveSite(Guid? property,long? revision,string? operation)
    {
        if(database.Rights?.Owner!=true || database.Staff is not {} owner || property!=database.ActiveHotelId)return Forbid();
        if(operation is "domain" or "verify" or "disconnect")
            return await SaveDomain(owner,revision,operation);
        if(operation is not ("save" or "publish" or "withdraw" or "restore"))return BadRequest();
        await using var tx=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await owner.Load(true);
        if(!await owner.Owner(database.Actor) || !await owner.Member(database.Actor))return Forbid();
        if(revision!=owner.Version)return StatusCode(409,"Website changed. Reload before editing.");
        var state=owner.State;
        var original=await LoadSite(owner);
        IActionResult Back(string message){
            PolicyNotice=message;
            return RedirectToPage(new {tab="website",section=operation=="save"?"content":"publish"});
        }
        if(operation=="save"){
            string F(string key)=>Request.Form["web"+key].ToString().Trim();
            var rooms=new List<WebRoom>();
            for(int i=0;i<WebCodes.Count;i++){
                if(F("Code"+i)!=WebCodes[i])return StatusCode(409,"Room types changed. Refresh the website editor.");
                if(F("Show"+i)!="yes")continue;
                rooms.Add(new(WebCodes[i],F("Room"+i),F("Description"+i),F("Amenities"+i),F("Photo"+i),F("Caption"+i),
                    F("SiRoom"+i),F("SiDescription"+i),F("SiAmenities"+i),F("SiCaption"+i)));
            }
            var draft=new HotelSite(F("Theme"),F("Name"),F("Location"),F("Title"),F("Intro"),F("Cover"),F("Alt"),
                F("Phone"),F("Email"),rooms,F("SiTitle"),F("SiIntro"),F("SiAlt")){
                    MapAddress=F("MapAddress"),WhatsApp=F("WhatsApp"),Facilities=F("Facilities"),
                    GuestInfo=F("GuestInfo"),LocalFacilities=F("LocalFacilities"),LocalGuestInfo=F("LocalGuestInfo")
                };
            if(!draft.Valid()){
                Website=draft;
                PolicyNotice=!HotelSite.ValidWhatsApp(draft.WhatsApp)?"Enter WhatsApp as + followed by 8 to 15 digits.":"Check room names, contact information, photo addresses and image descriptions.";
                return Page();
            }
            state.WebsiteDraft=draft;
        }else if(operation=="restore"){
            if(state.WebsitePrevious==null)return Back("No previous publication available.");
            state.WebsiteDraft=state.WebsitePrevious;
        }else{
            if(operation=="publish" && (state.WebsiteDraft==null || !original.Valid() || original.Email=="" || original.Phone.Count(char.IsAsciiDigit)<7 ||
                original.Rooms.Count==0 || original.Rooms.Any(x=>!WebCodes.Contains(x.Code))))
                return Back("Save a draft with a phone number, email and at least one active room type before publishing.");
            if(state.WebsiteLive!=null)state.WebsitePrevious=state.WebsiteLive;
            state.WebsiteLive=operation=="publish"?original:null;
            string? json=state.WebsiteLive==null?null:System.Text.Json.JsonSerializer.Serialize(state.WebsiteLive);
            await database.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE dbo.HotelWebsites WHERE TenantId={database.ActiveTenantId} AND HotelId={property};
                IF {json} IS NOT NULL INSERT dbo.HotelWebsites(TenantId,HotelId,Published)
                    VALUES({database.ActiveTenantId},{property},{json});
                """);
        }
        await owner.Save("Website "+operation,property.ToString()!,"Hotel website",false);
        await tx.CommitAsync();
        return Back(operation switch{"save"=>"Website draft saved.","publish"=>"Published for the configured website host.",
            "restore"=>"Previous version copied to draft.",_=>"Website withdrawn."});
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!database.CanManageProperty) return Forbid();
        if(HttpContext!=null && Request.Query["tab"]=="audit")
            return database.Rights?.Owner==true && database.Staff!=null ? Page() : Forbid();
        if(database.Rights is { CanSetLanguage:true } manager && !manager.Has("settings"))return Page();
        if(HttpContext!=null && Request.Query["tab"]=="website"){
            if(database.Rights?.Owner!=true || database.Staff is not {} owner)return Forbid();
            Website=await LoadSite(owner);
            if(Request.Query["preview"]=="1"){
                HotelSite.Headers(Response);
                if(Request.Query["rooms"]=="1")return new JsonResult(Website.Rooms);
                return Content(Website.Render(Request.Query["lang"]=="si"),"text/html; charset=utf-8");
            }
            return Page();
        }
        if(database.Rights?.Owner==true && (MailError!=null || Request.Query["tab"]=="email" || Request.Query["tab"]=="history")){
            try{
                if (HttpContext == null) return Page();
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
        if(id == -19)
        {
            if(database.Rights?.Owner!=true || database.Staff is not {} recoveryStore ||
                property==null || property!=database.ActiveHotelId) return Forbid();
            if(value is not (null or "on")) return BadRequest();
            await using var tx=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await recoveryStore.Load(true);
            if(!await recoveryStore.Member(database.Actor) || !await recoveryStore.Owner(database.Actor)) return Forbid();
            if(revision!=recoveryStore.Version) return StatusCode(409,"Settings changed. Refresh and review.");
            recoveryStore.State.TestRecovery=value=="on";
            await recoveryStore.Save("Test recovery setting",property.ToString()!,value??"off",false);
            await tx.CommitAsync();
            return RedirectToPage("/PropertySettings",new {tab="audit"});
        }
        if(id is -16 or -18)
        {
            if(database.Staff is not {} languageStore || database.Rights?.CanSetLanguage!=true ||
               property==null || property!=database.ActiveHotelId)return Forbid();
            if(id==-16 ? value is not ("en" or "si") : value is not ("off" or "same" or "mixed"))return BadRequest();
            await using var tx=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await languageStore.Load(true);
            if(!await languageStore.Member(database.Actor) ||
               (await languageStore.Resolve(database.Actor))?.CanSetLanguage!=true)return Forbid();
            if(revision!=languageStore.Version)return StatusCode(409,"Settings changed. Refresh and review.");
            if(id==-18)
            {
                languageStore.State.SmartRooms=value;
                await languageStore.Save("Room suggestions changed",property.ToString()!,value,false);
                await tx.CommitAsync();
                return RedirectToPage(new { tab="rooms" });
            }
            languageStore.State.DeskLanguage=value;
            await languageStore.Save("Workspace language changed",property.ToString()!,value,false);
            await tx.CommitAsync();
            PolicyNotice=value=="si"?"භාෂාව සුරකින ලදී.":"Language saved.";
            return RedirectToPage(new { tab="workspace" });
        }
        if(database.Rights is {} rights && !rights.Has("settings"))return Forbid();
        if(id==-12)return await SaveSite(property,revision,value);
        if(id is -15 or -17)
        {
            if(database.Staff is not {} desk || database.Rights?.Owner!=true ||
                property==null || property!=database.ActiveHotelId) return Forbid();
            string? logo=null, welcome=null;
            if(id==-17)
            {
                welcome=Request.Form["welcome"].ToString().Trim();
                if(welcome.Length>100 || welcome.Any(char.IsControl))return BadRequest();
                if(value is not ("keep" or "remove") && (logo=DeskLogo.Encode(value))==null)return BadRequest();
            }
            else if(value is not { Length: 7 } || value[0]!='#' || !value.Skip(1).All(Uri.IsHexDigit))
                return BadRequest("Choose a valid desk colour.");
            await using var transaction=await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await desk.Load(true);
            if(!await desk.Owner(database.Actor) || !await desk.Member(database.Actor))return Forbid();
            if(revision!=desk.Version)return StatusCode(409,"Settings changed. Refresh and review.");
            if(id==-17)
            {
                if(value!="keep")desk.State.WorkspaceLogo=logo;
                desk.State.WorkspaceWelcome=welcome;
                await desk.Save("Workspace branding changed",property.ToString()!,"Owner updated branding",false);
                await transaction.CommitAsync();
                PolicyNotice=desk.State.DeskLanguage=="si"?"වෙනස්කම් සුරකින ලදී.":"Branding saved.";
                return RedirectToPage(new { tab="branding" });
            }
            desk.DeskColour=value!.ToLowerInvariant();
            await desk.Save("Desk colour changed",property.ToString()!,desk.DeskColour,false);
            await transaction.CommitAsync();
            PolicyNotice="Desk colour saved for this hotel.";
            return RedirectToPage(new { tab="branding" });
        }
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
            return RedirectToPage(new { tab="shifts" });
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
            return id == -1 ? RedirectToPage(new { tab="policies" }) : RedirectToPage(new { tab="messages" });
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

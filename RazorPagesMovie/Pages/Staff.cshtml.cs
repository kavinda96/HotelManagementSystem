using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using static RazorPagesMovie.Data.StaffStore;
using System.Security.Cryptography;
namespace RazorPagesMovie.Pages;

public sealed class StaffModel(RazorPagesMovieContext db,EmailService mail,IHostEnvironment env,IConfiguration config):PageModel
{
    public StaffStore Store=>db.Staff!;
    public bool Owner=>db.Rights!.Owner;
    public Guid Hotel=>db.ActiveHotelId!.Value;
    public string Actor=>db.Actor;
    public Dictionary<string,string> People {get;}=new();
    public HashSet<string> Owners {get;}=new();
    public List<LoginSession> Devices {get;}=[];
    public List<StaffEvent> History {get;}=[];
    public Dictionary<int,string> Rooms {get;}=new();
    public IEnumerable<string> Roles=>HotelRights.Templates.Keys.Concat(Store.State.Roles.Keys);
    [TempData] public string? Notice{get;set;}
    public HistoryPager Pager {get;private set;}=null!;
    public HotelActivity? Activity {get;private set;}
    public async Task OnGetAsync()
    {
        bool auditView=Request.Query["audit"]=="true";
        if(!Owner){
            if(auditView)Response.StatusCode=403;
            return;
        }
        foreach(var u in await (from m in db.Set<HotelMembership>() join user in db.Users on m.UserId equals user.Id
            where m.TenantId==db.ActiveTenantId && m.HotelId==Hotel && m.IsActive select new{user.Id,user.Email}).ToListAsync())
        {
            People[u.Id]=u.Email??u.Id;
            if(await Store.Owner(u.Id))Owners.Add(u.Id);
        }
        Pager=new(Request.Query);
        if(auditView){
            Activity=new();
            await Activity.Read(env,db,Request,Pager);
            await Activity.ResolveReceipts(db);
            return;
        }
        if(Request.Query["tab"]=="activity"){
            History.AddRange(await Store.History(Pager));
            return;
        }
        foreach(var r in await db.Room.AsNoTracking().ToListAsync()) Rooms[r.Id]=$"{r.RoomNo}";
        Devices.AddRange(await Store.Sessions());

    }
    private async Task<IActionResult> Change(Func<Task> apply,bool review=false)
    {
        try
        {
            Check(ModelState.IsValid && Guid.TryParse(Request.Form["hotel"],out var hotel) && hotel==Hotel &&
                long.TryParse(Request.Form["revision"],out var version),"Check fields and reload.");
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await Store.Load(true);
            var reason=Request.Form["reason"].ToString();
            Check(!string.IsNullOrWhiteSpace(reason) && reason.Length<=250,"Give a short reason.");
            Check(Store.Version==long.Parse(Request.Form["revision"].ToString()) && await Store.Member(db.Actor) &&
                (review || Owner && await Store.Owner(db.Actor)));
            await apply();
            await tx.CommitAsync();
            Notice="Saved.";
        }
        catch(AccessConflict e){Notice=e.Message;}
        var tab=Request.Query["handler"].ToString() switch {
            "Invite"=>"invites","Role"=>"roles","Review"=>"reviews",_=>"people"
        };
        return RedirectToPage(new {tab});
    }
    public Task<IActionResult> OnPostReviewAsync(string key,string reason,bool accept)=>
        Change(()=>Store.Review(key,reason,accept),true);
    public Task<IActionResult> OnPostRoleAsync(string role,string[] grants,string reason)=>Change(async()=>{
        Check(role.Trim()==role && role.Length is >1 and <=48 && !HotelRights.Templates.Keys.Append("Owner").Any(x=>x.Equals(role,StringComparison.OrdinalIgnoreCase)) &&
            grants.Length>0 && grants.All(HotelRights.Catalogue.Contains),"Choose a custom name and valid permissions.");
        var previous=Store.State.Roles.GetValueOrDefault(role)??[];
        Store.State.Roles[role]=grants.Distinct().ToArray();
        foreach(var person in Store.State.Profiles.Where(x=>x.Value.Role==role))await Store.Revoke(person.Key);
        foreach(var item in previous.Union(grants).Where(x=>previous.Contains(x)!=grants.Contains(x)))
            await Store.Audit(grants.Contains(item)?"Granted "+item:"Removed "+item,role,reason);
        await Store.Save("Role saved",role,reason);
    });
    public async Task<IActionResult> OnPostPersonAsync(string target,string op,string reason,string? role,string[] allow,string[] deny,
        DateTime? until,DateTime? expiry,int start,int end,int devices,decimal discount,decimal refund,decimal expense,string? currency,int[] rooms,bool allRooms,bool mfa)
    {
        (string Email,string Token)? recovery=null;
        var result=await Change(async()=>{
        Check(target!=Actor && !await Store.Owner(target) && await db.Set<HotelMembership>().AnyAsync(m=>
            m.UserId==target && m.TenantId==db.ActiveTenantId && m.HotelId==Hotel && m.IsActive));
        if(op=="Recover")
        {
            Check(config.GetValue("EmailSettings:Enabled",!env.IsDevelopment()) && await db.Set<HotelMembership>().CountAsync(m=>m.UserId==target)==1 &&
                Store.State.Profiles.ContainsKey(target),"Recovery requires email delivery and a single active staff assignment.");
            var users=HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
            var user=await users.FindByIdAsync(target);
            Check(user?.EmailConfirmed==true && !string.IsNullOrWhiteSpace(user.Email));
            var token=await users.GeneratePasswordResetTokenAsync(user!);
            recovery=(user!.Email!,token);
        }
        else if(op=="Suspend")Store.State.Profiles.Remove(target);
        else if(op=="Assign")
        {
            Check(role!=null && Store.State.Role(role)!=null && allow.Concat(deny).All(HotelRights.Catalogue.Contains) &&
                start>=0 && start<end && end<=24 && devices is >=1 and <=10 && discount is >=0 and <=100 &&
                refund>=0 && expense>=0 && currency is "USD" or "LKR" && (allow.Length==0 || expiry>DateTime.UtcNow) &&
                (until==null || until>DateTime.UtcNow) && (rooms.Length==0 || await db.Room.CountAsync(r=>rooms.Contains(r.Id))==rooms.Length),
                "Check the role, hours, rooms and limits. Extra grants require a future expiry.");
            var profile=new StaffProfile(role!,allow,deny,until,start,end,devices,mfa,expiry,discount,refund,expense,currency!,allRooms?null:rooms);
            Store.State.Profiles[target]=profile;
            await Store.Audit("Assigned "+role,target,reason);
            foreach(var key in allow.Concat(deny))await Store.Audit((deny.Contains(key)?"Denied ":"Temporary ")+key,target,reason);
        }
        else Check(op=="Revoke sessions");
        await Store.Revoke(target);
        await Store.Save(op,target,reason);
        });
        if(recovery is { } reset && Notice=="Saved.")
        {
            await mail.SendEmailAsync(reset.Email,"KEEPER password reset",RazorPagesMovie.Services.HotelEmail.Render(new("recovery","Password recovery","KEEPER","Open /Join on your hotel’s KEEPER site and enter your email with this private code: "+reset.Token,reset.Email),0,null));
            Notice="Recovery email requested. Check delivery.";
        }
        return result;
    }
    public async Task<IActionResult> OnPostInviteAsync(string email,string role,string reason,bool cancel)
    {
        string? code=null;
        var result=await Change(async()=>{
            Check(new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) && email.Length<=254 &&
                Store.State.Role(role)!=null && !await db.Users.AnyAsync(u=>u.NormalizedEmail==email.ToUpperInvariant()),"Use a new staff email and a valid role.");
            var invites=Store.State.Invites;
            foreach(var pair in invites.Where(x=>x.Value.Email.Equals(email,StringComparison.OrdinalIgnoreCase)||x.Value.Until<=DateTime.UtcNow).ToList()) invites.Remove(pair.Key);
            var id=Guid.NewGuid();
            if(!cancel)
            {
                code=$"{db.ActiveTenantId}.{Hotel}.{id}.{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}";
                invites[id]=new(email,role,Digest(code),DateTime.UtcNow.AddHours(24));
            }
            await Store.Save(cancel?"Invitation cancelled":"Invited "+role,id.ToString(),reason,false);
        });
        if(code!=null && Notice=="Saved.")
        {
            if(email.EndsWith("@staff.invalid",StringComparison.OrdinalIgnoreCase))
                Notice="Give "+email+" this private code for /Join within 24 hours. Open a private window on a shared device. Code: "+code;
            else if(env.IsDevelopment() && !config.GetValue<bool>("EmailSettings:Enabled"))Notice="Development activation code · "+code;
            else if(Store.State.Mail.Enabled && Store.State.Mail.Automatic.Contains("invite"))
            {
                var queued=HttpContext.RequestServices.GetRequiredService<MailQueue>().TryAdd(db,new("invite",0,db.Actor,Code:code,Auto:true),Guid.NewGuid().ToString());
                Notice=queued?"Invitation queued. Check email delivery history.":"Invitation saved. Mail unavailable. Reissue the invitation.";
            }
            else if(env.IsDevelopment()) Notice="Development activation code · "+code;
            else Notice="Mail disabled. Configure staff invitation delivery and resend.";
        }
        return result;
    }
}

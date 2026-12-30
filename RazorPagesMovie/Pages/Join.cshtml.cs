using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
namespace RazorPagesMovie.Pages;

public sealed class JoinModel(RazorPagesMovieContext db,UserManager<ApplicationUser> users):PageModel
{
    public async Task<IActionResult> OnPostResetAsync(string email,string token,string password)
    {
        ModelState.AddModelError("","Unable to reset. Check your code, email and password.");
        if(!db.RequiresPropertyScope || User.Identity?.IsAuthenticated==true || string.IsNullOrEmpty(email) ||
            string.IsNullOrEmpty(token) || password?.Length is not (>=12 and <=128))return Page();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var user=await users.FindByEmailAsync(email);
        if(user==null || !user.EmailConfirmed || await db.Set<HotelMembership>().CountAsync(m=>m.UserId==user.Id)!=1)return Page();
        var member=await db.Set<HotelMembership>().SingleOrDefaultAsync(m=>m.UserId==user.Id && m.IsActive);
        if(member==null || !await db.AllowsAddress(member.TenantId,member.HotelId,HttpContext.RequestAborted))return Page();
        db.ActiveTenantId=member.TenantId;
        db.ActiveHotelId=member.HotelId;
        db.Actor=user.Id;
        var store=new StaffStore(db);
        await store.Load(true);
        if(!store.State.Profiles.ContainsKey(user.Id) || await store.Owner(user.Id) ||
            !(await users.ResetPasswordAsync(user,token,password)).Succeeded)return Page();
        await store.Revoke(user.Id);
        await store.Save("Password reset",user.Id,"Email recovery completed");
        await tx.CommitAsync();
        return LocalRedirect("~/Identity/Account/Login");
    }
    public async Task<IActionResult> OnPostAsync(string code,string password,string? fullName)
    {
        fullName = fullName?.Trim();
        if (string.IsNullOrEmpty(fullName) || fullName.Length > 80 || fullName.Contains('@') || fullName.Any(char.IsControl))
        {
            ModelState.AddModelError("", "Enter your name, up to 80 characters.");
            return Page();
        }
        ModelState.AddModelError("","Check the invitation and use a strong password of at least 12 characters.");
        if(!db.RequiresPropertyScope || User.Identity?.IsAuthenticated==true || password?.Length is not (>=12 and <=128) ||
            code?.Split('.') is not [var tenant,var hotel,var ticket,_] || !Guid.TryParse(tenant,out var t) ||
            !Guid.TryParse(hotel,out var h) || !Guid.TryParse(ticket,out var id))return Page();
        if(!await db.AllowsAddress(t,h,HttpContext.RequestAborted))return Page();
        db.ActiveTenantId=t;
        db.ActiveHotelId=h;
        var store=new StaffStore(db);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await store.Load(true);
        if(!store.State.Invites.Remove(id,out var invitation) || invitation.Until<=DateTime.UtcNow ||
            invitation.Digest!=StaffStore.Digest(code) || store.State.Role(invitation.Role)==null ||
            !await db.UserClaims.AnyAsync(c=>c.ClaimType=="hotel:owner" && c.ClaimValue==h.ToString("D")) ||
            await users.FindByEmailAsync(invitation.Email)!=null)return Page();
        var user=new ApplicationUser{UserName=invitation.Email,Email=invitation.Email,EmailConfirmed=true,
            SecondaryUserId=(await db.Users.MaxAsync(x=>(int?)x.SecondaryUserId)??0)+1};
        if(!(await users.CreateAsync(user,password)).Succeeded)return Page();
        if (!(await users.AddClaimAsync(user, new System.Security.Claims.Claim("keeper:display-name", fullName))).Succeeded)
            return Page();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.HotelMemberships(TenantId,HotelId,UserId,IsActive) VALUES({t},{h},{user.Id},1)");
        db.Actor=user.Id;
        store.State.Profiles[user.Id]=StaffStore.InvitedProfile(invitation.Role);
        await store.Save("Activated",id.ToString(),"Invitation redeemed");
        await tx.CommitAsync();
        return LocalRedirect("~/Identity/Account/Login");
    }
}

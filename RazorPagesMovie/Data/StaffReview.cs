using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace RazorPagesMovie.Data;

public sealed partial class StaffStore
{
    public static string Digest(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public async Task<bool> Member(string id)=>await db.Set<HotelMembership>().AnyAsync(m=>m.UserId==id &&
        m.IsActive && m.TenantId==T && m.HotelId==H) &&
        await db.Set<HotelMembership>().CountAsync(m=>m.UserId==id && m.IsActive)==1 &&
        await db.Users.AnyAsync(u=>u.Id==id && (!u.LockoutEnabled || u.LockoutEnd==null || u.LockoutEnd<=DateTimeOffset.UtcNow));
    public async Task<bool> Authorized(string subject,string action,bool reviewer=false)
    {
        if(!await Member(subject))return false;
        var rights=await Resolve(subject);
        return rights!=null && rights.Has(action) && (!reviewer || rights.Has("approve")) &&
            (!rights.RequiresMfa || await db.Users.AnyAsync(u=>u.Id==subject && u.TwoFactorEnabled));
    }
    public async Task Review(string key,string reason,bool accept)
    {
        var d=State.Decisions.GetValueOrDefault(key);
        Check(d!=null && d.Actor!=db.Actor && d.Reviewer==null && d.Until>DateTime.UtcNow &&
            await Authorized(db.Actor,d.Action,true) && await Authorized(d.Actor,d.Action));
        if(accept) State.Decisions[key]=d! with {Reviewer=db.Actor};
        else State.Decisions.Remove(key);
        await Save(accept?"Approved":"Declined",key,reason,false);
    }
    // Caller owns the transaction. Only commit the pending request when returning false.
    public async Task<bool> Permit(string action,decimal amount,string currency,string summary,object payload)
    {
        var epoch=State.Epoch;
        await Load(true);
        Check(epoch==State.Epoch && await Authorized(db.Actor,action));
        var rights=(await Resolve(db.Actor))!;
        var p=rights.Profile;
        if(rights.Owner || (action switch {
            "discount"=>amount<=p.Discount,
            "expense"=>currency==p.Currency && amount<=p.Expense,
            "refund"=>currency==p.Currency && amount<=p.Refund,
            _=>false}))return true;
        var key=Digest(JsonSerializer.Serialize(new{T,H,epoch,db.Actor,action,amount,currency,payload}));
        var now=DateTime.UtcNow;
        foreach(var old in State.Decisions.Where(x=>x.Value.Until<=now).ToList()) State.Decisions.Remove(old.Key);
        if(State.Decisions.TryGetValue(key,out var d))
        {
            if(d.Reviewer==null)return false;
            Check(d.Reviewer!=db.Actor && await Authorized(d.Reviewer,action,true));
            State.Decisions.Remove(key);
            await Save("Approval used",key,summary,false);
            return true;
        }
        Check(State.Decisions.Count<500,"Review pending requests first.");
        State.Decisions[key]=new(db.Actor,action,summary,now.AddMinutes(30));
        await Save("Requested",key,summary,false);
        return false;
    }
}

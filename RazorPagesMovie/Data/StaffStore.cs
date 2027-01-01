using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace RazorPagesMovie.Data;

public sealed class AccessConflict(string message):Exception(message);
public sealed record DirectoryRow(long Revision,string Document,string Mail,string Terms);
public sealed record StaffEvent(DateTime AtUtc,string Actor,string EventName,string Subject,string Reason);
public sealed record LoginSession(Guid Id,string UserId,DateTime Started,DateTime Seen,bool Revoked);

public sealed partial class StaffStore(RazorPagesMovieContext db)
{
    Guid T=>db.ActiveTenantId??throw new UnauthorizedAccessException();
    Guid H=>db.ActiveHotelId??throw new UnauthorizedAccessException();
    public StaffDirectory State {get;private set;}=new();
    public string? DeskColour { get; set; }
    public WebsiteDomain? SiteDomain {get;set;}
    public long Version {get;private set;}
    public static void Check(bool ok,string message="Access changed. Refresh and try again.")
    {
        if(!ok)throw new AccessConflict(message);
    }
    public async Task Load(bool write=false)
    {
        if(write)
        {
            Check(db.Database.CurrentTransaction!=null);
            var key=$"Staff/{T}/{H}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @rc int;
                EXEC @rc=sys.sp_getapplock @Resource={key},@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=5000;
                IF @rc<0 THROW 51000,'Staff settings busy.',1;
                """);
        }
        var row=await db.Database.SqlQuery<DirectoryRow>($"""
            SELECT s.Revision,s.Document,m.Document AS Mail,c.Document AS Terms
            FROM dbo.StaffControl s
            LEFT JOIN dbo.HotelEmailSettings m ON m.TenantId=s.TenantId AND m.HotelId=s.HotelId
            LEFT JOIN dbo.CancellationPolicies c ON c.TenantId=s.TenantId AND c.HotelId=s.HotelId
            WHERE s.TenantId={T} AND s.HotelId={H}
            """).SingleOrDefaultAsync();
        State=row==null ? new() : JsonSerializer.Deserialize<StaffDirectory>(row.Document)!;
        SiteDomain=null;
        DeskColour=null;
        if(row!=null)
        {
            using var doc=JsonDocument.Parse(row.Document);
            if(doc.RootElement.TryGetProperty("DeskColour",out var colour) && colour.ValueKind==JsonValueKind.String)
                DeskColour=colour.GetString();
            if(doc.RootElement.TryGetProperty("SiteDomain",out var domain))
                SiteDomain=domain.Deserialize<WebsiteDomain>();
            State.Mail=JsonSerializer.Deserialize<HotelMail>(row.Mail)!;
            State.Terms=JsonSerializer.Deserialize<GuestTerms>(row.Terms)!;
        }
        Version=row?.Revision??0;
    }
    public async Task Save(string action,string subject,string reason,bool policy=true)
    {
        Check(db.Database.CurrentTransaction!=null);
        Check(!string.IsNullOrWhiteSpace(reason) && reason.Length<=250,"Give a short reason without guest or payment details.");
        if(policy){State.Epoch++;State.Decisions.Clear();}
        var directory=JsonSerializer.SerializeToNode(State)!.AsObject();
        if(SiteDomain!=null)directory["SiteDomain"]=JsonSerializer.SerializeToNode(SiteDomain);
        if(DeskColour!=null)directory["DeskColour"]=DeskColour;
        var document=directory.ToJsonString();
        if(Version==0)
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.StaffControl(HotelId,TenantId,Revision,Document) VALUES({H},{T},1,{document})");
        else Check(await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.StaffControl SET Revision=Revision+1,Document={document} WHERE TenantId={T} AND HotelId={H} AND Revision={Version}")==1);
        var mail=JsonSerializer.Serialize(State.Mail);
        var terms=JsonSerializer.Serialize(State.Terms);
        if(Version==0)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.HotelEmailSettings(TenantId,HotelId,Document) VALUES({T},{H},{mail});
                INSERT dbo.CancellationPolicies(TenantId,HotelId,Document) VALUES({T},{H},{terms});
                """);
        else
        {
            Check(await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.HotelEmailSettings SET Document={mail} WHERE TenantId={T} AND HotelId={H}")==1);
            Check(await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.CancellationPolicies SET Document={terms} WHERE TenantId={T} AND HotelId={H}")==1);
        }
        await Audit(action,subject,reason);
        Version++;
    }
    public async Task Audit(string action,string subject,string reason)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT dbo.StaffHistory(TenantId,HotelId,Actor,EventName,Subject,Reason)
        VALUES({T},{H},{db.Actor},{action},{subject},{reason})
        """);
        var title=action switch {
            "Assign"=>"Staff access updated","Suspend"=>"Staff access suspended","Recover"=>"Password reset requested",
            "Revoke sessions"=>"Sessions revoked","Activated"=>"Staff account activated",
            "Cancellation request"=>"Cancellation requested","Cancellation reject"=>"Cancellation declined",
            "Cancellation release"=>"Reservation cancelled","No-show request"=>"No-show requested",
            "No-show reject"=>"No-show declined","No-show release"=>"No-show confirmed",
            "Release superseded"=>"Release request cleared","Role saved" or "Signed in" or "Signed out" or "Invitation cancelled"=>action,
            _ when action.StartsWith("Invited ")=>"Staff invitation created",_=>"Access activity recorded"
        };
        ActivityCommit.Add(db,title,int.TryParse(subject,out var id)?$"Reservation #{id}":
            Guid.TryParse(subject,out var key)?$"Reference {key:D}":"");
    }
    public async Task<List<StaffEvent>> History(HistoryPager? pager=null)
    {
        pager??=new HistoryPager(new QueryCollection());
        var cutoff=pager.Snapshot;
        pager.SetTotal(await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM dbo.StaffHistory
            WHERE TenantId={T} AND HotelId={H} AND AtUtc<={cutoff}
            AND EventName NOT IN ('Test reservation voided','Test reservation restored','Test removal refused','Test restore refused','Test recovery setting')
            """).SingleAsync());
        return await db.Database.SqlQuery<StaffEvent>($"""
            SELECT AtUtc,Actor,EventName,Subject,Reason FROM dbo.StaffHistory
            WHERE TenantId={T} AND HotelId={H} AND AtUtc<={cutoff}
            AND EventName NOT IN ('Test reservation voided','Test reservation restored','Test removal refused','Test restore refused','Test recovery setting')
            ORDER BY Id DESC OFFSET {pager.Offset} ROWS FETCH NEXT {pager.Size} ROWS ONLY
            """).ToListAsync();
    }
    public Task<List<LoginSession>> Sessions()=>db.Database.SqlQuery<LoginSession>($"""
        SELECT TOP 200 Id,UserId,Started,Seen,Revoked FROM dbo.StaffSessions
        WHERE TenantId={T} AND HotelId={H} ORDER BY Seen DESC
        """).ToListAsync();
    public async Task SignOut(Guid session)
    {
        await using var tx=await db.Database.BeginTransactionAsync();
        if(await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.StaffSessions SET Revoked=1 WHERE TenantId={T} AND HotelId={H} AND UserId={db.Actor} AND Id={session} AND Revoked=0")==1)
            await Audit("Signed out",db.Actor,"Session ended");
        await tx.CommitAsync();
    }
    public Task Revoke(string target)=>db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE dbo.StaffSessions SET Revoked=1 WHERE TenantId={T} AND HotelId={H} AND UserId={target}
        """);
    public async Task<bool> Session(ClaimsPrincipal user,int minutes)
    {
        if(!Guid.TryParse(user.FindFirstValue("keeper.session"),out var id))return false;
        var limit=db.Rights!.Profile.Devices;
        var now=DateTime.UtcNow;
        var cutoff=now.AddMinutes(-minutes);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var existing=await db.Database.SqlQuery<LoginSession>($"""
            SELECT Id,UserId,Started,Seen,Revoked FROM dbo.StaffSessions WITH (UPDLOCK,HOLDLOCK)
            WHERE Id={id} AND HotelId={H} AND TenantId={T} AND UserId={db.Actor}
            """).SingleOrDefaultAsync();
        if(existing!=null)
        {
            if(existing.Revoked || existing.Seen<cutoff)return false;
            if(existing.Seen<now.AddSeconds(-15))
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.StaffSessions SET Seen={now} WHERE Id={id} AND HotelId={H} AND TenantId={T}");
        }
        else
        {
            var count=await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM dbo.StaffSessions WITH (UPDLOCK,HOLDLOCK)
                WHERE TenantId={T} AND HotelId={H} AND UserId={db.Actor} AND Revoked=0 AND Seen>={cutoff}
                """).SingleAsync();
            if(count>=limit)return false;
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT dbo.StaffSessions(Id,TenantId,HotelId,UserId,Started,Seen,Revoked) VALUES({id},{T},{H},{db.Actor},{now},{now},0)");
            await Audit("Signed in",db.Actor,"Session established");
        }
        await tx.CommitAsync();
        return true;
    }
    public async Task<bool> Owner(string id)=>await db.UserClaims.AnyAsync(c=>c.UserId==id &&
        c.ClaimType=="hotel:owner" && c.ClaimValue==H.ToString("D"));
    public static StaffProfile InvitedProfile(string role)=>new(role,[],[],Rooms:role=="Manager"?null:[]);
    public async Task<StaffProfile?> EffectiveProfile(string id)
    {
        var profile=State.Profiles.GetValueOrDefault(id);
        if(profile is not {Role:"Manager",Rooms.Length:0})return profile;
        // Only the old invitation default can be inherited. A saved empty assignment stays empty.
        var inherited=await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN EXISTS(SELECT 1 FROM dbo.StaffHistory
                WHERE TenantId={T} AND HotelId={H} AND Actor={id} AND EventName='Activated')
            AND NOT EXISTS(SELECT 1 FROM dbo.StaffHistory WHERE TenantId={T} AND HotelId={H}
                AND Subject={id} AND (EventName='Assign' OR EventName LIKE 'Assigned %'))
            THEN 1 ELSE 0 END AS [Value]
            """).SingleAsync();
        return inherited==1?profile with{Rooms=null}:profile;
    }
    public async Task<HotelRights?> Resolve(string id)
    {
        var owner=await Owner(id);
        var profile=owner?new StaffProfile("Owner",[],[],Devices:10):await EffectiveProfile(id);
        if(profile==null)return null;
        var now=DateTime.UtcNow;
        return new HotelRights(State,profile,owner,now,TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now,db.HotelTimeZoneId).Hour);
    }
}

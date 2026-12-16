using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public record QuickSelection(int[] Rooms,Guid? Product,Dictionary<string,string> Fields);
public record ShortEntry(Guid Id,string OwnerId,string Workflow,Guid LinkId,string Tokens,DateTime ExpiresUtc);
public record HoldCard(ShortEntry Entry,string Owner,string Rooms,DateTime Start,DateTime End);
public sealed class HoldDesk(RazorPagesMovieContext db)
{
    public bool Enabled=>db.RequiresPropertyScope && db.ActiveHotelId.HasValue && db.ActiveTenantId.HasValue
        && !string.IsNullOrEmpty(db.Actor) && StaffPolicy.Allows(db.Access,"/Reserve/Create");

    public async Task<int> Minutes()
    {
        if(!Enabled) return 10;
        return await db.Database.SqlQuery<int>($"""
            SELECT COALESCE((SELECT TOP 1 Minutes FROM dbo.ShortHoldLimits WHERE TenantId={db.ActiveTenantId}
                AND HotelId={db.ActiveHotelId} ORDER BY Id DESC),10) AS Value
            """).SingleAsync();
    }

    public async Task Configure(int minutes)
    {
        if(!Enabled || !db.CanManageProperty) throw new UnauthorizedAccessException();
        if(minutes is <1 or >60) throw new PricingUnavailable("Choose 1 to 60 minutes.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.ShortHoldLimits(TenantId,HotelId,Actor,Minutes)
            VALUES({db.ActiveTenantId},{db.ActiveHotelId},{db.Actor},{minutes})
            """);
    }

    public async Task Track(string workflow,Guid link,IEnumerable<Guid> tokens,DateTime expires,QuickSelection? selection=null)
    {
        if(!Enabled) return;
        if(db.Database.CurrentTransaction==null) throw new InvalidOperationException();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.ShortHolds(Id,TenantId,HotelId,OwnerId,Workflow,LinkId,Tokens,Selection,ExpiresUtc)
            VALUES({Guid.NewGuid()},{db.ActiveTenantId},{db.ActiveHotelId},{db.Actor},{workflow},{link},
              {JsonSerializer.Serialize(tokens)},{(selection==null?null:JsonSerializer.Serialize(selection))},{expires})
            """);
    }

    private IQueryable<ShortEntry> Open(bool team=false)
    {
        if(!Enabled) throw new UnauthorizedAccessException();
        var all=team && db.CanManageProperty;
        return db.Database.SqlQuery<ShortEntry>($"""
            SELECT Id,OwnerId,Workflow,LinkId,Tokens,ExpiresUtc FROM dbo.ShortHolds
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND ReleasedUtc IS NULL
            AND ExpiresUtc>SYSUTCDATETIME() AND (OwnerId={db.Actor} OR {all}=1)
            """);
    }

    public async Task<long[]> Remaining()
    {
        if(!Enabled) return [];
        var entries=await Open().ToListAsync();
        if(entries.Count==0) return [];
        var active=await db.Holds.Where(x=>x.Actor==db.Actor && x.ReleasedUtc==null && x.ReservationId==null &&
            x.ExpiresUtc>DateTime.UtcNow).Select(x=>x.Token).Distinct().ToListAsync();
        var now=DateTime.UtcNow;
        return entries.Where(x=>JsonSerializer.Deserialize<Guid[]>(x.Tokens)!.Any(active.Contains))
            .Select(x=>(long)(x.ExpiresUtc-now).TotalMilliseconds).Where(n=>n>0).ToArray();
    }

    public async Task<List<HoldCard>> Cards(bool team=false)
    {
        if(!Enabled) return [];
        var entries=await Open(team).OrderBy(x=>x.ExpiresUtc).ToListAsync();
        if(entries.Count==0) return [];
        var tokens=entries.ToDictionary(x=>x.Id,x=>JsonSerializer.Deserialize<Guid[]>(x.Tokens)!);
        var keys=tokens.Values.SelectMany(x=>x).ToArray();
        var rooms=await (from hold in db.Holds join room in db.Room on hold.RoomId equals room.Id
            where keys.Contains(hold.Token) && hold.ReleasedUtc==null && hold.ReservationId==null && hold.ExpiresUtc>DateTime.UtcNow
            select new {hold.Actor,hold.Token,hold.Start,hold.End,room.RoomNo}).ToListAsync();
        var owners=entries.Select(x=>x.OwnerId).Distinct().ToArray();
        var names=await db.Users.Where(x=>owners.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,x=>x.UserName);
        List<HoldCard> result=[];
        foreach(var entry in entries)
        {
            var rows=rooms.Where(x=>x.Actor==entry.OwnerId && tokens[entry.Id].Contains(x.Token)).ToList();
            if(rows.Count>0) result.Add(new(entry,names.GetValueOrDefault(entry.OwnerId)??"Staff",
                string.Join(", ",rows.Select(x=>x.RoomNo).Distinct().Order()),rows.Min(x=>x.Start),rows.Max(x=>x.End)));
        }
        return result;
    }

    public async Task<QuickSelection?> Selection(Guid id)
    {
        if(!Enabled) return null;
        var json=await db.Database.SqlQuery<string>($"""
            SELECT Selection AS Value FROM dbo.ShortHolds WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND OwnerId={db.Actor} AND Id={id} AND Workflow='Quick' AND Selection IS NOT NULL
            AND ReleasedUtc IS NULL AND ExpiresUtc>SYSUTCDATETIME()
            """).SingleOrDefaultAsync();
        return json==null?null:JsonSerializer.Deserialize<QuickSelection>(json);
    }

    public async Task<string?> Quote(Guid id)
    {
        var entry=await Open().SingleOrDefaultAsync(x=>x.Id==id && x.Workflow=="Builder");
        if(entry==null) return null;
        return await db.Database.SqlQuery<string>($"""
            SELECT Document AS Value FROM dbo.DeskQuotes WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
              AND Id={entry.LinkId} AND Actor={db.Actor} AND State='Held' AND ExpiresUtc>SYSUTCDATETIME()
            """).SingleOrDefaultAsync();
    }

    public async Task Release(Guid id,string? reason)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var entry=await Open(true).SingleOrDefaultAsync(x=>x.Id==id);
        if(entry==null) throw new PricingUnavailable("Hold unavailable. Refresh the list.");
        if(entry.OwnerId!=db.Actor && (!db.CanManageProperty || string.IsNullOrWhiteSpace(reason) || reason.Length>250))
            throw new PricingUnavailable("Enter a manager release reason of up to 250 characters.");
        var keys=JsonSerializer.Deserialize<Guid[]>(entry.Tokens)!;
        var held=db.Holds.Where(x=>keys.Contains(x.Token) && x.Actor==entry.OwnerId && x.ReleasedUtc==null &&
            x.ReservationId==null && x.ExpiresUtc>DateTime.UtcNow);
        if(await held.Select(x=>x.Token).Distinct().CountAsync()!=keys.Length) throw new PricingUnavailable("Hold already ended.");
        if(entry.Workflow=="Builder")
        {
            if(await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.DeskQuotes SET State='Released' WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
                  AND Id={entry.LinkId} AND Actor={entry.OwnerId} AND State='Held' AND ExpiresUtc>SYSUTCDATETIME()
                """)!=1) throw new PricingUnavailable("Quote changed.");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE dbo.DeskClaims WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND QuoteId={entry.LinkId}
                """);
        }
        if(entry.Workflow=="Mixed" && await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.MixedOrders SET Released=1,Receipt='Released' WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
              AND Id={entry.LinkId} AND Actor={entry.OwnerId} AND Released=0 AND Receipt IS NULL AND ExpiresUtc>SYSUTCDATETIME()
            """)!=1) throw new PricingUnavailable("Order changed.");
        if(await held.ExecuteUpdateAsync(set=>set.SetProperty(x=>x.ReleasedUtc,DateTime.UtcNow))==0 ||
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE dbo.ShortHolds SET ReleasedBy={db.Actor},ReleasedUtc=SYSUTCDATETIME(),
                  ReleaseReason={(entry.OwnerId==db.Actor?"Owner release":reason)}
                WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND Id={id}
                  AND ReleasedUtc IS NULL AND ExpiresUtc>SYSUTCDATETIME()
                """)!=1) throw new PricingUnavailable("Hold expired.");
        await tx.CommitAsync();
    }
}

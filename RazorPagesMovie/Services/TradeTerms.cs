using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public sealed record Agreement(Guid Id,int HandlerId,Guid PlanId,string Code,DateTime Starts,DateTime Ends,decimal Commission)
{
    public decimal Fee(decimal gross)=>decimal.Round(gross*Commission/100m,2,MidpointRounding.AwayFromZero);
}

public sealed class TradeTerms(RazorPagesMovieContext db)
{
    public IQueryable<Agreement> Current()
    {
        var (t,h)=DeskPolicy.Scope(db);
        return db.Database.SqlQuery<Agreement>($"""
            SELECT Id,HandlerId,PlanId,Code,Starts,Ends,Commission FROM dbo.TradeTerms
            WHERE TenantId={t} AND HotelId={h} AND RetiredUtc IS NULL
            """);
    }
    public async Task<bool> Publish(int handler,Guid plan,string code,DateTime start,DateTime end,decimal percent)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(!db.CanManageProperty) throw new UnauthorizedAccessException();
        if(string.IsNullOrWhiteSpace(code) || code.Length>40 || start.Date>=end.Date ||
            percent is <0 or >100 || decimal.Round(percent,2)!=percent) return false;
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        code=code.Trim();
        if(!await db.ThirdPartyHandlers.AnyAsync(x=>x.Id==handler) ||
            !await new PlanPricing(db).Latest().AnyAsync(x=>x.Id==plan && !x.Closed) ||
            await Current().AnyAsync(x=>x.HandlerId==handler && x.Code==code)) return false;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.TradeTerms(TenantId,HotelId,Id,HandlerId,PlanId,Code,Starts,Ends,Commission,PublishedBy)
            VALUES({t},{h},{Guid.NewGuid()},{handler},{plan},{code},{start.Date},{end.Date},{percent},{db.Actor})
            """);
        await tx.CommitAsync();
        return true;
    }
    public async Task<bool> Retire(Guid id)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if(!db.CanManageProperty) throw new UnauthorizedAccessException();
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.TradeTerms SET RetiredUtc=SYSUTCDATETIME(),RetiredBy={db.Actor}
            WHERE TenantId={t} AND HotelId={h} AND Id={id} AND RetiredUtc IS NULL
            """)==1;
    }
}
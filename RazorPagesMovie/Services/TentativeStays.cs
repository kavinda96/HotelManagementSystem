using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public record TentativeInput(string Guest,string ContactInfo,string Reason,DateTime Deadline);
public record TentativeSummary(Guid QuoteId,string Guest,string ContactInfo,string Reason,DateTime RecordedUtc,
    DateTime DeadlineUtc,string State,string Document,int? ReservationId);
public record TentativeChange(Guid QuoteId,string ActionName,DateTime RecordedUtc,DateTime DeadlineUtc);

public sealed class TentativeStays(RazorPagesMovieContext db)
{
    public async Task<int> Limit()
    {
        var (t,h)=DeskPolicy.Scope(db);
        return await db.Database.SqlQuery<int>($"""
            SELECT COALESCE((SELECT TOP 1 MaxHours FROM dbo.TentativeEvents
             WHERE TenantId={t} AND HotelId={h} AND QuoteId IS NULL ORDER BY Id DESC),48) AS Value
            """).SingleAsync();
    }

    public async Task Configure(int hours)
    {
        var (t,h)=DeskPolicy.Scope(db);
        if (!db.CanManageProperty) throw new UnauthorizedAccessException();
        if (hours is <1 or >720) throw new PricingUnavailable("Choose 1 to 720 hours.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.TentativeEvents(TenantId,HotelId,Actor,ActionName,MaxHours)
            VALUES({t},{h},{db.Actor},'Limit',{hours})
            """);
    }

    public IQueryable<TentativeSummary> Mine()
    {
        var (t,h)=DeskPolicy.Scope(db);
        return db.Database.SqlQuery<TentativeSummary>($"""
            SELECT e.QuoteId,e.Guest,e.ContactInfo,e.Reason,e.RecordedUtc,q.ExpiresUtc AS DeadlineUtc,
                CASE WHEN q.State='Held' AND q.ExpiresUtc<=SYSUTCDATETIME() THEN 'Expired' ELSE q.State END AS State,
                q.Document,q.ReservationId
            FROM dbo.TentativeEvents e JOIN dbo.DeskQuotes q
              ON q.TenantId=e.TenantId AND q.HotelId=e.HotelId AND q.Id=e.QuoteId
            WHERE e.TenantId={t} AND e.HotelId={h} AND e.ActionName='Tentative' AND q.Actor={db.Actor}
            """);
    }

    public IQueryable<TentativeChange> History()
    {
        var (t,h)=DeskPolicy.Scope(db);
        return db.Database.SqlQuery<TentativeChange>($"""
            SELECT QuoteId,ActionName,RecordedUtc,DeadlineUtc FROM dbo.TentativeEvents
            WHERE TenantId={t} AND HotelId={h} AND Actor={db.Actor} AND QuoteId IS NOT NULL
            """);
    }

    internal async Task<DateTime> Deadline(DateTime local,DateTime arrival,DateTime created)
    {
        var limit=await Limit();
        if (!HotelClock.TryCutoff(local,db.HotelTimeZoneId,out var utc) || utc<=DateTime.UtcNow ||
            utc>created.AddHours(limit) || local.Date>arrival.Date)
            throw new PricingUnavailable($"Choose a future hotel time within {limit} hours of creation and no later than arrival day. Avoid skipped or repeated hours.");
        return utc;
    }

    internal async Task Record(Guid id,string action,DateTime cutoff,TentativeInput? input=null)
    {
        var (t,h)=DeskPolicy.Scope(db);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.TentativeEvents(TenantId,HotelId,Actor,QuoteId,ActionName,DeadlineUtc,Guest,ContactInfo,Reason)
            VALUES({t},{h},{db.Actor},{id},{action},{cutoff},{input?.Guest.Trim()},{input?.ContactInfo.Trim()},{input?.Reason.Trim()})
            """);
    }
}

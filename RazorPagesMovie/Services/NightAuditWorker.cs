using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed class NightAuditWorker(IServiceScopeFactory scopes, ILogger<NightAuditWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try { await Sweep(token); StaffProduction.Beat(nameof(NightAuditWorker)); }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                log.LogError("Night audit discovery failed ({Failure}). Retrying next minute.",ex.GetType().Name);
            }
            var now=DateTimeOffset.UtcNow;
            await Task.Delay(TimeSpan.FromTicks(TimeSpan.TicksPerMinute - now.Ticks % TimeSpan.TicksPerMinute),token);
        }
    }

    public async Task Sweep(CancellationToken token)
    {
        await using var discovery=scopes.CreateAsyncScope();
        var db=discovery.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        var properties=await db.Set<Hotel>().AsNoTracking().Select(h=>new { h.TenantId,h.Id }).ToListAsync(token);
        foreach(var hotel in properties)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // Bound restart catch-up and use a fresh property scope for every business day.
                for(var day=0;day<7;day++){
                    await using var scope=scopes.CreateAsyncScope();
                    var target=scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                    if(!await FinancialDesk.AuditDay(target,hotel.TenantId,hotel.Id,token))break;
                    log.LogInformation("Closed one completed business day for {Hotel}",hotel.Id);
                }
            }
            catch(FinanceError)
            {
                log.LogWarning("Night audit pending for {Hotel}. Review close controls in Finance.",hotel.Id);
            }
            catch(Exception ex) when (!token.IsCancellationRequested)
            {
                log.LogError("Night audit failed for {Hotel} ({Failure}). Retrying next minute.",hotel.Id,ex.GetType().Name);
            }
        }
    }
}

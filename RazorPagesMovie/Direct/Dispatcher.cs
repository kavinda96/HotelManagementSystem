using Microsoft.EntityFrameworkCore;
using Keeper.Direct;
using RazorPagesMovie.Data;
using System.Text.Json;
using System.Data;

namespace RazorPagesMovie.Services;

// The public database user can only submit a ticket and poll its result.
// Processing and the response commit in the same serializable transaction.
public sealed class DirectDispatcher(IServiceScopeFactory scopes,ILogger<DirectDispatcher> logger,IConfiguration config):BackgroundService
{
    internal record Work(Guid TenantId,Guid HotelId,Guid Ticket,string Payload);
    internal record TimerRow(Guid TenantId,Guid HotelId,string Ref);
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var maintenance=DateTime.MinValue;
        while(!stop.IsCancellationRequested)
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                if(maintenance<=DateTime.UtcNow)
                {
                    maintenance=DateTime.UtcNow.AddMinutes(1);
                    await Sweep(db,stop);
                }
                if(config.GetValue<bool>("Direct:Dispatcher") && !config.GetValue<bool>("Direct:Suspended"))
                {
                    var work=await db.Database.SqlQueryRaw<Work>("SELECT TOP 1 TenantId,HotelId,Ticket,Payload FROM dbo.DirectCommands WHERE Result IS NULL AND Entered>DATEADD(second,-10,SYSUTCDATETIME()) ORDER BY Entered").ToListAsync(stop);
                    if(work.Count>0){await Process(work[0],stop);continue;}
                }
                await Task.Delay(config.GetValue<bool>("Direct:Dispatcher")?200:30000,stop);
            }
            catch(Exception ex) when(!stop.IsCancellationRequested)
            {
                logger.LogError("Direct dispatch unavailable {Type}",ex.GetType().Name);
                await Task.Delay(1000,stop);
            }
        }
    }
    static async Task<DirectDesk> Bind(IServiceProvider services,Guid t,Guid h,CancellationToken stop)
    {
        var db=services.GetRequiredService<RazorPagesMovieContext>();
        await db.BindJobAsync(t,h,stop);
        db.Actor="system:direct";db.Access=StaffAccess.Desk;
        db.Staff=new StaffStore(db);
        await db.Staff.Load();
        var desk=services.GetRequiredService<DirectDesk>();
        await desk.Lock();
        return desk;
    }
    internal async Task Process(Work item,CancellationToken stop)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,stop);
            var desk=await Bind(scope.ServiceProvider,item.TenantId,item.HotelId,stop);
            var body=await db.Database.SqlQuery<string>($"""
                SELECT Payload AS [Value] FROM dbo.DirectCommands WITH(UPDLOCK)
                WHERE Ticket={item.Ticket} AND TenantId={item.TenantId} AND HotelId={item.HotelId}
                AND Result IS NULL AND Entered>DATEADD(second,-10,SYSUTCDATETIME())
                """).SingleOrDefaultAsync(stop);
            if(body==null)return;
            if(config.GetValue<bool>("Direct:Suspended"))return;
            var result=await desk.Public(JsonSerializer.Deserialize<Command>(body,Contract.Json)!);
            await Respond(db,item,result);
            await tx.CommitAsync(stop);
        }
        catch(Exception ex) when(!stop.IsCancellationRequested)
        {
            var status=ex is PricingUnavailable?409:ex is JsonException?400:503;
            logger.LogWarning("Direct command rejected {Status} {Type}",status,ex.GetType().Name);
            await Respond(db,item,new(status,"Request unavailable. Review your dates and details or contact the hotel."));
        }
    }
    static Task Respond(RazorPagesMovieContext db,Work w,Reply reply)=>db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE dbo.DirectCommands SET Result={JsonSerializer.Serialize(reply,Contract.Json)},Payload=N'processed'
        WHERE Ticket={w.Ticket} AND TenantId={w.TenantId} AND HotelId={w.HotelId} AND Result IS NULL
        """);
    async Task Sweep(RazorPagesMovieContext root,CancellationToken stop)
    {
        await root.Database.ExecuteSqlRawAsync("DELETE TOP(1000) FROM dbo.DirectCommands WHERE Entered<DATEADD(minute,-2,SYSUTCDATETIME())",stop);
        var due=await root.Database.SqlQueryRaw<TimerRow>("""
            SELECT TOP 200 TenantId,HotelId,Ref FROM dbo.BookingRequests
            WHERE (Status IN ('Quoted','PendingApproval','Offered','AwaitingAdvancePayment') AND Deadline<=SYSUTCDATETIME())
            OR (Status='AwaitingAdvancePayment' AND Deadline<=DATEADD(hour,2,SYSUTCDATETIME()) AND JSON_VALUE(Document,'$.Reminded')='false')
            ORDER BY Deadline
            """).ToListAsync(stop);
        foreach(var row in due)
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,stop);
                var desk=await Bind(scope.ServiceProvider,row.TenantId,row.HotelId,stop);
                await desk.Tick(row.Ref);
                await tx.CommitAsync(stop);
            }
            catch(Exception ex) when(!stop.IsCancellationRequested){logger.LogError("Direct deadline error {Type}",ex.GetType().Name);}
        }
    }
}
public sealed partial class DirectDesk
{
    internal async Task Tick(string reference)
    {
        var r=await Find(reference);
        if(r==null || !r.Active() && r.State!="Quoted")return;
        if(r.Deadline<=DateTime.UtcNow)await Expire(r);
        else if(!r.Reminded && r.State=="AwaitingAdvancePayment" && r.Deadline<=DateTime.UtcNow.AddHours(2))
        {
            r.Reminded=true;
            await Save(r);
            await Send(r,"Advance payment reminder");
        }
    }
}

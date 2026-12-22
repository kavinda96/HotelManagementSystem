using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RazorPagesMovie.Data;

// Only server-defined names and opaque identifiers. Never serialize entity values or request data.
public sealed class SecurityAudit(IWebHostEnvironment environment, IHttpContextAccessor accessor)
    : SaveChangesInterceptor
{
    private static readonly object Gate = new();
    private readonly string directory = Path.Combine(environment.ContentRootPath, "App_Data", "audit");
    private readonly string correlation = Guid.NewGuid().ToString("N");

    public string? Handler { get; set; }
    public int? RecordId { get; set; }

    private readonly List<(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry, EntityState State)> saving=new();
    public void Publish(RazorPagesMovieContext db,string title,string reference)
    {
        try {
            if(!db.DirectConversion && db.Staff?.State.Mail is {Enabled:true} && accessor.HttpContext is {} request)
                request.RequestServices.GetService<MailQueue>()?.Committed(db,title,reference,correlation);
        } catch(Exception ex){ Console.Error.WriteLine("Mail enqueue unavailable: "+ex.GetType().Name); }
        // A logging failure after commit must not tell staff to repeat a completed operation.
        try { Record(db,"committed",reference,title:title); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException)
        { Console.Error.WriteLine("Committed activity could not be written to the audit file."); }
    }

    public void Record(RazorPagesMovieContext db, string action, string? resource = null, int? status = null, string? title = null)
    {
        var http = accessor.HttpContext;
        var now = DateTimeOffset.UtcNow;
        var role = db.Rights is {} rights ? rights.Owner ? "Owner" :
            HotelRights.Templates.ContainsKey(rights.Profile.Role) ? rights.Profile.Role : "Custom" : null;
        var line = JsonSerializer.Serialize(new
        {
            utc = now, correlation, title, role, handler = Handler, recordId = RecordId, actor = http?.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? (string.IsNullOrEmpty(db.Actor)?null:db.Actor),
            tenant = db.ActiveTenantId, hotel = db.ActiveHotelId,
            page = http?.GetRouteValue("page"), verb = http?.Request.Method, action, resource, status
        });
        try
        {
            using var connection=OperationalStore.Connect(db);
            using var cmd=connection.CreateCommand();
            cmd.CommandTimeout=3;
            cmd.CommandText="INSERT dbo.AuditEvents(TenantId,HotelId,AtUtc,Document) VALUES(@tenant,@hotel,@at,@body)";
            cmd.Parameters.Add("@tenant",System.Data.SqlDbType.UniqueIdentifier).Value=(object?)db.ActiveTenantId??DBNull.Value;
            cmd.Parameters.Add("@hotel",System.Data.SqlDbType.UniqueIdentifier).Value=(object?)db.ActiveHotelId??DBNull.Value;
            cmd.Parameters.Add("@at",System.Data.SqlDbType.DateTime2).Value=now.UtcDateTime;
            cmd.Parameters.AddWithValue("@body",line);
            cmd.ExecuteNonQuery();
            return;
        }
        catch(Exception ex)
        {
            Console.Error.WriteLine($"SQL audit unavailable ({ex.GetType().Name}). Using local audit storage.");
        }
        lock (Gate)
        {
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, $"{now:yyyy-MM-dd}.jsonl"), line + Environment.NewLine);
        }
    }

    private void Changes(DbContext? context)
    {
        if (context is not RazorPagesMovieContext db) return;
        saving.Clear();
        foreach (var entry in db.ChangeTracker.Entries().Where(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            saving.Add((entry,entry.State));
            var key = entry.Metadata.FindPrimaryKey()?.Properties;
            var id = key?.Count == 1 && key[0].Name == "Id" && !entry.Property("Id").IsTemporary
                ? entry.Property("Id").CurrentValue : null;
            var fields = string.Join(",", entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name));
            Record(db, $"pending.{entry.State}", $"{entry.Metadata.ClrType.Name}/{id} [{fields}]");
        }
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData data, InterceptionResult<int> result)
    {
        Changes(data.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(SavingChanges(data, result));

    public override int SavedChanges(SaveChangesCompletedEventData data, int result)
    {
        if (data.Context is RazorPagesMovieContext db)
        {
            Record(db, "save.completed", $"entries/{result}");
            if(result>0 && db.ActiveHotelId!=null)
                foreach(var (entry,state) in saving)
                {
                    var (title,reference)=ActivityCommit.Describe(entry,state,Handler);
                    if(db.Database.CurrentTransaction!=null)ActivityCommit.Add(db,title,reference);
                    else Publish(db,title,reference);
                }
            saving.Clear();
        }
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data,
        int result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(SavedChanges(data, result));

    public async Task Track(HttpContext http, RazorPagesMovieContext db, RequestDelegate next)
    {
        http.Response.Headers.CacheControl = "no-store";
        Record(db, "request");
        try { await next(http); }
        catch
        {
            Record(db, "exception");
            throw;
        }
        Record(db, "response", status: http.Response.StatusCode);
    }
}

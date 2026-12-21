using System.Text.Json;
namespace RazorPagesMovie.Data;

public sealed record ActivityLine(DateTimeOffset Utc, Guid? Tenant, Guid? Hotel, string? Actor,
    string? Role, string? Page, string? Verb, string? Handler, int? RecordId, string? Action,
    string? Resource, int? Status, string? Correlation);

public sealed class HotelActivity
{
    public DateOnly Day {get; private set;}
    public string Search {get; private set;}="";
    public string Person {get; private set;}="";
    public string Kind {get; private set;}="";
    public string? Warning {get; private set;}
    public Queue<(int Line,ActivityLine Item)> Rows {get;}=new();
    public bool More {get;private set;}
    private static readonly JsonSerializerOptions Options=new(JsonSerializerDefaults.Web);

    public async Task Read(IHostEnvironment env,RazorPagesMovieContext db,HttpRequest request)
    {
        if(db.Rights?.Owner!=true || db.ActiveTenantId is not Guid tenant || db.ActiveHotelId is not Guid hotel)
            throw new UnauthorizedAccessException();
        var query=request.Query;
        Day=DateOnly.TryParseExact(query["day"].ToString(),"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,out var date)?date:DateOnly.FromDateTime(DateTime.UtcNow);
        Search=query["find"].ToString().Trim();
        if(Search.Length>100)Search=Search[..100];
        Kind=query["kind"].ToString();
        Person=query["person"].ToString();
        int.TryParse(query["before"],out var before);
        var file=Path.Combine(env.ContentRootPath,"App_Data","audit",Day.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)+".jsonl");
        try
        {
            using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            using var reader=new StreamReader(stream);
            int line=0;
            while(await reader.ReadLineAsync(request.HttpContext.RequestAborted) is {} json)
            {
                if(++line>=before && before>0)break;
                ActivityLine? a;
                try { a=JsonSerializer.Deserialize<ActivityLine>(json,Options); }
                catch(JsonException){Warning="Some log records could not be read.";continue;}
                if(a==null || a.Tenant!=tenant || a.Hotel!=hotel || (Person!="" && a.Actor!=Person))continue;
                bool match=Kind switch {
                    "changes"=>a.Action?.StartsWith("pending.")==true || a.Action=="save.completed",
                    "issues"=>a.Status>=400 || a.Action is "handler.denied" or "exception",
                    "writes"=>a.Action=="response" && a.Verb=="POST",
                    "all"=>true,
                    _=>a.Action is "response" or "exception" or "handler.denied"
                };
                if(!match || !$"{a.Page} {a.Handler} {a.RecordId} {a.Action} {a.Resource} {a.Correlation} {a.Actor}".Contains(Search,StringComparison.OrdinalIgnoreCase))continue;
                Rows.Enqueue((line,a));
                if(Rows.Count>50){Rows.Dequeue();More=true;}
            }
        }
        catch(FileNotFoundException){Warning="No log file is available for this UTC date.";}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Warning="Activity log unavailable. Check server storage and permissions.";}
    }
}

using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;

namespace RazorPagesMovie.Data;

public sealed class HotelMail
{
    public bool Enabled {get;set;}
    public bool CustomerBookings {get;set;}
    public string Host {get;set;}="";
    public int Port {get;set;}=587;
    public string Sender {get;set;}="";
    public string Password {get;set;}="";
    public string[] Automatic {get;set;}=[];
    public string? Signature {get;set;}
    public static readonly Dictionary<string,string> Choices=new(){
        ["confirmation"]="Booking confirmation",["receipt"]="Advance and payment receipts",
        ["checkin"]="Check-in confirmation",["checkout"]="Checkout confirmation",
        ["arrival"]="Arrival reminder · one day before",["cancel"]="Cancellation and no-show",
        ["refund"]="Refund receipt",["invoice"]="Finalized invoice",["invite"]="Staff invitation"
    };
    public static bool Address(string? value)=>MailAddress.TryCreate(value,out var parsed) && parsed.Address==value;
    public static bool Allowed(IConfiguration config,string host)=>
        new[]{"smtp.gmail.com","smtp.office365.com","smtp-relay.brevo.com"}
            .Concat((config["EmailSettings:AllowedHosts"]??"").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
            .Contains(host,StringComparer.OrdinalIgnoreCase);
}

public sealed record MailJob(string Kind,int Stay,string Actor,string? Stamp=null,string? Code=null,bool Auto=false)
{
    public DateTime Created {get;init;}=DateTime.UtcNow;
    public DateTime Updated {get;init;}=DateTime.UtcNow;
    public string State {get;init;}="Queued";
    public int Attempts {get;init;}
    public Guid Id {get;init;}=Guid.NewGuid();
    public RazorPagesMovie.Services.DirectMail? Direct {get;init;}
    public string? RequestedBy {get;init;}
}

// One durable, protected record per event. Atomic replacement keeps readers away from partial writes.
public sealed class MailQueue(IWebHostEnvironment env,IDataProtectionProvider protection,IConfiguration config,ILogger<MailQueue> log)
{
    public bool Live=>config.GetValue<bool>("EmailSettings:Enabled");
    public bool CustomerOnly=>!Live && env.IsDevelopment() && config.GetValue<bool>("Direct:Simulator")
        && config.GetValue<bool>("Direct:CustomerMail") && !config.GetValue<bool>("Direct:Dispatcher");
    public bool CustomerEnabled(HotelMail? mail)=>CustomerOnly && mail is {Enabled:true,CustomerBookings:true};
    const string CustomerPrefix="guest:";
    static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    static string Key(RazorPagesMovieContext db){
        var c=db.Database.GetDbConnection();
        return Hash($"{c.DataSource}/{c.Database}/{db.ActiveTenantId!.Value}/{db.ActiveHotelId!.Value}");
    }
    public IDataProtector Secret(RazorPagesMovieContext db,HotelMail cfg)=>
        protection.CreateProtector("keeper.smtp",Key(db),cfg.Host,cfg.Sender,cfg.Port.ToString());
    IDataProtector Box(RazorPagesMovieContext db)=>protection.CreateProtector("keeper.delivery",Key(db));
    string Folder(RazorPagesMovieContext db)=>Path.Combine(env.ContentRootPath,"App_Data","delivery",Key(db));
    public static bool StayNotice(string kind)=>kind is "checkin" or "checkout";
    public static string? EventKind(string title)=>title switch{
        "Guest checked in" or "Guest checked in early"=>"checkin","Guest checked out"=>"checkout",
        "Reservation created"=>"confirmation","Advance received" or "Payment received" or "Balance collected"=>"receipt",
        "Payment refunded" or "Advance refunded"=>"refund","Reservation cancelled" or "No-show confirmed"=>"cancel",
        "Invoice finalized" or "Invoice posted"=>"invoice",_=>null
    };
    public void Committed(RazorPagesMovieContext db,string title,string reference,string correlation){
        if(EventKind(title) is not {} kind || !reference.StartsWith("Reservation #",StringComparison.Ordinal)
            || !int.TryParse(reference[13..].Split(' ')[0],out var stay) || stay<=0)return;
        TryAdd(db,new(kind,stay,db.Actor,Auto:true),kind is "receipt" or "refund"?correlation:kind);
    }
    public bool TryAdd(RazorPagesMovieContext db,MailJob job,string key){
        try{
            if(db.Staff?.State.Mail is not {Enabled:true} cfg || job.Auto && !cfg.Automatic.Contains(job.Kind))return false;
            var eventKey=Hash($"{job.Kind}/{job.Stay}/{key}");
            if(!Live){
                if(!CustomerOnly || !job.Auto || !StayNotice(job.Kind) || job.Stay<=0)return false;
                return Insert(db,CustomerPrefix+eventKey[CustomerPrefix.Length..],job);
            }
            try
            {
                return Insert(db,eventKey,job);
            }
            catch (Exception failure) when (job.Auto && job.Direct == null && job.Stay > 0)
            {
                // Only automatic post-commit events may be replayed without staff resubmission.
                var payload = Box(db).Protect(JsonSerializer.Serialize(job));
                Stage(Folder(db),eventKey,payload);
                log.LogWarning("Automatic mail deferred for protected retry ({Type}).",failure.GetType().Name);
                return true;
            }
        }catch(Exception ex){log.LogError("Mail enqueue failed ({Type})",ex.GetType().Name);return false;}
    }

    internal static void Stage(string folder, string key, string protectedJob)
    {
        if (key.Length != 64 || !key.All(Uri.IsHexDigit)) throw new ArgumentException(nameof(key));
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, key + ".job");
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp,protectedJob);
            try { File.Move(temp,target); }
            catch (IOException) when (File.Exists(target)) { /* same event already staged */ }
        }
        finally { File.Delete(temp); }
    }

    internal async Task<Guid> EnqueueDirect(RazorPagesMovieContext db,RazorPagesMovie.Services.DirectMail letter,int version,bool customer=false)
    {
        if(customer && !CustomerEnabled(db.Staff?.State.Mail))throw new InvalidOperationException();
        var job=new MailJob(customer?"customer":"direct",0,db.Actor){Direct=letter};
        var payload=Box(db).Protect(JsonSerializer.Serialize(job));
        var key=Hash($"direct/{letter.Ref}/{version}/{letter.Title}/{letter.To}");
        if(customer)key=CustomerPrefix+key[CustomerPrefix.Length..];
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.EmailDeliveries(TenantId,HotelId,EventKey,JobId,Updated,State,Payload)
            VALUES({db.ActiveTenantId},{db.ActiveHotelId},{key},{job.Id},{job.Updated},{job.State},{payload})
            """);
        return job.Id;
    }

    bool Insert(RazorPagesMovieContext db,string key,MailJob job)
    {
        using var connection=OperationalStore.Connect(db);
        using var cmd=connection.CreateCommand();
        cmd.CommandText="""
            INSERT dbo.EmailDeliveries(TenantId,HotelId,EventKey,JobId,Updated,State,Payload)
            VALUES(@t,@h,@key,@id,@at,@state,@body)
            """;
        cmd.Parameters.AddWithValue("@t",db.ActiveTenantId!.Value);
        cmd.Parameters.AddWithValue("@h",db.ActiveHotelId!.Value);
        cmd.Parameters.AddWithValue("@key",key);
        cmd.Parameters.AddWithValue("@id",job.Id);
        cmd.Parameters.AddWithValue("@at",job.Updated);
        cmd.Parameters.AddWithValue("@state",job.State);
        cmd.Parameters.AddWithValue("@body",Box(db).Protect(JsonSerializer.Serialize(job)));
        try { return cmd.ExecuteNonQuery()==1; }
        catch(Microsoft.Data.SqlClient.SqlException ex) when(ex.Number is 2601 or 2627){return false;}
    }

    MailJob Decode(RazorPagesMovieContext db,string payload)=>
        JsonSerializer.Deserialize<MailJob>(Box(db).Unprotect(payload))!;

    // Keep an encrypted archive. The same unique event key survives interrupted imports.
    void Import(RazorPagesMovieContext db)
    {
        if(!Directory.Exists(Folder(db)))return;
        foreach(var file in Directory.EnumerateFiles(Folder(db),"*.job"))
        {
            var key=Path.GetFileNameWithoutExtension(file);
            if(key.Length!=64 || !key.All(Uri.IsHexDigit))continue;
            try
            {
                var job=Decode(db,File.ReadAllText(file));
                Insert(db,key,job);
                File.Move(file, File.Exists(file+".imported") ? file+"."+job.Id.ToString("N")+".imported" : file+".imported");
            }
            catch(FileNotFoundException){ }
            catch(Exception ex) when(ex is IOException or CryptographicException or JsonException)
            {
                log.LogWarning("Mail import incomplete ({Type})",ex.GetType().Name);
            }
        }
    }

    internal sealed record Delivery(string EventKey,string Payload);
    internal List<Delivery> Pending(RazorPagesMovieContext db)
    {
        if(!CustomerOnly)Import(db);
        var stale=DateTime.UtcNow.AddMinutes(-5);
        var customerOnly=CustomerOnly;
        return db.Database.SqlQuery<Delivery>($"""
            SELECT TOP (100) EventKey,Payload FROM dbo.EmailDeliveries
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND CASE WHEN EventKey LIKE N'guest:%' THEN 1 ELSE 0 END={customerOnly}
            AND (State=N'Queued' OR (State=N'Sending' AND Updated<{stale})) ORDER BY Updated
            """).ToList();
    }
    internal MailJob Read(RazorPagesMovieContext db,Delivery row)=>Decode(db,row.Payload);

    // Compare the original protected payload before advancing the job. Only one worker may send.
    internal Delivery Write(RazorPagesMovieContext db,Delivery row,MailJob job)
    {
        var body=Box(db).Protect(JsonSerializer.Serialize(job));
        var count=db.Database.ExecuteSqlInterpolated($"""
            UPDATE dbo.EmailDeliveries SET State={job.State},Updated={job.Updated},Payload={body}
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND EventKey={row.EventKey} AND JobId={job.Id}
            AND Payload COLLATE Latin1_General_100_BIN2={row.Payload}
            """);
        if(count!=1)throw new DbUpdateConcurrencyException();
        return row with { Payload=body };
    }

    public List<MailJob> History(RazorPagesMovieContext db)=>NotificationJobs(db,DateTime.MaxValue);
    public List<MailJob> NotificationJobs(RazorPagesMovieContext db,DateTime day)
    {
        Import(db);
        var cutoff=day.AddDays(-1);
        var rows=db.Database.SqlQuery<Delivery>($"""
            SELECT TOP (100) EventKey,Payload FROM dbo.EmailDeliveries
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            ORDER BY Updated DESC,JobId
            """).ToList();
        if(day!=DateTime.MaxValue)
            rows.AddRange(db.Database.SqlQuery<Delivery>($"""
                SELECT EventKey,Payload FROM dbo.EmailDeliveries
                WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND Updated>={cutoff}
                """));
        return rows.DistinctBy(x=>x.EventKey).Select(x=>Read(db,x)).OrderByDescending(x=>x.Updated).ToList();
    }
    public bool Retry(RazorPagesMovieContext db,Guid id)
    {
        Import(db);
        var row=db.Database.SqlQuery<Delivery>($"""
            SELECT EventKey,Payload FROM dbo.EmailDeliveries
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND JobId={id}
            """).SingleOrDefault();
        if(row==null)return false;
        var job=Read(db,row);
        if(job.Kind=="customer" || job.Id!=id || job.State is not ("Failed" or "Unconfirmed") || job.Kind=="invite")return false;
        return TryAdd(db,new(job.Kind,job.Stay,db.Actor,job.Stamp,Auto:job.Auto){RequestedBy="Retry",Direct=job.Direct},id.ToString());
    }
}

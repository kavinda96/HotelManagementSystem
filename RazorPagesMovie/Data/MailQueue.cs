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
    public string Host {get;set;}="";
    public int Port {get;set;}=587;
    public string Sender {get;set;}="";
    public string Password {get;set;}="";
    public string[] Automatic {get;set;}=[];
    public string? Signature {get;set;}
    public static readonly Dictionary<string,string> Choices=new(){
        ["confirmation"]="Booking confirmation",["receipt"]="Advance and payment receipts",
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
    public string? RequestedBy {get;init;}
}

// One durable, protected record per event. Atomic replacement keeps readers away from partial writes.
public sealed class MailQueue(IWebHostEnvironment env,IDataProtectionProvider protection,IConfiguration config,ILogger<MailQueue> log)
{
    public bool Live=>config.GetValue<bool>("EmailSettings:Enabled");
    static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    static string Key(RazorPagesMovieContext db){
        var c=db.Database.GetDbConnection();
        return Hash($"{c.DataSource}/{c.Database}/{db.ActiveTenantId!.Value}/{db.ActiveHotelId!.Value}");
    }
    public IDataProtector Secret(RazorPagesMovieContext db,HotelMail cfg)=>
        protection.CreateProtector("keeper.smtp",Key(db),cfg.Host,cfg.Sender,cfg.Port.ToString());
    IDataProtector Box(RazorPagesMovieContext db)=>protection.CreateProtector("keeper.delivery",Key(db));
    string Folder(RazorPagesMovieContext db)=>Path.Combine(env.ContentRootPath,"App_Data","delivery",Key(db));
    public static string? EventKind(string title)=>title switch{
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
            if(!Live || db.Staff?.State.Mail is not {Enabled:true} cfg || job.Auto && !cfg.Automatic.Contains(job.Kind))return false;
            var folder=Directory.CreateDirectory(Folder(db)).FullName;
            var path=Path.Combine(folder,Hash($"{job.Kind}/{job.Stay}/{key}")+".job");
            if(File.Exists(path))return false;
            Write(db,path,job,false);
            return true;
        }catch(Exception ex){log.LogError("Mail enqueue failed ({Type})",ex.GetType().Name);return false;}
    }
    public void Write(RazorPagesMovieContext db,string path,MailJob job,bool replace=true){
        var temp=path+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,Box(db).Protect(JsonSerializer.Serialize(job)));
            File.Move(temp,path,replace);
        }finally{File.Delete(temp);}
    }
    public MailJob Read(RazorPagesMovieContext db,string path)=>JsonSerializer.Deserialize<MailJob>(Box(db).Unprotect(File.ReadAllText(path)))!;
    public IEnumerable<string> Files(RazorPagesMovieContext db)=>Directory.Exists(Folder(db))
        ?Directory.EnumerateFiles(Folder(db),"*.job"):[];
    public List<MailJob> History(RazorPagesMovieContext db)=>Files(db).OrderByDescending(File.GetLastWriteTimeUtc).Take(100).Select(p=>Read(db,p)).ToList();
    public List<MailJob> NotificationJobs(RazorPagesMovieContext db,DateTime day)
    {
        var cutoff=day.AddDays(-1);
        return Files(db).Select(path=>(path,at:File.GetLastWriteTimeUtc(path))).OrderByDescending(x=>x.at)
            .TakeWhile((x,i)=>i<100 || x.at>=cutoff).Select(x=>Read(db,x.path)).ToList();
    }
    public bool Retry(RazorPagesMovieContext db,Guid id){
        foreach(var path in Files(db)){
            var job=Read(db,path);
            if(job.Id!=id || job.State is not ("Failed" or "Unconfirmed") || job.Kind=="invite")continue;
            return TryAdd(db,new(job.Kind,job.Stay,db.Actor,job.Stamp,Auto:job.Auto){RequestedBy="Retry"},id.ToString());
        }
        return false;
    }
}

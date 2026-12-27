using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Net;
using System.Collections.Concurrent;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;

namespace RazorPagesMovie.Services;

internal static class StaffProduction
{
    // One staff process per pilot. A sweep heartbeat measures scheduling, not a
    // guarantee that all shifts closed or every queued message was accepted.
    private static readonly ConcurrentDictionary<string,DateTimeOffset> Sweeps=new();
    internal static void Beat(string worker)=>Sweeps[worker]=DateTimeOffset.UtcNow;
    internal static bool Current(IConfiguration c,DateTimeOffset now,IReadOnlyDictionary<string,DateTimeOffset> beats)
    {
        bool Fresh(string name,int minutes)=>beats.TryGetValue(name,out var last) && now-last<TimeSpan.FromMinutes(minutes);
        return !c.GetValue<bool>("Production:WorkersEnabled") ||
            (Fresh(nameof(ExpenseWorker),35) && (!c.GetValue("Finance:NightAudit",true)||Fresh(nameof(NightAuditWorker),5))
                && (!c.GetValue<bool>("EmailSettings:Enabled")||Fresh(nameof(MailWorker),5)));
    }

    // Construct the entire connection from two identifiers. Never inherit LocalDB credentials,
    // alternate endpoints or TLS overrides from a developer connection string.
    internal static string Connection(IConfiguration config)
    {
        string[] forbidden=["DevelopmentSetup:Enabled","DevelopmentSetup:SeedDemoData","Direct:Simulator",
            "Direct:CustomerMail","Direct:Dispatcher","Finance:AllowOpening","Finance:BlueSkyLocal"];
        if(config.GetValue<bool>("FORWARDEDHEADERS_ENABLED") || config.GetValue<bool>("ASPNETCORE_FORWARDEDHEADERS_ENABLED"))
            throw new InvalidOperationException("Disable automatic forwarding and configure a trusted proxy explicitly.");
        if(!config.GetValue<bool>("Production:StaffEnabled") || !config.GetValue<bool>("PropertyScope:ReservationsEnabled")
            || forbidden.Any(k=>config.GetValue<bool>(k)) || config["EmailSettings:Enabled"]==null)
            throw new InvalidOperationException("Explicit scoped staff and email settings required. Disable demo and local options.");
        var server=config["Production:SqlServer"]??"";
        var name=config["Production:Database"]??"";
        var host=config["AllowedHosts"]??"";
        if(!Regex.IsMatch(server,@"\A[a-z0-9][a-z0-9-]{0,61}[a-z0-9]\z") ||
            !Regex.IsMatch(name,@"\A[A-Za-z][A-Za-z0-9_-]{1,100}\z") ||
            name.Equals("master",StringComparison.OrdinalIgnoreCase) ||
            name.Equals("HotelBlueSkyDev",StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("HotelPhase05",StringComparison.OrdinalIgnoreCase) ||
            !host.Contains('.') || Uri.CheckHostName(host)!=UriHostNameType.Dns || host.Contains('*'))
            throw new InvalidOperationException("Specify one staff hostname, an Azure SQL server label and a dedicated database.");
        return new SqlConnectionStringBuilder {
            DataSource=$"tcp:{server}.database.windows.net,1433",InitialCatalog=name,
            Authentication=SqlAuthenticationMethod.ActiveDirectoryManagedIdentity,
            Encrypt=SqlConnectionEncryptOption.Mandatory,TrustServerCertificate=false,
            ConnectTimeout=15,MaxPoolSize=30,MultipleActiveResultSets=true,ApplicationName="KEEPER Staff"
        }.ConnectionString;
    }

    internal static void Configure(WebApplicationBuilder builder)
    {
        var c=builder.Configuration;
        var services=builder.Services;
        var path=c["Production:KeyDirectory"];
        var certPath=c["Production:CertificatePath"];
        if(!Path.IsPathFullyQualified(path??"") || !Directory.Exists(path) ||
           !Path.IsPathFullyQualified(certPath??"") || !File.Exists(certPath))
            throw new InvalidOperationException("Mount a persistent key directory and private certificate outside the web root.");
        var webRoot=Path.GetFullPath(builder.Environment.WebRootPath??Path.Combine(builder.Environment.ContentRootPath,"wwwroot"));
        foreach(var file in new[]{path!,certPath!}){
            var relative=Path.GetRelativePath(webRoot,file);
            if(!Path.IsPathFullyQualified(relative) && !relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                throw new InvalidOperationException("Private keys must be outside the web root.");
        }
        var cert=X509CertificateLoader.LoadPkcs12FromFile(certPath!,c["Production:CertificatePassword"],
            X509KeyStorageFlags.EphemeralKeySet);
        if(!cert.HasPrivateKey || cert.NotAfter.ToUniversalTime()<=DateTime.UtcNow || cert.NotBefore.ToUniversalTime()>DateTime.UtcNow)
            throw new InvalidOperationException("Check the key encryption certificate.");
        services.AddDataProtection().SetApplicationName("KEEPER.Staff."+c["Production:Database"])
            .PersistKeysToFileSystem(new DirectoryInfo(path!)).ProtectKeysWithCertificate(cert).UnprotectKeysWithAnyCertificate(cert);
        if(c["Production:ProxyIp"] is { Length:>0 } proxy){
            var trusted=IPAddress.Parse(proxy);
            services.Configure<ForwardedHeadersOptions>(o=>{
                o.ForwardedHeaders=ForwardedHeaders.XForwardedProto|ForwardedHeaders.XForwardedFor;
                o.ForwardLimit=1;
                o.KnownIPNetworks.Clear();
                o.KnownProxies.Clear();
                o.KnownProxies.Add(trusted);
            });
        }
        services.Configure<CookiePolicyOptions>(o=>o.Secure=CookieSecurePolicy.Always);
        services.AddRateLimiter(o=>{
            o.RejectionStatusCode=429;
            o.GlobalLimiter=PartitionedRateLimiter.Create<HttpContext,string>(http=>
                SensitivePost(http.Request) ? RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString()??"unknown",_=>new FixedWindowRateLimiterOptions {
                        PermitLimit=20,Window=TimeSpan.FromMinutes(1),QueueLimit=0
                    }) : RateLimitPartition.GetNoLimiter("other"));
        });
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore",LogLevel.None);
        builder.Logging.AddFilter("Microsoft.AspNetCore",LogLevel.None);
    }

    internal static bool SensitivePost(HttpRequest r)=>HttpMethods.IsPost(r.Method) &&
        (r.Path.StartsWithSegments("/Identity") || r.Path.StartsWithSegments("/Join"));

    internal static async Task Verify(WebApplication app)
    {
        await using var scope=app.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        var expected=db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        if(expected.Count==0 || !expected.SetEquals(await db.Database.GetAppliedMigrationsAsync()) ||
            !await db.Set<Hotel>().AnyAsync() ||
            await db.Database.SqlQuery<int>($"""
                SELECT CASE WHEN SERVERPROPERTY('EngineEdition')=5 AND IS_MEMBER('db_owner')=0
                    AND HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','ALTER')=0 THEN 1 ELSE 0 END AS [Value]
                """).SingleAsync()!=1)
            throw new InvalidOperationException("Check Azure SQL permissions, hotel provisioning and migration history.");
        await CheckDirectory(db);
        var protector=scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("startup");
        if(protector.Unprotect(protector.Protect("ready"))!="ready")throw new InvalidOperationException("Key check failed.");
    }

    internal static async Task CheckDirectory(RazorPagesMovieContext db)
    {
        // Reject invalid directory data before any job starts. The pilot requires
        // a single active property per operator and an MFA owner for each property.
        if(await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM dbo.Hotels h WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.HotelMemberships m
                    JOIN dbo.AspNetUsers u ON u.Id=m.UserId AND u.TwoFactorEnabled=1
                    JOIN dbo.AspNetUserClaims c ON c.UserId=u.Id AND c.ClaimType='hotel:owner'
                    AND c.ClaimValue=CONVERT(nvarchar(36),h.Id)
                    WHERE m.IsActive=1 AND m.HotelId=h.Id AND m.TenantId=h.TenantId
                )) OR EXISTS (
                    SELECT UserId FROM dbo.HotelMemberships WHERE IsActive=1 GROUP BY UserId HAVING COUNT(*)>1
                ) THEN 0 ELSE 1 END AS [Value]
            """).SingleAsync()!=1)
            throw new InvalidOperationException("Check owner MFA and property membership.");
    }

    internal static Task RequireHttps(HttpContext context,RequestDelegate next)
    {
        if(context.Request.IsHttps)return next(context);
        context.Response.StatusCode=StatusCodes.Status400BadRequest;
        context.Response.Headers.CacheControl="no-store";
        return Task.CompletedTask;
    }

    internal static void Use(WebApplication app)
    {
        if(!string.IsNullOrWhiteSpace(app.Configuration["Production:ProxyIp"]))app.UseForwardedHeaders();
        // Fail closed even if Kestrel cannot infer an HTTPS redirect port.
        app.Use(RequireHttps);
        app.UseCookiePolicy();
        app.Use(async (ctx,next)=>{
            ctx.Response.OnStarting(()=>{
                var headers=ctx.Response.Headers;
                headers["X-Content-Type-Options"]="nosniff";
                headers["Referrer-Policy"]="no-referrer";
                headers["Content-Security-Policy"]="frame-ancestors 'self'; object-src 'none'; base-uri 'self'";
                if(ctx.Response.StatusCode>=500)
                    app.Logger.LogError("Staff request failed {Status} trace {Trace}",ctx.Response.StatusCode,ctx.TraceIdentifier);
                return Task.CompletedTask;
            });
            await next();
        });
        app.MapGet("/health/live",()=>Results.Ok()).AllowAnonymous();
        app.MapGet("/health/ready",async (RazorPagesMovieContext db,HttpContext http)=>{
            http.Response.Headers.CacheControl="no-store";
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            try{
                if(Current(app.Configuration,DateTimeOffset.UtcNow,Sweeps) && await db.Set<Hotel>().AnyAsync(timeout.Token))return Results.Ok();
            }catch(Exception ex){app.Logger.LogWarning("Readiness failed {Type}",ex.GetType().Name);}
            return Results.StatusCode(503);
        }).AllowAnonymous();
    }
}

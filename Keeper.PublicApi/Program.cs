using Keeper.Direct;
using Microsoft.Data.SqlClient;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using System.Data;
using System.Net.Http.Json;

var builder=WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(k=>{k.AddServerHeader=false;k.Limits.MaxRequestBodySize=6000;});
builder.Services.AddHttpClient("challenge",c=>c.Timeout=TimeSpan.FromSeconds(4));
builder.Services.AddRateLimiter(o=>{
    o.RejectionStatusCode=429;
    o.GlobalLimiter=PartitionedRateLimiter.CreateChained(
        PartitionedRateLimiter.Create<HttpContext,string>(_=>RateLimitPartition.GetConcurrencyLimiter("host",
            _=>new(){PermitLimit=24,QueueLimit=0})),
        PartitionedRateLimiter.Create<HttpContext,string>(c=>RateLimitPartition.GetFixedWindowLimiter(
            c.Connection.RemoteIpAddress?.ToString()??"unknown",_=>new(){PermitLimit=24,Window=TimeSpan.FromMinutes(1)})));
});
var app=builder.Build();
app.Use(async (context,next)=>{
    context.Response.Headers["X-Content-Type-Options"]="nosniff";
    context.Response.Headers["Referrer-Policy"]="no-referrer";
    context.Response.Headers["Permissions-Policy"]="camera=(), microphone=(), geolocation=()";
    if(context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/booking"))
        context.Response.Headers["X-Robots-Tag"]="noindex, nofollow";
    await next();
});
app.UseRateLimiter();
app.MapGet("/booking", (HttpContext ctx) => GuestPage(ctx,null));
app.MapGet("/guest/{file}", (HttpContext ctx,string file) => GuestPage(ctx,file));
foreach(var route in Contract.Routes)
    app.MapPost("/api/public/v1/"+route,(HttpContext ctx,IHttpClientFactory clients)=>Handle(ctx,clients,route));
app.MapGet("/", async (HttpContext ctx, IConfiguration cfg, ILoggerFactory logs) =>
{
    var domain=cfg["Public:Domain"];
    if(!cfg.GetValue<bool>("Public:Enabled") || !cfg.GetValue<bool>("Public:Website") ||
        !ctx.Request.IsHttps || string.IsNullOrEmpty(domain) || domain.Length>253 ||
        Uri.CheckHostName(domain)!=UriHostNameType.Dns ||
        !string.Equals(ctx.Request.Host.Host,domain,StringComparison.OrdinalIgnoreCase))return Results.NotFound();
    HotelSite.Headers(ctx.Response);
    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
    timeout.CancelAfter(TimeSpan.FromSeconds(5));
    try{
        await using var sql=new SqlConnection(cfg.GetConnectionString("BookingApi"));
        await sql.OpenAsync(timeout.Token);
        using var cmd=new SqlCommand("dbo.PublicWebsite",sql){CommandType=CommandType.StoredProcedure};
        cmd.Parameters.Add("@Domain",SqlDbType.VarChar,253).Value=domain;
        if(await cmd.ExecuteScalarAsync(timeout.Token) is not string json)return Results.NotFound();
        var site=JsonSerializer.Deserialize<HotelSite>(json);
        if(site==null || !site.Valid())return Results.NotFound();
        if(ctx.Request.Query["rooms"]=="1")return Results.Json(site.Rooms);
        return Results.Content(site.Render(ctx.Request.Query["lang"]=="si",domain),"text/html; charset=utf-8");
    }catch(Exception ex){
        logs.CreateLogger("Website").LogWarning("Website unavailable ({Type})",ex.GetType().Name);
        return Results.StatusCode(503);
    }
});
app.Run();

static IResult GuestPage(HttpContext ctx,string? file)
{
    var cfg=ctx.RequestServices.GetRequiredService<IConfiguration>();
    if(!cfg.GetValue<bool>("Public:Enabled") || !ctx.Request.IsHttps ||
        !string.Equals(ctx.Request.Host.Host,cfg["Public:Domain"],StringComparison.OrdinalIgnoreCase))
        return Results.NotFound();
    if(file!=null)
    {
        if(file is not ("booking.js" or "booking.css" or "site.css"))return Results.NotFound();
        ctx.Response.Headers.CacheControl="public, max-age=300";
        return Results.Stream(typeof(Input).Assembly.GetManifestResourceStream(file)!,
            file=="booking.js"?"text/javascript; charset=utf-8":"text/css; charset=utf-8");
    }
    var challenge=cfg.GetValue("Public:Challenge",true);
    var site=challenge?cfg["Public:TurnstileSiteKey"]:"";
    if(challenge && string.IsNullOrWhiteSpace(site))return Results.StatusCode(503);
    ctx.Response.Headers.CacheControl="no-store";
    ctx.Response.Headers["Referrer-Policy"]="no-referrer";
    ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; object-src 'none'; form-action 'self'; img-src 'self' https://images.unsplash.com; base-uri 'none'; frame-ancestors 'self'; script-src 'self' https://challenges.cloudflare.com; frame-src https://challenges.cloudflare.com";
    return Results.Content($"""
        <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <title>Book your stay</title><link rel="stylesheet" href="/guest/booking.css"></head>
        <body><main id="booking" data-site="{System.Net.WebUtility.HtmlEncode(site)}"></main>
        <script type="module" src="/guest/booking.js"></script></body></html>
        ""","text/html; charset=utf-8");
}

static async Task<IResult> Handle(HttpContext ctx,IHttpClientFactory clients,string operation)
{
    var cfg=ctx.RequestServices.GetRequiredService<IConfiguration>();
    var req=ctx.Request;
    ctx.Response.Headers.CacheControl="no-store";
    var domain=cfg["Public:Domain"];
    if(!cfg.GetValue<bool>("Public:Enabled") || !req.IsHttps || string.IsNullOrWhiteSpace(domain)
        || !string.Equals(req.Host.Host,domain,StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
    var key=req.Headers["Idempotency-Key"].ToString();
    if(!Contract.ValidKey(key)||!req.HasJsonContentType())return Results.BadRequest();
    using var limit=CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
    limit.CancelAfter(TimeSpan.FromSeconds(14));
    var ct=limit.Token;
    try
    {
        var input=await req.ReadFromJsonAsync<Input>(Contract.Json,ct);
        if(input==null)return Results.BadRequest();
        if(operation is "quotes" or "holds" or "verification" or "booking-requests" &&
           cfg.GetValue("Public:Challenge",true))
        {
            if(string.IsNullOrEmpty(cfg["Public:TurnstileSecret"])||string.IsNullOrEmpty(input.Challenge))return Results.StatusCode(403);
            using var response=await clients.CreateClient("challenge").PostAsync(
                "https://challenges.cloudflare.com/turnstile/v0/siteverify",
                new FormUrlEncodedContent(new Dictionary<string,string>{{"secret",cfg["Public:TurnstileSecret"]!},{"response",input.Challenge}}),ct);
            var proof=await response.Content.ReadFromJsonAsync<Proof>(ct);
            if(proof?.Success!=true || proof.Hostname!=domain)return Results.StatusCode(403);
        }
        var body=JsonSerializer.Serialize(new Command(operation,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Convert.FromHexString(key))),input.Stay,input.Guest,input.Version,input.Code),Contract.Json);
        if(body.Length>4000)return Results.BadRequest();
        await using var connection=new SqlConnection(cfg.GetConnectionString("BookingApi"));
        await connection.OpenAsync(ct);
        using var command=new SqlCommand("dbo.PublicBooking",connection){CommandType=CommandType.StoredProcedure};
        command.Parameters.AddWithValue("@Domain",domain);
        command.Parameters.AddWithValue("@Ticket",Guid.NewGuid());
        var payload=command.Parameters.Add("@Body",SqlDbType.NVarChar,-1);
        payload.Value=body;
        for(int i=0;i<30;i++)
        {
            if(await command.ExecuteScalarAsync(ct) is string json)
            {
                var response=JsonSerializer.Deserialize<Reply>(json,Contract.Json)!;
                return Results.Json(response.Data,statusCode:response.Status);
            }
            payload.Value=DBNull.Value;
            await Task.Delay(Math.Min(400,80+i*50),ct);
        }
    }
    catch(JsonException){return Results.BadRequest();}
    catch(BadHttpRequestException e){return Results.StatusCode(e.StatusCode);}
    catch(Exception e){ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Direct").LogWarning("Booking unavailable {Type}",e.GetType().Name);}
    return Results.StatusCode(503);
}
record Input(Selection? Stay=null,Visitor? Guest=null,int Version=0,string? Code=null,string? Challenge=null);
record Proof(bool Success,string Hostname);

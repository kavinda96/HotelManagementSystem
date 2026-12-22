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
app.UseRateLimiter();
foreach(var route in Contract.Routes)
    app.MapPost("/api/public/v1/"+route,(HttpContext ctx,IHttpClientFactory clients)=>Handle(ctx,clients,route));
app.Run();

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

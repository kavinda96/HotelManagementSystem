using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.RegularExpressions;

namespace RazorPagesMovie.Services;

internal sealed record StaffAddress(Guid TenantId, Guid HotelId);

// One request, one server-resolved address. Never derive a database key from a label.
internal sealed class StaffDomains(RequestDelegate next, IConfiguration config, ILogger<StaffDomains> log)
{
    const string Root = "keeper.lk";
    const string TicketHost = "keeper.origin";
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin","api","app","support","status","docs","mail","notify","www","smtp","imap","pop","pop3",
        "autodiscover","autoconfig","webmail","asuid","ns1","ns2","ftp","localhost","booking"
    };

    internal static string? Slug(string host)
    {
        if (!host.EndsWith("." + Root, StringComparison.OrdinalIgnoreCase)) return null;
        var label = host[..^(Root.Length + 1)];
        if (!Regex.IsMatch(label, @"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z") ||
            label.StartsWith("xn--",StringComparison.OrdinalIgnoreCase) || Reserved.Contains(label)) return null;
        return label.ToLowerInvariant();
    }

    internal static void Configure(WebApplicationBuilder builder)
    {
        var legacy = builder.Configuration["AllowedHosts"]!;
        if (legacy.Equals(Root,StringComparison.OrdinalIgnoreCase) || legacy.EndsWith("." + Root,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Keep the existing independent staff hostname.");
        builder.Services.PostConfigure<HostFilteringOptions>(o => {
            o.AllowedHosts = [legacy,Root,"*."+Root];
            o.AllowEmptyHosts = false;
        });
        builder.Services.AddAntiforgery(o => {
            o.Cookie.Name="__Host-KeeperCsrf";
            o.Cookie.SecurePolicy=CookieSecurePolicy.Always;
            o.Cookie.Path="/";
        });
        builder.Services.Configure<SessionOptions>(o => {
            o.Cookie.Name="__Host-KeeperSession";
            o.Cookie.SecurePolicy=CookieSecurePolicy.Always;
            o.Cookie.Path="/";
        });
        builder.Services.PostConfigureAll<CookieAuthenticationOptions>(o => {
            o.Cookie.Name="__Host-"+o.Cookie.Name;
            o.Cookie.Path="/";
            o.Cookie.Domain=null;
            o.Cookie.HttpOnly=true;
            o.Cookie.SecurePolicy=CookieSecurePolicy.Always;
            o.Cookie.SameSite=SameSiteMode.Lax;
            var signing=o.Events.OnSigningIn;
            var validate=o.Events.OnValidatePrincipal;
            o.Events.OnSigningIn=async ctx=>{
                await signing(ctx);
                ctx.Properties.Items[TicketHost]=ctx.Request.Host.Host.ToLowerInvariant();
            };
            o.Events.OnValidatePrincipal=async ctx=>{
                if(!ctx.Properties.Items.TryGetValue(TicketHost,out var origin) ||
                    !string.Equals(origin,ctx.Request.Host.Host,StringComparison.OrdinalIgnoreCase)){
                    ctx.RejectPrincipal();
                    return;
                }
                await validate(ctx);
            };
        });
    }

    public async Task InvokeAsync(HttpContext http,RazorPagesMovieContext db)
    {
        var host=(http.Request.Host.Value ?? string.Empty).ToLowerInvariant();
        if(host.EndsWith(":443",StringComparison.Ordinal)) host=host[..^4];
        http.Response.Headers.CacheControl="no-store";
        if(host=="www."+Root){
            http.Response.Redirect("https://keeper.lk/",permanent:true);
            return;
        }
        if(host==Root){
            if(http.Request.Path!="/" || !(HttpMethods.IsGet(http.Request.Method)||HttpMethods.IsHead(http.Request.Method))){
                http.Response.StatusCode=404;
                return;
            }
            http.Response.ContentType="text/html; charset=utf-8";
            http.Response.Headers.ContentSecurityPolicy="default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'";
            await http.Response.WriteAsync("""
                <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
                <title>KEEPER · Hotel management</title>
                <style>body{margin:0;display:grid;place-items:center;min-height:100svh;background:linear-gradient(125deg,#211431,#452454);color:white;font:1.15rem/1.6 system-ui}main{padding:8vw;max-width:42rem}b{letter-spacing:.38em;color:#ffc394}h1{font-size:clamp(2.4rem,6vw,4.7rem);line-height:1.06;letter-spacing:-.05em}p{color:#eedff8}</style>
                <main><b>KEEPER</b><h1>From first booking to final checkout.</h1><p>Manage reservations, rooms and guest billing in one hotel workspace.</p>
                <p>Hotel staff can sign in using the private address provided by their manager.</p></main></html>
                """);
            return;
        }
        db.DomainRouting=true;
        if(string.Equals(host,config["AllowedHosts"],StringComparison.OrdinalIgnoreCase)){
            await next(http);
            return;
        }
        var slug=Slug(host);
        if(slug==null){http.Response.StatusCode=404;return;}
        var address=await db.Database.SqlQuery<StaffAddress>($"""
            SELECT TenantId,HotelId FROM dbo.KeeperStaffDomains
            WHERE Slug={slug} AND Active=1 AND Retired=0
            """).SingleOrDefaultAsync(http.RequestAborted);
        if(address==null){http.Response.StatusCode=404;return;}
        db.Address=address;
        using var scope=log.BeginScope("Tenant {TenantId} Hotel {HotelId}",address.TenantId,address.HotelId);
        await next(http);
    }
}

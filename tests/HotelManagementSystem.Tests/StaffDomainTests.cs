using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using Xunit;

public class StaffDomainTests
{
    [Theory]
    [InlineData("BLUESKY.keeper.LK","bluesky")]
    [InlineData("ritas.keeper.lk","ritas")]
    [InlineData("a-1.keeper.lk","a-1")]
    [InlineData("xn--abc.keeper.lk",null)]
    [InlineData("one.two.keeper.lk",null)]
    [InlineData("a.keeper.lk.",null)]
    [InlineData("a.keeper.lk.evil.invalid",null)]
    [InlineData("-a.keeper.lk",null)]
    [InlineData("a-.keeper.lk",null)]
    [InlineData("a_.keeper.lk",null)]
    [InlineData("api.keeper.lk",null)]
    [InlineData("MAIL.keeper.lk",null)]
    public void OneAsciiLabel(string host,string? expected)=>Assert.Equal(expected,StaffDomains.Slug(host));

    static RazorPagesMovieContext Db()=>new(new DbContextOptionsBuilder<RazorPagesMovieContext>().Options);

    [Fact] public async Task CopiedTicketIsRejectedAtOtherOrigin()
    {
        var builder=WebApplication.CreateBuilder();
        builder.Configuration["AllowedHosts"]="staff.example.invalid";
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddAuthentication("fixture").AddCookie("fixture");
        StaffDomains.Configure(builder);
        await using var app=builder.Build();
        static DefaultHttpContext Context(IServiceProvider services,string host){
            var c=new DefaultHttpContext {RequestServices=services};
            c.Request.Scheme="https";
            c.Request.Host=new HostString(host);
            return c;
        }
        using var signIn=app.Services.CreateScope();
        var first=Context(signIn.ServiceProvider,"one.keeper.lk");
        await first.SignInAsync("fixture",new ClaimsPrincipal(new ClaimsIdentity(
            new[]{new Claim(ClaimTypes.NameIdentifier,"fixture-user")},"fixture")));
        var header=first.Response.Headers.SetCookie.Single()!;
        Assert.StartsWith("__Host-",header);
        Assert.DoesNotContain("domain=",header.ToLowerInvariant());
        Assert.Contains("secure",header.ToLowerInvariant());
        Assert.Contains("httponly",header.ToLowerInvariant());
        foreach(var host in new[]{"one.keeper.lk","two.keeper.lk","staff.example.invalid"}){
            using var request=app.Services.CreateScope();
            var replay=Context(request.ServiceProvider,host);
            replay.Request.Headers.Cookie=header.Split(';')[0];
            Assert.Equal(host=="one.keeper.lk",(await replay.AuthenticateAsync("fixture")).Succeeded);
        }
    }

    [Fact] public async Task BothOwnershipKeysMustMatch()
    {
        using var db=Db();
        var t=Guid.NewGuid();
        var h=Guid.NewGuid();
        db.DomainRouting=true;
        db.Address=new(t,h);
        Assert.True(await db.AllowsAddress(t,h,default));
        Assert.False(await db.AllowsAddress(t,Guid.NewGuid(),default));
        Assert.False(await db.AllowsAddress(Guid.NewGuid(),h,default));
        Assert.Null(StaffDomains.Slug(new string('a',64)+".keeper.lk"));
    }

    [Theory]
    [InlineData("keeper.lk","/",200)]
    [InlineData("keeper.lk","/Billing",404)]
    [InlineData("www.keeper.lk","/Login",301)]
    [InlineData("support.keeper.lk","/",404)]
    [InlineData("external.invalid","/",404)]
    [InlineData("staff.example.invalid","/",204)]
    public async Task FixedRoutesIgnoreForwardedHost(string host,string path,int expected)
    {
        using var db=Db();
        var context=new DefaultHttpContext();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"AllowedHosts","staff.example.invalid"}}).Build();
        context.Request.Host=new HostString(host);
        context.Request.Path=path;
        context.Request.Method="GET";
        context.Request.Headers["X-Forwarded-Host"]="bluesky.keeper.lk";
        var router=new StaffDomains(c=>{c.Response.StatusCode=204;return Task.CompletedTask;},config,NullLogger<StaffDomains>.Instance);
        await router.InvokeAsync(context,db);
        Assert.Equal(expected,context.Response.StatusCode);
        if(expected==301)Assert.Equal("https://keeper.lk/",context.Response.Headers.Location.ToString());
    }
}

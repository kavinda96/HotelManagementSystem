using System.Buffers.Binary;
using System.Security.Cryptography;
using Keeper.Provisioning;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using Xunit;
using RazorPagesMovie.Services;
using System.Security.Claims;

namespace OwnerChecks;

public class OwnerTests
{
    [Fact]
    public async Task FirstOwnerIsAtomicScopedAndRecoverable()
    {
        if (!OperatingSystem.IsWindows()) return;
        string dbName="KeeperOwnerTest"+Guid.NewGuid().ToString("N");
        await using var provider=Owner.Services($@"Server=(localdb)\MSSQLLocalDB;Database={dbName};Integrated Security=true;TrustServerCertificate=true");
        await using var setup=provider.CreateAsyncScope();
        var db=setup.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        try
        {
            await db.Database.MigrateAsync();
            var a=Guid.NewGuid();
            var b=Guid.NewGuid();
            var h=Guid.NewGuid();
            var other=Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.Tenants(Id,Code,Name) VALUES({a},'TESTA','A'),({b},'TESTB','B');
                INSERT dbo.Hotels(Id,TenantId,Code,Name,TimeZoneId)
                VALUES({h},{a},'ONE','First','Asia/Colombo'),({other},{b},'TWO','Second','Asia/Colombo');
                """);
            var target=await Owner.Find(db,"TESTA","ONE");
            await Assert.ThrowsAsync<InvalidOperationException>(()=>Owner.Find(db,"TESTB","ONE"));
            const string key="GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
            var password=Guid.NewGuid().ToString("N")+"!Ab1";
            async Task<string[]> Run(Target t,string otp,string email="owner@example.invalid")
            {
                await using var scope=provider.CreateAsyncScope();
                return await Owner.Enrol(scope.ServiceProvider,t,"TESTA","ONE",email,password,key,otp);
            }
            await Assert.ThrowsAsync<InvalidOperationException>(()=>Run(target with { Tenant=b },"bad"));
            await Assert.ThrowsAsync<CodeRejectedException>(()=>Run(target,"invalid"));
            Assert.False(await db.Users.AnyAsync());
            Assert.False(await db.UserTokens.AnyAsync());
            var wrong = Otp()=="000000" ? "999999" : "000000";
            var attempts=0;
            var codes=await Enrolment.Verify(_=>++attempts==1?wrong:Otp(),_=>{},otp=>Run(target,otp));
            Assert.NotNull(codes);
            Assert.Equal(2,attempts);
            Assert.Equal(10,codes.Distinct().Count());
            await Assert.ThrowsAnyAsync<Exception>(()=>Run(target,Otp(),"another@example.invalid"));
            var user=await db.Users.SingleAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(()=>StaffProduction.CheckDirectory(db));
            await using (var second = provider.CreateAsyncScope())
            {
                var secondTarget=await Owner.Find(db,"TESTB","TWO");
                await Owner.Enrol(second.ServiceProvider,secondTarget,"TESTB","TWO","other@example.invalid",password,key,Otp());
            }
            await StaffProduction.CheckDirectory(db);
            await using (var signin = provider.CreateAsyncScope())
            {
                var context=signin.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                context.RequirePropertyScope();
                var identity=new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier,user.Id) },"Test");
                Assert.True(await context.ResolvePropertyScopeAsync(new ClaimsPrincipal(identity),CancellationToken.None));
                Assert.Equal(h,context.ActiveHotelId);
                Assert.True(context.Rights!.Owner);
            }
            var manager=setup.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True(await manager.CheckPasswordAsync(user,password));
            Assert.True(user.TwoFactorEnabled);
            Assert.True(await manager.VerifyTwoFactorTokenAsync(user,TokenOptions.DefaultAuthenticatorProvider,Otp()));
            Assert.True((await manager.RedeemTwoFactorRecoveryCodeAsync(user,codes[0])).Succeeded);
            Assert.False((await manager.RedeemTwoFactorRecoveryCodeAsync(user,codes[0])).Succeeded);
            Assert.Equal(h.ToString(),(await db.UserClaims.SingleAsync(x=>x.UserId==user.Id && x.ClaimType=="hotel:owner")).ClaimValue);
            var secondUser=await db.Users.SingleAsync(x=>x.Id!=user.Id);
            Assert.Equal(other.ToString(),(await db.UserClaims.SingleAsync(x=>x.UserId==secondUser.Id && x.ClaimType=="hotel:owner")).ClaimValue);
            Assert.Equal(1,await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM dbo.HotelMemberships m
                JOIN dbo.StaffHistory s ON m.HotelId=s.HotelId AND m.UserId=s.Subject
                JOIN dbo.StaffControl c ON c.HotelId=m.HotelId
                WHERE m.TenantId={a} AND m.HotelId={h} AND m.IsActive=1
                """).SingleAsync());
            Assert.Equal(0,await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM dbo.HotelMemberships WHERE TenantId={b} AND UserId={user.Id}
                """).SingleAsync());
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    static string Otp()
    {
        var counter=new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter,DateTimeOffset.UtcNow.ToUnixTimeSeconds()/30);
        var hash=HMACSHA1.HashData("12345678901234567890"u8,counter);
        return ((BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(hash[^1]&15))&int.MaxValue)%1000000).ToString("D6");
    }
}

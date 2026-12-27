using System.Data;
using System.Text.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace Keeper.Provisioning;

internal sealed record Target(Guid Tenant, Guid Hotel, string Name);

internal static class Owner
{
    internal static ServiceProvider Services(string connection)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RazorPagesMovieContext>(o => o.UseSqlServer(connection));
        services.AddIdentityCore<ApplicationUser>(o =>
        {
            o.User.RequireUniqueEmail = true;
            o.Password.RequiredLength = 16;
        }).AddRoles<IdentityRole>()
          .AddEntityFrameworkStores<RazorPagesMovieContext>()
          .AddTokenProvider<AuthenticatorTokenProvider<ApplicationUser>>(TokenOptions.DefaultAuthenticatorProvider);
        return services.BuildServiceProvider(true);
    }

    internal static async Task<Target> Find(RazorPagesMovieContext db, string tenant, string hotel)
    {
        var target = await db.Database.SqlQuery<Target>($"""
            SELECT t.Id Tenant, h.Id Hotel, h.Name
            FROM dbo.Tenants t JOIN dbo.Hotels h ON h.TenantId=t.Id
            WHERE t.Code={tenant} AND h.Code={hotel}
            """).SingleAsync();
        return target;
    }

    internal static async Task<string[]> Enrol(IServiceProvider scope, Target expected,
        string tenant, string hotel, string email, string password, string key, string code)
    {
        var db = scope.GetRequiredService<RazorPagesMovieContext>();
        var users = scope.GetRequiredService<UserManager<ApplicationUser>>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var target = await Find(db, tenant, hotel);
        if (target != expected) throw new InvalidOperationException("Target changed");
        var id = target.Hotel;
        var tid = target.Tenant;
        var grant = id.ToString("D");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF EXISTS(SELECT 1 FROM dbo.StaffControl WITH(UPDLOCK,HOLDLOCK) WHERE HotelId={id})
              OR EXISTS(SELECT 1 FROM dbo.HotelMemberships WITH(UPDLOCK,HOLDLOCK) WHERE HotelId={id})
              OR EXISTS(SELECT 1 FROM dbo.AspNetUserClaims WHERE ClaimValue={grant}
                        AND ClaimType IN ('hotel:owner','hotel:managed'))
              OR EXISTS(SELECT 1 FROM dbo.StaffHistory WHERE HotelId={id})
                THROW 51001,'Property is already managed or has prior staff.',1;
            """);
        var next = await db.Database.SqlQueryRaw<int>(
            "SELECT ISNULL(MAX(SecondaryUserId),0)+1 AS [Value] FROM dbo.AspNetUsers WITH(UPDLOCK,HOLDLOCK)").SingleAsync();
        var user = new ApplicationUser { UserName=email, Email=email, SecondaryUserId=next };
        Check(await users.CreateAsync(user,password));
        var store = (IUserAuthenticatorKeyStore<ApplicationUser>)scope.GetRequiredService<IUserStore<ApplicationUser>>();
        await store.SetAuthenticatorKeyAsync(user,key,CancellationToken.None);
        Check(await users.UpdateAsync(user));
        if (!await users.VerifyTwoFactorTokenAsync(user,TokenOptions.DefaultAuthenticatorProvider,code))
            throw new InvalidOperationException("Invalid MFA");
        Check(await users.SetTwoFactorEnabledAsync(user,true));
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user,10))?.ToArray();
        if (codes?.Length != 10) throw new InvalidOperationException("Recovery codes missing");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.HotelMemberships(TenantId,HotelId,UserId,IsActive)
                VALUES({tid},{id},{user.Id},1);
            """);
        Check(await users.AddClaimsAsync(user,new[] {
            new Claim("hotel:manage",grant), new Claim("hotel:managed",grant), new Claim("hotel:owner",grant)
        }));
        // StaffStore.Load requires both settings documents when a directory exists.
        var defaults = new StaffStore(db).State;
        var mail = JsonSerializer.Serialize(defaults.Mail);
        var terms = JsonSerializer.Serialize(defaults.Terms);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF NOT EXISTS (SELECT 1 FROM dbo.HotelEmailSettings WHERE TenantId={tid} AND HotelId={id})
                INSERT dbo.HotelEmailSettings(TenantId,HotelId,Document) VALUES({tid},{id},{mail});
            IF NOT EXISTS (SELECT 1 FROM dbo.CancellationPolicies WHERE TenantId={tid} AND HotelId={id})
                INSERT dbo.CancellationPolicies(TenantId,HotelId,Document) VALUES({tid},{id},{terms});
            INSERT dbo.StaffControl(HotelId,TenantId,Revision,Document)
                VALUES({id},{tid},1,NCHAR(123)+NCHAR(125));
            INSERT dbo.StaffHistory(TenantId,HotelId,Actor,EventName,Subject,Reason)
                VALUES({tid},{id},ORIGINAL_LOGIN(),'Provisioned owner',{user.Id},'First owner with verified authenticator');
            """);
        await tx.CommitAsync();
        return codes;
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException("Identity operation refused");
    }
}

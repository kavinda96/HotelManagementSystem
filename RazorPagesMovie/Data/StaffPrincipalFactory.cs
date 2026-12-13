using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Data;

// Authentication method is session evidence, never a durable user or role grant.
public sealed class StaffPrincipalFactory(UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(users, roles, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        foreach (var claim in identity.FindAll("amr").ToArray()) identity.RemoveClaim(claim);
        return identity;
    }

    public static Task Refresh(SecurityStampRefreshingPrincipalContext context)
    {
        if (context.CurrentPrincipal?.HasClaim("amr", "mfa") == true &&
            context.NewPrincipal?.Identity is ClaimsIdentity identity &&
            context.CurrentPrincipal.FindFirstValue(ClaimTypes.NameIdentifier) is { } id &&
            id == context.NewPrincipal.FindFirstValue(ClaimTypes.NameIdentifier))
            identity.AddClaim(new Claim("amr", "mfa"));
        return Task.CompletedTask;
    }
}

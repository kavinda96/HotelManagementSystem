using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace RazorPagesMovie.Data;

public sealed class PropertyReservationScopeMiddleware(RequestDelegate next, bool scoped = true)
{
    public async Task InvokeAsync(HttpContext http, RazorPagesMovieContext database)
    {
        if (scoped) database.RequirePropertyScope();
        var page = http.GetRouteValue("page") as string;
        var area = http.GetRouteValue("area") as string;
        var identity = area == "Identity";
        if (identity && page is "/Account/Login" or "/Account/Logout" or "/Account/AccessDenied" or
            "/Account/LoginWith2fa" or "/Account/LoginWithRecoveryCode" or "/Account/Lockout" or
            "/Account/Manage/EnableAuthenticator" or "/Account/Manage/ShowRecoveryCodes")
        {
            await next(http);
            return;
        }

        var id = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (http.User.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(id))
        {
            http.Response.StatusCode = 403;
            return;
        }

        database.Actor = id;
        var admin = http.User.IsInRole("Admin");
        if (scoped)
        {
            if (!await database.ResolvePropertyScopeAsync(http.User, http.RequestAborted))
            {
                http.Response.StatusCode = 403;
                return;
            }
        }
        else
        {
            database.Access = admin ? StaffAccess.Manager :
                http.User.HasClaim("legacy:desk", "true") ? StaffAccess.Desk : StaffAccess.None;
        }

        var user = await database.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(u => new { u.TwoFactorEnabled, u.LockoutEnabled, u.LockoutEnd })
            .SingleOrDefaultAsync(http.RequestAborted);
        if (user == null || user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow)
        {
            http.Response.StatusCode = 403;
            return;
        }

        if ((admin || StaffPolicy.Privileged(database.Access)) &&
            (!user.TwoFactorEnabled || !http.User.HasClaim("amr", "mfa")))
        {
            if (HttpMethods.IsGet(http.Request.Method))
                http.Response.Redirect(user.TwoFactorEnabled ? "/Identity/Account/Login" :
                    "/Identity/Account/Manage/EnableAuthenticator");
            else http.Response.StatusCode = 403;
            return;
        }

        var provisioning = !scoped && admin && (identity && page == "/Account/Register" ||
            string.IsNullOrEmpty(area) && page == "/UserManagement/Index");
        if (!provisioning && (!string.IsNullOrEmpty(area) || !StaffPolicy.Allows(database.Access, page)))
        {
            if (string.IsNullOrEmpty(area) && page == "/Homepage/Index" && HttpMethods.IsGet(http.Request.Method)
                && StaffPolicy.Allows(database.Access, "/Reserve/Index"))
                http.Response.Redirect("/Reserve");
            else http.Response.StatusCode = 403;
            return;
        }
        await next(http);
    }
}

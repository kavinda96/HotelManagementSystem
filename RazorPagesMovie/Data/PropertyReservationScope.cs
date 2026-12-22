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
        if(scoped && string.IsNullOrEmpty(area) && page=="/Join" && http.User.Identity?.IsAuthenticated==true && HttpMethods.IsGet(http.Request.Method))
        {
            if (KeeperScreen.IsDocument(http.Request))
            {
                await KeeperScreen.Write(http, 200, joining: true);
                return;
            }
            http.Response.ContentType="text/plain; charset=utf-8";
            await http.Response.WriteAsync("You are signed in. Sign out or open a private browser window to activate a different staff account.");
            return;
        }
        if(scoped && string.IsNullOrEmpty(area) && page=="/Join" && http.User.Identity?.IsAuthenticated!=true)
        {
            await next(http);
            return;
        }
        if(scoped && identity && page=="/Account/Logout" && http.User.Identity?.IsAuthenticated==true &&
            Guid.TryParse(http.User.FindFirstValue("keeper.session"),out var session) &&
            await database.ResolvePropertyScopeAsync(http.User,http.RequestAborted) && database.Staff is { } staff)
        {
            database.Actor=http.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            await next(http);
            if(http.Response.StatusCode<400)
                await staff.SignOut(session);
            return;
        }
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
            if (http.RequestAborted.IsCancellationRequested) return;
            bool resolved;
            try
            {
                resolved = await database.ResolvePropertyScopeAsync(http.User, http.RequestAborted);
            }
            catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
            {
                return;
            }
            catch (Microsoft.Data.SqlClient.SqlException error) when (http.RequestAborted.IsCancellationRequested &&
                error.Number == 0 && error.Message.Contains("Operation cancelled by user",StringComparison.OrdinalIgnoreCase))
            {
                // SqlClient can surface an HTTP disconnect during this read as a SQL cancellation.
                // Never authorise a cancelled lookup or hide failures on an active request.
                http.RequestServices.GetService<ILogger<PropertyReservationScopeMiddleware>>()?
                    .LogDebug(error,"Request cancelled during property membership lookup");
                return;
            }
            if (http.RequestAborted.IsCancellationRequested) return;
            if (!resolved)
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

        if ((admin || database.Rights?.RequiresMfa==true || StaffPolicy.Privileged(database.Access)) &&
            (!user.TwoFactorEnabled || !http.User.HasClaim("amr", "mfa")))
        {
            if (HttpMethods.IsGet(http.Request.Method))
                http.Response.Redirect(user.TwoFactorEnabled ? "/Identity/Account/Login" :
                    "/Identity/Account/Manage/EnableAuthenticator");
            else http.Response.StatusCode = 403;
            return;
        }

        if(database.Rights is { } rights)
        {
            if(!await database.Staff!.Session(http.User,http.RequestServices.GetRequiredService<IConfiguration>().GetValue("StaffSession:IdleMinutes",60)))
            {
                http.Response.StatusCode=403;
                return;
            }
            if(page=="/Homepage/Index" && !rights.Page(page))
            {
                var target=new[]{"/Reserve/Index","/Reserve/Care","/Finance","/Billing/Index","/Calender/CalenderView","/Availability/Index","/Staff","/Catalogue","/TypeRates","/Reserve/Create","/Reserve/Guests","/PropertySettings"}.FirstOrDefault(rights.Page);
                if(target!=null && HttpMethods.IsGet(http.Request.Method)){http.Response.Redirect(target);return;}
            }
            database.Access=rights.ForPage(page);
        }
        var provisioning = !scoped && admin && (identity && page == "/Account/Register" ||
            string.IsNullOrEmpty(area) && page == "/UserManagement/Index");
        if (!provisioning && (!string.IsNullOrEmpty(area) || page==null || !database.CanVisit(page) || !StaffPolicy.Allows(database.Access, page)))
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

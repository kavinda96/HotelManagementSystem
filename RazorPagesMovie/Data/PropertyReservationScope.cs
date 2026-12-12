namespace RazorPagesMovie.Data;

public sealed class PropertyReservationScopeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, RazorPagesMovieContext database)
    {
        database.RequirePropertyScope();

        if (http.GetRouteValue("area") is "Identity" &&
            http.GetRouteValue("page") is "/Account/Login" or "/Account/Logout" or "/Account/AccessDenied")
        {
            await next(http);
            return;
        }

        var page = http.GetRouteValue("page") as string;
        var admin = page == "/PropertySettings" || page?.Split('/') is
            ["", "Rooms" or "FoodData" or "BeverageData" or "ThirdParty", "Index" or "Create" or "Edit" or "Details" or "Delete"];
        if (http.GetRouteValue("area") is string { Length: > 0 } ||
            !admin && page is not ("/Reserve/Index" or "/Reserve/Create" or "/Reserve/Edit" or
            "/Reserve/Delete" or "/Reserve/Details" or "/Availability/Index" or
            "/Billing/Index" or "/Homepage/Index" or "/Calender/CalenderView" or "/Finalized/Index") ||
            !await database.ResolvePropertyScopeAsync(http.User, http.RequestAborted) ||
            admin && !database.CanManageProperty)
        {
            http.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await next(http);
    }
}

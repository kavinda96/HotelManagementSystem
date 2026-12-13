using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace RazorPagesMovie.Data;

[Flags]
public enum StaffAccess { None = 0, Desk = 1, Cashier = 2, Finance = 4, Manager = 8 }

public static class StaffPolicy
{
    public static StaffAccess Grants(IEnumerable<string> claims) =>
        claims.Aggregate(StaffAccess.None, (access, claim) => access | (claim switch
        {
            "hotel:manage" => StaffAccess.Manager,
            "hotel:desk" => StaffAccess.Desk,
            "hotel:cashier" => StaffAccess.Cashier,
            "hotel:finance" => StaffAccess.Finance,
            _ => StaffAccess.None
        }));

    public static bool Privileged(StaffAccess access) =>
        (access & (StaffAccess.Manager | StaffAccess.Cashier | StaffAccess.Finance)) != 0;

    public static bool Allows(StaffAccess access, string? page)
    {
        var required = page switch
        {
            "/Homepage/Index" or "/Finalized/Index" => StaffAccess.Finance,
            "/Reserve/Index" or "/Reserve/Details" => StaffAccess.Desk | StaffAccess.Cashier,
            "/Reserve/Create" or "/Reserve/Edit" or "/Reserve/Delete" or
                "/Availability/Index" or "/Calender/CalenderView" => StaffAccess.Desk,
            "/Billing/Index" => StaffAccess.Cashier,
            "/PropertySettings" => StaffAccess.Manager,
            _ when page?.Split('/') is ["", "Rooms" or "FoodData" or "BeverageData" or "ThirdParty",
                "Index" or "Create" or "Edit" or "Details" or "Delete"] => StaffAccess.Manager,
            _ => StaffAccess.None
        };
        return required != StaffAccess.None && (access & (required | StaffAccess.Manager)) != 0;
    }

    public static bool Billing(StaffAccess access, string? method) => method switch
    {
        "OnGetAsync" or "OnGetNotesAsync" or "OnGetFoodItems" or "OnGetBeverageItems" or
        "OnPostAsync" or "OnPostAddAdditionalChargesAsync" or "OnPostAddNoteAsync" or
        "OnPostCheckInAsync" or "OnPostCheckOutAsync" or "OnPostBillFinalizedAsync"
            => (access & (StaffAccess.Manager | StaffAccess.Cashier)) != 0,
        "OnPostDeletedddAsync" or "OnPostDiscountAsync" or "OnPostEditCheckoutDateAsync" or
        "OnPostSendEmailWithPDF" => access.HasFlag(StaffAccess.Manager),
        _ => false
    };
}

// Use the handler selected by Razor, never a client-supplied permission or handler name.
public sealed class BillingAuthorization : IPageFilter
{
    public void OnPageHandlerSelected(PageHandlerSelectedContext context) { }
    public void OnPageHandlerExecuted(PageHandlerExecutedContext context) { }
    public void OnPageHandlerExecuting(PageHandlerExecutingContext context)
    {
        if (context.ActionDescriptor.ViewEnginePath != "/Billing/Index") return;
        var db = context.HttpContext.RequestServices.GetRequiredService<RazorPagesMovieContext>();
        if (!StaffPolicy.Billing(db.Access, context.HandlerMethod?.MethodInfo.Name))
            context.Result = new StatusCodeResult(403);
    }
}

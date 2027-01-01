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
            "/BookingRequests" => StaffAccess.Desk,
            "/Reserve/Index" or "/Reserve/Details" => StaffAccess.Desk | StaffAccess.Cashier,
            "/Reserve/Mixed" or "/Reserve/Care" or "/Reserve/Guests" or "/Reserve/Holds" or "/Reserve/Tentative" or "/Reserve/Builder" or "/Reserve/Create" or "/Reserve/Edit" or "/Reserve/Delete" or
                "/Catalogue" or "/Availability/Index" or "/Calender/CalenderView" => StaffAccess.Desk,
            "/Billing/Index" => StaffAccess.Cashier,
            "/Stock" or "/Expenses" or "/Reports" or "/Staff" or "/AuditRecovery" => StaffAccess.Manager,
            "/Transactions" => StaffAccess.Finance,
            "/Finance" => StaffAccess.Cashier | StaffAccess.Finance,
            "/Accommodation/Occupancy" or "/Accommodation/Legacy" or "/Accommodation/Types" or "/Accommodation/Edit" or "/Accommodation/Create" or "/Accommodation/Units" or "/Accommodation/Facilities" or "/Reserve/Amend" or "/Reserve/Agreements" or "/Reserve/Blocks" or "/Reserve/Day" or "/Occasions" or "/TypeRates" or "/RatePlans" or "/Inventory" or "/PropertySettings" => StaffAccess.Manager,
            _ when page?.Split('/') is ["", "FoodData" or "BeverageData" or "ThirdParty",
                "Index" or "Create" or "Edit" or "Details" or "Delete"] => StaffAccess.Manager,
            _ => StaffAccess.None
        };
        return required != StaffAccess.None && (access & (required | StaffAccess.Manager)) != 0;
    }

    public static bool Billing(StaffAccess access, string? method) => method switch
    {
        "OnPostGuestMailAsync" or "OnPostReassignAsync" or
        "OnGetAsync" or "OnGetNotesAsync" or "OnGetFoodItems" or "OnGetBeverageItems" or
        "OnPostAsync" or "OnPostAddAdditionalChargesAsync" or "OnPostAddNoteAsync" or
        "OnPostSplitTransferAsync" or "OnPostCheckInAsync" or "OnPostCheckOutAsync" or "OnPostBillFinalizedAsync"
            => (access & (StaffAccess.Manager | StaffAccess.Cashier)) != 0,
        "OnPostEarlyCheckInAsync" or "OnPostDeletedddAsync" or "OnPostDiscountAsync" or "OnPostEditCheckoutDateAsync" or
        "OnPostSendEmailWithPDF" => access.HasFlag(StaffAccess.Manager),
        _ => false
    };
}

// Use the handler selected by Razor, never a client-supplied permission or handler name.
public sealed class StaffAuthorization : IPageFilter
{
    public void OnPageHandlerSelected(PageHandlerSelectedContext context) { }
    public void OnPageHandlerExecuted(PageHandlerExecutedContext context) { }
    public void OnPageHandlerExecuting(PageHandlerExecutingContext context)
    {
        var services = context.HttpContext.RequestServices;
        var db = services.GetRequiredService<RazorPagesMovieContext>();
        var method = context.HandlerMethod?.MethodInfo.Name;
        var page = context.ActionDescriptor.ViewEnginePath;
        var audit = services.GetRequiredService<SecurityAudit>();
        audit.Handler = method;
        foreach(var keyName in new[]{"reservationId","ReservationId","sid","stayId","id","room"})
            if (context.HandlerArguments.TryGetValue(keyName,out var targetId) && targetId is int numberId && numberId>0)
            {
                audit.RecordId = numberId;
                break;
            }
        if(db.Rights is { } rights && string.IsNullOrEmpty(context.ActionDescriptor.AreaName))
        {
            var op=context.HandlerArguments.TryGetValue(page=="/Reserve/Tentative"?"action":"operation",out var operation)?operation as string:null;
            if(!rights.Handler(page,method,HttpMethods.IsGet(context.HttpContext.Request.Method),op) ||
                page=="/Reserve/Care" && !rights.Owner && rights.Profile.Rooms is { } rooms &&
                    context.HandlerArguments.TryGetValue("room",out var room) && room is int number && !rooms.Contains(number) ||
                page=="/Reserve/Create" && context.HandlerInstance is Pages.Reserve.CreateModel booking && booking.Received>0 && !rights.Money("Deposit"))
            {
                services.GetRequiredService<SecurityAudit>().Record(db,"handler.denied",method);
                context.Result=new StatusCodeResult(403);
                return;
            }
            if(page=="/Reserve/Guests" && method=="OnPostLinkAsync" && context.HandlerArguments.TryGetValue("remove",out var remove) && remove is true && rights.Has("guest.merge"))
                db.Access=StaffAccess.Manager;
            if(page=="/Billing/Index" && method is "OnPostEarlyCheckInAsync" or "OnPostDiscountAsync" or "OnPostDeletedddAsync" or "OnPostEditCheckoutDateAsync" ||
               page=="/Reserve/Edit" && method is "OnPostReleaseLineAsync" or "OnPostOptimizeAsync" ||
               page=="/Reserve/Guests" && method=="OnPostMergeAsync")
                db.Access=StaffAccess.Manager;
        }
        var allowed = page switch
        {
            "/BookingRequests" => db.Rights?.Has("direct.review")==true && db.RequiresPropertyScope && (method is "OnGetAsync" or "OnPostAsync" || (method is "OnPostSimulateAsync" or "OnPostCustomerAsync") && db.Rights.Has("direct.policy")),
            "/AuditRecovery" => db.RequiresPropertyScope && db.Rights?.RecoveryEnabled==true && method is "OnGetAsync" or "OnPostAsync",
            "/Staff" => db.Rights!=null && db.RequiresPropertyScope,
            "/RatePlans" or "/Inventory" => db.RequiresPropertyScope && db.CanManageProperty && method is "OnGetAsync" or "OnPostAsync",
            "/Catalogue" => db.RequiresPropertyScope &&
                (method == "OnGetAsync" || method == "OnPostAsync" && db.CanManageProperty),
            "/Reports" when method=="OnPostScheduleAsync"=>db.RequiresPropertyScope && db.Rights?.Owner==true,
            "/Reports" or "/Transactions" => db.RequiresPropertyScope && StaffPolicy.Allows(db.Access,page) && method=="OnGetAsync",
            "/Stock" or "/Expenses" => db.RequiresPropertyScope && db.Rights?.Page(page)==true && method is "OnGetAsync" or "OnPostAsync",
            "/Finance" => db.RequiresPropertyScope && StaffPolicy.Allows(db.Access,page) && method is "OnGetAsync" or "OnPostAsync",
            "/Billing/Index" when method=="OnPostVoidTestAsync"=>db.RequiresPropertyScope && db.Rights?.RecoveryEnabled==true,
            "/Billing/Index" => StaffPolicy.Billing(db.Access, method),
            "/Reserve/Edit" when method is "OnPostReleaseLineAsync" or "OnPostOptimizeAsync" =>
                db.RequiresPropertyScope && db.CanManageProperty && StaffPolicy.Allows(db.Access,page),
            "/Reserve/Edit" when method is "OnGetMoveAsync" or "OnPostMoveAsync" => db.RequiresPropertyScope && StaffPolicy.Allows(db.Access,page),
            "/Reserve/Create" when method is "OnPostPriceAsync" or "OnPostVoucherAsync"=>db.RequiresPropertyScope && StaffPolicy.Allows(db.Access,page),
            "/Reserve/Create" when method is "OnPostHoldAsync" or "OnPostReleaseAsync" => true,
            "/Accommodation/Types" or "/Accommodation/Edit" or "/Accommodation/Create" or "/Accommodation/Units" or "/Accommodation/Facilities" or "/Occasions" or "/TypeRates"
                => db.RequiresPropertyScope && db.CanManageProperty && (method == null && HttpMethods.IsGet(context.HttpContext.Request.Method) || method is "OnGet" or "OnGetAsync" or "OnPostAsync" or "OnPostRoomTypeAsync" or "OnPostPreviewAsync"),
            "/Reserve/Create" or "/Reserve/Edit" => method is "OnGetAsync" or "OnPostAsync" or "OnGetAvailableRoomsAsync",
            "/Reserve/Delete" or "/PropertySettings" => method is "OnGetAsync" or "OnPostAsync",
            "/Reserve/Index" when method == "OnGetDrawerAsync" => db.RequiresPropertyScope && db.CanVisit(page),
            "/Reserve/Index" or "/Finalized/Index" => method is "OnGetAsync" or "OnGetThirdPartyHandlerNameAsync",
            "/Reserve/Details" or "/Homepage/Index" or "/Calender/CalenderView" => method == "OnGetAsync",
            "/Availability/Index" => method is "OnGetAvailableRoomsAsync" or "OnGetCombinationsAsync" ||
                method == null && HttpMethods.IsGet(context.HttpContext.Request.Method),
            _ => true // Identity, legacy provisioning and manager-only CRUD have separate page gates.
        };
        services.GetRequiredService<SecurityAudit>().Record(db, allowed ? "handler" : "handler.denied", method);
        if (!allowed) context.Result = new StatusCodeResult(403);
    }
}

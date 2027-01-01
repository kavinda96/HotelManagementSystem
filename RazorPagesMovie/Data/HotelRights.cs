namespace RazorPagesMovie.Data;

public record StaffProfile(string Role,string[] Allow,string[] Deny,DateTime? Until=null,
    int Start=0,int End=24,int Devices=2,bool Mfa=true,DateTime? ExceptionsEnd=null,
    decimal Discount=0,decimal Refund=0,decimal Expense=0,string Currency="LKR",int[]? Rooms=null);
public record Invitation(string Email,string Role,string Digest,DateTime Until);
public record Decision(string Actor,string Action,string Summary,DateTime Until,string? Reviewer=null);
public record ReleaseRequest(Guid Key,string Actor,string Reason,bool Missed,long Revision,DateTime Arrival,DateTime Departure,DateTime RequestedUtc,long Epoch);
public record VoucherRule(int Partner,string Room,string Board,Guid Category,string Meal);
public sealed class StaffDirectory
{
    public Keeper.Direct.HotelSite? WebsiteDraft {get;set;}
    public Keeper.Direct.HotelSite? WebsiteLive {get;set;}
    public Keeper.Direct.HotelSite? WebsitePrevious {get;set;}
    public string? DailyReportTo {get;set;}
    public int DailyReportHour {get;set;}=7;
    public string? WorkspaceLogo {get;set;}
    public string? WorkspaceWelcome {get;set;}
    public List<VoucherRule> VoucherRules {get;set;}=new();
    public bool TestRecovery {get;set;}
    public string SmartRooms {get;set;}="off";
    public string DeskLanguage {get;set;}="en";
    public bool? AutomaticShifts {get;set;}
    public Dictionary<string,string[]> Roles {get;set;}=new();
    public Dictionary<string,StaffProfile> Profiles {get;set;}=new();
    public Dictionary<Guid,Invitation> Invites {get;set;}=new();
    public Dictionary<string,Decision> Decisions {get;set;}=new();
    [System.Text.Json.Serialization.JsonIgnore]
    public HotelMail Mail {get;set;}=new();
    [System.Text.Json.Serialization.JsonIgnore]
    public GuestTerms Terms {get;set;}=new();
    public Dictionary<int,ReleaseQuote> ReleaseQuotes {get;set;}=new();
    public Dictionary<int,ReleaseRequest> Releases {get;set;}=new();
    public long Epoch {get;set;}
    public string[]? Role(string name)=>HotelRights.Templates.GetValueOrDefault(name)??Roles.GetValueOrDefault(name);
}

public sealed class HotelRights
{
    public static readonly string[] Catalogue=("calendar availability reservations create edit move cancel holds groups guest.view guest.edit guest.merge " +
        "bill.view checkin checkout finalize charge void notes discount early dates receipts refund shifts expense finance.read finance.close finance.adjust " +
        "housekeeping inspect inventory stock.view stock.move stock.buy stock.manage rates partners menu reports settings approve occupancy amend day price.external price.negotiate price.increase price.free price.contract price.unlisted price.amend direct.review direct.approve direct.decline direct.revise direct.deposit direct.verify direct.policy").Split(' ');
    public static readonly Dictionary<string,string[]> Templates=new()
    {
        ["Manager"]=Catalogue.Except(["settings","finance.adjust","direct.policy"]).ToArray(),
        ["Front office manager"]="calendar availability reservations create edit move cancel holds groups guest.view guest.edit bill.view checkin checkout finalize charge notes discount early dates receipts shifts housekeeping day".Split(' '),
        ["Receptionist"]="calendar availability reservations create edit move holds guest.view guest.edit bill.view checkin checkout finalize charge notes".Split(' '),
        ["Cashier"]="reservations bill.view checkout finalize charge notes receipts shifts".Split(' '),
        ["Accountant"]="finance.read finance.close bill.view receipts shifts expense".Split(' '),
        ["Housekeeper"]=["housekeeping"],
        ["Housekeeping supervisor"]=["housekeeping","inspect"],
        ["Auditor"]=["reports","finance.read"]
    };
    public bool CanSetLanguage {get;}
    public bool RecoveryEnabled {get;}
    public bool Owner {get;}
    public StaffProfile Profile {get;}
    public HashSet<string> Actions {get;}=new();
    public bool Has(string key)=>Owner || Actions.Contains(key);
    public bool RequiresMfa=>Owner || Profile.Mfa || Actions.Except(["housekeeping","availability","calendar","reservations"]).Any();
    public HotelRights(StaffDirectory directory, StaffProfile profile,bool owner,DateTime now,int localHour)
    {
        Profile=profile;
        Owner=owner;
        RecoveryEnabled=owner && directory.TestRecovery;
        if(owner){CanSetLanguage=true;Actions.UnionWith(Catalogue);return;}
        var basis=directory.Role(profile.Role);
        if(basis==null || profile.Until<=now || localHour<profile.Start || localHour>=profile.End) return;
        CanSetLanguage=profile.Role=="Manager" && !profile.Deny.Contains("settings");
        Actions.UnionWith(basis);
        if(profile.ExceptionsEnd==null || profile.ExceptionsEnd>now) Actions.UnionWith(profile.Allow);
        Actions.IntersectWith(Catalogue);
        Actions.ExceptWith(profile.Deny);
    }
    public bool Page(string? path)=>path switch
    {
        "/BookingRequests"=>Has("direct.review"),
        "/AuditRecovery"=>RecoveryEnabled,
        "/Staff"=>Owner || Has("approve"),
        "/Homepage/Index"=>Has("reports"),
        "/Stock"=>Profile.Rooms==null && Has("stock.view"),
        "/Expenses"=>Profile.Rooms==null && Has("expense") && Has("finance.read"),
        "/Reports"=>Has("reports"),
        "/Finalized/Index"=>Has("reports") || Has("finance.read"),
        "/Transactions"=>Has("finance.read"),
        "/Finance"=>Has("finance.read") || Has("shifts") || Has("receipts") || Has("refund") || Has("expense") || Has("finance.close") || Has("finance.adjust"),
        "/Reserve/Index" or "/Reserve/Details"=>Has("reservations"),
        "/Calender/CalenderView"=>Has("calendar"),
        "/Availability/Index"=>Has("availability"),
        "/Reserve/Create" or "/Reserve/Builder"=>Has("create"),
        "/Reserve/Mixed"=>Has("create") && Has("holds"),
        "/Reserve/Edit"=>Has("edit") || Has("move"),
        "/Reserve/Amend"=>Has("amend"),
        "/Reserve/Delete"=>Has("cancel") || Has("reservations") && Has("edit"),
        "/Reserve/Tentative" or "/Reserve/Holds"=>Has("holds"),
        "/Reserve/Day"=>Has("day"),
        "/Reserve/Blocks"=>Has("groups"),
        "/Reserve/Guests"=>Has("guest.view"),
        "/Reserve/Care"=>Has("housekeeping"),
        "/Billing/Index"=>Has("bill.view"),
        "/Catalogue" or "/Inventory"=>Has("inventory"),
        "/RatePlans" or "/Occasions" or "/TypeRates"=>Has("rates"),
        "/Reserve/Agreements"=>Has("partners") && Has("price.contract"),
        "/PropertySettings"=>Has("settings") || CanSetLanguage,
        _ when path?.StartsWith("/Accommodation/")==true=>Has("inventory"),
        _ when path?.StartsWith("/ThirdParty/")==true=>Has("partners"),
        _ when path?.StartsWith("/FoodData/")==true || path?.StartsWith("/BeverageData/")==true=>Has("menu"),
        _=>false
    };

    // Retain existing service gates. Never confer the manager flag globally on a custom role.
    public StaffAccess ForPage(string? path)
    {
        if(!Page(path)) return StaffAccess.None;
        if(Owner) return StaffAccess.Manager;
        return path switch
        {
            "/Finance"=> (Has("finance.read")?StaffAccess.Finance:0) |
                (Has("shifts") || Has("receipts") || Has("refund") || Has("expense") || Has("finance.close") || Has("finance.adjust") ? StaffAccess.Cashier:0),
            "/Transactions" or "/Homepage/Index" or "/Finalized/Index"=>StaffAccess.Finance,
            "/Billing/Index"=>StaffAccess.Cashier,
            "/Catalogue"=>StaffAccess.Manager,
            "/Reserve/Create" when Has("bill.view") && Has("receipts")=>StaffAccess.Desk|StaffAccess.Cashier,
            "/Reserve/Holds" or "/Reserve/Tentative" when Has("settings")=>StaffAccess.Manager,
            "/Reserve/Care" when Has("inspect")=>StaffAccess.Manager,
            "/Reserve/Builder" when Has("occupancy")=>StaffAccess.Manager,
            "/BookingRequests" when Money("Deposit")=>StaffAccess.Desk|StaffAccess.Cashier,
            "/Reserve/Builder" when Money("Deposit")=>StaffAccess.Desk|StaffAccess.Cashier,
            "/Reserve/Blocks" or "/Reserve/Agreements" or "/Reserve/Day" or "/Reserve/Amend"=>StaffAccess.Manager,
            "/Reserve/Delete" when Has("cancel") && Has("approve")=>StaffAccess.Manager,
            _ when StaffPolicy.Allows(StaffAccess.Desk,path)=>StaffAccess.Desk,
            _=>StaffAccess.Manager
        };
    }

    public bool Handler(string? page,string? name,bool read,string? operation=null)
    {
        if(!Page(page))return false;
        if(read)return name switch {
            null or "OnGet" or "OnGetAsync"=>true,
            "OnGetMoveAsync"=>page=="/Reserve/Edit" && Has("move"),
            "OnGetCombinationsAsync"=>page=="/Availability/Index" && Page("/Reserve/Create"),
            "OnGetAvailableRoomsAsync"=>page is "/Reserve/Edit" or "/Reserve/Create" or "/Availability/Index",
            "OnGetNotesAsync" or "OnGetFoodItems" or "OnGetBeverageItems"=>page=="/Billing/Index",
            "OnGetDrawerAsync"=>page=="/Reserve/Index",
            "OnGetThirdPartyHandlerNameAsync"=>page is "/Reserve/Index" or "/Finalized/Index",
            _=>false};
        if(name==null || !name.StartsWith("OnPost",StringComparison.Ordinal))return false;
        return page switch
        {
            "/Staff"=>name switch {
                "OnPostReviewAsync"=>Has("approve"),
                "OnPostInviteAsync" or "OnPostPersonAsync" or "OnPostRoleAsync"=>Owner,_=>false},
            "/Billing/Index"=>name switch {
                "OnPostVoidTestAsync"=>RecoveryEnabled,
                "OnPostGuestMailAsync"=>Has("guest.view") && Has("bill.view"),
                "OnPostReassignAsync"=>Has("finance.adjust") && Has("approve"),
                "OnPostSplitTransferAsync"=>Has("move"),
                "OnPostCheckInAsync"=>Has("checkin"),
                "OnPostCheckOutAsync"=>Has("checkout"),
                "OnPostBillFinalizedAsync"=>Has("finalize"),
                "OnPostAsync" or "OnPostAddAdditionalChargesAsync"=>Has("charge"),
                "OnPostAddNoteAsync"=>Has("notes"),
                "OnPostDiscountAsync"=>Has("discount"),
                "OnPostDeletedddAsync"=>Has("void"),
                "OnPostEarlyCheckInAsync"=>Has("early"),
                "OnPostEditCheckoutDateAsync"=>Has("dates"),
                _=>false},
            "/Reserve/Edit"=>name switch {
                "OnPostMoveAsync"=>Has("move"),
                "OnPostAsync"=>Has("edit"),
                "OnPostReleaseLineAsync"=>Has("cancel"),
                "OnPostOptimizeAsync"=>Has("move") && Has("amend"),_=>false},
            "/Reserve/Guests"=>name switch {
                "OnPostSearchAsync"=>true,"OnPostMergeAsync"=>Has("guest.merge"),
                "OnPostSaveAsync" or "OnPostLinkAsync"=>Has("guest.edit"),_=>false},
            "/Reserve/Builder"=>name=="OnPostAsync" && (operation switch {
                "decide"=>Has("occupancy"),"hold" or "tentative" or "extend" or "release"=>Has("holds"),
                "linked" or "quote" or "confirm" or "distribute" or "recommend" or "history"=>true,_=>false}),
            "/Reserve/Day"=>name=="OnPostNoShowAsync" && Has("cancel"),
            "/Reserve/Create" when name=="OnPostVoucherAsync"=>Has("price.external"),
            "/Reserve/Create" when name=="OnPostPriceAsync"=>Has("create"),
            "/Reserve/Create" when name!="OnPostAsync"=>(name is "OnPostHoldAsync" or "OnPostReleaseAsync") && Has("holds"),
            "/Reserve/Care"=>name=="OnPostAsync",
            "/Reserve/Blocks"=>name is "OnPostBlockAsync" or "OnPostPickAsync",
            "/Reserve/Agreements"=>name is "OnPostPolicyAsync" or "OnPostAmendAsync" or "OnPostSourceAsync" or "OnPostTaskAsync" or "OnPostPublishAsync" or "OnPostRetireAsync",
            "/Reserve/Mixed"=>Has("holds") && name is "OnPostHoldAsync" or "OnPostCompleteAsync",
            "/Reserve/Tentative"=>name=="OnPostAsync" && (operation!="confirm" || Has("create")) && (operation!="limit" || Has("settings")),
            "/Accommodation/Types" or "/Accommodation/Create" or "/Accommodation/Edit" or "/Accommodation/Units" or "/Accommodation/Facilities" or "/TypeRates" or "/Occasions"
                =>name is "OnPostAsync" or "OnPostRoomTypeAsync" or "OnPostPreviewAsync",
            "/Stock" or "/Expenses"=>name=="OnPostAsync",
            "/Reports"=>Owner && name=="OnPostScheduleAsync",
            "/Transactions" or "/Homepage/Index" or "/Reserve/Index" or "/Finalized/Index" or "/Reserve/Details" or "/Calender/CalenderView" or "/Availability/Index"=>false,
            "/BookingRequests"=>name=="OnPostAsync" || (name is "OnPostSimulateAsync" or "OnPostCustomerAsync") && Has("direct.policy"),
            _=>name=="OnPostAsync"
        };
    }
    public bool Money(string kind)=>kind switch
    {
        "Open" or "Pause" or "Resume" or "CarryForward" or "Opening"=>Owner,
        "Float" or "Count"=>Has("shifts"),
        "Expense"=>Has("expense"),
        "Deposit" or "Pay" or "Collect"=>Has("receipts") && Has("bill.view"),
        "Refund" or "RefundDeposit"=>Has("refund") && Has("bill.view"),
        "Rate" or "Reconcile" or "Close" or "ApproveVariance"=>Has("finance.close"),
        "Apply" or "Transfer" or "InvoiceAR" or "MoveDeposit" or "Complimentary" or "ServiceCharge" or "Reverse"=>Has("finance.adjust"),
        _=>false
    };
}

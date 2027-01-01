using RazorPagesMovie.Data;
using Xunit;

public class HotelRightsTests
{
    static readonly DateTime Now=new(2026,1,1,12,0,0,DateTimeKind.Utc);
    static HotelRights Role(string role)=>new(new(),new(role,[],[]),false,Now,12);
    [Fact]
    public void DrawerRequiresReservationReadAccess()
    {
        var desk=Role("Receptionist");
        Assert.True(desk.Handler("/Reserve/Index","OnGetDrawerAsync",true));
        Assert.False(desk.Handler("/Reserve/Index","OnGetDrawerAsync",false));
        Assert.False(desk.Handler("/Reserve/Details","OnGetDrawerAsync",true));
        Assert.False(Role("Housekeeper").Handler("/Reserve/Index","OnGetDrawerAsync",true));
    }

    [Theory]
    [InlineData("Receptionist","/Reserve/Create",true)]
    [InlineData("Receptionist","/Finance",false)]
    [InlineData("Receptionist","/PropertySettings",false)]
    [InlineData("Receptionist","/Staff",false)]
    [InlineData("Manager","/PropertySettings",true)]
    [InlineData("Manager","/Staff",true)]
    [InlineData("Housekeeper","/Reserve/Care",true)]
    [InlineData("Housekeeper","/Reserve/Index",false)]
    [InlineData("Auditor","/Transactions",true)]
    [InlineData("Auditor","/Billing/Index",false)]
    [InlineData("Cashier","/Reports",false)]
    [InlineData("Accountant","/Finance",true)]
    public void Routes(string role,string page,bool expected)
    {
        var r=Role(role);
        Assert.Equal(expected,r.Page(page));
        Assert.Equal(expected,StaffPolicy.Allows(r.ForPage(page),page));
    }
    [Fact] public void LanguageAccessIsSeparateFromGeneralSettings()
    {
        Assert.True(Role("Manager").CanSetLanguage);
        Assert.False(Role("Manager").Has("settings"));
        Assert.True(new HotelRights(new(),new("Owner",[],[]),true,Now,12).CanSetLanguage);
        Assert.False(Role("Receptionist").CanSetLanguage);
        Assert.False(Role("Owner").CanSetLanguage);
        Assert.False(new HotelRights(new(),new("Manager",[],["settings"]),false,Now,12).CanSetLanguage);
        Assert.False(new HotelRights(new(),new("Manager",[],[],Now.AddDays(-1)),false,Now,12).CanSetLanguage);
        var directory=new StaffDirectory();
        directory.Roles["Custom"]=["settings"];
        var delegated=new HotelRights(directory,new("Custom",[],[]),false,Now,12);
        Assert.True(delegated.Has("settings"));
        Assert.False(delegated.CanSetLanguage);
    }
    [Fact] public void WorkspaceDefaultsToEnglishAndFallsBackForUnknownLabels()
    {
        Assert.Equal("en",new StaffDirectory().DeskLanguage);
        Assert.Equal("වෙන්කිරීම්",WorkspaceText.Translate("si","Reservations"));
        Assert.Equal("Reservations",WorkspaceText.Translate("en","Reservations"));
        Assert.Equal("Unknown",WorkspaceText.Translate("si","Unknown"));
    }
    [Fact] public void TemplateIsNotOwnership()
    {
        foreach(var role in HotelRights.Templates.Keys)
        {
            var r=Role(role);
            Assert.False(r.Money("Open"));
            Assert.False(r.Handler("/Staff","OnPostRoleAsync",false));
            Assert.False(r.Handler("/Staff","OnPostPersonAsync",false));
            Assert.False(r.Page("/UserManagement/Index"));
            Assert.False(r.Money("unknown"));
        }
        Assert.True(Role("Manager").Handler("/Staff","OnPostReviewAsync",false));
        Assert.False(Role("Receptionist").Handler("/Reserve/Builder","OnPostAsync",false,"decide"));
        Assert.False(Role("Cashier").Money("Refund"));
        Assert.True(Role("Cashier").Money("Pay"));
        Assert.False(Role("Auditor").Money("Pay"));
    }
    [Fact] public void RevocationExpiryAndDenyWin()
    {
        var d=new StaffDirectory();
        d.Roles["Night"]=["bill.view","charge"];
        var p=new StaffProfile("Night",["charge","discount"],["charge"],Now.AddHours(2),12,14,ExceptionsEnd:Now.AddHours(1));
        HotelRights At(int hour)=>new(d,p,false,Now.AddHours(hour-12),hour);
        Assert.Empty(At(11).Actions);
        Assert.False(At(12).Handler("/Billing/Index","OnPostAsync",false));
        Assert.True(At(12).Handler("/Billing/Index","OnPostDiscountAsync",false));
        Assert.False(At(13).Has("discount"));
        Assert.Empty(At(14).Actions);
        d.Roles.Clear();
        Assert.Empty(At(12).Actions);
    }
}

public sealed class AccessMatrixTests
{
    [Fact]
    public void EveryTemplateRejectsUnknownOperationsAndForeignAdministration()
    {
        var pages=new[]{"/Staff","/Finance","/Reports","/Reserve/Create","/Reserve/Builder","/Reserve/Care","/Reserve/Edit",
            "/Reserve/Tentative","/Billing/Index","/Reserve/Guests","/Inventory","/PropertySettings","/Transactions"};
        foreach(var role in HotelRights.Templates.Keys.Append("Owner"))
        {
            var r=new HotelRights(new(),new(role,[],[]),role=="Owner",DateTime.UtcNow,10);
            foreach(var page in pages)
            {
                Assert.False(r.Handler(page,"OnGetExportAll",true));
                Assert.False(r.Handler(page,"OnPostUnknownAsync",false));
                Assert.False(r.Handler(page,"OnGetAsync",false));
            }
            Assert.False(r.Page("/SwitchProperty"));
            Assert.False(r.Page("/Account/Register"));
            Assert.Equal(r.Owner,r.Handler("/Staff","OnPostPersonAsync",false));
            Assert.Equal(r.Owner,r.Money("Pause"));
        }
    }
    [Fact]
    public void ReadOnlyBillAndDeniedReceiptsStayRestricted()
    {
        var d=new StaffDirectory();
        d.Roles["Reader"]=["bill.view","receipts"];
        var r=new HotelRights(d,new("Reader",[],["receipts"]),false,DateTime.UtcNow,8);
        Assert.True(r.Handler("/Billing/Index","OnGetAsync",true));
        foreach(var h in new[]{"OnPostAsync","OnPostCheckOutAsync","OnPostCheckInAsync","OnPostDiscountAsync","OnPostDeletedddAsync","OnPostBillFinalizedAsync"})
            Assert.False(r.Handler("/Billing/Index",h,false));
        Assert.False(r.Money("Deposit"));
        Assert.False(r.Money("Refund"));
        Assert.True(r.RequiresMfa);
    }
}

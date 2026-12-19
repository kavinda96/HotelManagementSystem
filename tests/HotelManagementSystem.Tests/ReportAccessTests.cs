using RazorPagesMovie.Data;
using Xunit;

namespace HotelManagementSystem.Tests;

public class ReportAccessTests
{
    [Theory]
    [InlineData(StaffAccess.None,false,false)]
    [InlineData(StaffAccess.Desk,false,false)]
    [InlineData(StaffAccess.Cashier,false,false)]
    [InlineData(StaffAccess.Finance,false,true)]
    [InlineData(StaffAccess.Manager,true,true)]
    public void ReportsRespectRoles(StaffAccess access,bool hotel,bool journal)
    {
        Assert.Equal(hotel,StaffPolicy.Allows(access,"/Reports"));
        Assert.Equal(journal,StaffPolicy.Allows(access,"/Transactions"));
    }
}

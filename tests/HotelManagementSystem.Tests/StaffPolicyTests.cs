using RazorPagesMovie.Data;
using Xunit;

public class StaffPolicyTests
{
    [Theory]
    [InlineData("hotel:desk", "/Reserve/Create", true)]
    [InlineData("hotel:desk", "/Billing/Index", false)]
    [InlineData("hotel:desk", "/Finalized/Index", false)]
    [InlineData("hotel:cashier", "/Reserve/Delete", false)]
    [InlineData("hotel:cashier", "/Billing/Index", true)]
    [InlineData("hotel:finance", "/Finalized/Index", true)]
    [InlineData("hotel:finance", "/Billing/Index", false)]
    [InlineData("hotel:finance", "/PropertySettings", false)]
    [InlineData("hotel:desk", "/RatePlans", false)]
    [InlineData("hotel:manage", "/RatePlans", true)]
    [InlineData("hotel:manage", "/Accommodation/Edit", true)]
    [InlineData("hotel:manage", "/Rooms/Unknown", false)]
    [InlineData("hotel:manage", "/UserManagement/Index", false)]
    [InlineData("hotel:distribution", "/Reserve/Index", false)]
    [InlineData("platform:support", "/Reserve/Index", false)]
    [InlineData("Admin", "/Reserve/Index", false)]
    public void PageMatrix(string claim, string page, bool allow) =>
        Assert.Equal(allow, StaffPolicy.Allows(StaffPolicy.Grants([claim]), page));

    [Theory]
    [InlineData("OnPostEarlyCheckInAsync")]
    [InlineData("OnPostDiscountAsync")]
    [InlineData("OnPostDeletedddAsync")]
    [InlineData("OnPostSendEmailWithPDF")]
    [InlineData("OnPostEditCheckoutDateAsync")]
    public void RestrictedBilling(string method)
    {
        Assert.False(StaffPolicy.Billing(StaffAccess.Cashier, method));
        Assert.True(StaffPolicy.Billing(StaffAccess.Manager, method));
    }

    [Fact]
    public void DenyUnknownAndRequireMfaForCombinedGrants()
    {
        Assert.False(StaffPolicy.Billing(StaffAccess.Manager, "NewHandler"));
        Assert.False(StaffPolicy.Billing(StaffAccess.Desk, "OnPostAsync"));
        Assert.True(StaffPolicy.Billing(StaffAccess.Cashier, "OnPostAsync"));
        Assert.True(StaffPolicy.Privileged(StaffPolicy.Grants(["hotel:desk", "hotel:finance"])));
        Assert.False(StaffPolicy.Privileged(StaffAccess.Desk));
    }
}

public class SessionEvidenceTests
{
    [Theory]
    [InlineData("mfa", "same", true)]
    [InlineData("pwd", "same", false)]
    [InlineData("mfa", "different", false)]
    public async Task RefreshPreservesMfaOnlyForSameVerifiedUser(string method, string id, bool expected)
    {
        var current = new System.Security.Claims.ClaimsIdentity("cookie");
        current.AddClaim(new(System.Security.Claims.ClaimTypes.NameIdentifier, "same"));
        current.AddClaim(new("amr", method));
        var renewed = new System.Security.Claims.ClaimsIdentity("cookie");
        renewed.AddClaim(new(System.Security.Claims.ClaimTypes.NameIdentifier, id));
        await StaffPrincipalFactory.Refresh(new Microsoft.AspNetCore.Identity.SecurityStampRefreshingPrincipalContext
        {
            CurrentPrincipal = new(current),
            NewPrincipal = new(renewed)
        });
        Assert.Equal(expected, renewed.HasClaim("amr", "mfa"));
    }
}

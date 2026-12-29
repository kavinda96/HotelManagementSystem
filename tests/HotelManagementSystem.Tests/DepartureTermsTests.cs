using System.Text.Json;
using RazorPagesMovie.Services;
using Xunit;

public class DepartureTermsTests
{
    static Night Rate => new(1,new DateTime(2031,1,1),110m,10m,10m,null,null,null);
    [Theory]
    [InlineData("BOOKINGCOM",true)]
    [InlineData("AGODA",true)]
    [InlineData("P-19",true)]
    [InlineData("DIRECT",false)]
    [InlineData("WALK-IN",false)]
    [InlineData("HOTELWEBSITE",false)]
    public void SourceControlsWarningRegardlessOfPayer(string key,bool partner) =>
        Assert.Equal(partner,new DepartureSource(7,key,"Display",null).Partner);

    [Theory]
    [InlineData(true,110)]
    [InlineData(false,220)]
    public void GuestBillOnlyIncludesGuestNightsAfterSnapshotRoundTrip(bool agency,int guestTotal)
    {
        var start=Rate.Date;
        var guest=DepartureTerms.Assign(Rate with {Date=start.AddDays(1)},"Guest",0);
        var partner=DepartureTerms.Assign(Rate with {Date=start.AddDays(2)},"Partner",10);
        var free=DepartureTerms.Assign(Rate with {Date=start.AddDays(3)},"Free",0);
        var sale=new StaySnapshot(start,start.AddDays(4),"USD",2,agency,1,0,1,1,0,[Rate,guest,partner,free]);
        var saved=JsonSerializer.Deserialize<StaySnapshot>(JsonSerializer.Serialize(sale))!;
        Assert.Equal((decimal)guestTotal,DepartureTerms.GuestEstimate(saved,999));
        Assert.Equal(121m,partner.Gross);
        Assert.Equal(11m,partner.IncludedTax);
        Assert.Equal(0m,free.Gross);
        Assert.Equal(0m,free.IncludedTax);
        Assert.Equal(agency?10m:20m,saved.Nights.Where(n=>DepartureTerms.Guest(n,agency)).Sum(n=>n.IncludedTax));
        Assert.Equal(110m,saved.Nights[0].Gross);
        Assert.Null(saved.Nights[0].Payer);
        Assert.Equal(agency?0m:110m,DepartureTerms.GuestEstimate(saved with {Nights=[Rate,partner]},null));
    }

    [Fact]
    public void UnknownPayersFailClosed(){
        Assert.Throws<PricingUnavailable>(()=>DepartureTerms.Assign(Rate,"Other",0));
        Assert.Throws<PricingUnavailable>(()=>DepartureTerms.Guest(Rate with {Payer="Other"},false));
    }
}

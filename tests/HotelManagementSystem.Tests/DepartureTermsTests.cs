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

    [Theory]
    [InlineData("Partner",0)]
    [InlineData("Guest",100)]
    public void OneTotalOnlyAcrossAddedNights(string payer,int guest)
    {
        List<Night> nights=[Rate];
        for(int i=1;i<=3;i++) nights.Add(Rate with {Date=Rate.Date.AddDays(i),Payer=payer});
        DepartureTerms.PriceExtension(nights,Rate.Date.AddDays(1),payer,"Agreed",100m,_=>true);
        Assert.Equal(Rate,nights[0]);
        Assert.Equal(new decimal[]{33.33m,33.34m,33.33m},nights.Skip(1).Select(n=>n.Gross));
        Assert.Equal(210m,nights.Sum(n=>n.Gross));
        Assert.Equal((decimal)guest,nights.Where(n=>DepartureTerms.Guest(n,true)).Sum(n=>n.Gross));
    }

    [Fact]
    public void PublishedOnlyForGuestAndOverridesRequirePermission()
    {
        List<Night> added=[Rate with {Payer="Guest"}];
        DepartureTerms.PriceExtension(added,Rate.Date,"Guest","Published",null,_=>false);
        Assert.Equal(110m,added.Single().Gross);
        Assert.Throws<PricingUnavailable>(()=>DepartureTerms.PriceExtension(added,Rate.Date,"Partner","Published",null,_=>true));
        Assert.Throws<PricingUnavailable>(()=>DepartureTerms.PriceExtension(added,Rate.Date,"Guest","Published",50,_=>true));
        foreach(var amount in new decimal?[]{null,0,-1,10.123m})
            Assert.Throws<PricingUnavailable>(()=>DepartureTerms.PriceExtension(added,Rate.Date,"Guest","Agreed",amount,_=>true));
        foreach(var amount in new[]{90m,120m})
            Assert.Throws<PricingUnavailable>(()=>DepartureTerms.PriceExtension(added,Rate.Date,"Guest","Agreed",amount,p=>p=="price.negotiate"));
    }

    [Theory]
    [InlineData("Published",null,330)]
    [InlineData("Agreed","100",210)]
    public void DirectExtensionKeepsOriginalAndBillsOnlySelectedAddition(string mode,string? input,int expected)
    {
        var start=Rate.Date;
        List<Night> nights=[Rate,Rate with {Date=start.AddDays(1),Payer="Guest"},
            Rate with {Date=start.AddDays(2),Payer="Guest"}];
        DepartureTerms.PriceExtension(nights,start.AddDays(1),"Guest",mode,
            input==null?null:decimal.Parse(input,System.Globalization.CultureInfo.InvariantCulture),_=>true);
        var sale=new StaySnapshot(start,start.AddDays(3),"USD",2,false,null,0,1,1,0,nights);
        Assert.Equal(Rate,nights[0]);
        Assert.Equal((decimal)expected,DepartureTerms.GuestEstimate(sale,0));
    }
}

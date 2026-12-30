using RazorPagesMovie.Services;
using RazorPagesMovie.Data;
using Xunit;
namespace HotelManagementSystem.Tests;

public sealed class SourcePricingTests
{
    static decimal[] Price(string mode,string values)=>SourcePricing.Calculate([[50,50,60],[50,50,60],[70,70,80]],
        new SaleInput(Method:"Negotiated",Mode:mode,Values:values),0);
    [Theory]
    [InlineData("Standard", 32000)]
    [InlineData("Negotiated", 26000)]
    public void TwoRoomsThreeAdults(string method,int expected)
    {
        var split=DeskPolicy.SplitGuests([42,9],3,[2,1]);
        OccupancyRules.ValidateParty(split.Values.SelectMany(p=>p).ToArray(),3);
        var rules=new OccupancyRules{Normal=2,Physical=2};
        Assert.Equal(2,split[42].Length);
        Assert.Single(split[9]);
        foreach(var guests in split.Values) Assert.Null(rules.Check(guests,0,0,2,0));
        var prices=SourcePricing.Calculate([[16000m],[16000m]],new SaleInput(Method:method,Mode:"Total",Values:"26000"),0);
        Assert.Equal((decimal)expected,prices.Sum());
        Assert.Throws<PricingUnavailable>(()=>DeskPolicy.SplitGuests([42,9],3,[1,1]));
        Assert.Throws<PricingUnavailable>(()=>DeskPolicy.SplitGuests([42,9],3,[3,0]));
        Assert.Throws<PricingUnavailable>(()=>rules.Check(DeskPolicy.SplitGuests([42,9],4,[3,1])[42],0,0,2,0));
    }

    [Fact]
    public void MultiRoomNightlyAndRoundedTotals()
    {
        Assert.Equal(540m,Price("Nights","50,50,60,50,50,60,70,70,80").Sum());
        Assert.Equal(539.99m,Price("Total","539.99").Sum());
        Assert.Equal(500m,Price("Rooms","150,150,200").Sum());
        Assert.Equal(450m,Price("Night","50").Sum());
        Assert.Equal(486m,Price("Percent","-10").Sum());
        Assert.Equal(550m,Price("Change","10").Sum());
        Assert.Equal(new decimal[]{33.33m,33.34m,33.33m},SourcePricing.Allocate([1,1,1],100));
    }
    [Theory]
    [InlineData("Total","-1")]
    [InlineData("Rooms","1,2")]
    [InlineData("Nights","1,2")]
    [InlineData("Night","0.001")]
    [InlineData("Percent","-100")]
    [InlineData("Change","-540")]
    [InlineData("Total","0.01")]
    public void RejectsBadOverrides(string mode,string values)=>Assert.Throws<PricingUnavailable>(()=>Price(mode,values));
    [Fact]
    public void PublishedAndNegotiatedRemainIndependent()
    {
        decimal[][] room=[[100,100,100]];
        Assert.Equal(240m,SourcePricing.Calculate(room,new SaleInput(Method:"External",Values:"240"),0).Sum());
        Assert.Equal(330m,SourcePricing.Calculate(room,new SaleInput(),10).Sum());
        Assert.Equal(0m,SourcePricing.Calculate(room,new SaleInput(Method:"Complimentary"),0).Sum());
        Assert.Equal(300m,room[0].Sum());
        Assert.DoesNotContain("price.free",HotelRights.Templates["Receptionist"]);
    }
}

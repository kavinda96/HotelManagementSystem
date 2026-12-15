using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class OccasionTests
{
    [Fact]
    public void RelativePricesFollowEachBaseAndProtectExplicitDates()
    {
        var first=new DateTime(2031,12,23);
        var rule=new Occasion(Guid.NewGuid(),"Holiday",first,first.AddDays(5),40,0,0);
        foreach(var price in new[]{35m,50m,75m})
        {
            var c=new RateCalendar{Base=new(){USD=price,LKR=10000},Tax=10,Occasions=[rule],
                Windows=[new(first.AddDays(1),first.AddDays(2),new(){USD=200,LKR=50000},5)]};
            var saved=RateCalendar.Publish("A",1,c,"test");
            var read=RateCalendar.Read(saved);
            Assert.Equal(price*1.4m,TypePricing.Resolve(saved,read,first,"USD").Gross);
            Assert.Equal(14000m,read.Resolve(first).Amount.LKR);
            Assert.Equal(200m,read.Resolve(first.AddDays(1)).Amount.USD);
            Assert.Equal(price,read.Resolve(rule.End).Amount.USD);
            read.Occasions.Add(rule with {Id=Guid.NewGuid(),Start=first.AddDays(2)});
            Assert.False(read.Valid());
            Assert.False((rule with {Percent=0,USD=-price}).Valid(c.Base));
            Assert.Equal(price+25,(rule with {Percent=0,USD=25}).Apply(c.Base).USD);
            Assert.Equal(price*0.85m,(rule with {Percent=-15}).Apply(c.Base).USD);
        }
    }
}
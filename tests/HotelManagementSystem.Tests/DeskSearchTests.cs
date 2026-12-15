using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;
using System.Diagnostics;

namespace HotelManagementSystem.Tests;
public class DeskSearchTests
{
    private static readonly DateTime Day=new(2032,1,5);
    private static DeskType Type(string code,int capacity,int rooms,int first,decimal usd)
    {
        var rate=RateCalendar.Publish(code,1,new(){Base=new(){USD=usd,LKR=usd*300}},"test");
        return new(Guid.NewGuid(),code,new(){Normal=capacity,Physical=capacity},rate,
            Enumerable.Range(first,rooms).Select(i=>new DeskUnit(i,i.ToString(),capacity,1,"","Twin")).ToArray());
    }
    private static DeskRequest Four()=>new(Day,Day.AddDays(3),4,[],0,"USD",[]);
    [Fact]
    public void FourAdultsCanChooseManualOrCustomiseRankedResults()
    {
        var twin=Type("Twin",2,2,1,35);
        var triple=Type("Triple",3,1,3,75);
        var search=new DeskSearch(Four(),[triple,twin],[],Day);
        var results=search.Recommend();
        Assert.False(results.Incomplete);
        Assert.Equal(210m,results.Choices.First().Total);
        Assert.Single(results.Choices.Where(q=>q.Lines.All(l=>l.Input.Type==twin.Id)));
        Assert.Contains(results.Choices,q=>q.Total==330m);
        var manual=search.Build([new(twin.Id,null,null,[1,2]),new(twin.Id,1,null,[3,4])]);
        Assert.Equal(2,manual.Lines.First().Physical);
        Assert.Equal(210m,manual.Total);
        var requested=Four() with {Lines=[new(twin.Id,2,null,[]),new(twin.Id,null,null,[])]};
        var assigned=Assert.Single(new DeskSearch(requested,[twin],[],Day).Recommend(distribute:true).Choices);
        Assert.Equal(2,assigned.Lines[0].Physical);
        Assert.Equal(4,assigned.Lines.SelectMany(l=>l.Party).Distinct().Count());
        Assert.Throws<PricingUnavailable>(()=>search.Build([new(twin.Id,1,null,[1,2]),new(twin.Id,1,null,[3,4])]));
        Assert.Throws<PricingUnavailable>(()=>search.Build([new(twin.Id,null,null,[1,2,3]),new(twin.Id,null,null,[4])]));
        Assert.Throws<PricingUnavailable>(()=>search.Build([new(twin.Id,null,null,[1,2]),new(twin.Id,null,null,[2,4])]));
        Assert.Throws<PricingUnavailable>(()=>search.Build([new(twin.Id,null,null,[1,2])]));
        Assert.True(search.Recommend(limit:1).Incomplete);
    }
    [Fact]
    public void HardLimitsCannotBeApprovedAway()
    {
        var rules=new OccupancyRules{Physical=3,Normal=2,ExtraBeds=1,OccupancyApproval=true};
        PartySlot[] party=[new(1,"Adult",null),new(2,"Adult",null),new(3,"Adult",null)];
        Assert.Equal("Occupancy",rules.Check(party,1,0,2,0)!.Rule);
        Assert.Throws<PricingUnavailable>(()=>rules.Check(party,0,0,2,0));
        Assert.Throws<PricingUnavailable>(()=>(rules with {Physical=2}).Check(party,1,0,2,0));
        Assert.Throws<PricingUnavailable>(()=>rules.Check([new(1,"Child",6)],0,0,2,1));
        Assert.Throws<PricingUnavailable>(()=>rules.Check([party[0],new(2,"Infant",null)],0,0,2,1));
        Assert.Throws<PricingUnavailable>(()=>rules.Check([party[0],new(2,"Child",14)],0,0,2,1));
    }
    [Fact]
    public void BenchmarkInteractiveAndBoundedSearch()
    {
        var catalogue=Enumerable.Range(1,8).Select(i=>Type($"T{i}",2,40,i*100,i+30)).ToArray();
        var times=new List<double>();
        for(int i=0;i<20;i++)
        {
            var clock=Stopwatch.StartNew();
            Assert.Equal(10,new DeskSearch(Four(),catalogue,[],Day).Recommend().Choices.Length);
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        Assert.True(times.Order().ElementAt(18)<1000);
        var watch=Stopwatch.StartNew();
        Assert.True(new DeskSearch(Four() with {Adults=45},catalogue,[],Day).Recommend(500,1000).Incomplete);
        Assert.True(watch.Elapsed.TotalSeconds<3);
    }
}

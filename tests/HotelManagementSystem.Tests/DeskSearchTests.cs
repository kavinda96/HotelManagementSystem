using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;
using System.Diagnostics;

namespace HotelManagementSystem.Tests;
public class DeskSearchTests
{
    [Fact]
    public void OccupancyAndPriceFormsPreserveEachOtherAndKeepSubmittedVersion()
    {
        var saved = new OccupancyRules { Version=7, Physical=4, Normal=3, Infants=1, ShareBed=true,
            OccupancyApproval=true, Evidence="Permit", Extra=new(){USD=15,LKR=4500}, Cot=new(){USD=3,LKR=900} };
        var input = new OccupancyRules { Version=6, Normal=2, Physical=2, Evidence="Other",
            Extra=new(){USD=9,LKR=2700}, Cot=new(){USD=1,LKR=300} };
        Assert.Equal(saved with {Version=6,Extra=input.Extra,Cot=input.Cot},
            RazorPagesMovie.Pages.Accommodation.OccupancyModel.MergeSection(input,saved,true));
        Assert.Equal(input with {Extra=saved.Extra,Cot=saved.Cot},
            RazorPagesMovie.Pages.Accommodation.OccupancyModel.MergeSection(input,saved,false));
        Assert.Throws<PricingUnavailable>(() =>
            RazorPagesMovie.Pages.Accommodation.OccupancyModel.MergeSection(input,null,true));
    }

    private static readonly DateTime Day=new(2032,1,5);
    private static DeskType Type(string code,int capacity,int rooms,int first,decimal usd)
    {
        var rate=RateCalendar.Publish(code,1,new(){Base=new(){USD=usd,LKR=usd*300}},"test");
        return new(Guid.NewGuid(),code,new(){Normal=capacity,Physical=capacity},rate,
            Enumerable.Range(first,rooms).Select(i=>new DeskUnit(i,i.ToString(),capacity,1,"","Twin")).ToArray());
    }
    [Fact]
    public void AccommodationControlsFamilyEligibilityWithOrWithoutPricingPlan()
    {
        var suite=Type("Family",3,1,1,40);
        var rules=suite.Rules with {Version=1,ChildThrough=15};
        suite=suite with {Rules=rules};
        var request=new DeskRequest(Day,Day.AddDays(1),2,[14],0,"USD",[]);
        var terms=new PlanTerms { Types=[suite.Id],Name="Family",Mode="Fixed",ChildThrough=10,
            YoungThrough=5,Child=new(){USD=7},IncludedAdults=1,ExtraAdult=new(){USD=4} };
        var rate=new RatePlan {Code="FAMILY",Version=1,Rules=System.Text.Json.JsonSerializer.Serialize(terms)};
        var line=new DeskLine(suite.Id,1,rate.Id,[1,2,3]);
        var search=new DeskSearch(request,[suite],[rate],Day);
        Assert.True(rules.Fits(request.Party(),3,1));
        Assert.Equal(51m,search.Build([line]).Total);
        Assert.Equal(40m,search.Build([line with {Plan=null}]).Total);
        foreach(var limited in new[]{rules with {ChildThrough=13},rules with {Normal=2,Physical=2},
            OccupancyRules.Default(new AccommodationType{Adults=2,Children=1})})
        {
            Assert.False(limited.Fits(request.Party(),3,1));
            var restricted=new DeskSearch(request,[suite with {Rules=limited}],[rate],Day);
            Assert.Throws<PricingUnavailable>(()=>restricted.Build([line]));
            Assert.Throws<PricingUnavailable>(()=>restricted.Build([line with {Plan=null}]));
        }
        Assert.False(rules.Fits(request.Party(),3,0));
        Assert.False(rules.Fits(request.Party(),1,1));
    }

    [Fact]
    public void LinkedRoomsRespectSupervisionForEachOccupiedRoom()
    {
        var policy = new OccupancyRules { Normal=2,Physical=3,Supervision=2 };
        Assert.True(OccupancyRules.FitsGroup(2,[(policy,3),(policy,3)]));
        Assert.False(OccupancyRules.FitsGroup(3,[(policy,3),(policy,3)]));
        Assert.True(OccupancyRules.FitsGroup(4,[(policy,3),(policy,3)]));
        Assert.False(OccupancyRules.FitsGroup(4,[(policy,3),(policy,1)]));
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
    public void CommercialPriorityAndPreferredRoomsNeverReplaceExactSelection()
    {
        var a=Type("Garden",2,2,1,20);
        var b=Type("Lake",2,2,3,40);
        b=b with {Rules=b.Rules with {Priority=1}};
        var result=new DeskSearch(Four() with {Rank="Property"},[a,b],[],Day).Recommend();
        Assert.All(result.Choices.First().Lines,l=>Assert.Equal(b.Id,l.Input.Type));
        var query=new DeskSearch(Four() with {PreferredRoom=4},[a,b],[],Day);
        Assert.Contains(query.Recommend().Choices.First().Lines,l=>l.Physical==4);
        Assert.Equal(3,query.Build([new(a.Id,null,null,[1,2]),new(b.Id,3,null,[3,4])]).Lines[1].Physical);
    }

    [Fact]
    public void DifferentPlansOnOneStayKeepIndependentCalculationsAndEligibility()
    {
        var a=Type("Lake",2,1,1,40);
        var b=Type("Garden",2,1,2,50);
        RatePlan Plan(DeskType type,string code,string mode,decimal adjustment)=>new(){
            Code=code,Version=1,Rules=System.Text.Json.JsonSerializer.Serialize(new PlanTerms{
                Types=[type.Id],Mode=mode,Name=code,Meals="Breakfast",IncludedAdults=2,
                Nightly=new(){USD=mode=="Absolute"?adjustment:0},Percent=mode=="Percent"?adjustment:0})};
        var first=Plan(a,"BB","Absolute",45);
        var second=Plan(b,"FLEX","Percent",10);
        var search=new DeskSearch(Four() with {Meal="Breakfast"},[a,b],[first,second],Day);
        var quote=Assert.Single(search.Recommend().Choices);
        Assert.Equal(300m,quote.Total);
        Assert.Equal(2,quote.Lines.Select(l=>l.Nights.First().Plan!.Id).Distinct().Count());
        Assert.Throws<PricingUnavailable>(()=>search.Build([new(a.Id,null,second.Id,[1,2]),new(b.Id,null,first.Id,[3,4])]));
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
        var firstPage=new DeskSearch(Four(),catalogue,[],Day).Recommend();
        Assert.NotNull(firstPage.Next);
        var secondPage=new DeskSearch(Four(),catalogue,[],Day).Recommend(cursor:firstPage.Next);
        Assert.Equal(10,secondPage.Choices.Length);
        Assert.True(secondPage.Choices.First().Total>=firstPage.Choices.Last().Total);
        Assert.Throws<PricingUnavailable>(()=>new DeskSearch(Four(),catalogue.Skip(1).ToArray(),[],Day).Recommend(cursor:firstPage.Next));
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

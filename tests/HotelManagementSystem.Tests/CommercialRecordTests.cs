using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class CommercialRecordTests
{
    private static readonly DateTime Start = new(2035,1,5);
    private static Night Charge(int room, int offset) =>
        new(room,Start.AddDays(offset),50m,10m,4.55m,null,null,null,TypeKey:"Twin");
    private static StaySnapshot Sample() =>
        new(Start,Start.AddDays(2),"USD",4,false,null,0,0,1,200,
            [Charge(1,0),Charge(2,0),Charge(1,1),Charge(2,1)]);

    [Fact]
    public void IdenticalPhysicalFootprintCanBeTwoPrivateLinesOrOneBuyout()
    {
        var prior = new Dictionary<int,Guid>();
        var separate = CommercialRecord.FromDesk(Sample(),null,prior);
        Assert.Equal(2,separate.Lines.Select(l=>l.LineId).Distinct().Count());
        Assert.Equal(4,separate.Party.Length);
        Assert.All(separate.Party,s=>Assert.Equal("Unknown",s.Kind));
        var product = Guid.NewGuid();
        var group = Assert.Single(CommercialRecord.FromDesk(Sample(),product,prior).Lines);
        Assert.Equal(product,group.ProductId);
        Assert.Null(group.TypeKey);
        Assert.Equal(2,group.Rooms.Length);
        Assert.Equal(2,group.Nights.Length);
        Assert.All(group.Nights,n=>Assert.Equal(9.10m,n.IncludedTax));
        Assert.Equal(200m,group.Nights.Sum(n=>n.Gross));
    }

    [Fact]
    public void IncompleteAndDuplicateComponentNightsFailClosed()
    {
        var stay = Sample();
        stay.Nights.RemoveAt(3);
        Assert.Throws<PricingUnavailable>(()=>CommercialRecord.FromDesk(stay,Guid.NewGuid(),new Dictionary<int,Guid>()));
        stay.Nights.Add(Charge(1,1));
        Assert.Throws<PricingUnavailable>(()=>CommercialRecord.FromDesk(stay,Guid.NewGuid(),new Dictionary<int,Guid>()));
    }

    [Fact]
    public void PartyIsIndependentOfCustomerAndUsesOnlyAcceptedAges()
    {
        var plan = new SoldPlan(Guid.NewGuid(),"BB",3,"Breakfast","Daily","Deposit","Terms",2,[8]);
        var stay = Sample() with { Guests=3, Nights=[Charge(1,0) with {Plan=plan},Charge(1,1) with {Plan=plan}] };
        var record = CommercialRecord.FromDesk(stay,null,new Dictionary<int,Guid>());
        Assert.Equal(new[]{"Adult","Adult","Child"},record.Party.Select(p=>p.Kind));
        Assert.Equal(8,record.Party.Last().AgeYears);
        Assert.Equal(plan.Id,Assert.Single(record.Lines).PlanId);
    }
}

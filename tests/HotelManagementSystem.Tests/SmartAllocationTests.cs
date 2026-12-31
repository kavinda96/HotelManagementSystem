using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class SmartAllocationTests
{
    static readonly DateTime Start = new(2027,2,4), Move = new(2027,2,9), End = new(2027,2,12);
    static readonly RoomWindow Twin = new(4,"004",Guid.NewGuid(),"Twin","Twin","",Start,End);
    static readonly RoomWindow Double = new(101,"101",Guid.NewGuid(),"Double","Double","",Start,End);

    [Fact]
    public void DisabledByDefaultAndOwnerCanOnlyReadOnAvailability()
    {
        var state = new StaffDirectory();
        Assert.Equal("off",state.SmartRooms);
        var owner = new HotelRights(state,new StaffProfile("Manager",[],[]),true,DateTime.UtcNow,12);
        Assert.True(owner.Handler("/Availability/Index","OnGetCombinationsAsync",true));
        Assert.False(owner.Handler("/Availability/Index","OnGetCombinationsAsync",false));
        Assert.False(owner.Handler("/Reserve/Create","OnGetCombinationsAsync",true));
    }

    [Fact]
    public void ContinuousFirstThenFiveAndThreeWithPermission()
    {
        var first = SmartAllocation.FreeEdge(Twin,Start,End,[(Move,End)],true)!;
        var result = SmartAllocation.Rank([first,Double],[Double],Start,End,true,1,null);
        Assert.Equal(2,result.Count);
        Assert.Null(result[0].Second);
        Assert.Equal("004",result[1].First.Number);
        Assert.Equal("101",result[1].Second!.Number);
        Assert.Equal(5,(result[1].Move-Start).Days);
        Assert.Equal(3,(End-result[1].Move).Days);
        Assert.Empty(SmartAllocation.Rank([first],[Double],Start,End,false,1,null));
        Assert.Empty(SmartAllocation.Rank([first],[Double],Start,End,true,1,Move.AddDays(1)));
        Assert.Empty(SmartAllocation.Rank([first],[Double],Start,End,true,4,Move));
    }

    [Fact]
    public void HalfOpenTurnoverAndGaps()
    {
        var a = SmartAllocation.FreeEdge(Twin,Start,End,[(Start.AddDays(-3),Start),(Move,End)],true)!;
        var b = SmartAllocation.FreeEdge(Double,Start,End,[(Start,Move),(End,End.AddDays(3))],false)!;
        Assert.Single(SmartAllocation.Rank([a],[b],Start,End,true,1,Move));
        Assert.Empty(SmartAllocation.Rank([a],[b with {From=Move.AddDays(1)}],Start,End,true,1,null));
        Assert.Null(SmartAllocation.FreeEdge(Twin,Start,End,[(Start,End)],true));
        Assert.Null(SmartAllocation.FreeEdge(Twin,Start,End,[(Start,End)],false));
    }

    [Fact]
    public void SameCategoryWinsAndSelfMovesAreExcluded()
    {
        var other = Twin with { Id=5,Number="005" };
        var routes = SmartAllocation.Rank([Twin with {Until=Move}],[Double,Twin,other],Start,End,true,1,null);
        Assert.Equal(2,routes.Count);
        Assert.Equal(other,routes[0].Second);
        Assert.Equal(Double,routes[1].Second);
    }
}

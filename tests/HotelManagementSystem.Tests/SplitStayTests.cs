using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class SplitStayTests
{
    static readonly DateTime Start=new(2027,2,4);
    static List<Night> Nights()=>Enumerable.Range(0,8).Select(i=>
        new Night(i<5?104:1,Start.AddDays(i),i<5?30:25,0,0,null,null,null){Split=true}).ToList();
    static StaySnapshot Stay(List<Night> nights)=>new(Start,Start.AddDays(8),"USD",2,false,null,0,0,1,0,nights);
    static List<RoomReservationcs> Rooms()=>[
        new(){ RoomId=104,CheckInDate=Start,CheckOutDate=Start.AddDays(5) },
        new(){ RoomId=1,CheckInDate=Start.AddDays(5),CheckOutDate=Start.AddDays(8) }];

    [Theory]
    [InlineData("Standard",225)]
    [InlineData("Negotiated",199)]
    [InlineData("External",199)]
    public void TwoSegmentsChargeEightNightsOnce(string method,int expected)
    {
        var nights=Nights();
        var amounts=SourcePricing.Calculate(nights.GroupBy(n=>n.RoomId).Select(g=>g.Select(n=>n.Gross).ToArray()).ToArray(),
            new SaleInput(Method:method,Values:"199"),0);
        var priced=nights.Select((n,i)=>SourcePricing.Reprice(n,amounts[i])).ToList();
        Assert.True(SplitStay.Matches(priced,Rooms(),Start,Start.AddDays(8)));
        var record=CommercialRecord.FromDesk(Stay(priced),null,new Dictionary<int,Guid>());
        Assert.Equal(2,record.Party.Length);
        Assert.Equal(5,record.Lines[0].Nights.Length);
        Assert.Equal(3,record.Lines[1].Nights.Length);
        Assert.Equal(Start.AddDays(5),record.Lines[0].Departure);
        Assert.Equal(record.Lines[0].Departure,record.Lines[1].Arrival);
        Assert.All(record.Lines,l=>Assert.Equal(new[]{1,2},l.Slots));
        Assert.Equal(expected,record.Lines.SelectMany(l=>l.Nights).Sum(n=>n.Gross));
        var previous=record.Lines.ToDictionary(l=>l.Rooms.Single(),l=>l.LineId);
        var saved=CommercialRecord.FromDesk(Stay(priced),null,previous);
        Assert.Equal(record.Lines.Select(l=>l.LineId),saved.Lines.Select(l=>l.LineId));
    }

    [Fact]
    public void SplitMarkerCannotRelaxOrdinaryBookingChecks()
    {
        var nights=Nights();
        var malformed=new[]{nights.Skip(1).ToList(),nights.Append(nights[0]).ToList(),
            nights.Select((n,i)=>i==3?n with {RoomId=1}:n).ToList(),
            nights.Select(n=>n with {Split=false}).ToList()};
        foreach(var batch in malformed)
            Assert.Throws<PricingUnavailable>(()=>CommercialRecord.FromDesk(Stay(batch),null,new Dictionary<int,Guid>()));
        var rooms=Rooms();
        rooms[0].CheckOutDate=Start.AddDays(6);
        Assert.False(SplitStay.Matches(nights,rooms,Start,Start.AddDays(8)));
    }

    [Fact]
    public void ExtensionFollowsLastRoomAndKeepsOriginalPrices()
    {
        var rooms=Rooms();
        var nights=Nights();
        nights.Add(nights.Last() with {Date=Start.AddDays(8),Gross=35});
        rooms[1].CheckOutDate=Start.AddDays(9);
        Assert.True(SplitStay.Matches(nights,rooms,Start,Start.AddDays(9)));
        Assert.Equal(260,nights.Sum(n=>n.Gross));
        nights[8]=nights[8] with {RoomId=104};
        Assert.False(SplitStay.Matches(nights,rooms,Start,Start.AddDays(9)));
    }
}

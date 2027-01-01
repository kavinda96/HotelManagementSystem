using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using RazorPagesMovie.Models;
using Xunit;

namespace HotelManagementSystem.Tests;

public class StabilityTests
{
    static readonly DateTime Start = new(2027,1,1);

    [Theory]
    [InlineData(0, 1, 3)]
    [InlineData(1, 1, 3)]
    [InlineData(2, 0, 0)]
    [InlineData(3, 1, 1)]
    [InlineData(2, -1, 3)]
    [InlineData(3, 4, 3)]
    public void PhysicalNightsDoNotRewriteTheContract(int status,int actual,int expected)
    {
        var end = Start.AddDays(3);
        var stay = new Reservations { status=status, CheckInDate=Start, ExpectedCheckOutDate=end,
            RealCheckOutDate=Start.AddDays(actual), TotalFinalAmount=75 };
        Assert.Equal(Start.AddDays(expected), ManagementReports.OccupancyEnd(stay,end));
        Assert.Equal(end,stay.ExpectedCheckOutDate);
        Assert.Equal(75m,stay.TotalFinalAmount);
    }

    [Fact]
    public void EarlyDepartureExcludesLaterSplitRoom()
    {
        var stay = new Reservations { status=2, CheckInDate=Start, RealCheckOutDate=Start.AddDays(1) };
        Assert.True(ManagementReports.OccupancyEnd(stay,Start.AddDays(6)) < Start.AddDays(3));
        stay.RealCheckOutDate=default;
        Assert.Equal(Start.AddDays(3),ManagementReports.OccupancyEnd(stay,Start.AddDays(3)));
    }

    [Theory]
    [InlineData(true,0)]
    [InlineData(false,2)]
    [InlineData(true,5)]
    public void BoundedRankingMatchesExhaustiveOrdering(bool mixed,int fixedDay)
    {
        var end=Start.AddDays(8);
        var types=new[]{Guid.NewGuid(),Guid.NewGuid()};
        var rooms=Enumerable.Range(1,100).Select(i=>new RoomWindow(i,(i%19).ToString(),types[i%2],
            "Standard","","",Start,i%3==0?end:end.AddDays(-i%5))).ToList();
        var last=rooms.Select(r=>r with {From=Start.AddDays(r.Id%4),Until=end}).ToList();
        DateTime? move=fixedDay==0?null:Start.AddDays(fixedDay);
        var continuous=rooms.Where(r=>r.Until==end).OrderBy(r=>r.Number).Take(10).Select(r=>new RoomRoute(r,null,end));
        var splits=from a in rooms from b in last
                   let day=move??(a.Until<end.AddDays(-2)?a.Until:end.AddDays(-2))
                   where a.Id!=b.Id && (mixed || a.Type==b.Type) && day>=b.From && day<=a.Until
                   orderby a.Type!=b.Type, day descending,a.Number,b.Number
                   select new RoomRoute(a,b,day);
        Assert.Equal(continuous.Concat(splits.Take(10)).ToArray(),
            SmartAllocation.Rank(rooms,last,Start,end,mixed,2,move).ToArray());
    }

    [Fact]
    public async Task ConcurrentMailRetriesKeepOneCompletePayloadPerHotel()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var key=new string('A',64);
            var payloads=Enumerable.Range(1,12).Select(i=>new string((char)('a'+i),1000)).ToArray();
            await Task.WhenAll(payloads.Select(p=>Task.Run(()=>MailQueue.Stage(folder.FullName,key,p))));
            Assert.Contains(File.ReadAllText(Assert.Single(folder.GetFiles()).FullName),payloads);
            var other=Path.Combine(folder.FullName,"other");
            MailQueue.Stage(other,key,"different");
            Assert.Equal("different",File.ReadAllText(Path.Combine(other,key+".job")));
            Assert.Throws<ArgumentException>(()=>MailQueue.Stage(other,"../invalid","bad"));
        }
        finally { folder.Delete(true); }
    }
}

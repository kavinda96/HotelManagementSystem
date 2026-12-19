using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public sealed class HousekeepingStatusTests
{
    [Theory]
    [InlineData("Dirty", "Dirty")]
    [InlineData("Clean", "Clean")]
    [InlineData("Inspected", "Inspected")]
    public void LatestBedChangeAdvancesRoomVersion(string child,string expected)
    {
        Housekeeping.Entry[] rows=[
            new(){RoomId=4,Version=7,State="Inspected"},
            new(){RoomId=4,BedId=Guid.NewGuid(),Version=5,State="Dirty"},
            new(){RoomId=4,BedId=Guid.NewGuid(),Version=8,State=child},
            new(){RoomId=5,Version=9,State="Dirty"}];
        var room=Housekeeping.RoomStatus(rows,4);
        Assert.Equal(expected,room.State);
        Assert.Equal(8L,room.Version);
        Assert.Equal("Inspected",rows[0].State);
    }

    [Fact]
    public void IndividualInspectionCannotCertifyAnUnverifiedRoom()
    {
        var room=Housekeeping.RoomStatus([new(){RoomId=1,BedId=Guid.NewGuid(),Version=3,State="Inspected"}],1);
        Assert.Equal("Unverified",room.State);
        Assert.Equal(3L,room.Version);
    }
}

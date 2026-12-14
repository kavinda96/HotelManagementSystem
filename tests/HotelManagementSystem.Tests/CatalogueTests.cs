using RazorPagesMovie.Services;
using RazorPagesMovie.Models;
using RazorPagesMovie.Data;
using Xunit;

public class CatalogueTests
{
    [Fact]
    public void MappingRequiresExplicitCapacityAndCleanRoomNumbers()
    {
        var command = new CatalogueCommand { Code = "DBL", Layout = "Twin", Adults = 2 };
        Assert.False(AccommodationCatalogue.Valid(command));
        command.Children = 0;
        Assert.True(AccommodationCatalogue.Valid(command));
        Assert.Empty(AccommodationCatalogue.Inspect("suite", [new Room { RoomNo = "001", BedsCount = 1 }], []));
        Assert.Equal(2, AccommodationCatalogue.Inspect("suite", [new Room { RoomNo = "001" }], ["001"]).Length);
        Assert.True(StaffPolicy.Allows(StaffAccess.Desk, "/Catalogue"));
        Assert.False(StaffPolicy.Allows(StaffAccess.Finance, "/Catalogue"));
    }
}

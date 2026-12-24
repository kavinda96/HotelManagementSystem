using Keeper.Direct;
using Xunit;

public class WebsiteTests
{
    [Theory]
    [InlineData("Hotel Blue Sky",false)]
    [InlineData("Rita’s",true)]
    public void LandingIsEncodedAndLinksToTheConfiguredHost(string name,bool garden)
    {
        var draft=HotelSite.Starter(name,garden) with {Title="<script>bad()</script>",
            Rooms=[new("A+B","Suite","Two beds","Tea,Wi-Fi","/media/room.webp","Room")]};
        Assert.True(draft.Valid());
        var page=draft.Render(false,"example.invalid");
        Assert.DoesNotContain("<script>",page);
        Assert.Contains("/booking?room=A%2BB",page);
        Assert.Contains("https://example.invalid/",page);
        Assert.DoesNotContain("/BookingRequests",page);
        Assert.Contains("noindex",draft.Render(true));
        Assert.False((draft with {Cover="javascript:alert(1)",Caption="bad"}).Valid());
        Assert.False((draft with {Cover="/media/../admin.jpg",Caption="bad"}).Valid());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StockPhotosAreOnlyForEmptyPreviewSlots(bool garden)
    {
        var site=HotelSite.Starter("Example",garden);
        Assert.Contains("Sample photo",site.Render(false));
        Assert.DoesNotContain("images.unsplash.com",site.Render(false,"example.invalid"));
        var configured=site with {Cover="/media/cover.jpg",Caption="Pool",
            Rooms=[new("D","Double","Bedroom","Tea","/media/room.jpg","Bed")]};
        Assert.DoesNotContain("images.unsplash.com",configured.Render(false));
        Assert.Contains("/media/cover.jpg",configured.Render(false));
    }

    [Theory]
    [InlineData("Hotel Blue Sky")]
    [InlineData("Rita’s")]
    public void CoastGuideRespectsHotelCopyAndLocation(string name)
    {
        var site=HotelSite.Starter(name,false) with {Description="Our own introduction"};
        Assert.Contains("Our own introduction",site.Render(false));
        Assert.Contains("Galle Old Town",site.Render(false));
        Assert.Contains("Hikkaduwa_under_water.jpg",site.Render(false));
        Assert.Contains("Drone-view-thiranagama-beach-narigama.jpg",site.Render(false));
        Assert.Contains("CC BY-SA 4.0",site.Render(false));
        Assert.Contains("නාරිගම",site.Render(true));
        Assert.DoesNotContain("Galle Old Town",(site with {Location="Paris"}).Render(false));
    }
}

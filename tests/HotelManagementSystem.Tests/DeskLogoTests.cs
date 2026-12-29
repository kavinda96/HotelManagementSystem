using RazorPagesMovie.Data;
using Xunit;

public class DeskLogoTests
{
    [Fact]
    public void OnlyFixedSizePixelsCanBecomeWorkspaceImages()
    {
        Assert.Null(DeskLogo.Encode("https://example.invalid/logo"));
        Assert.Null(DeskLogo.Encode(new string('!',49152)));
        var pixels = new byte[96*96*4];
        pixels[0]=255;
        var logo = DeskLogo.Encode(Convert.ToBase64String(pixels));
        Assert.StartsWith("data:image/png;base64,iVBOR",logo);
        var png = Convert.FromBase64String(logo!.Split(',')[1]);
        Assert.Equal(96,png[19]);
        Assert.Equal(96,png[23]);
        Assert.Equal("IEND",System.Text.Encoding.ASCII.GetString(png[^8..^4]));
    }
}

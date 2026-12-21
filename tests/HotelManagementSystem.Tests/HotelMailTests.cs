using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using Xunit;
using Letter=RazorPagesMovie.Pages.Billing.IndexModel.Letter;

public class HotelMailTests
{
    [Fact]
    public void MailIsOptInAndDoesNotAcceptAddressLists(){
        Assert.False(new HotelMail().Enabled);
        Assert.Empty(new HotelMail().Automatic);
        Assert.False(HotelMail.Address("one@example.invalid,two@example.invalid"));
        Assert.Null(MailQueue.EventKind("Cancellation requested"));
        Assert.Equal("cancel",MailQueue.EventKind("Reservation cancelled"));
        Assert.Equal("refund",MailQueue.EventKind("Advance refunded"));
    }

    [Fact]
    public void InvoiceHasEncodedHtmlAndPdf(){
        if(!OperatingSystem.IsWindows())return;
        var letter=new Letter("invoice","Invoice #123","Demo","<script>guest</script>\nTotal: USD 50","guest@example.invalid");
        using var message=MailWorker.Build(new HotelMail{Sender="hotel@example.invalid"},letter,123);
        Assert.Equal(2,message.AlternateViews.Count);
        using var reader=new StreamReader(message.AlternateViews[1].ContentStream);
        Assert.Contains("&lt;script&gt;",reader.ReadToEnd());
        Assert.Single(message.Attachments);
        Assert.Equal("application/pdf",message.Attachments[0].ContentType.MediaType);
        using var pdf=new StreamReader(message.Attachments[0].ContentStream);
        Assert.StartsWith("%PDF",pdf.ReadLine());
    }
}

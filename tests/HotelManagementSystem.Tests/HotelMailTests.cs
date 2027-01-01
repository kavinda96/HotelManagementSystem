using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using Xunit;
using Letter=RazorPagesMovie.Pages.Billing.IndexModel.Letter;

public class HotelMailTests
{
    [Theory]
    [InlineData("Refund",null,true)]
    [InlineData("RefundDeposit",null,true)]
    [InlineData("RefundDeposit","Correction · duplicate",false)]
    [InlineData("Refund","Correction · mistake",false)]
    [InlineData("MoveDeposit",null,false)]
    [InlineData("Reverse",null,false)]
    public void RefundReceiptsRequireAnActualRefund(string kind,string? memo,bool expected)
    {
        var row=new StayReceipt {Kind=kind,Memo=memo!,Amount=-1m};
        Assert.Equal(expected,row.IsRefund);
        Assert.Equal(expected,MailQueue.EventKind(ActivityCommit.Money(kind,memo))=="refund");
    }

    [Fact]
    public void MailIsOptInAndDoesNotAcceptAddressLists(){
        Assert.False(new HotelMail().Enabled);
        Assert.Empty(new HotelMail().Automatic);
        Assert.False(HotelMail.Address("one@example.invalid,two@example.invalid"));
        Assert.Null(MailQueue.EventKind("Cancellation requested"));
        Assert.Equal("cancel",MailQueue.EventKind("Reservation cancelled"));
        Assert.Equal("refund",MailQueue.EventKind("Advance refunded"));
    }

    [Theory]
    [InlineData("Guest checked in","checkin")]
    [InlineData("Guest checked in early","checkin")]
    [InlineData("Guest checked out","checkout")]
    public void StayEventsAreIndependentOfInvoices(string action,string kind){
        Assert.Equal(kind,MailQueue.EventKind(action));
        Assert.True(HotelMail.Choices.ContainsKey(kind));
        Assert.True(MailQueue.StayNotice(kind));
        Assert.False(MailQueue.StayNotice("invoice"));
        Assert.Null(MailQueue.EventKind("Checkout date changed"));
    }

    [Theory]
    [InlineData("checkin","You’re checked in")]
    [InlineData("confirmation","Your stay is confirmed")]
    [InlineData("arrival","welcome you")]
    [InlineData("receipt","Payment received")]
    [InlineData("refund","Refund recorded")]
    [InlineData("checkout","Thank you for staying")]
    [InlineData("invoice","PDF attached")]
    [InlineData("cancel","Cancellation confirmed")]
    [InlineData("invite","Welcome to the team")]
    [InlineData("recovery","Reset your password")]
    [InlineData("test","Email is connected")]
    public void MessagesUseSafeOccasionLayout(string kind,string headline){
        var guest=kind is not ("invite" or "recovery" or "test");
        var letter=new Letter(kind,"Demo","Hotel <test>","Code: <test>","a@example.invalid"){
            Guest=guest?"Guest <test>":null,Content=["Total: USD 30","<test>"]
        };
        var html=HotelEmail.Render(letter,guest?42:0,"<test>");
        Assert.Contains(headline,html);
        Assert.DoesNotContain("<test>",html);
        Assert.Contains("&lt;test&gt;",html);
        if(guest)Assert.Contains("#42",html);
        if(kind=="cancel")Assert.Contains("We missed you",HotelEmail.Render(letter with{Title="No-show statement"},42,null));
    }

    [Fact]
    public void InvoiceHasEncodedHtmlAndPdf(){
        if(!OperatingSystem.IsWindows())return;
        var letter=new Letter("invoice","Invoice #123","Demo","<script>guest</script>\nTotal: USD 50","guest@example.invalid");
        var paper=new GuestPaper("Demo","Invoice","#123","Street","<script>guest</script>","Stay","101","Footer"){Currency="USD",Total="50.00"};
        for(int i=0;i<90;i++)paper.Charges.Add(["Room "+i,"1","0.50","0.50"]);
        paper.Charges.Add(["Meal","1","5.00","5.00"]);
        paper.Payments.Add(["20 Dec","Advance · R1","Cash","USD 51.00"]);
        paper.Payments.Add(["21 Dec","Refund · R2 for R1","Cash","USD -1.00"]);
        paper.Totals.Add(["Balance due · Paid","USD 0.00"]);
        letter=letter with { Paper=paper };
        Assert.Contains("Refund · R2 for R1",System.Net.WebUtility.HtmlDecode(paper.Html()));
        Assert.Contains("Balance due · Paid",System.Net.WebUtility.HtmlDecode(paper.Html()));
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

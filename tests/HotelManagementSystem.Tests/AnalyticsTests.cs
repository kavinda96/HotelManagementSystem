using RazorPagesMovie.Services;
using System.IO.Compression;
using Xunit;
public sealed class AnalyticsTests
{
    [Fact] public void PdfPaginatesWideTablesAndLongCells(){
        if(!OperatingSystem.IsWindows())return;
        var report=new ManagementReports(null!){Hotel="Test Hotel",View="daily",Start=new DateTime(2026,1,1),End=new DateTime(2026,1,2)};
        var table=new ReportTable("Guest payments","Receipt","Reference","Date","Method","Activity","Currency","Net","Staff");
        for(int i=0;i<90;i++)table.Add(i,"#25",report.Start,"Cash","Payment","LKR",125.50m,"Test User");
        table.Add(91,"#25",report.Start,"Card","Payment","LKR",-12m,new string('a',2200));
        using var input=new MemoryStream(ReportFiles.Pdf(report,new[]{table,new ReportTable("Empty","Guest")}));
        using var pdf=PdfSharp.Pdf.IO.PdfReader.Open(input,PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(pdf.PageCount>=5);
        Assert.True(pdf.Pages[0].Width.Point>pdf.Pages[0].Height.Point);
    }

    [Fact] public void StaffReportsPreferNamesAndFallBackToEmail(){
        Assert.Equal("Sam",ManagementReports.StaffLabel(" Sam ","desk@example.invalid"));
        Assert.Equal("desk@example.invalid",ManagementReports.StaffLabel(null,"desk@example.invalid"));
        Assert.Equal("Unknown staff",ManagementReports.StaffLabel(Guid.NewGuid().ToString(),null));
    }

    [Fact] public void RoomTypesUseTheHotelLabelAndHideUnmappedIdentifiers(){
        var key=Guid.NewGuid().ToString("N");
        var names=new Dictionary<string,string>{{key,"Deluxe Twin"}};
        Assert.Equal("Deluxe Twin",ManagementReports.RoomTypeLabel(names,key));
        Assert.Equal("Unclassified",ManagementReports.RoomTypeLabel(new Dictionary<string,string>(),key));
        Assert.Equal("Beach villa",ManagementReports.RoomTypeLabel(names,"Beach villa"));
    }

    [Fact] public void BothCountryReportsUseConsistentNames(){
        Assert.Equal(249,GuestCountries.Names.Distinct().Count());
        Assert.All(GuestCountries.Names,name=>Assert.Equal(name,GuestCountries.ReportingName(name)));
        Assert.Equal("Sri Lanka",GuestCountries.ReportingName(" lk "));
        Assert.Equal("United Kingdom",GuestCountries.ReportingName("UK"));
        Assert.Equal("Unknown",GuestCountries.ReportingName(null));
        Assert.Equal("Historical entry",GuestCountries.ReportingName("Historical entry"));
    }

    [Fact] public void RatiosHandleClosedInventoryAndRoomNights(){
        Assert.Null(ManagementReports.Percent(0,0));
        Assert.Equal(33.33m,ManagementReports.Percent(1,3));
        Assert.Equal(12500m,ManagementReports.Divide(50000m,4));
        var date=new DateTime(2026,1,1);
        Assert.True(ManagementReports.Inside(date,date,date.AddDays(1)));
        Assert.False(ManagementReports.Inside(date.AddDays(1),date,date.AddDays(1)));
    }
    [Fact] public void SpreadsheetCellsNeverEvaluateGuestContent(){
        Assert.StartsWith("\"'",ReportFiles.Cell(" =1+2"));
        Assert.Equal("\"-25\"",ReportFiles.Cell(-25m));
        var t=new ReportTable("Test","Guest","Net");
        t.Add("=1+2",-25m);
        using var book=new ZipArchive(new MemoryStream(ReportFiles.Workbook(t)));
        using var input=new StreamReader(book.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var xml=input.ReadToEnd();
        Assert.Contains("inlineStr",xml);
        Assert.DoesNotContain("<f>",xml);
        Assert.Contains("-25",xml);
    }

    [Fact] public void AdvancesCountOnceEvenWhenTransferred(){
        var rows=new[]{
            new StayReceipt{Kind="Deposit",Tender="Cash",Amount=10000m},
            new StayReceipt{Kind="MoveDeposit",Tender="Credit",Amount=-10000m},
            new StayReceipt{Kind="ReceiveDeposit",Tender="Cash",Amount=10000m},
            new StayReceipt{Kind="Pay",Tender="Card",Amount=40000m},
            new StayReceipt{Kind="Refund",Tender="Bank",Amount=-2500m}};
        Assert.Equal(47500m,rows.Where(ManagementReports.IsCollection).Sum(x=>x.Amount));
    }

    [Fact] public void CollectionsSeparateRefundsFromReceipts(){
        Assert.Equal((4500m,-650m,3850m),ManagementReports.CashTotals(new[]{2000m,2500m,-500m,-150m,0m}));
        Assert.Equal((0m,-50m,-50m),ManagementReports.CashTotals(new[]{-50m}));
        Assert.Equal((0m,0m,0m),ManagementReports.CashTotals(Array.Empty<decimal>()));
    }

    [Fact] public void BlankHistoryIsNotZeroRevenueAndNegativeRefundsStayNumeric(){
        Assert.Equal("—",ReportTable.Display(null));
        Assert.Equal("-42.50",ReportTable.Display(-42.50m));
        Assert.Null(ManagementReports.Divide(120m,0));
    }
}
